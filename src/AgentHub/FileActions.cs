using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit.Document;
using IOPath=System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        bool allowDiscardFiles;
        void CheckUnsavedFiles()
        {
            var drafts=sessions.SelectMany(chat=>chat.Tabs.Open).Where(file=>file.Dirty).ToArray();
            Action exit=delegate {
                CloseOverlay();
                allowDiscardFiles=true;
                Dispatcher.BeginInvoke(new Action(ExitApplication));
            };
            var save=Press("全部保存",delegate {
                CloseOverlay();
                foreach (var file in drafts) {
                    if (SaveDocument(file)) continue;
                    active=sessions.First(chat=>chat.Tabs.Open.Contains(file));
                    active.Tabs.Current=file;showGraph=true;showingPreferences=false;
                    Redraw();
                    return;
                }
                exit();
            },true);
            var message=Message("还有 {0} 个文件尚未保存。退出前要保存吗？",drafts.Length);
            Dialog("文件尚未保存",Body(message,14,Secondary),RightOf(Row(Press("取消",CloseOverlay),
                Space(Press("放弃并退出",exit),8),Space(save,8))),490);
        }
        void OpenAttachmentPreview(Attachment attachment)
        {
            try {
                string parent=IOPath.GetDirectoryName(attachment.Location);
                using (var folder=new BoundFolder(parent)) {
                    string relative;
                    if (!BoundFolder.CheckFile(attachment.Location,folder.Path,out relative)) throw new IOException();
                    var tabs=active.Tabs;
                    var existing=tabs.Open.FirstOrDefault(item=>item.Book.AttachmentOnly && SameFolder(item.Path,attachment.Location));
                    if (existing!=null) { tabs.Current=existing;MakeVisible();return; }
                    var book=new ReviewBook(folder.Path,folder.Id,"") { AttachmentOnly=true };
                    var image=FileImage.Read(book.Root,relative,true);
                    if (!image.Exists) throw new IOException();
                    var file=new FileTab { Book=book,Relative=relative,Disk=image };
                    tabs.Open.Add(file);tabs.Current=file;tabs.Tree=false;
                    MakeVisible();
                }
            } catch (Exception) { Notice("无法读取文件，请检查位置和权限"); }
        }
        void PickWorkspaceFile()
        {
            var book=CurrentFolder();
            if (book==null) return;
            var dialog=new Microsoft.Win32.OpenFileDialog {
                Title=Translate("打开文件"),InitialDirectory=book.Root,Multiselect=true,CheckFileExists=true,
                Filter=Translate("所有文件")+"|*.*",DereferenceLinks=false
            };
            if (dialog.ShowDialog(this)!=true) return;
            foreach (string file in dialog.FileNames) {
                string name;
                if (!BoundFolder.CheckFile(file,book.Root,out name)) { Notice("请选择当前工作文件夹内的文件");continue; }
                OpenDocument(book,name);
            }
        }
        void NewWorkspaceFile()
        {
            var book=CurrentFolder();
            if (book==null) return;
            var name=new TextBox();
            Action create=delegate {
                string relative=name.Text.Trim().Replace('/','\\');
                try {
                    string path=FileImage.VerifyName(book.Root,relative);
                    if (!book.Available || !Directory.Exists(IOPath.GetDirectoryName(path)) || FileImage.IsMedia(relative)) {
                        Notice("请输入现有目录中的文本文件名");return;
                    }
                    if (File.Exists(path) || active.Tabs.Open.Any(item=>item.Book==book && SameFolder(item.Relative,relative))) {
                        Notice("同名文件已存在");return;
                    }
                    CloseOverlay();
                    var tab=new FileTab { Book=book,Relative=relative,Disk=FileImage.Missing,Creating=true,
                        Draft=new TextDocument(),Editing=true,Dirty=true };
                    active.Tabs.Open.Add(tab);
                    active.Tabs.Current=tab;
                    SelectFileRoot(active.Tabs,book);
                    MakeVisible();
                } catch(Exception) { Notice("请输入现有目录中的文本文件名"); }
            };
            name.KeyDown+=delegate(object sender,KeyEventArgs args) {
                if (args.Key==Key.Return) { args.Handled=true;create(); }
            };
            Dialog("新建文件",Stack(Space(Body(book.Root,12.5,Muted,19),0,0,0,10),Field(name,"文件名或相对路径","file")),
                RightOf(Row(Press("取消",CloseOverlay),Space(Press("新建文件",create,true),8))),460,name);
        }
        void OpenRecordedFile(string folder,string identity,string relative,Stage step=null)
        {
            try {
                var book=ReviewFolder(folder,identity);
                CloseOverlay();
                long ticks;
                EditRevision change=null;
                if (step!=null && step.FileRevisions!=null && step.FileRevisions.TryGetValue(relative,out ticks))
                    change=book.Changes.FirstOrDefault(entry=>entry.Ticks==ticks && SameFolder(entry.Name,relative));
                OpenDocument(book,relative,change);
            } catch(Exception) { Notice("原工作目录已变化"); }
        }
        void OpenDocument(ReviewBook book,string relative,EditRevision revision=null)
        {
            try {
                if (!book.Available) { Notice("原工作目录已变化");return; }
                relative=relative.Replace('/','\\');
                var tabs=active.Tabs;
                var file=tabs.Open.FirstOrDefault(item=>item.Book==book && SameFolder(item.Relative,relative));
                if (file==null) {
                    var image=FileImage.Read(book.Root,relative,true);
                    var latest=book.Latest(relative);
                    if (!image.Exists && latest==null) { Notice("原文件已移动或不在本轮工作目录内");return; }
                    file=new FileTab { Book=book,Relative=relative,Disk=image,Revision=latest };
                    file.Diff=latest!=null && latest.Status==0 && latest.After.SameContent(image);
                    tabs.Open.Add(file);
                } else ObserveDisk(file);
                if (revision!=null) {
                    if (file.Dirty) { Notice("请先保存或放弃当前编辑");return; }
                    file.Editing=false;file.Draft=null;
                    file.Revision=revision;file.Diff=true;file.ReviewTop=0;
                }
                tabs.Current=file;
                SelectFileRoot(tabs,book);
                if (tabHost!=null && tabHost.ActualWidth<542) tabs.Tree=false;
                MakeVisible();
            } catch (Exception) { Notice("无法读取文件，请检查位置和权限"); }
        }
        bool ObserveDisk(FileTab file)
        {
            if (file==null) return false;
            try {
                if (!file.Book.Available) throw new IOException();
                string stamp=BoundFolder.FileStamp(file.Book.Root,file.Relative);
                if (stamp!="" && stamp==file.Disk.Stamp && !file.Outdated) return false;
                var current=FileImage.Read(file.Book.Root,file.Relative,true);
                if (current.SameContent(file.Disk)) {
                    file.Disk=current;
                    bool previous=file.Outdated;
                    file.Outdated=false;file.Alert="";
                    return previous;
                }
                var latest=file.Book.Latest(file.Relative);
                if (file.Dirty) {
                    if (file.Outdated) return false;
                    if (!file.Creating && !file.Book.AttachmentOnly && !file.Book.Capturing &&
                        (latest==null || !latest.After.SameContent(current)))
                        file.Book.Record(file.Relative,file.Disk,current,"外部修改");
                    file.Outdated=true;file.Alert="磁盘文件已改变，当前草稿已保留";
                    return true;
                }
                if (!file.Book.AttachmentOnly && (latest==null || !latest.After.SameContent(current)))
                    latest=file.Book.Record(file.Relative,file.Disk,current,"外部修改");
                file.Disk=current;file.Revision=latest;file.Draft=null;file.Editing=false;
                file.Diff=latest!=null && latest.Status==0;
                file.Outdated=false;file.Alert="";file.ReviewTop=0;
                return true;
            } catch (Exception) {
                if (file.Outdated) return false;
                file.Outdated=true;file.Alert="无法读取文件，请检查位置和权限";
                return true;
            }
        }
        void StartEditing(FileTab file)
        {
            if (file==null || file.Book.AttachmentOnly || !file.Disk.TextFile) return;
            if (ObserveDisk(file)) { DrawTabs();return; }
            if (file.Outdated) { Notice(file.Alert);return; }
            file.Editing=true;file.Diff=false;
            if (file.Draft==null) file.Draft=new TextDocument(file.Disk.Text);
            DrawTabs();
            if (codeView!=null) codeView.Focus();
        }
        void CancelEditing(FileTab file)
        {
            Action cancel=delegate {
                file.Editing=false;file.Dirty=false;file.Draft=null;
                if (file.Creating) { CloseFileTab(file);return; }
                ObserveDisk(file);
                file.Diff=file.Revision!=null && file.Revision.Status==0;
                DrawTabs();
            };
            if (!file.Dirty) { cancel();return; }
            Dialog("放弃更改",Body(Message("放弃「{0}」中尚未保存的修改？",file.Name),14,Secondary),
                RightOf(Row(Press("取消",CloseOverlay),Space(Press("放弃更改",delegate { CloseOverlay();cancel(); },true),8))),456);
        }
        bool WriteAllowed(FileTab file)
        {
            if (file.Book.AttachmentOnly) return false;
            if (sessions.Any(chat=>chat.Run!=null && (SameFolder(chat.Directory,file.Book.Root) ||
                (chat.Latest!=null && SameFolder(chat.Latest.WorkPath,file.Book.Root))))) {
                Notice("客户端正在使用此目录，请在任务结束后保存");return false;
            }
            if (!file.Book.Available) { Notice("原工作目录已变化");return false; }
            return true;
        }
        bool SaveDocument(FileTab file)
        {
            if (file==null || !file.Editing || file.Draft==null || !WriteAllowed(file)) return false;
            if (!file.Dirty) return true;
            try {
                var before=file.Disk;
                var bytes=before.Encode(file.Draft.Text);
                if (before.SameContent(FileImage.FromBytes(bytes,file.Relative))) {
                    file.Dirty=false;file.Editing=false;file.Draft=null;file.Diff=false;DrawTabs();return true;
                }
                var after=FileImage.Commit(file.Book,file.Relative,before,bytes);
                var change=file.Book.Record(file.Relative,before,after,"手动编辑");
                file.Disk=after;file.Editing=false;file.Draft=null;file.Dirty=false;file.Creating=false;
                file.Alert="";file.Outdated=false;file.Revision=change??file.Book.Latest(file.Relative);
                file.Diff=change!=null;file.ReviewTop=0;
                DrawTabs();
                if (file.Book.StorageFailed) Notice("更改历史暂时仅保存在本次会话中");
                return true;
            } catch (FileConflict) { file.Outdated=true;file.Alert="磁盘文件已改变，当前草稿已保留"; }
            catch (InvalidDataException) { Notice("文本过大或包含无效字符，未保存");return false; }
            catch (System.Text.EncoderFallbackException) { Notice("原编码无法表示这些字符，未保存");return false; }
            catch (Exception) {
                if (!ObserveDisk(file)) { Notice("文件无法保存，请检查权限和占用情况");return false; }
            }
            DrawTabs();Notice("磁盘文件已改变，当前草稿已保留");return false;
        }
        void ResolveRevision(FileTab file,bool accept)
        {
            var change=file.Revision;
            if (change==null || file.Dirty || change.Status!=0) return;
            if (accept) {
                file.Book.Mark(change,1);
                file.Diff=false;
                DrawTabs();return;
            }
            if (!WriteAllowed(file)) return;
            if (!file.Disk.SameContent(change.After)) { Notice("文件已有后续修改，无法直接还原");return; }
            Action revert=delegate {
                CloseOverlay();
                if (!WriteAllowed(file)) return;
                try {
                    var disk=FileImage.Commit(file.Book,file.Relative,change.After,change.Before.Exists?change.Before.Data:null);
                    file.Book.Mark(change,2);
                    file.Disk=disk;file.Outdated=false;file.Diff=false;file.Alert="";
                    file.Editing=false;file.Draft=null;
                    var prior=file.Book.Changes.FirstOrDefault(entry=>entry.Status==0 && SameFolder(entry.Name,file.Relative) &&
                        entry.Ticks<change.Ticks && entry.After.SameContent(disk));
                    if (prior!=null) { file.Revision=prior;file.Diff=true;file.ReviewTop=0; }
                    DrawTabs();
                    Notice("已还原此次更改");
                } catch (Exception) {
                    ObserveDisk(file);DrawTabs();Notice("还原失败，文件已变化或不可写");
                }
            };
            string prompt=change.Before.Exists?"将「{0}」还原到本次修改前的内容？":"此次修改创建了「{0}」。拒绝后将移除这个文件。";
            Dialog("拒绝更改",Body(Message(prompt,file.Name),14,Secondary),
                RightOf(Row(Press("取消",CloseOverlay),Space(Press("确认还原",revert,true),8))),458);
        }
        void ExternalFile(FileTab file)
        {
            try {
                if (!file.Book.Available || !file.Disk.Exists) throw new IOException();
                string path=FileImage.VerifyName(file.Book.Root,file.Relative);
                string ext=IOPath.GetExtension(path).ToLowerInvariant();
                var start=new ProcessStartInfo { UseShellExecute=true,FileName=path };
                if (file.Disk.Charset!=null) {
                    start.FileName=IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"notepad.exe");
                    start.Arguments=QuoteArg(path);
                } else if (!new [] { ".png",".bmp",".jpg",".jpeg",".webp",".gif",".ico",".tiff",".tif",".pdf",".docx",".xlsx",
                        ".pptx",".mp4",".mp3",".wav",".mov",".mkv",".avi",".zip",".doc",".xls",".ppt" }.Contains(ext)) {
                    ExploreWorkPath(file.Book.Root,file.Book.Id,file.Relative);
                    return;
                }
                using (var process=Process.Start(start)) {}
            } catch (Exception) { Notice("无法打开文件"); }
        }
        void OpenFileMenu(FrameworkElement anchor,FileTab file)
        {
            var list=Stack();
            if (file.Disk.Exists) {
                list.Children.Add(MenuLine(file.Disk.Charset!=null?"用记事本打开":"打开文件",Icon("open",15,Secondary),delegate { ExternalFile(file); }));
                list.Children.Add(MenuLine("定位文件",Icon("folder",15,Secondary),delegate {
                    ExploreWorkPath(file.Book.Root,file.Book.Id,file.Relative);
                }));
            }
            list.Children.Add(MenuLine("复制路径",Icon("copy",15,Secondary),delegate {
                try { Clipboard.SetText(file.Path);Notice("已复制路径"); } catch(Exception) { Notice("无法复制路径"); }
            }));
            list.Children.Add(MenuLine("刷新",Icon("reload",15,Secondary),delegate { ObserveDisk(file);DrawTabs(); }));
            Pop(anchor,list,208,false,true);
        }
    }
}
