using System;
using System.IO;
using System.Linq;
using System.Text;
using IOPath=System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        sealed class FileImage
        {
            internal const int TextLimit=4*1024*1024;
            internal const int PreviewLimit=48*1024*1024;
            internal readonly bool Exists;
            internal readonly byte[] Data;
            internal readonly long Length;
            internal readonly string Stamp;
            internal readonly Encoding Charset;
            internal readonly int Prefix;
            internal readonly bool Clipped;
            internal static readonly FileImage Missing=new FileImage();
            internal bool TextFile { get { return Charset!=null && !Clipped; } }
            internal bool CanRestore { get { return !Exists || TextFile; } }
            internal string Text { get { return Charset==null?"":Charset.GetString(Data,Prefix,Data.Length-Prefix); } }
            internal string Format { get { return Charset==null?"":Charset.WebName.ToUpperInvariant()+(Prefix>0?" BOM":""); } }
            FileImage() { Stamp="";Data=new byte[0]; }
            FileImage(byte[] data,long length,string stamp,string relative)
            {
                Data=data;Length=length;Stamp=stamp;Exists=true;
                Clipped=data.Length!=length;
                if (data.Length>TextLimit || IsMedia(relative) || (Clipped && data.Length==0)) return;
                int start;
                Charset=Identify(data,out start);
                Prefix=start;
            }
            internal static FileImage FromBytes(byte[] bytes,string name)
            {
                return bytes==null?Missing:new FileImage(bytes,bytes.Length,"",name);
            }
            internal static bool IsMedia(string file)
            {
                switch(IOPath.GetExtension(file).ToLowerInvariant()) {
                    case ".bmp":case ".png":case ".jpg":case ".jpeg":case ".webp":case ".ico":case ".tif":case ".tiff":
                    case ".gif":case ".heic":case ".avif":case ".pdf":case ".zip":case ".rar":case ".7z":case ".gz":
                    case ".docx":case ".xlsx":case ".pptx":case ".doc":case ".xls":case ".ppt":case ".exe":case ".dll":
                    case ".mp3":case ".mp4":case ".mkv":case ".wav":case ".avi":case ".woff":case ".ttf":case ".bin":
                        return true;
                }
                return false;
            }
            static Encoding Identify(byte[] bytes,out int start)
            {
                start=0;
                Encoding encoding=null;
                if (bytes.Length>=4 && bytes[0]==255 && bytes[1]==254 && bytes[2]==0 && bytes[3]==0) {
                    encoding=new UTF32Encoding(false,true,true);start=4;
                } else if (bytes.Length>=4 && bytes[0]==0 && bytes[1]==0 && bytes[2]==254 && bytes[3]==255) {
                    encoding=new UTF32Encoding(true,true,true);start=4;
                } else if (bytes.Length>=3 && bytes[0]==239 && bytes[1]==187 && bytes[2]==191) {
                    encoding=new UTF8Encoding(true,true);start=3;
                } else if (bytes.Length>=2 && bytes[0]==255 && bytes[1]==254) {
                    encoding=new UnicodeEncoding(false,true,true);start=2;
                } else if (bytes.Length>=2 && bytes[0]==254 && bytes[1]==255) {
                    encoding=new UnicodeEncoding(true,true,true);start=2;
                }
                string text;
                try {
                    if (encoding==null) {
                        int zeros=0,odd=0,sample=Math.Min(4096,bytes.Length);
                        for (int pos=0;pos<sample;pos++) if (bytes[pos]==0) { zeros++;odd+=pos%2; }
                        if (zeros>0) {
                            if (zeros<sample/8 || (odd!=0 && odd!=zeros) || bytes.Length%2!=0) return null;
                            encoding=new UnicodeEncoding(odd==0,false,true);
                        } else encoding=new UTF8Encoding(false,true);
                    }
                    text=encoding.GetString(bytes,start,bytes.Length-start);
                } catch (DecoderFallbackException) {
                    if (start!=0) return null;
                    try {
                        encoding=Encoding.GetEncoding(54936,EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback);
                        text=encoding.GetString(bytes);
                        if (!EqualBytes(encoding.GetBytes(text),bytes)) return null;
                    } catch (ArgumentException) { return null; }
                }
                foreach (char value in text)
                    if (value<' ' && value!='\n' && value!='\r' && value!='\t' && value!='\f') return null;
                return encoding;
            }
            internal byte[] Encode(string text)
            {
                var encoding=Charset??new UTF8Encoding(false,true);
                if (text.IndexOf('\0')>=0) throw new InvalidDataException();
                int count=encoding.GetByteCount(text);
                if (count+Prefix>TextLimit) throw new InvalidDataException();
                var bytes=new byte[count+Prefix];
                if (Prefix>0) Buffer.BlockCopy(Data,0,bytes,0,Prefix);
                encoding.GetBytes(text,0,text.Length,bytes,Prefix);
                return bytes;
            }
            static bool EqualBytes(byte[] first,byte[] second)
            {
                if (first.Length!=second.Length) return false;
                for (int position=0;position<first.Length;position++)
                    if (first[position]!=second[position]) return false;
                return true;
            }
            internal bool SameContent(FileImage other)
            {
                if (other==null || Exists!=other.Exists || Length!=other.Length) return false;
                if (!Exists) return true;
                if (Clipped || other.Clipped) return Stamp!="" && Stamp==other.Stamp;
                return EqualBytes(Data,other.Data);
            }
            internal static string VerifyName(string root,string name)
            {
                string clean;
                if (String.IsNullOrWhiteSpace(name) || IOPath.IsPathRooted(name) || !BoundFolder.OutputPath(root,name,out clean) ||
                    !SameFolder(clean,name.Replace('/','\\'))) throw new IOException();
                return IOPath.Combine(root,clean);
            }
            internal static FileImage Read(string root,string name,bool preview=false)
            {
                string full=VerifyName(root,name);
                FileAttributes attributes;
                try { attributes=File.GetAttributes(full); }
                catch(FileNotFoundException) { return Missing; }
                catch(DirectoryNotFoundException) { return Missing; }
                if ((attributes & (FileAttributes.Directory|FileAttributes.ReparsePoint))!=0) throw new IOException();
                string stamp=BoundFolder.FileStamp(root,name);
                if (stamp=="") throw new IOException();
                using (var input=new FileStream(full,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)) {
                    long size=input.Length;
                    int limit=preview && IsMedia(name)?PreviewLimit:TextLimit;
                    int length=size>limit || (!preview && IsMedia(name))?0:(int)size;
                    if (preview && size>limit) length=IsMedia(name)?65536:512*1024;
                    var data=new byte[length];
                    int offset=0;
                    while (offset<length) {
                        int read=input.Read(data,offset,length-offset);
                        if (read==0) throw new EndOfStreamException();
                        offset+=read;
                    }
                    if (stamp!=BoundFolder.FileStamp(root,name)) throw new IOException();
                    if (length<size && length>0 && !IsMedia(name)) {
                        int last=Array.LastIndexOf(data,(byte)10);
                        if (last>=length-4096) {
                            if (last+1<length && data[last+1]==0) last++;
                            Array.Resize(ref data,last+1);
                        }
                    }
                    return new FileImage(data,size,stamp,name);
                }
            }
            internal static FileImage Commit(ReviewBook book,string name,FileImage expected,byte[] replacement)
            {
                if (expected==null || !expected.CanRestore) throw new IOException();
                using (var root=new BoundFolder(book.Root)) {
                    if (!root.Matches(book.Root,book.Id)) throw new IOException();
                    string target=VerifyName(root.Path,name);
                    using (var parent=new BoundFolder(IOPath.GetDirectoryName(target))) {
                        if (!SameFolder(parent.Path,IOPath.GetDirectoryName(target))) throw new IOException();
                        string temp=IOPath.Combine(parent.Path,".agenthub-edit-"+Guid.NewGuid().ToString("N")+".tmp");
                        bool own=false;
                        try {
                            if (replacement!=null) {
                                using (var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                                    own=true;
                                    output.Write(replacement,0,replacement.Length);
                                    output.Flush(true);
                                }
                            }
                            using (var guard=expected.Exists?new FileStream(target,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete):null) {
                                var current=Read(root.Path,name);
                                if (!expected.SameContent(current)) throw new FileConflict();
                                if (!current.Exists) {
                                    if (replacement==null) return Missing;
                                    File.Move(temp,target);
                                } else if (replacement==null) {
                                    if (current.Stamp!=BoundFolder.FileStamp(root.Path,name)) throw new FileConflict();
                                    File.Delete(target);
                                    return Missing;
                                } else {
                                    if (current.Stamp!=BoundFolder.FileStamp(root.Path,name)) throw new FileConflict();
                                    File.Replace(temp,target,null);
                                }
                                own=false;
                            }
                            return Read(root.Path,name,true);
                        } finally {
                            if (own) try { File.Delete(temp); } catch (IOException) {} catch(UnauthorizedAccessException) {}
                        }
                    }
                }
            }
        }
        sealed class FileConflict:IOException {}
    }
}
