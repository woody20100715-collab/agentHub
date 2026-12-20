using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using IOPath=System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        sealed class FileTab
        {
            public ReviewBook Book;
            public string Relative,Alert="";
            public FileImage Disk;
            public EditRevision Revision;
            public TextDocument Draft;
            public bool Editing,Dirty,Diff,Outdated,Creating;
            public int Caret,Page;
            public double Top,Left,ReviewTop,Zoom=1;
            public string Name { get { return IOPath.GetFileName(Relative); } }
            public string Path { get { return IOPath.Combine(Book.Root,Relative); } }
        }
        sealed class TabState
        {
            public readonly List<FileTab> Open=new List<FileTab>();
            public FileTab Current;
            public bool Wide,Tree,History;
            public ReviewBook TreeBook;
            public readonly HashSet<string> Expanded=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public string Query="";
            public double TreeOffset,TreeWidth=218;
            public bool Dirty { get { return Open.Any(item=>item.Dirty); } }
        }
        Border tabHost;
        TextEditor codeView;
        FileTab shownFile;
        bool shownDiff;
        Action releaseEditor,releaseTree;
        Action paintFileBadges;
        static string AddInk { get { return darkTheme?"#6DDD9A":"#117749"; } }
        static string RemoveInk { get { return darkTheme?"#FF817A":"#C13636"; } }
        static string AddFill { get { return darkTheme?"#142E23":"#DFF6E7"; } }
        static string RemoveFill { get { return darkTheme?"#3A201F":"#FFE4E2"; } }
        void LeaveTabBody()
        {
            if (stopWatching!=null) stopWatching();
            if (codeView!=null && shownFile!=null) {
                if (shownDiff) shownFile.ReviewTop=codeView.VerticalOffset;
                else {
                    shownFile.Top=codeView.VerticalOffset;shownFile.Left=codeView.HorizontalOffset;
                    shownFile.Caret=codeView.CaretOffset;
                }
            }
            if (releaseEditor!=null) releaseEditor();
            if (releaseTree!=null) releaseTree();
            releaseTree=null;releaseEditor=null;paintFileBadges=null;
            codeView=null;shownFile=null;shownDiff=false;
            graphViewport=null;graphStage=null;nodes.Clear();centers.Clear();links=null;
        }
        void DetachTabs()
        {
            LeaveTabBody();
            tabHost=null;
        }
        void MakeVisible()
        {
            if (!showGraph || tabHost==null) {
                showGraph=true;
                SaveSoon();
                RedrawKeepingScroll();
            } else DrawTabs();
        }
        void DrawTabs()
        {
            if (tabHost==null || closing || showingPreferences) return;
            bool restoreEditor=codeView!=null && codeView.IsKeyboardFocusWithin && shownFile==active.Tabs.Current;
            LeaveTabBody();
            var tabs=active.Tabs;
            var panel=Rows(46,-1);
            var header=Box(null,0,darkTheme?StrongLine:BorderLine,TabHeader(tabs));
            if (PhotoVisible) FrostCard(header,darkTheme?.63:.52);
            header.BorderThickness=Gap(0,0,0,1);
            Put(panel,header);
            var layout=Columns(-1,0);
            Put(panel,layout,0,1);
            var document=tabs.Current;
            var center=document==null?Graph():FileBody(document);
            center.ClipToBounds=true;
            Put(layout,center);
            if (tabs.Tree) {
                var tree=FileExplorer(tabs);
                var side=Box(darkTheme?"#191A1B":"#F9F9F9",0,BorderLine,tree);
                side.BorderThickness=Gap(1);
                side.Width=tabs.TreeWidth;
                var grip=new Thumb { Width=5,Cursor=Cursors.SizeWE,Opacity=0,Focusable=false,HorizontalAlignment=HorizontalAlignment.Left };
                var rail=Overlay(side,grip);
                Put(layout,rail,1);
                Action fit=delegate {
                    if (layout.ActualWidth<=0) return;
                    double width=layout.ActualWidth;
                    bool overlay=width<(document==null?505:542);
                    var column=layout.ColumnDefinitions[1];
                    double limit=overlay?Math.Min(320,width*.79):Math.Min(width*.43,width-324);
                    double target=Math.Max(166,Math.Min(tabs.TreeWidth,limit));
                    side.Width=target;
                    column.Width=new GridLength(overlay?0:target);
                    if (overlay) {
                        Grid.SetColumn(rail,0);rail.HorizontalAlignment=HorizontalAlignment.Right;
                    } else {
                        Grid.SetColumn(rail,1);rail.HorizontalAlignment=HorizontalAlignment.Stretch;
                    }
                };
                layout.SizeChanged+=delegate { fit(); };
                center.PreviewMouseDown+=delegate(object sender,MouseButtonEventArgs args) {
                    if (Grid.GetColumn(rail)!=0) return;
                    args.Handled=true;tabs.Tree=false;DrawTabs();
                };
                grip.DragDelta+=delegate(object sender,DragDeltaEventArgs args) {
                    tabs.TreeWidth=Math.Max(166,Math.Min(460,side.Width-args.HorizontalChange));fit();
                };
                grip.MouseDoubleClick+=delegate { tabs.TreeWidth=218;fit(); };
            }
            var frame=Box(tabs.Current==null?CanvasColor:Surface,0,BorderLine,panel);
            frame.BorderThickness=Gap(tabs.Wide?0:1,1);
            if (PhotoVisible && tabs.Current==null) { frame.Background=WindowTint(darkTheme?.24:.18);frame.BorderBrush=GlassEdge; }
            tabHost.Background=Brushes.Transparent;
            tabHost.Child=frame;
            WatchOpenFiles(tabs);
            if (restoreEditor && codeView!=null) codeView.Focus();
        }
        static FrameworkElement FileGlyph(string file,double size)
        {
            string extension=IOPath.GetExtension(file).ToLowerInvariant();
            string name="file",ink=Secondary;
            switch(extension) {
                case ".cs":case ".csx": name="code";ink=darkTheme?"#CA96FA":"#8247B0";break;
                case ".py":case ".pyw":name="code";ink=darkTheme?"#F0C661":"#936000";break;
                case ".json":case ".yaml":case ".yml":case ".toml":name="code";ink=darkTheme?"#EBB86D":"#A56419";break;
                case ".ts":case ".js":case ".tsx":case ".jsx":case ".css":case ".html":case ".cpp":case ".rs":case ".java":
                case ".go":case ".ps1":case ".bat":case ".cmd":case ".sql":case ".vue":case ".xaml":case ".xml":
                    name="code";ink=darkTheme?"#85C6FF":"#2674B9";break;
                case ".png":case ".jpg":case ".jpeg":case ".webp":case ".gif":case ".bmp":case ".ico":case ".tiff":case ".svg":
                    name="photo";ink=darkTheme?"#84D9B4":"#187459";break;
                case ".md":case ".docx":ink=darkTheme?"#92C7FF":"#2870A5";break;
                case ".pdf":ink=RemoveInk;break;
                case ".xlsx":case ".csv":name="list";ink=AddInk;break;
            }
            return Icon(name,size,ink,1.75);
        }
        FrameworkElement TabHeader(TabState tabs)
        {
            var row=Columns(0,-1,0);
            row.Margin=Gap(8,0,7);
            var graph=Btn(Row(Icon("graph",15,tabs.Current==null?TextInk:Muted),
                Space(Label("协作图",12.5,tabs.Current==null?TextInk:Secondary,true),6),Space(Icon("pin",12,Muted),4)),
                delegate { SwitchFile(null); },30,0,tabs.Current==null?SelectedFill:null,9,null,"协作图 · 已固定");
            graph.Padding=Inset(8,0);
            Put(row,graph);
            var strip=Row();
            var scroll=new ScrollViewer { HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,
                Content=strip,CanContentScroll=false,Focusable=false,Margin=Gap(4,0,2) };
            scroll.PreviewMouseWheel+=delegate(object sender,MouseWheelEventArgs args) {
                scroll.ScrollToHorizontalOffset(scroll.HorizontalOffset-args.Delta*.65);
                args.Handled=true;
            };
            Put(row,scroll,1);
            var badges=new List<Action>();
            foreach (var file in tabs.Open) {
                bool selected=file==tabs.Current;
                var name=RawLabel(file.Name,12.5,selected?TextInk:Secondary,selected);
                name.MaxWidth=136;
                var dot=Dot(AddInk,6);
                var content=Row(FileGlyph(file.Relative,14),Space(name,6),Space(dot,6));
                var choose=Btn(content,delegate { SwitchFile(file); },30,0,null,7,null,file.Path);
                choose.Padding=Gap(9,0,3);
                var close=ActionIcon("close",Message("关闭 {0}",file.Name),delegate { CloseFileTab(file); },22,13,Muted);
                var shell=Box(selected?SelectedFill:null,8,null,Row(choose,Space(close,0,0,4)));
                shell.MouseDown+=delegate(object sender,MouseButtonEventArgs args) {
                    if (args.ChangedButton==MouseButton.Middle) { args.Handled=true;CloseFileTab(file); }
                };
                badges.Add(delegate {
                    bool pending=file.Revision!=null && file.Revision.Status==0;
                    dot.Visibility=file.Dirty || pending || file.Outdated?Visibility.Visible:Visibility.Collapsed;
                    dot.Background=Paint(file.Outdated?ProblemInk:file.Dirty?TextInk:AddInk);
                });
                strip.Children.Add(Space(shell,1,0,1));
                if (selected) shell.Loaded+=delegate { shell.BringIntoView(); };
            }
            var add=ActionIcon("plus","打开或新建文件",null,29,17);
            add.Click+=delegate { FileMenu(add); };
            var history=ActionIcon("diff","文件更改",delegate {
                if(tabs.Tree && tabs.History) { tabs.Tree=false;DrawTabs(); }
                else ShowFileReviews();
            },30,17,tabs.Tree && tabs.History?LinkText:Secondary,tabs.Tree && tabs.History?Tint:null);
            var folder=ActionIcon("folder","文件浏览器",delegate {
                if(tabs.Tree && !tabs.History) { tabs.Tree=false;DrawTabs(); }
                else ShowFileExplorer();
            },30,17,tabs.Tree && !tabs.History?LinkText:Secondary,tabs.Tree && !tabs.History?Tint:null);
            var expand=ActionIcon(tabs.Wide?"restore":"fit",tabs.Wide?"退出放大":"放大标签页",delegate {
                tabs.Wide=!tabs.Wide;RedrawKeepingScroll();
            },30,16);
            var tools=Row(add,history,folder,Space(Rule(true),4,8,4,8),expand);
            if (tabs.Wide) tools.Children.Add(ActionIcon("panelR","隐藏标签页",ToggleGraph,30,17));
            Put(row,tools,2);
            paintFileBadges=delegate { foreach(var update in badges) update(); };
            paintFileBadges();
            return row;
        }
        void FileMenu(FrameworkElement anchor)
        {
            var menu=Stack(MenuLine("打开文件",Icon("file",16,Secondary),PickWorkspaceFile,TextInk,"Ctrl+O"),
                MenuLine("新建文件",Icon("plus",16,Secondary),NewWorkspaceFile),
                MenuLine("文件浏览器",Icon("folder",16,Secondary),ShowFileExplorer),
                MenuLine("文件更改",Icon("diff",16,Secondary),ShowFileReviews),
                Space(Rule(),5,4,5,4), MenuLine("选择工作文件夹",Icon("swap",16,Secondary),WorkspaceOptions));
            Pop(anchor,menu,226,false,true);
        }
        void SwitchFile(FileTab file)
        {
            var tabs=active.Tabs;
            if (file!=null && !tabs.Open.Contains(file)) return;
            tabs.Current=file;
            if (file!=null) {
                if (!file.Book.AttachmentOnly) SelectFileRoot(tabs,file.Book);
                ObserveDisk(file);
            }
            if (tabHost!=null && tabHost.ActualWidth<542) tabs.Tree=false;
            DrawTabs();
        }
        void CloseFileTab(FileTab file)
        {
            var tabs=active.Tabs;
            if (file==null || !tabs.Open.Contains(file)) return;
            Action close=delegate {
                int index=tabs.Open.IndexOf(file);
                if (index<0) return;
                tabs.Open.RemoveAt(index);
                if (file==tabs.Current) tabs.Current=tabs.Open.Count==0?null:tabs.Open[Math.Min(index,tabs.Open.Count-1)];
                if (tabs.Current!=null && !tabs.Current.Book.AttachmentOnly) SelectFileRoot(tabs,tabs.Current.Book);
                DrawTabs();
            };
            if (!file.Dirty) { close();return; }
            var save=Press("保存",delegate { CloseOverlay(); if (SaveDocument(file)) close(); },true);
            var discard=Press("放弃更改",delegate { CloseOverlay();close(); });
            Dialog("文件尚未保存",Body(Message("要保存对「{0}」的修改吗？",file.Name),14,Secondary),
                RightOf(Row(Press("取消",CloseOverlay),Space(discard,8),Space(save,8))),460);
        }
        bool HandleFileKeys(Key key,ModifierKeys modifiers,bool repeat)
        {
            if (showingPreferences || modalLayer.IsVisible || menuLayer!=null || active==null) return false;
            var tabs=active.Tabs;
            var file=tabs.Current;
            if (modifiers==ModifierKeys.Control && key==Key.O && !shortcutEntries.Any(entry=>entry.Current.Same(new KeyChord(key,modifiers)))) {
                if (!repeat) PickWorkspaceFile();
                return true;
            }
            if (!showGraph || tabHost==null) return false;
            if (modifiers==ModifierKeys.None && key==Key.Escape && tabs.Wide && !(Keyboard.FocusedElement is TextBox)) {
                tabs.Wide=false;RedrawKeepingScroll();return true;
            }
            if (modifiers==ModifierKeys.Control && key==Key.Tab && tabs.Open.Count>0) {
                if (!repeat) {
                    int next=tabs.Open.IndexOf(file)+1;
                    SwitchFile(next<tabs.Open.Count?tabs.Open[next]:null);
                }
                return true;
            }
            if (modifiers==ModifierKeys.Control && key==Key.W) {
                if (!repeat && file!=null) CloseFileTab(file);
                return true;
            }
            if (file==null) return false;
            if (modifiers==ModifierKeys.Control && key==Key.S) {
                if (!repeat && file.Editing) SaveDocument(file);
                return true;
            }
            if (codeView!=null && codeView.IsKeyboardFocusWithin && modifiers==ModifierKeys.Control && key==Key.F) {
                if (!repeat) ShowCodeSearch();
                return true;
            }
            return false;
        }
    }
}
