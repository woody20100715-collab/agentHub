using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using IOPath=System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        sealed class EditRevision
        {
            internal string Name,Source;
            internal long Ticks;
            internal FileImage Before,After;
            internal int Status;
            internal string Kind { get { return !Before.Exists?"新建":!After.Exists?"删除":"修改"; } }
            internal string When { get { return new DateTime(Ticks,DateTimeKind.Utc).ToLocalTime().ToString("MM-dd HH:mm:ss"); } }
        }
        sealed class ReviewBook
        {
            internal readonly string Root,Id;
            readonly string store;
            readonly List<EditRevision> revisions=new List<EditRevision>();
            const int MaxEntries=240,ByteBudget=32*1024*1024;
            long bytes;
            int generation;
            Task saving=Task.FromResult(0);
            internal volatile bool StorageFailed;
            internal volatile bool Capturing;
            internal bool AttachmentOnly;
            internal ReviewBook(string root,string id,string state)
            {
                Root=root;Id=id;
                if (String.IsNullOrEmpty(state)) return;
                using (var hash=SHA256.Create()) {
                    string key=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(id+"\n"+root.ToUpperInvariant()))).Replace("-","");
                    store=IOPath.Combine(IOPath.GetDirectoryName(state),"file-reviews",key+".dat");
                }
                Load();
            }
            internal bool Available { get { return BoundFolder.Current(Root,Root,Id); } }
            internal EditRevision[] Changes { get { lock(revisions) return revisions.ToArray(); } }
            internal EditRevision Latest(string name)
            {
                lock(revisions) return revisions.FirstOrDefault(change=>SameFolder(change.Name,name));
            }
            internal EditRevision Record(string name,FileImage before,FileImage after,string source)
            {
                if (before==null || after==null || !before.CanRestore || !after.CanRestore || before.SameContent(after)) return null;
                lock(revisions) {
                    var last=Latest(name);
                    if (last!=null && last.Status==0 && last.After.SameContent(after) && last.Before.SameContent(before)) return last;
                    var revision=new EditRevision { Name=name,Before=before,After=after,Source=source,Ticks=DateTime.UtcNow.Ticks };
                    revisions.Insert(0,revision);
                    bytes+=before.Length+after.Length;
                    while (revisions.Count>MaxEntries || bytes>ByteBudget) {
                        var end=revisions[revisions.Count-1];
                        bytes-=end.Before.Length+end.After.Length;
                        revisions.RemoveAt(revisions.Count-1);
                    }
                    Persist();
                    return revision;
                }
            }
            internal void Mark(EditRevision revision,int status)
            {
                lock(revisions) {
                    if (revisions.Contains(revision)) { revision.Status=status;Persist(); }
                }
            }
            static FileImage ReadImage(BinaryReader reader,string name)
            {
                int length=reader.ReadInt32();
                if (length==-1) return FileImage.Missing;
                if (length<0 || length>FileImage.TextLimit) throw new InvalidDataException();
                byte[] buffer=reader.ReadBytes(length);
                if (buffer.Length!=length) throw new EndOfStreamException();
                return FileImage.FromBytes(buffer,name);
            }
            static void WriteImage(BinaryWriter writer,FileImage image)
            {
                writer.Write(image.Exists?image.Data.Length:-1);
                if (image.Exists) writer.Write(image.Data);
            }
            void Load()
            {
                try {
                    if (!File.Exists(store)) return;
                    if (new FileInfo(store).Length>ByteBudget+1048576) throw new InvalidDataException();
                    using (var memory=new MemoryStream(Unprotect(File.ReadAllBytes(store))))
                    using (var buffer=new DeflateStream(memory,CompressionMode.Decompress))
                    using (var reader=new BinaryReader(buffer,Encoding.UTF8)) {
                        if (reader.ReadString()!="agentHub/changes/1" || reader.ReadString()!=Id || !SameFolder(reader.ReadString(),Root))
                            throw new InvalidDataException();
                        int count=reader.ReadInt32();
                        if (count<0 || count>MaxEntries) throw new InvalidDataException();
                        for(int index=0;index<count;index++) {
                            var change=new EditRevision { Name=reader.ReadString(),Source=reader.ReadString(),Ticks=reader.ReadInt64(),Status=reader.ReadInt32() };
                            change.Before=ReadImage(reader,change.Name);change.After=ReadImage(reader,change.Name);
                            bytes+=change.Before.Length+change.After.Length;
                            if (bytes>ByteBudget || change.Ticks<0 || change.Ticks>DateTime.MaxValue.Ticks) throw new InvalidDataException();
                            revisions.Add(change);
                        }
                    }
                } catch(Exception) { StorageFailed=true;revisions.Clear();bytes=0; }
            }
            void Persist()
            {
                if (store==null || StorageFailed) return;
                int version=++generation;
                saving=saving.ContinueWith(delegate(Task previous) {
                    EditRevision[] edits;
                    lock(revisions) {
                        if (generation!=version || StorageFailed) return;
                        edits=revisions.ToArray();
                    }
                    try {
                        byte[] encoded;
                        using (var packed=new MemoryStream()) {
                            using (var buffer=new DeflateStream(packed,CompressionLevel.Fastest,true))
                            using (var writer=new BinaryWriter(buffer,Encoding.UTF8)) {
                                writer.Write("agentHub/changes/1");writer.Write(Id);writer.Write(Root);
                                writer.Write(edits.Length);
                                foreach (var change in edits) {
                                    writer.Write(change.Name);writer.Write(change.Source);writer.Write(change.Ticks);writer.Write(change.Status);
                                    WriteImage(writer,change.Before);WriteImage(writer,change.After);
                                }
                            }
                            encoded=Protect(packed.ToArray());
                        }
                        Directory.CreateDirectory(IOPath.GetDirectoryName(store));
                        string temp=IOPath.Combine(IOPath.GetDirectoryName(store),Guid.NewGuid().ToString("N")+".tmp");
                        try {
                            File.WriteAllBytes(temp,encoded);
                            if (File.Exists(store)) File.Replace(temp,store,null);
                            else File.Move(temp,store);
                        } finally { if (File.Exists(temp)) File.Delete(temp); }
                    } catch (Exception) { StorageFailed=true; }
                },TaskScheduler.Default);
            }
            internal void Flush() { saving.GetAwaiter().GetResult(); }
        }
        readonly Dictionary<string,ReviewBook> fileBooks=new Dictionary<string,ReviewBook>(StringComparer.OrdinalIgnoreCase);
        ReviewBook ReviewFolder(string directory,string expectedId="")
        {
            using (var folder=new BoundFolder(directory)) {
                if (!CanWriteHere(folder.Path) || (!String.IsNullOrEmpty(expectedId) && !folder.Matches(directory,expectedId))) throw new IOException();
                ReviewBook book;
                string key=folder.Id+"|"+folder.Path;
                if (!fileBooks.TryGetValue(key,out book)) {
                    book=new ReviewBook(folder.Path,folder.Id,statePath);
                    fileBooks.Add(key,book);
                }
                return book;
            }
        }
        ReviewBook CurrentFolder()
        {
            string path=active.Directory;
            string issue;
            if (!ReadyFolder(path,active.AutomaticFolder,true,out issue)) { Notice(issue);return null; }
            string identity="";
            if (String.IsNullOrEmpty(path) && active.Latest!=null) {
                path=active.Latest.WorkPath;identity=active.Latest.FolderId;
            }
            if (String.IsNullOrEmpty(path)) { WorkspaceOptions();return null; }
            try { return ReviewFolder(path,identity); }
            catch (Exception) { Notice("无法打开原工作文件夹，请检查路径");return null; }
        }
        static void SelectFileRoot(TabState tabs,ReviewBook book)
        {
            if (tabs.TreeBook==book) return;
            tabs.TreeBook=book;tabs.TreeOffset=0;tabs.Expanded.Clear();tabs.Query="";
        }
    }
}
