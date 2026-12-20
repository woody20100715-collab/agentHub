using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;
using System.Xml.Linq;
using ICSharpCode.AvalonEdit;
using IOPath=System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        static BitmapSource ReadPhoto(byte[] contents)
        {
            int width;
            using (var metadata=new MemoryStream(contents,false)) {
                var frame=BitmapDecoder.Create(metadata,BitmapCreateOptions.DelayCreation|BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.None).Frames[0];
                if (frame.PixelWidth<1 || frame.PixelHeight<1) throw new InvalidDataException();
                double ratio=Math.Min(1,4096.0/Math.Max(frame.PixelWidth,frame.PixelHeight));
                width=Math.Max(1,(int)(frame.PixelWidth*ratio));
            }
            using (var memory=new MemoryStream(contents,false)) {
                var image=new BitmapImage();
                image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.StreamSource=memory;
                image.DecodePixelWidth=width;
                image.EndInit();image.Freeze();
                return image;
            }
        }
        static async Task<BitmapSource> ReadPdf(FileImage disk,int index,Action<int> pages)
        {
            using (var memory=new MemoryStream(disk.Data,false))
            using (var data=memory.AsRandomAccessStream()) {
                var document=await global::Windows.Data.Pdf.PdfDocument.LoadFromStreamAsync(data);
                pages((int)document.PageCount);
                using (var page=document.GetPage((uint)index))
                using (var output=new MemoryStream())
                using (var destination=output.AsRandomAccessStream()) {
                    var options=new global::Windows.Data.Pdf.PdfPageRenderOptions { DestinationWidth=1600 };
                    await page.RenderToStreamAsync(destination,options);
                    return ReadPhoto(output.ToArray());
                }
            }
        }
        static XDocument DocumentPart(ZipArchiveEntry entry)
        {
            if (entry==null || entry.Length>16*1024*1024) throw new InvalidDataException();
            var settings=new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=16*1024*1024 };
            using (var input=entry.Open())
            using (var reader=XmlReader.Create(input,settings)) return XDocument.Load(reader);
        }
        static string ReadOfficeText(byte[] contents,string extension)
        {
            using (var input=new MemoryStream(contents,false))
            using (var zip=new ZipArchive(input,ZipArchiveMode.Read)) {
                var text=new StringBuilder();
                var shared=new List<string>();
                if (extension==".xlsx" && zip.GetEntry("xl/sharedStrings.xml")!=null) {
                    foreach(var item in DocumentPart(zip.GetEntry("xl/sharedStrings.xml")).Descendants().Where(node=>node.Name.LocalName=="si"))
                        shared.Add(String.Concat(item.Descendants().Where(node=>node.Name.LocalName=="t").Select(node=>node.Value)));
                }
                long total=0;
                foreach (var entry in zip.Entries.OrderBy(part=>part.FullName.Length).ThenBy(part=>part.FullName)) {
                    if (text.Length>1500000 || total>48*1024*1024) { text.AppendLine("…");break; }
                    if (extension==".zip") { text.AppendLine(entry.FullName+"    "+ShortSize(entry.Length));continue; }
                    if (!entry.Name.EndsWith(".xml",StringComparison.OrdinalIgnoreCase)) continue;
                    if (extension==".docx" && entry.FullName!="word/document.xml") continue;
                    if (extension==".pptx" && !entry.FullName.StartsWith("ppt/slides/slide",StringComparison.Ordinal)) continue;
                    if (extension==".xlsx" && !entry.FullName.StartsWith("xl/worksheets/sheet",StringComparison.Ordinal)) continue;
                    total+=entry.Length;
                    var content=DocumentPart(entry);
                    if (extension!=".docx") text.AppendLine("—  "+IOPath.GetFileNameWithoutExtension(entry.Name)+"  —").AppendLine();
                    if (extension==".xlsx") {
                        foreach (var row in content.Descendants().Where(node=>node.Name.LocalName=="row")) {
                            foreach(var cell in row.Elements().Where(node=>node.Name.LocalName=="c")) {
                                var value=cell.Descendants().FirstOrDefault(node=>node.Name.LocalName=="v" || node.Name.LocalName=="t");
                                int position;
                                string raw=value==null?"":value.Value;
                                if ((string)cell.Attribute("t")=="s" && Int32.TryParse(raw,out position) && position>=0 && position<shared.Count)
                                    raw=shared[position];
                                text.Append(raw).Append('\t');
                                if (text.Length>1500000) break;
                            }
                            text.AppendLine();
                            if (text.Length>1500000) break;
                        }
                    } else {
                        foreach(var paragraph in content.Descendants().Where(node=>node.Name.LocalName=="p")) {
                            foreach(var span in paragraph.Descendants().Where(node=>node.Name.LocalName=="t")) text.Append(span.Value);
                            text.AppendLine();
                            if (text.Length>1500000) break;
                        }
                    }
                    text.AppendLine();
                }
                return text.ToString();
            }
        }
        static string BinaryPage(FileTab file,int page)
        {
            const int pageSize=16384;
            var offset=(long)page*pageSize;
            var data=file.Disk.Data;
            if (offset>0 || file.Disk.Clipped) {
                if (!file.Book.Available || BoundFolder.FileStamp(file.Book.Root,file.Relative)!=file.Disk.Stamp) throw new IOException();
                using (var source=new FileStream(FileImage.VerifyName(file.Book.Root,file.Relative),FileMode.Open,FileAccess.Read,FileShare.Read)) {
                    source.Seek(offset,SeekOrigin.Begin);
                    using (var reader=new BinaryReader(source)) data=reader.ReadBytes(pageSize);
                }
            }
            var output=new StringBuilder();
            for(int start=0;start<Math.Min(data.Length,pageSize);start+=16) {
                output.Append((start+offset).ToString("X8")).Append("  ");
                for (int col=0;col<16;col++) output.Append(start+col<data.Length?data[start+col].ToString("X2")+" ":"   ");
                output.Append("  ");
                for (int col=0;col<16 && start+col<data.Length;col++) {
                    byte value=data[start+col];
                    output.Append(value>=32 && value<127?(char)value:'.');
                }
                output.AppendLine();
            }
            return output.ToString();
        }
        FrameworkElement PreviewFile(FileTab file)
        {
            string ext=IOPath.GetExtension(file.Relative).ToLowerInvariant();
            var view=Rows(-1,41);
            var content=new Border { Background=Paint(Subtle),ClipToBounds=true };
            var label=RawLabel(ShortSize(file.Disk.Length),12,Muted);
            var previous=ActionIcon("left","上一页",null,26,15);
            var next=ActionIcon("next","下一页",null,26,15);
            var number=RawLabel("",12,Secondary);
            var navigation=Row(previous,Space(number,4,0,4),next);
            navigation.Visibility=Visibility.Collapsed;
            var controls=Row(navigation);
            Put(view,content);
            var bottom=Box(null,0,BorderLine,Space(Pair(label,controls),11,0,10));bottom.BorderThickness=Gap(0,1);
            Put(view,bottom,0,1);
            int count=1,generation=0;
            bool closed=false,binary=false;
            var image=new Image { Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center };
            var viewer=new ScrollViewer { HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=image };
            var zoom=FileButton("100%",null);
            var scale=Row(ActionIcon("minus","缩小",delegate { file.Zoom=Math.Max(.25,file.Zoom-.25); },26,15),zoom,
                ActionIcon("plus","放大",delegate { file.Zoom=Math.Min(5,file.Zoom+.25); },26,15));
            controls.Children.Add(scale);
            scale.Visibility=Visibility.Collapsed;
            Action resize=delegate {
                if (image.Source==null || content.ActualWidth<=0 || content.ActualHeight<=0) return;
                double fit=Math.Min((content.ActualWidth-24)/image.Source.Width,(content.ActualHeight-24)/image.Source.Height);
                double ratio=Math.Max(.001,fit*file.Zoom);
                image.Width=image.Source.Width*ratio;image.Height=image.Source.Height*ratio;
                zoom.Content=RawLabel(Math.Round(file.Zoom*100)+"%",12,Secondary);
            };
            zoom.Click+=delegate { file.Zoom=1;resize(); };
            ((Button)scale.Children[0]).Click+=delegate { resize(); };
            ((Button)scale.Children[2]).Click+=delegate { resize(); };
            content.SizeChanged+=delegate { resize(); };
            Action load=null;
            Action<string> displayText=delegate(string value) {
                var editor=new TextEditor { FontFamily=new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI"),
                    FontSize=13.5,Foreground=Paint(TextInk),Background=Paint(Surface),Padding=Inset(12,10),Text=value,
                    IsReadOnly=true,WordWrap=!binary && ext!=".xlsx",HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,
                    VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
                editor.Options.EnableHyperlinks=false;editor.Options.EnableEmailHyperlinks=false;
                editor.TextArea.ContextMenu=TextActions(true);
                editor.GotKeyboardFocus+=delegate { lastTextArea.Target=editor.TextArea; };
                AutomationProperties.SetName(editor,file.Name);
                var center=Rows(0,-1);
                Put(center,editor,0,1);
                InstallCodeSearch(center,editor);
                codeView=editor;content.Child=center;
            };
            load=async delegate {
                int version=++generation;
                int requested=file.Page;
                content.Child=CenterOf(Label("正在读取…",13,Muted));
                scale.Visibility=Visibility.Collapsed;
                try {
                    if (file.Disk.Clipped && file.Disk.Charset!=null) {
                        displayText(file.Disk.Text);
                        label.Text=Translate("已截断，完整内容请在外部打开");bottom.ToolTip=label.Text;
                        return;
                    }
                    if (binary || file.Disk.Clipped) throw new InvalidDataException();
                    if (ext==".docx" || ext==".pptx" || ext==".xlsx" || ext==".zip") {
                        var text=await Task.Run(()=>ReadOfficeText(file.Disk.Data,ext));
                        if (closed || generation!=version) return;
                        label.Text=Translate(ext==".zip"?"压缩包目录":"文字预览")+"    "+ShortSize(file.Disk.Length);
                        displayText(text);
                    } else {
                        if (!new [] { ".pdf",".png",".jpg",".jpeg",".bmp",".tif",".tiff",".gif",".ico",".avif",".webp",".heic" }.Contains(ext))
                            throw new InvalidDataException();
                        var source=ext==".pdf"?await ReadPdf(file.Disk,requested,pages=>count=pages):
                            await Task.Run(()=>ReadPhoto(file.Disk.Data));
                        if (closed || generation!=version) return;
                        image.Source=source;content.Child=viewer;
                        scale.Visibility=Visibility.Visible;
                        label.Text=ext==".pdf"?"PDF":source.PixelWidth+" × "+source.PixelHeight;
                        viewer.ScrollToHome();resize();
                    }
                } catch (Exception) {
                    if (closed || generation!=version) return;
                    binary=true;
                    count=(int)Math.Min(Int32.MaxValue,Math.Max(1,(file.Disk.Length+16383)/16384));
                    file.Page=Math.Max(0,Math.Min(count-1,requested));
                    try {
                        string text=BinaryPage(file,file.Page);
                        displayText(text);
                        label.Text=Translate("十六进制")+"    "+ShortSize(file.Disk.Length);
                    } catch (Exception) { content.Child=CenterOf(Label("无法读取文件，请检查位置和权限",13,Muted)); }
                }
                navigation.Visibility=count>1?Visibility.Visible:Visibility.Collapsed;
                number.Text=(file.Page+1)+" / "+count;
                previous.IsEnabled=file.Page>0;next.IsEnabled=file.Page+1<count;
            };
            previous.Click+=delegate { if (file.Page>0) { file.Page--;load(); } };
            next.Click+=delegate { if (file.Page+1<count) { file.Page++;load(); } };
            releaseEditor=delegate { closed=true;openCodeSearch=null; };
            load();
            return view;
        }
    }
}
