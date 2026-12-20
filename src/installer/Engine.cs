using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace AgentHubSetup
{
    internal enum SetupJob { Install, Repair, Upgrade, Remove }

    internal sealed class InstallIssue:Exception
    {
        internal readonly string Key;
        internal readonly uint Code;
        internal InstallIssue(string key,uint code=0) : base(key) { Key=key;Code=code; }
    }

    internal sealed class Installation
    {
        internal string DirectoryPath;
        internal bool Desktop;
        internal bool Installed,Newer,Upgrade;
        internal string ExistingProduct="";
        internal static string DefaultPath {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs",Release.Name); }
        }
        internal static Installation Read()
        {
            var found=new Installation { DirectoryPath=DefaultPath,Desktop=true };
            using (var key=Registry.CurrentUser.OpenSubKey(Release.RegistryKey)) {
                if (key==null) return found;
                string product=key.GetValue("Product") as string;
                string location=key.GetValue("Location") as string;
                string installed=key.GetValue("Version") as string;
                Guid identifier;
                Version version;
                if (!Guid.TryParse(product,out identifier) || !Version.TryParse(installed,out version)
                    || String.IsNullOrEmpty(location) || !Path.IsPathRooted(location)) return found;
                if (MsiQueryProductState(product)!=5) return found;
                found.Installed=true;
                found.ExistingProduct=product;
                found.DirectoryPath=Path.GetFullPath(location).TrimEnd('\\');
                found.Desktop=key.GetValue("Desktop")!=null;
                found.Newer=version>new Version(Release.Version);
                found.Upgrade=version<new Version(Release.Version);
            }
            return found;
        }
        [DllImport("msi.dll",CharSet=CharSet.Unicode,EntryPoint="MsiQueryProductStateW")]
        static extern int MsiQueryProductState(string code);
        internal static bool InUse(string target)
        {
            int session;
            using (var current=Process.GetCurrentProcess()) session=current.SessionId;
            foreach (var process in Process.GetProcessesByName("agentHub")) {
                using (process) {
                    try {
                        if (process.SessionId!=session) continue;
                        if (target==null || String.Equals(process.MainModule.FileName,Path.Combine(target,"agentHub.exe"),StringComparison.OrdinalIgnoreCase))
                            return true;
                    } catch (InvalidOperationException) {} catch (System.ComponentModel.Win32Exception) {}
                }
            }
            return false;
        }
    }

    internal sealed class PackageEngine
    {
        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        delegate int RecordHandler(IntPtr context,uint kind,uint record);
        [DllImport("msi.dll")]
        static extern uint MsiSetInternalUI(uint level,IntPtr owner);
        [DllImport("msi.dll")]
        static extern uint MsiSetExternalUIRecord(RecordHandler callback,uint filter,IntPtr context,out IntPtr previous);
        [DllImport("msi.dll")]
        static extern int MsiRecordGetInteger(uint record,uint field);
        [DllImport("msi.dll",CharSet=CharSet.Unicode,EntryPoint="MsiRecordGetStringW")]
        static extern uint MsiRecordGetString(uint record,uint field,StringBuilder output,ref uint size);
        [DllImport("msi.dll",CharSet=CharSet.Unicode,EntryPoint="MsiInstallProductW")]
        static extern uint MsiInstallProduct(string path,string arguments);
        [DllImport("msi.dll",CharSet=CharSet.Unicode,EntryPoint="MsiConfigureProductExW")]
        static extern uint MsiConfigureProductEx(string product,int level,int state,string arguments);

        readonly Action<int,string> changed;
        readonly SetupJob job;
        readonly string target;
        readonly bool desktop;
        readonly Stopwatch clock=new Stopwatch();
        long lastNotify;
        int last=-1;
        string lastPhase="";
        int ticks,total;
        bool backward,executing;
        volatile bool cancelled;
        internal volatile bool Finalizing;
        internal bool RestartNeeded;
        internal PackageEngine(SetupJob task,string path,bool shortcut,Action<int,string> update)
        {
            job=task;target=path;desktop=shortcut;changed=update;
        }
        internal void Cancel() { if (!Finalizing) cancelled=true; }
        void Progress(int percent,string phase)
        {
            percent=Math.Max(last,Math.Min(100,percent));
            if (lastPhase==phase && (percent==last || (percent!=100 && clock.ElapsedMilliseconds-lastNotify<35))) return;
            lastNotify=clock.ElapsedMilliseconds;
            last=percent;lastPhase=phase;
            if (changed!=null) changed(percent,phase);
        }
        static string ReadString(uint handle,uint index)
        {
            uint size=512;
            var text=new StringBuilder((int)size);
            return MsiRecordGetString(handle,index,text,ref size)==0?text.ToString():"";
        }
        int HandleRecord(IntPtr context,uint kind,uint record)
        {
            try {
                int type=(int)(kind>>24);
                if (type==5 || type==25) return 2;
                if (cancelled && !Finalizing) return 2;
                if (type==8) {
                    string action=ReadString(record,1);
                    if (action=="InstallFinalize" && executing) Finalizing=true;
                    if (action=="CreateShortcuts" && executing) Progress(81,"Links");
                    if (action=="WriteRegistryValues" && executing) Progress(84,"Links");
                } else if (type==10 && record!=0) {
                    int update=MsiRecordGetInteger(record,1);
                    int amount=MsiRecordGetInteger(record,2);
                    if (update==0) {
                        total=Math.Max(1,amount);
                        ticks=0;
                        backward=MsiRecordGetInteger(record,3)!=0;
                        executing=MsiRecordGetInteger(record,4)==0;
                    } else if (update==2) {
                        ticks+=Math.Abs(amount);
                    } else if (update==3 && amount>0) total+=amount;
                    if (total>0 && executing && !backward) {
                        int start=job==SetupJob.Remove?4:30;
                        Progress(start+(int)(Math.Min(1.0,ticks/(double)total)*(86-start)),job==SetupJob.Remove?"Removing":"Copying");
                    }
                }
                if (type==0 || type==1 || type==3 || type==4) return 0;
                return 1;
            } catch (Exception) { return 0; }
        }
        internal static void ValidateFolder(string full,bool existing)
        {
            if (String.IsNullOrWhiteSpace(full) || full.Length>200 || full.Length<4 || full[1]!=':' || full[2]!='\\'
                || !Char.IsLetter(full[0]) || !String.Equals(full,Path.GetFullPath(full),StringComparison.OrdinalIgnoreCase)
                || full.IndexOfAny(new [] {'"','\r','\n'})>=0) throw new InstallIssue("BadPath");
            var drive=new DriveInfo(Path.GetPathRoot(full));
            if (!drive.IsReady || (drive.DriveType!=DriveType.Fixed && drive.DriveType!=DriveType.Removable))
                throw new InstallIssue("BadPath");
            if (File.Exists(full)) throw new InstallIssue("BadPath");
            string cursor=full;
            while (cursor!=null) {
                if (Directory.Exists(cursor) && (File.GetAttributes(cursor)&FileAttributes.ReparsePoint)!=0)
                    throw new InstallIssue("BadPath");
                cursor=Path.GetDirectoryName(cursor);
            }
            if (!existing && Directory.Exists(full) && Directory.EnumerateFileSystemEntries(full).Any()) throw new InstallIssue("NotEmpty");
            string applicationData=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string data=Path.Combine(applicationData,"AgentHub");
            if (String.Equals(full,data,StringComparison.OrdinalIgnoreCase) || full.StartsWith(data+"\\",StringComparison.OrdinalIgnoreCase))
                throw new InstallIssue("BadPath");
        }
        internal static long RequiredMegabytes { get { return (Release.ApplicationBytes+1048575)/1048576; } }
        static string Hex(byte[] bytes) { return BitConverter.ToString(bytes).Replace("-",""); }
        static Stream Resource(string name)
        {
            var source=typeof(PackageEngine).Assembly.GetManifestResourceStream(name);
            if (source==null) throw new InstallIssue("Corrupt");
            return source;
        }
        void Materialize(string path)
        {
            var buffer=new byte[1024*1024];
            using (var input=Resource("AgentHub.msi"))
            using (var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using (var digest=SHA256.Create()) {
                if (input.Length!=Release.PackageBytes) throw new InstallIssue("Corrupt");
                int count;
                while ((count=input.Read(buffer,0,buffer.Length))>0) {
                    if (cancelled) throw new OperationCanceledException();
                    output.Write(buffer,0,count);
                    digest.TransformBlock(buffer,0,count,null,0);
                    Progress(2+(int)(input.Position*26/Release.PackageBytes),"Preparing");
                }
                digest.TransformFinalBlock(new byte[0],0,0);
                if (Hex(digest.Hash)!=Release.Digest) throw new InstallIssue("Corrupt");
                output.Flush(true);
            }
        }
        void Verify()
        {
            long checkedBytes=0;
            int count=0;
            using (var reader=new StreamReader(Resource("Inventory"),Encoding.UTF8)) {
                while (!reader.EndOfStream) {
                    string[] entry=reader.ReadLine().Split('\t');
                    string path=Path.Combine(target,entry[2]);
                    if (!File.Exists(path) || new FileInfo(path).Length!=Int64.Parse(entry[1],CultureInfo.InvariantCulture))
                        throw new InstallIssue("VerifyFailed");
                    using (var input=File.OpenRead(path))
                    using (var checksum=SHA256.Create()) {
                        if (Hex(checksum.ComputeHash(input))!=entry[0]) throw new InstallIssue("VerifyFailed");
                        checkedBytes+=input.Length;
                    }
                    count++;
                    Progress(88+(int)(checkedBytes*11/Release.ApplicationBytes),"Checking");
                }
            }
            if (count<1 || checkedBytes!=Release.ApplicationBytes) throw new InstallIssue("VerifyFailed");
        }
        internal void Execute()
        {
            clock.Start();
            var state=Installation.Read();
            bool remove=job==SetupJob.Remove;
            if (state.Newer) throw new InstallIssue("Newer");
            if ((job==SetupJob.Repair || remove) && !String.Equals(state.ExistingProduct,Release.ProductCode,StringComparison.OrdinalIgnoreCase))
                throw new InstallIssue("Changed");
            if (state.Installed!=(job!=SetupJob.Install) || (state.Installed &&
                !String.Equals(state.DirectoryPath,target,StringComparison.OrdinalIgnoreCase))) throw new InstallIssue("Changed");
            if (Installation.InUse(target)) throw new InstallIssue("Running");
            ValidateFolder(target,state.Installed);
            Progress(1,remove?"Removing":"Preparing");
            string temp=Path.Combine(Path.GetTempPath(),"agentHub-Setup-"+Guid.NewGuid().ToString("N"));
            string path=Path.Combine(temp,"agentHub.msi");
            try {
                if (!remove) {
                    var drive=new DriveInfo(Path.GetPathRoot(target));
                    var staging=new DriveInfo(Path.GetPathRoot(temp));
                    long reserve=80*1024*1024;
                    long extra=String.Equals(drive.Name,staging.Name,StringComparison.OrdinalIgnoreCase)?Release.PackageBytes:0;
                    if (drive.AvailableFreeSpace<Release.ApplicationBytes+extra+reserve || staging.AvailableFreeSpace<Release.PackageBytes+reserve)
                        throw new InstallIssue("Space");
                    Directory.CreateDirectory(temp);
                    Materialize(path);
                    ValidateFolder(target,state.Installed);
                }
                if (cancelled) throw new OperationCanceledException();
                var callback=new RecordHandler(HandleRecord);
                uint previous=MsiSetInternalUI(2,IntPtr.Zero);
                IntPtr old;
                uint result;
                try {
                    var status=MsiSetExternalUIRecord(callback,0x02000fff,IntPtr.Zero,out old);
                    if (status!=0) throw new InstallIssue("Native",status);
                    if (remove) {
                        result=MsiConfigureProductEx(state.ExistingProduct,0,2,"REMOVE=ALL REBOOT=ReallySuppress");
                    } else {
                        string options="REBOOT=ReallySuppress INSTALLFOLDER=\""+target+"\" DESKTOPLINK="+(desktop?"1":"0");
                        if (job==SetupJob.Repair) options+=" REINSTALL=ALL REINSTALLMODE=vamus";
                        result=MsiInstallProduct(path,options);
                    }
                } finally {
                    MsiSetExternalUIRecord(null,0,IntPtr.Zero,out old);
                    MsiSetInternalUI(previous,IntPtr.Zero);
                    GC.KeepAlive(callback);
                }
                if (result==1602 && cancelled) throw new OperationCanceledException();
                if (result!=0 && result!=3010) {
                    if (result==1618) throw new InstallIssue("Busy",result);
                    if (result==1625) throw new InstallIssue("Blocked",result);
                    if (result==1602 || Installation.InUse(target)) throw new InstallIssue("Running",result);
                    throw new InstallIssue("Native",result);
                }
                Finalizing=true;
                RestartNeeded=result==3010;
                if (!remove && !RestartNeeded) {
                    Progress(88,"Checking");
                    Verify();
                }
                Progress(100,remove?"Removed":"Ready");
            } finally {
                try {
                    if (File.Exists(path)) File.Delete(path);
                    if (Directory.Exists(temp)) Directory.Delete(temp,false);
                } catch (IOException) {} catch (UnauthorizedAccessException) {}
            }
        }
    }
}
