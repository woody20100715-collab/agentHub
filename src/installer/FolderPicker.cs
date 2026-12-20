using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace AgentHubSetup
{
    internal sealed partial class SetupWindow
    {
        [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(IntPtr context,ref Guid handler,ref Guid iid,out IntPtr result);
            void GetParent(out IShellItem parent);
            void GetDisplayName(uint type,[MarshalAs(UnmanagedType.LPWStr)] out string name);
        }

        [ComImport,Guid("42f85136-db7e-439c-85f1-e4075d135fc8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFolderDialog
        {
            [PreserveSig] int Show(IntPtr owner);
            void SetFileTypes(uint count,IntPtr specs);
            void SetFileTypeIndex(uint index);
            void GetFileTypeIndex(out uint index);
            void Advise(IntPtr callback,out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(uint options);
            void GetOptions(out uint options);
            void SetDefaultFolder(IShellItem folder);
            void SetFolder(IShellItem folder);
            void GetFolder(out IShellItem folder);
            void GetCurrentSelection(out IShellItem item);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            void GetResult(out IShellItem item);
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int SHCreateItemFromParsingName(string path,IntPtr context,ref Guid iid,out IShellItem item);

        IFolderDialog CreateFolderDialog(string start,string title)
        {
            const uint pickFolders=0x20,forceFileSystem=0x40,pathMustExist=0x800,noChangeDirectory=0x8,noRecent=0x2000000;
            var type=Type.GetTypeFromCLSID(new Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7"));
            var picker=(IFolderDialog)Activator.CreateInstance(type);
            try {
                uint options;
                picker.GetOptions(out options);
                picker.SetOptions(options|pickFolders|forceFileSystem|pathMustExist|noChangeDirectory|noRecent);
                picker.SetTitle(title);
                picker.SetOkButtonLabel(T("Choose"));
                if (System.IO.Directory.Exists(start)) {
                    var iid=typeof(IShellItem).GUID;
                    IShellItem item;
                    if (SHCreateItemFromParsingName(start,IntPtr.Zero,ref iid,out item)>=0 && item!=null) {
                        try { picker.SetFolder(item); }
                        finally { Marshal.ReleaseComObject(item); }
                    }
                }
                return picker;
            } catch {
                Marshal.ReleaseComObject(picker);
                throw;
            }
        }

        string ChooseParent(string start,string title)
        {
            const int cancelled=unchecked((int)0x800704C7);
            const uint fileSystemPath=0x80058000;
            var picker=CreateFolderDialog(start,title);
            try {
                int status=picker.Show(new WindowInteropHelper(this).Handle);
                if (status==cancelled) return null;
                Marshal.ThrowExceptionForHR(status);
                IShellItem item;
                picker.GetResult(out item);
                try {
                    string path;
                    item.GetDisplayName(fileSystemPath,out path);
                    return path;
                } finally { Marshal.ReleaseComObject(item); }
            } finally { Marshal.ReleaseComObject(picker); }
        }
    }
}
