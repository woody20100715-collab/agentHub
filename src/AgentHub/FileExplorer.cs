using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using IOPath=System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        sealed class FileEntry
        {
            public string Name,Hint="";
            public int Depth;
            public bool Folder,Expanded;
            public EditRevision Revision;
        }
        sealed class FileList:ListBox
        {
            internal Func<FileEntry,Button> Renderer;
            internal FileList()
            {
                Background=Brushes.Transparent;BorderThickness=new Thickness(0);
                HorizontalContentAlignment=HorizontalAlignment.Stretch;
                ScrollViewer.SetCanContentScroll(this,true);
                ScrollViewer.SetHorizontalScrollBarVisibility(this,ScrollBarVisibility.Disabled);
                ScrollViewer.SetVerticalScrollBarVisibility(this,ScrollBarVisibility.Auto);
                VirtualizingPanel.SetIsVirtualizing(this,true);
                VirtualizingPanel.SetVirtualizationMode(this,VirtualizationMode.Recycling);
                VirtualizingPanel.SetScrollUnit(this,ScrollUnit.Pixel);
                var style=new Style(typeof(ListBoxItem));
                var template=new ControlTemplate(typeof(ListBoxItem)) { VisualTree=new FrameworkElementFactory(typeof(ContentPresenter)) };
                style.Setters.Add(new Setter(Control.TemplateProperty,template));
                style.Setters.Add(new Setter(FocusableProperty,false));
                ItemContainerStyle=style;
            }
            protected override void PrepareContainerForItemOverride(DependencyObject element,object item)
            {
                base.PrepareContainerForItemOverride(element,item);
                ((ListBoxItem)element).Content=Renderer((FileEntry)item);
            }
        }
        void ShowFileExplorer() { DisplayExplorer(false); }
        void ShowFileReviews() { DisplayExplorer(true); }
        void DisplayExplorer(bool history)
        {
            var tabs=active.Tabs;
            var book=tabs.Current==null || tabs.Current.Book.AttachmentOnly?CurrentFolder():tabs.Current.Book;
            if (book==null) return;
            DisplayExplorer(book,history);
        }
        void DisplayExplorer(ReviewBook book,bool history)
        {
            if (book.AttachmentOnly) { DisplayExplorer(history);return; }
            var tabs=active.Tabs;
            SelectFileRoot(tabs,book);
            if (tabs.History!=history) { tabs.TreeOffset=0;tabs.Query=""; }
            tabs.History=history;tabs.Tree=true;
            if (tabs.Current!=null && book==tabs.Current.Book) {
                string relative=IOPath.GetDirectoryName(tabs.Current.Relative);
                while(!String.IsNullOrEmpty(relative)) {
                    tabs.Expanded.Add(relative);
                    relative=IOPath.GetDirectoryName(relative);
                }
            }
            MakeVisible();
        }
        static FileEntry[] EnumerateFiles(ReviewBook book,string filter,HashSet<string> expanded,CancellationToken token)
        {
            var entries=new List<FileEntry>();
            if (!book.Available) throw new IOException();
            string term=filter.Trim().Replace('/','\\');
            var folders=new Stack<FileEntry>();
            folders.Push(new FileEntry { Name="",Folder=true,Depth=-1 });
            while (folders.Count>0) {
                token.ThrowIfCancellationRequested();
                var current=folders.Pop();
                if (current.Name!="" && (term=="" || current.Name.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0)) entries.Add(current);
                if (!current.Folder || (current.Name!="" && term=="" && !current.Expanded)) continue;
                string path=IOPath.Combine(book.Root,current.Name);
                try {
                    using (var folder=new BoundFolder(path)) {
                        if (!SameFolder(path,folder.Path)) continue;
                        var pending=new List<FileEntry>();
                        foreach (string full in Directory.EnumerateFileSystemEntries(path)) {
                            token.ThrowIfCancellationRequested();
                            try {
                                var attr=File.GetAttributes(full);
                                if ((attr & FileAttributes.ReparsePoint)!=0 || IOPath.GetFileName(full).StartsWith(".agenthub-edit-",StringComparison.OrdinalIgnoreCase)) continue;
                                string relative=IOPath.Combine(current.Name,IOPath.GetFileName(full));
                                bool directory=(attr & FileAttributes.Directory)!=0;
                                pending.Add(new FileEntry { Name=relative,Folder=directory,Depth=current.Depth+1,Expanded=expanded.Contains(relative) });
                            } catch (IOException) {} catch(UnauthorizedAccessException) {}
                        }
                        foreach (var item in pending.OrderBy(node=>node.Folder).ThenByDescending(node=>node.Name,StringComparer.CurrentCultureIgnoreCase))
                            folders.Push(item);
                    }
                } catch (IOException) { if (current.Name=="") throw;current.Hint="无法打开文件夹"; }
                catch(UnauthorizedAccessException) { if (current.Name=="") throw;current.Hint="无法打开文件夹"; }
            }
            return entries.ToArray();
        }
        static string RevisionState(EditRevision change)
        {
            return change.Status==1?"已接受":change.Status==2?"已拒绝":"待审阅";
        }
        FrameworkElement FileExplorer(TabState tabs)
        {
            var book=tabs.TreeBook;
            var panel=Rows(39,39,-1,0);
            var location=Btn(Prefix(Space(Icon(tabs.History?"diff":"folder",15,Secondary),0,0,6),
                RawLabel(tabs.History?Translate("文件更改"):FolderName(book.Root),12.5,TextInk,true)),
                delegate { ExploreWorkPath(book.Root,book.Id); },29,0,null,8,BorderLine,book.Root);
            location.Padding=Inset(8,0);location.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            var hide=ActionIcon("close","收起文件列表",delegate { tabs.Tree=false;DrawTabs(); },25,14);
            Put(panel,Space(Pair(location,Space(hide,4)),9,4,6));
            var search=new TextBox { Text=tabs.Query,FontSize=12 };
            var field=Field(search,tabs.History?"筛选更改…":"筛选文件…","search");
            var border=(Border)field.Children[0];
            border.Height=29;border.Padding=Inset(8,0);border.CornerRadius=new CornerRadius(14);
            search.FontSize=12.5;
            var reload=ActionIcon("reload","刷新",null,26,15);
            Put(panel,Space(Pair(field,Space(reload,4)),9,0,6),0,1);
            var list=new FileList { Margin=Gap(5,2,1,6) };
            var empty=Body("",12.5,Muted,19);
            empty.TextAlignment=TextAlignment.Center;empty.IsHitTestVisible=false;
            Put(panel,Overlay(list,Space(TopOf(empty),10,15,10)),0,2);
            if (book.StorageFailed) Put(panel,Space(Body("更改历史暂时仅保存在本次会话中",12,ProblemInk,18),10,7,10,9),0,3);
            var timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(175) };
            var pending=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            CancellationTokenSource scan=null;
            bool disposed=false;
            ScrollViewer viewer=null;
            list.Loaded+=delegate {
                if (VisualTreeHelper.GetChildrenCount(list)>0)
                    viewer=FindFileScroll(list);
                if (viewer!=null) viewer.ScrollToVerticalOffset(tabs.TreeOffset);
            };
            Action refresh=null;
            list.Renderer=delegate(FileEntry item) {
                var change=item.Revision;
                string file=IOPath.GetFileName(item.Name);
                bool filtered=tabs.Query.Trim()!="";
                var label=RawLabel(file,12.5,TextInk);
                var content=Prefix(Space(item.Folder?Icon(item.Expanded?"down":"next",13,Muted):FileGlyph(file,14),0,0,6),label);
                string hint=item.Name;
                double height=27;
                UIElement face=content;
                if (change!=null) {
                    var state=Label(RevisionState(change),11,change.Status==0?LinkText:Muted);
                    string stamp=change.When+"   "+Translate(change.Source);
                    face=Stack(Pair(content,Space(state,4)),Space(RawLabel(stamp,11,Muted),19,4));
                    hint=item.Name+"\n"+stamp+" · "+Translate(change.Kind);
                    height=49;
                } else if (filtered) {
                    face=Stack(content,Space(RawLabel(item.Name,11.5,Muted),19,3));
                    height=45;
                } else if (pending.Contains(item.Name)) face=Pair(content,Space(Dot(AddInk,5),4));
                bool selected=tabs.Current!=null && tabs.Current.Book==book && SameFolder(tabs.Current.Relative,item.Name) &&
                    (change==null || change==tabs.Current.Revision);
                var line=Btn(face,delegate {
                    if (item.Folder) {
                        if (item.Hint!="") { Notice(item.Hint);return; }
                        if (filtered) {
                            tabs.Expanded.Add(item.Name);
                            string parent=IOPath.GetDirectoryName(item.Name);
                            while (!String.IsNullOrEmpty(parent)) { tabs.Expanded.Add(parent);parent=IOPath.GetDirectoryName(parent); }
                            search.Clear();
                        } else {
                            if (!tabs.Expanded.Remove(item.Name)) tabs.Expanded.Add(item.Name);
                            refresh();
                        }
                    } else OpenDocument(book,item.Name,change);
                },height,0,selected?SelectedFill:null,7,null,hint);
                line.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                line.Padding=Gap(7+(filtered?0:Math.Min(7,item.Depth)*13),0,9);
                AutomationProperties.SetName(line,item.Name);
                return line;
            };
            refresh=async delegate {
                timer.Stop();
                if (disposed) return;
                if (scan!=null) scan.Cancel();
                var source=new CancellationTokenSource();
                scan=source;
                var token=source.Token;
                string filter=tabs.Query;
                double offset=viewer==null?tabs.TreeOffset:viewer.VerticalOffset;
                var expanded=new HashSet<string>(tabs.Expanded,StringComparer.OrdinalIgnoreCase);
                try {
                    var changes=book.Changes;
                    pending=new HashSet<string>(changes.GroupBy(item=>item.Name,StringComparer.OrdinalIgnoreCase)
                        .Where(group=>group.First().Status==0).Select(group=>group.Key),StringComparer.OrdinalIgnoreCase);
                    FileEntry[] items;
                    if (tabs.History) {
                        items=changes.Where(change=>change.Name.IndexOf(filter,StringComparison.CurrentCultureIgnoreCase)>=0)
                            .Select(change=>new FileEntry { Name=change.Name,Revision=change }).ToArray();
                    } else {
                        if (list.Items.Count==0) empty.Text=Translate("正在读取…");
                        items=await Task.Run(()=>EnumerateFiles(book,filter,expanded,token),token);
                    }
                    if (disposed || token.IsCancellationRequested) return;
                    list.ItemsSource=items;
                    empty.Text=items.Length>0?"":Translate(filter!=""?"没有匹配的文件":tabs.History?"暂无更改":"文件夹为空");
                    if (viewer!=null) viewer.ScrollToVerticalOffset(offset);
                } catch (OperationCanceledException) {}
                catch (Exception) { if (!disposed && !token.IsCancellationRequested) empty.Text=Translate("无法打开文件夹"); }
                finally { if (scan==source) scan=null;source.Dispose(); }
            };
            timer.Tick+=delegate { refresh(); };
            search.TextChanged+=delegate {
                tabs.Query=search.Text;tabs.TreeOffset=0;
                if (scan!=null) scan.Cancel();
                if (viewer!=null) viewer.ScrollToTop();
                timer.Stop();timer.Start();
            };
            reload.Click+=delegate { if (tabs.Current!=null && ObserveDisk(tabs.Current)) DrawTabs();else refresh(); };
            refreshFileList=refresh;
            releaseTree=delegate {
                refreshFileList=null;
                disposed=true;timer.Stop();if (scan!=null) scan.Cancel();
                if (viewer!=null && tabs.TreeBook==book) tabs.TreeOffset=viewer.VerticalOffset;
            };
            refresh();
            return panel;
        }
        static ScrollViewer FindFileScroll(DependencyObject root)
        {
            if (root is ScrollViewer) return (ScrollViewer)root;
            for(int index=0;index<VisualTreeHelper.GetChildrenCount(root);index++) {
                var result=FindFileScroll(VisualTreeHelper.GetChild(root,index));
                if (result!=null) return result;
            }
            return null;
        }
    }
}
