using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Threading;
using IOPath=System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        sealed class WorkspaceChanges:IDisposable
        {
            readonly ReviewBook book;
            readonly string source;
            readonly FileSystemWatcher watcher;
            readonly Dictionary<string,FileImage> previous=new Dictionary<string,FileImage>(StringComparer.OrdinalIgnoreCase);
            readonly HashSet<string> baseline=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            readonly HashSet<string> directories=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            readonly Dictionary<string,DateTime> originalTimes=new Dictionary<string,DateTime>(StringComparer.OrdinalIgnoreCase);
            readonly HashSet<string> changed=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            readonly HashSet<string> pending=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            readonly Dictionary<string,long> ids=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);
            readonly Dictionary<string,FileLineCounts> counts=new Dictionary<string,FileLineCounts>(StringComparer.OrdinalIgnoreCase);
            readonly Timer settle;
            long bytes;
            volatile bool incomplete;
            bool disposed;
            const long MemoryLimit=96L*1024*1024;
            public WorkspaceChanges(ReviewBook root,string name,CancellationToken token)
            {
                book=root;source=name;
                Snapshot(token);
                settle=new Timer(Drain,null,Timeout.Infinite,Timeout.Infinite);
                book.Capturing=true;
                try {
                    watcher=new FileSystemWatcher(book.Root) {
                        IncludeSubdirectories=true,InternalBufferSize=65536,
                        NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size
                    };
                    watcher.Created+=Note;watcher.Changed+=Note;watcher.Deleted+=Note;
                    watcher.Renamed+=delegate(object sender,RenamedEventArgs args) {
                        Queue(args.OldName);Queue(args.Name);
                    };
                    watcher.Error+=delegate { incomplete=true; };
                    watcher.EnableRaisingEvents=true;
                } catch (Exception) { incomplete=true; }
            }
            static bool Ignored(string relative)
            {
                if (String.IsNullOrEmpty(relative)) return true;
                var file=IOPath.GetFileName(relative);
                return relative.StartsWith(@".git\",StringComparison.OrdinalIgnoreCase) ||
                    relative.StartsWith("agenthub-check-",StringComparison.OrdinalIgnoreCase) ||
                    relative.StartsWith("agenthub-reply-",StringComparison.OrdinalIgnoreCase) ||
                    relative.StartsWith("agentHub-files-",StringComparison.OrdinalIgnoreCase) ||
                    file.StartsWith(".agenthub-edit-",StringComparison.OrdinalIgnoreCase);
            }
            void Snapshot(CancellationToken token)
            {
                var folders=new Queue<string>();
                folders.Enqueue(book.Root);
                while (folders.Count>0) {
                    token.ThrowIfCancellationRequested();
                    string folder=folders.Dequeue();
                    try {
                        using (var held=new BoundFolder(folder)) {
                            if (!SameFolder(folder,held.Path)) { incomplete=true;continue; }
                            foreach (string path in Directory.EnumerateFileSystemEntries(folder)) {
                                token.ThrowIfCancellationRequested();
                                if (baseline.Count>=30000) { incomplete=true;return; }
                                string relative=path.Substring(WithSeparator(book.Root).Length);
                                if (Ignored(relative)) continue;
                                try {
                                    var attributes=File.GetAttributes(path);
                                    if ((attributes & FileAttributes.ReparsePoint)!=0) continue;
                                    if ((attributes & FileAttributes.Directory)!=0) {
                                        if (!IOPath.GetFileName(path).Equals(".git",StringComparison.OrdinalIgnoreCase)) folders.Enqueue(path);
                                        continue;
                                    }
                                    baseline.Add(relative);
                                    if (FileImage.IsMedia(relative) || (attributes & FileAttributes.Offline)!=0) continue;
                                    var metadata=new FileInfo(path);
                                    long length=metadata.Length;
                                    if (length>FileImage.TextLimit || length+bytes>MemoryLimit) continue;
                                    var current=FileImage.Read(book.Root,relative);
                                    if (current.TextFile) {
                                        previous[relative]=current;bytes+=current.Length;
                                        originalTimes[relative]=metadata.LastWriteTimeUtc;
                                    }
                                } catch(IOException) {} catch(UnauthorizedAccessException) {}
                            }
                            directories.Add(folder);
                        }
                    } catch(IOException) { incomplete=true; }
                    catch(UnauthorizedAccessException) { incomplete=true; }
                }
            }
            void Note(object sender,FileSystemEventArgs args) { Queue(args.Name); }
            void Queue(string relative)
            {
                if (Ignored(relative)) return;
                lock (pending) {
                    if (disposed) return;
                    if (changed.Count>=2048 && !changed.Contains(relative)) { incomplete=true;return; }
                    changed.Add(relative);
                    pending.Add(relative);
                    if (pending.Count==1) settle.Change(85,Timeout.Infinite);
                }
            }
            void Capture(string name)
            {
                try {
                    var image=FileImage.Read(book.Root,name);
                    FileImage before;
                    if (!previous.TryGetValue(name,out before)) {
                        if (baseline.Contains(name)) { if (image.TextFile) incomplete=true;return; }
                        string parent=IOPath.GetDirectoryName(IOPath.Combine(book.Root,name));
                        if (!directories.Contains(parent) && incomplete) return;
                        before=FileImage.Missing;
                    }
                    if (!image.CanRestore) return;
                    if (!before.SameContent(image)) {
                        var entry=book.Record(name,before,image,source);
                        if (entry!=null) {
                            ids[name]=entry.Ticks;
                            counts.Remove(name);
                            if (!before.Exists || !image.Exists) counts[name]=DiffMap.CountChanges(entry);
                        }
                        bytes+=image.Length-before.Length;
                        if (bytes<=MemoryLimit || !image.Exists) previous[name]=image;
                        else { previous.Remove(name);baseline.Add(name);incomplete=true; }
                    }
                } catch (IOException) { if (disposed) incomplete=true; }
                catch(UnauthorizedAccessException) { incomplete=true; }
            }
            void Drain(object state)
            {
                lock(pending) {
                    if (disposed) return;
                    foreach (var name in pending) Capture(name);
                    pending.Clear();
                }
            }
            public void Dispose()
            {
                if (disposed) return;
                if (watcher!=null) watcher.Dispose();
                lock(pending) {
                    if (disposed) return;
                    disposed=true;
                    settle.Dispose();
                    try {
                        foreach (var original in originalTimes) {
                            if (changed.Contains(original.Key)) continue;
                            try {
                                if (File.GetLastWriteTimeUtc(IOPath.Combine(book.Root,original.Key))!=original.Value)
                                    changed.Add(original.Key);
                            } catch (IOException) { incomplete=true; }
                            catch (UnauthorizedAccessException) { incomplete=true; }
                        }
                        foreach(string name in changed) Capture(name);
                        if (ids.Count!=0) {
                            foreach (var change in book.Changes) {
                                long ticks;
                                if (!ids.TryGetValue(change.Name,out ticks) || ticks!=change.Ticks || counts.ContainsKey(change.Name)) continue;
                                var totals=DiffMap.CountChanges(change);
                                if (totals!=null) counts[change.Name]=totals;
                            }
                        }
                    } finally { book.Capturing=false;previous.Clear();originalTimes.Clear(); }
                }
            }
            public void Publish(Stage step)
            {
                foreach(string name in changed) {
                    string relative;
                    long ticks;
                    if (ids.TryGetValue(name,out ticks)) step.FileRevisions[name]=ticks;
                    else if (!BoundFolder.CheckFile(IOPath.Combine(book.Root,name),book.Root,out relative)) continue;
                    FileLineCounts totals;
                    if (counts.TryGetValue(name,out totals)) step.LineCounts[name]=totals;
                    if (!step.WorkFiles.Contains(name)) step.WorkFiles.Add(name);
                }
                step.FileNote=incomplete?"文件变化记录可能不完整，请打开目录核对。":
                    step.WorkFiles.Count==0?"未检测到仍保留在此目录中的新增或修改文件。":"";
            }
        }

        void RefreshBook(ReviewBook book)
        {
            if (closing || active==null) return;
            bool repaint=active.Tabs.Tree && active.Tabs.TreeBook==book;
            foreach (var file in active.Tabs.Open.Where(item=>item.Book==book)) {
                if (ObserveDisk(file)) repaint=true;
                var latest=book.Latest(file.Relative);
                if (!file.Dirty && latest!=null && latest!=file.Revision && file.Disk.SameContent(latest.After)) {
                    file.Revision=latest;file.Diff=latest.Status==0;repaint=true;
                }
            }
            if (repaint && tabHost!=null && !showingPreferences) DrawTabs();
        }
        Action stopWatching;
        void WatchOpenFiles(TabState tabs)
        {
            if (stopWatching!=null) stopWatching();
            var book=tabs.Current==null?tabs.TreeBook:tabs.Current.Book;
            if (book==null || book.AttachmentOnly || (tabs.Current==null && !tabs.Tree)) return;
            var debounce=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(190) };
            var watcher=new FileSystemWatcher();
            bool ended=false;
            try {
                watcher.Path=book.Root;
                watcher.IncludeSubdirectories=true;
                watcher.NotifyFilter=NotifyFilters.FileName|NotifyFilters.Size|NotifyFilters.LastWrite|NotifyFilters.DirectoryName;
                int queued=0;
                FileSystemEventHandler note=delegate(object sender,FileSystemEventArgs args) {
                    if (book.Capturing || Dispatcher.HasShutdownStarted || Interlocked.Exchange(ref queued,1)!=0) return;
                    Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate {
                        if (ended || closing) return;
                        debounce.Start();
                    }));
                };
                watcher.Created+=note;watcher.Deleted+=note;watcher.Changed+=note;
                watcher.Renamed+=delegate(object sender,RenamedEventArgs args) { note(sender,args); };
                debounce.Tick+=delegate {
                    debounce.Stop();Interlocked.Exchange(ref queued,0);
                    if (ended || book.Capturing || closing || active.Tabs!=tabs) return;
                    bool changed=false;
                    foreach(var file in tabs.Open.Where(item=>item.Book==book)) if (ObserveDisk(file)) changed=true;
                    if (changed) DrawTabs();
                    else if (refreshFileList!=null) refreshFileList();
                };
                watcher.EnableRaisingEvents=true;
                stopWatching=delegate {
                    ended=true;debounce.Stop();watcher.Dispose();stopWatching=null;
                };
            } catch (Exception) { watcher.Dispose(); }
        }
        Action refreshFileList;
    }
}
