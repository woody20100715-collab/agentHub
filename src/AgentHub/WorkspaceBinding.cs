using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using IOPath=System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        sealed class BoundFolder:IDisposable
        {
            [StructLayout(LayoutKind.Sequential)]
            struct FileInfoNative
            {
                public uint Attributes;
                public System.Runtime.InteropServices.ComTypes.FILETIME Created,Accessed,Written;
                public uint Volume,SizeHigh,SizeLow,Links,IndexHigh,IndexLow;
            }
            [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
            static extern SafeFileHandle CreateFileW(string name,uint access,FileShare share,IntPtr security,FileMode creation,uint flags,IntPtr template);
            [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
            static extern uint GetFinalPathNameByHandleW(SafeFileHandle file,StringBuilder target,uint length,uint flags);
            [DllImport("kernel32.dll",SetLastError=true)]
            static extern bool GetFileInformationByHandle(SafeFileHandle handle,out FileInfoNative info);

            readonly SafeFileHandle handle;
            public readonly string Path,Id;

            static string Resolve(SafeFileHandle file)
            {
                var buffer=new StringBuilder(32768);
                uint count=GetFinalPathNameByHandleW(file,buffer,(uint)buffer.Capacity,0);
                if (count==0 || count>=buffer.Capacity) throw new IOException("无法核实目录的实际位置。");
                string path=buffer.ToString();
                if (path.StartsWith(@"\\?\",StringComparison.Ordinal)) path=path.Substring(4);
                if (!IsDrivePath(path) || !OnLocalDrive(path)) throw new IOException("请使用本机磁盘上的工作目录。");
                return NormalFolder(path);
            }
            public BoundFolder(string selected)
            {
                string requested=NormalFolder(selected);
                if (requested=="" || !LocalFolder(requested)) throw new IOException("工作文件夹已移动或不可访问。");
                handle=CreateFileW(requested,0,FileShare.ReadWrite,IntPtr.Zero,FileMode.Open,0x02000000,IntPtr.Zero);
                try {
                    FileInfoNative info;
                    if (handle.IsInvalid || !GetFileInformationByHandle(handle,out info) || (info.Attributes & 16)==0)
                        throw new IOException("无法锁定工作文件夹，请检查目录和权限。");
                    Path=Resolve(handle);
                    Id=String.Format("{0:X8}-{1:X8}{2:X8}-{3:X8}{4:X8}",info.Volume,info.IndexHigh,info.IndexLow,
                        info.Created.dwHighDateTime,info.Created.dwLowDateTime);
                } catch { handle.Dispose();throw; }
            }
            public bool Matches(string path,string id)
            {
                return Id==id && SameFolder(Path,path);
            }
            public static bool Current(string requested,string directory,string identity)
            {
                try { using (var found=new BoundFolder(requested)) return found.Matches(directory,identity); }
                catch (Exception) { return false; }
            }
            public static bool SameLocation(string first,string second)
            {
                try {
                    if (SameFolder(NormalFolder(first),NormalFolder(second)) && IsDrivePath(first)) return true;
                    using (var source=new BoundFolder(first))
                    using (var target=new BoundFolder(second)) return source.Matches(target.Path,target.Id);
                } catch (Exception) { return false; }
            }
            public static bool CheckFile(string file,string root,out string relative)
            {
                relative="";
                try {
                    if (!IsDrivePath(file) || !IsDrivePath(root) || !File.Exists(file) ||
                        (File.GetAttributes(file) & FileAttributes.ReparsePoint)!=0) return false;
                    using (var handle=CreateFileW(file,0,FileShare.ReadWrite|FileShare.Delete,IntPtr.Zero,FileMode.Open,0,IntPtr.Zero)) {
                        if (handle.IsInvalid) return false;
                        string physical=Resolve(handle);
                        string prefix=WithSeparator(root);
                        if (!physical.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)) return false;
                        relative=physical.Substring(prefix.Length);
                        return relative.Length>0;
                    }
                } catch (Exception) { return false; }
            }
            public static bool OutputPath(string root,string input,out string relative)
            {
                relative="";
                if (!IsDrivePath(root) || String.IsNullOrWhiteSpace(input)) return false;
                try {
                    string name=input.Replace('/','\\');
                    if (name.StartsWith("\\",StringComparison.Ordinal) ||
                        (IOPath.IsPathRooted(name) && !IsDrivePath(name))) return false;
                    string raw=IsDrivePath(name)?name.Substring(3):name;
                    if (raw.IndexOf(':')>=0 || raw.EndsWith("\\",StringComparison.Ordinal)) return false;
                    foreach (var item in raw.Split('\\')) {
                        if (item=="." || item=="") continue;
                        if (item==".." || item.EndsWith(" ",StringComparison.Ordinal) || item.EndsWith(".",StringComparison.Ordinal) ||
                            item.IndexOfAny(IOPath.GetInvalidFileNameChars())>=0 ||
                            System.Text.RegularExpressions.Regex.IsMatch(item,@"(?i)^(?:CON|NUL|PRN|AUX|COM[1-9]|LPT[1-9])(?:\.|$)")) return false;
                    }
                    string absolute=IOPath.GetFullPath(IOPath.Combine(root,name));
                    string prefix=WithSeparator(root);
                    if (!absolute.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)) return false;
                    string sub=absolute.Substring(prefix.Length);
                    if (sub.Length==0) return false;
                    string cursor=root;
                    foreach (var part in sub.Split('\\')) {
                        cursor=IOPath.Combine(cursor,part);
                        FileAttributes attributes;
                        try { attributes=File.GetAttributes(cursor); }
                        catch (FileNotFoundException) { break; }
                        catch (DirectoryNotFoundException) { break; }
                        if ((attributes & FileAttributes.ReparsePoint)!=0) return false;
                        if ((attributes & FileAttributes.Directory)!=0) {
                            if (SameFolder(cursor,absolute)) return false;
                            using (var check=new BoundFolder(cursor))
                                if (!check.Path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)) return false;
                        } else if (!SameFolder(cursor,absolute) || FileStamp(root,sub)=="") return false;
                    }
                    relative=sub;return true;
                } catch (Exception) { return false; }
            }
            public static string FileStamp(string root,string relative)
            {
                try {
                    string full=IOPath.Combine(root,relative);
                    using (var file=CreateFileW(full,0,FileShare.ReadWrite|FileShare.Delete,IntPtr.Zero,FileMode.Open,0x00200000,IntPtr.Zero)) {
                        FileInfoNative info;
                        if (file.IsInvalid || !GetFileInformationByHandle(file,out info) || info.Links!=1 ||
                            (info.Attributes & 0x410)!=0 || !SameFolder(Resolve(file),full)) return "";
                        return String.Format("{0:X8}/{1:X8}{2:X8}/{3:X8}{4:X8}/{5:X8}{6:X8}",
                            info.Volume,info.IndexHigh,info.IndexLow,info.Written.dwHighDateTime,info.Written.dwLowDateTime,
                            info.SizeHigh,info.SizeLow);
                    }
                } catch (Exception) { return ""; }
            }
            public void Dispose() { handle.Dispose(); }
        }

        static void BindEnvironment(System.Diagnostics.ProcessStartInfo settings)
        {
            string path=settings.WorkingDirectory;
            if (!IsDrivePath(path) || !LocalFolder(path)) throw new IOException("无法使用指定的工作文件夹，已停止调用。");
            settings.EnvironmentVariables["PWD"]=path;
            settings.EnvironmentVariables["INIT_CWD"]=path;
            foreach (var variable in new[]{"OLDPWD","GIT_DIR","GIT_WORK_TREE","GIT_INDEX_FILE","GIT_PREFIX","GIT_COMMON_DIR"})
                settings.EnvironmentVariables.Remove(variable);
        }
        const string WrongWorkspace="客户端工作目录与所选目录不一致。请核对工作目录与权限。";
    }
}
