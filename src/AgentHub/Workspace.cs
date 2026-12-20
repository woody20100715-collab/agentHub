using System;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using IOPath=System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        string preferredFolder="";
        readonly string documentsWorkspace=DetectDocumentsWorkspace();

        static string DetectDocumentsWorkspace()
        {
            try {
                var path=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments,Environment.SpecialFolderOption.DoNotVerify);
                return DocumentsWorkspacePath(path);
            } catch (Exception) { return ""; }
        }
        static string DocumentsWorkspacePath(string documents)
        {
            return IsDrivePath(documents)?IOPath.Combine(IOPath.GetFullPath(documents),"agentHub"):"";
        }
        static bool IsDrivePath(string folder)
        {
            return !String.IsNullOrWhiteSpace(folder) && folder.Length>=3 && Char.IsLetter(folder[0]) &&
                folder[1]==':' && (folder[2]=='\\' || folder[2]=='/');
        }
        static string NormalFolder(string folder)
        {
            if (!IsDrivePath(folder)) return "";
            string full=IOPath.GetFullPath(folder);
            return full.Length==3?full:full.TrimEnd('\\');
        }
        static bool OnLocalDrive(string folder)
        {
            if (!IsDrivePath(folder)) return false;
            var drive=new DriveInfo(IOPath.GetPathRoot(folder));
            return drive.DriveType!=DriveType.Network && drive.IsReady;
        }
        static string WithSeparator(string folder)
        {
            return IOPath.GetFullPath(folder).TrimEnd('\\')+"\\";
        }
        static bool LocalFolder(string directory)
        {
            try { return OnLocalDrive(directory) && Directory.Exists(directory); }
            catch (Exception) { return false; }
        }
        static bool SameFolder(string first,string second)
        {
            return String.Equals(first,second,StringComparison.OrdinalIgnoreCase);
        }
        string DefaultFolder { get { return preferredFolder==""?documentsWorkspace:preferredFolder; } }
        static string FolderCaption(string path,bool automatic)
        {
            if (String.IsNullOrEmpty(path)) return automatic?"找不到系统文档文件夹":"临时文件夹";
            return automatic?"文档  ›  agentHub":path;
        }
        bool UsingDefault(Session chat)
        {
            return chat.AutomaticFolder==(preferredFolder=="") && SameFolder(chat.Directory,DefaultFolder);
        }
        static bool EmptyChat(Session chat)
        {
            return chat.Name=="新建对话" && chat.File==null && chat.Items.Count==0 && chat.Draft=="" && chat.Run==null;
        }
        Session CreateChat(Member[] team)
        {
            return new Session(team) { Directory=DefaultFolder, AutomaticFolder=preferredFolder=="" };
        }
        void RestoreWorkspace(Session chat,bool legacy)
        {
            chat.Directory=chat.Directory??"";
            if (legacy && chat.Directory=="" && EmptyChat(chat)) chat.AutomaticFolder=true;
            if (chat.AutomaticFolder && !EmptyChat(chat) &&
                chat.Directory.TrimEnd('\\').EndsWith(@"\agent中枢",StringComparison.OrdinalIgnoreCase))
                chat.AutomaticFolder=false;
            if (chat.AutomaticFolder) chat.Directory=documentsWorkspace;
        }
        void SetPreferredFolder(string customPath)
        {
            bool updateBlank=EmptyChat(active) && UsingDefault(active);
            preferredFolder=customPath;
            if (updateBlank) {
                active.AutomaticFolder=preferredFolder=="";
                active.Directory=DefaultFolder;
            }
            SaveSoon();
        }
        static string FolderName(string folder)
        {
            if (String.IsNullOrEmpty(folder)) return "";
            string name=IOPath.GetFileName(folder.TrimEnd('\\'));
            return String.IsNullOrEmpty(name)?folder:name;
        }
        static bool CanWriteHere(string folder)
        {
            try { return IsDrivePath(folder) && NormalFolder(folder).Length>3; }
            catch (ArgumentException) { return false; }
            catch (NotSupportedException) { return false; }
            catch (PathTooLongException) { return false; }
        }
        bool ReadyFolder(string folder,bool automatic,bool create,out string reason)
        {
            reason="";
            try {
                if (automatic) {
                    if (folder=="" || !SameFolder(folder,documentsWorkspace) || !OnLocalDrive(folder)) {
                        reason="无法定位本机的“文档”文件夹，请选择其他文件夹。";return false;
                    }
                    if (File.Exists(folder)) {
                        reason="默认位置已有同名文件，请选择其他文件夹。";return false;
                    }
                    if (!Directory.Exists(folder)) {
                        if (!LocalFolder(IOPath.GetDirectoryName(folder))) {
                            reason="系统文档位置暂不可用，请选择其他文件夹。";return false;
                        }
                        if (!create) return true;
                        Directory.CreateDirectory(folder);
                    }
                } else if (folder=="") return true;
                if (!CanWriteHere(folder)) {
                    reason="请选择本地项目文件夹，不能使用整个磁盘。";return false;
                }
                if (!LocalFolder(folder)) {
                    reason="文件夹不可用。请检查磁盘连接，或重新选择工作文件夹。";return false;
                }
                return true;
            } catch (Exception) {
                reason="无法打开或创建工作文件夹，请检查权限或选择其他位置。";return false;
            }
        }
        static string InitialBrowseFolder(string selected)
        {
            if (LocalFolder(selected)) return selected;
            if (IsDrivePath(selected)) {
                string parent=IOPath.GetDirectoryName(selected);
                if (LocalFolder(parent)) return parent;
            }
            string docs=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            return LocalFolder(docs)?docs:"";
        }
        static bool InFolder(string name,string directory)
        {
            if (!IOPath.GetFullPath(name).StartsWith(WithSeparator(directory),StringComparison.OrdinalIgnoreCase)) return false;
            try {
                string relative;
                using (var workspace=new BoundFolder(directory)) return BoundFolder.CheckFile(name,workspace.Path,out relative);
            } catch (Exception) { return false; }
        }
        static Attachment DescribeFile(string file)
        {
            var info=new FileInfo(file);
            if (!info.Exists || !LocalFolder(info.DirectoryName) || (info.Attributes & FileAttributes.ReparsePoint)!=0)
                throw new IOException("请选择普通的本地文件。");
            return new Attachment { Name=info.Name, Location=info.FullName, Length=info.Length,
                Size=ShortSize(info.Length), Modified=info.LastWriteTimeUtc.Ticks };
        }
        static bool MatchesAttachment(Attachment actual,Attachment selected)
        {
            return actual.Name==selected.Name && actual.Modified==selected.Modified && actual.Length==selected.Length;
        }
        bool ValidateWorkspace()
        {
            try {
                string reason;
                if (!ReadyFolder(active.Directory,active.AutomaticFolder,false,out reason)) {
                    WorkspaceOptions();Notice(reason);return false;
                }
                foreach (var attachment in active.Files) {
                    if (String.IsNullOrEmpty(attachment.Location)) {
                        Notice("导入的附件只保留了文件名，请重新添加或移除后再发送");return false;
                    }
                    var file=DescribeFile(attachment.Location);
                    if (!MatchesAttachment(file,attachment)) {
                        Notice("附件已变化，请重新添加后发送");return false;
                    }
                    if (!attachment.CopyForRun && active.Directory!="" && !InFolder(file.Location,active.Directory)) {
                        Notice("附件位于当前工作目录之外，请重新选择");return false;
                    }
                }
                return true;
            } catch (Exception) { Notice("无法打开工作目录或附件，请重新选择");return false; }
        }
        // External files are exposed to clients only as copies inside this turn's selected workspace.
        sealed class RunAttachments : IDisposable
        {
            readonly BoundFolder root;
            readonly bool temporary;
            BoundFolder staging;
            readonly Dictionary<string,string> copies=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);

            public RunAttachments(BoundFolder workspace,bool temp)
            {
                root=workspace;
                temporary=temp;
            }
            public async Task<string> Prepare(Turn turn,CancellationToken token)
            {
                var names=new List<string>();
                foreach (var file in turn.Files) {
                    token.ThrowIfCancellationRequested();
                    if (!MatchesAttachment(DescribeFile(file.Location),file))
                        throw new IOException(Translate("附件已变化，请重新选择文件。"));
                    string relative;
                    if (temporary || file.CopyForRun) {
                        string path=await Copy(file,token).ConfigureAwait(false);
                        if (!BoundFolder.CheckFile(path,root.Path,out relative))
                            throw new IOException(Translate("无法打开工作目录或附件，请重新选择"));
                    } else if (!BoundFolder.CheckFile(file.Location,root.Path,out relative)) {
                        throw new IOException(Translate("附件位于当前工作目录之外，请重新选择"));
                    }
                    names.Add(relative);
                }
                return String.Join("\n",names);
            }
            async Task<string> Copy(Attachment file,CancellationToken token)
            {
                if (!temporary && staging==null) {
                    string path=IOPath.Combine(root.Path,"agentHub-files-"+Guid.NewGuid().ToString("N").Substring(0,12));
                    Directory.CreateDirectory(path);
                    staging=new BoundFolder(path);
                    if (!SameFolder(staging.Path,path)) throw new IOException(Translate("无法打开工作目录或附件，请重新选择"));
                }
                string directory=temporary?root.Path:staging.Path;
                string name=(temporary?"附件-":"")+file.Name;
                for (int i=2;copies.ContainsKey(name);i++) name=i+"-"+file.Name;
                string destination=IOPath.Combine(directory,name);
                using (var source=new FileStream(file.Location,FileMode.Open,FileAccess.Read,FileShare.Read,81920,true)) {
                    if (source.Length!=file.Length || File.GetLastWriteTimeUtc(file.Location).Ticks!=file.Modified)
                        throw new IOException(Translate("附件已变化，请重新选择文件。"));
                    bool created=false;
                    try {
                        using (var target=new FileStream(destination,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true)) {
                            created=true;
                            await source.CopyToAsync(target,81920,token).ConfigureAwait(false);
                        }
                    } finally {
                        if (created) copies[name]=BoundFolder.FileStamp(directory,name);
                    }
                }
                return destination;
            }
            public void Dispose()
            {
                var dir=staging??root;
                try {
                    if (copies.Count!=0 && BoundFolder.Current(dir.Path,dir.Path,dir.Id)) {
                        foreach (var copy in copies) {
                            try {
                                // Only discard our own unchanged copies. Leave edited files and results intact.
                                if (copy.Value!="" && BoundFolder.FileStamp(dir.Path,copy.Key)==copy.Value)
                                    File.Delete(IOPath.Combine(dir.Path,copy.Key));
                            } catch (IOException) { } catch (UnauthorizedAccessException) { }
                        }
                    }
                } finally {
                    if (staging!=null) {
                        staging.Dispose();
                        if (staging.Path.StartsWith(WithSeparator(root.Path),StringComparison.OrdinalIgnoreCase))
                            RemoveEmptyFolder(staging.Path,staging.Id);
                    }
                }
            }
        }
        static void RemoveEmptyFolder(string directory,string id)
        {
            try {
                if (BoundFolder.Current(directory,directory,id)) Directory.Delete(directory,false);
            } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

    }
}
