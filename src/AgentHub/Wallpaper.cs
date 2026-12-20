using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using IOPath=System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        const int DefaultPhotoTransparency=22;
        int photoTransparency=DefaultPhotoTransparency;
        WallpaperPhoto wallpaper;
        bool photoBusy,closeAfterPhoto;
        string photoError="";
        bool Personalizing { get { return showingPreferences && category=="个性化"; } }
        string PhotoPath {
            get { return String.IsNullOrEmpty(statePath)?"":IOPath.Combine(IOPath.GetDirectoryName(statePath),"wallpaper-v1.dat"); }
        }

        sealed class WallpaperPhoto
        {
            public readonly BitmapSource Original,Blurred;

            public WallpaperPhoto(BitmapSource original)
            {
                Original=original;
                Blurred=Soften(original);
            }
            static Matrix Orientation(BitmapFrame frame)
            {
                try {
                    var metadata=frame.Metadata as BitmapMetadata;
                    if (metadata!=null) {
                        string path=metadata.Format=="tiff"?"/ifd/{ushort=274}":"/app1/ifd/{ushort=274}";
                        int rotation=Convert.ToInt32(metadata.GetQuery(path));
                        switch (rotation) {
                            case 2:return new Matrix(-1,0,0,1,0,0);
                            case 3:return new Matrix(-1,0,0,-1,0,0);
                            case 4:return new Matrix(1,0,0,-1,0,0);
                            case 5:return new Matrix(0,1,1,0,0,0);
                            case 6:return new Matrix(0,1,-1,0,0,0);
                            case 7:return new Matrix(0,-1,-1,0,0,0);
                            case 8:return new Matrix(0,-1,1,0,0,0);
                        }
                    }
                } catch (Exception) { }
                return Matrix.Identity;
            }
            static BitmapSource Decode(Stream stream)
            {
                var frame=BitmapFrame.Create(stream,BitmapCreateOptions.DelayCreation|BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.None);
                int width=frame.PixelWidth,height=frame.PixelHeight;
                if (width<1 || height<1 || (long)width*height>160000000)
                    throw new InvalidDataException("照片尺寸过大，请先缩小后再导入。");
                Matrix orientation=Orientation(frame);
                stream.Position=0;
                var bitmap=new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption=BitmapCacheOption.OnLoad;
                bitmap.CreateOptions=BitmapCreateOptions.IgnoreColorProfile;
                bitmap.StreamSource=stream;
                if (width>=height && width>3840) bitmap.DecodePixelWidth=3840;
                if (height>width && height>3840) bitmap.DecodePixelHeight=3840;
                bitmap.EndInit();
                bitmap.Freeze();
                BitmapSource source=bitmap;
                if (!orientation.IsIdentity) source=new TransformedBitmap(source,new MatrixTransform(orientation));
                var converted=new FormatConvertedBitmap(source,PixelFormats.Pbgra32,null,0);
                var pixels=new byte[converted.PixelWidth*converted.PixelHeight*4];
                converted.CopyPixels(pixels,converted.PixelWidth*4,0);
                return FromPixels(converted.PixelWidth,converted.PixelHeight,pixels);
            }
            static BitmapSource FromPixels(int width,int height,byte[] pixels)
            {
                var result=BitmapSource.Create(width,height,96,96,PixelFormats.Pbgra32,null,pixels,width*4);
                result.Freeze();
                return result;
            }
            static BitmapSource Soften(BitmapSource photo)
            {
                double scale=Math.Min(1,512.0/Math.Max(photo.PixelWidth,photo.PixelHeight));
                BitmapSource small=photo;
                if (scale<1 && Math.Min(photo.PixelWidth,photo.PixelHeight)*scale>=1)
                    small=new TransformedBitmap(photo,new ScaleTransform(scale,scale));
                int width=small.PixelWidth,height=small.PixelHeight;
                var pixels=new byte[width*height*4];
                small.CopyPixels(pixels,4*width,0);
                var scratch=new byte[pixels.Length];
                int radius=Math.Max(1,Math.Max(width,height)/135);
                for (int pass=0;pass<3;pass++) {
                    BlurRows(pixels,scratch,width,height,4,4*width,radius);
                    BlurRows(scratch,pixels,height,width,4*width,4,radius);
                }
                return FromPixels(width,height,pixels);
            }
            static void BlurRows(byte[] input,byte[] output,int length,int count,int step,int stride,int radius)
            {
                int window=radius*2+1;
                for (int line=0;line<count;line++) {
                    for (int channel=0;channel<4;channel++) {
                        int start=line*stride+channel;
                        int sum=input[start]*(radius+1);
                        for (int sample=1;sample<=radius;sample++)
                            sum+=input[start+Math.Min(sample,length-1)*step];
                        for (int position=0;position<length;position++) {
                            output[start+position*step]=(byte)((sum+radius)/window);
                            sum+=input[start+Math.Min(length-1,position+radius+1)*step]-
                                input[start+Math.Max(0,position-radius)*step];
                        }
                    }
                }
            }
            public static WallpaperPhoto Restore(string path)
            {
                using (var stream=new MemoryStream(Unprotect(File.ReadAllBytes(path))))
                    return new WallpaperPhoto(Decode(stream));
            }
            public static WallpaperPhoto Import(string path,string destination)
            {
                if (String.Equals(IOPath.GetFullPath(path),destination,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("请选择普通照片文件。");
                BitmapSource photo;
                using (var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
                    photo=Decode(input);
                var result=new WallpaperPhoto(photo);
                if (destination!="") {
                    var encoder=new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(photo));
                    string temp=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
                    Directory.CreateDirectory(IOPath.GetDirectoryName(destination));
                    try {
                        using (var data=new MemoryStream()) {
                            encoder.Save(data);
                            File.WriteAllBytes(temp,Protect(data.ToArray()));
                        }
                        if (File.Exists(destination)) File.Replace(temp,destination,null);
                        else File.Move(temp,destination);
                    } finally {
                        if (File.Exists(temp)) File.Delete(temp);
                    }
                }
                return result;
            }
        }
        void InitializeWallpaper()
        {
            surface.LayoutUpdated+=delegate { AlignGlass(); };
            Loaded+=delegate {
                if (PhotoPath!="" && File.Exists(PhotoPath)) LoadPhoto(null);
            };
        }
        void PickPhoto()
        {
            if (photoBusy) return;
            try {
                var dialog=new OpenFileDialog {
                    Title=Translate("选择背景照片"),CheckFileExists=true,Multiselect=false,
                    Filter=Translate("图片文件")+"|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff;*.gif|"+Translate("所有文件")+"|*.*",
                    InitialDirectory=Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)
                };
                if (dialog.ShowDialog(this)==true) LoadPhoto(dialog.FileName);
            } catch (Exception) { Notice("无法打开照片选择窗口"); }
        }
        async void LoadPhoto(string path)
        {
            if (closing || photoBusy) return;
            bool restoring=path==null;
            string target=PhotoPath;
            photoBusy=true;
            photoError="";
            if (Personalizing) ShowSection(category);
            try {
                var next=await Task.Run(()=>restoring?WallpaperPhoto.Restore(target):WallpaperPhoto.Import(path,target));
                if (closing) return;
                if (!restoring && (wallpaper==null || photoTransparency==100))
                    photoTransparency=DefaultPhotoTransparency;
                wallpaper=next;
                if (!restoring) SaveSoon();
            } catch (Exception error) {
                photoError=restoring?"背景照片无法读取，请重新导入。":
                    error is InvalidDataException?error.Message:"无法导入照片，请检查图片格式、文件权限和可用空间。";
            } finally {
                photoBusy=false;
                if (closeAfterPhoto) {
                    closeAfterPhoto=false;
                    ExitApplication();
                }
            }
            if (closing) return;
            if (photoError=="") RefreshWallpaper();
            else if (Personalizing) ShowSection(category);
            else Notice(photoError);
        }
        void RemovePhoto()
        {
            if (photoBusy) return;
            try {
                if (PhotoPath!="" && File.Exists(PhotoPath)) File.Delete(PhotoPath);
            } catch (Exception) { Notice("无法移除背景，请检查本地存储权限");return; }
            wallpaper=null;
            photoError="";
            photoTransparency=DefaultPhotoTransparency;
            SaveSoon();
            RefreshWallpaper();
        }
    }
}
