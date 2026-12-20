using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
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
        Action openCodeSearch;
        void ShowCodeSearch() { if (openCodeSearch!=null) openCodeSearch(); }

        static Button FileButton(string caption,Action action,string ink=Secondary,string background=null,string icon=null)
        {
            var label=Label(caption,12.5,ink,true);
            UIElement content=icon==null?(UIElement)label:Row(Icon(icon,14,ink),Space(label,5));
            var button=Btn(content,action,29,0,background??Raised,10,background==null?BorderLine:null,caption);
            button.Padding=Inset(10,0);
            return button;
        }
        FrameworkElement FileBody(FileTab file)
        {
            shownFile=file;
            var body=Rows(46,0,-1,0);
            bool text=file.Disk.TextFile || file.Editing || file.Diff;
            string path=file.Relative.Replace("\\","  /  ");
            var name=RawLabel(file.Name,12.5,TextInk,true);
            var crumbs=IOPath.GetDirectoryName(file.Relative);
            string prefix=FolderName(file.Book.Root)+(crumbs==""?"":"  /  "+crumbs.Replace("\\","  /  "));
            var chain=RawLabel(prefix,12,Muted);
            chain.MinWidth=10;
            var crumb=Columns(0,-1);
            Put(crumb,chain);Put(crumb,Prefix(Space(Label("/",12,Muted),5,0,5),name),1);
            var title=Btn(crumb,delegate { DisplayExplorer(file.Book,false); },30,0,Tint,15,null,file.Path);
            title.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            title.Padding=Inset(11,0);
            title.SizeChanged+=delegate {
                name.Measure(new Size(Double.PositiveInfinity,35));
                chain.MaxWidth=Math.Max(0,title.ActualWidth-48-Math.Min(name.DesiredSize.Width,title.ActualWidth*.65));
                chain.Visibility=chain.MaxWidth<12?Visibility.Collapsed:Visibility.Visible;
            };
            var open=FileButton("打开",null,Secondary,null,"open");
            open.Click+=delegate { OpenFileMenu(open,file); };
            var search=ActionIcon("search","查找  Ctrl+F",ShowCodeSearch,29,16);
            string extension=IOPath.GetExtension(file.Name).ToLowerInvariant();
            search.Visibility=text || file.Disk.Charset!=null || new [] { ".docx",".xlsx",".pptx",".zip" }.Contains(extension)?Visibility.Visible:Visibility.Collapsed;
            var tools=Row();
            if (file.Editing) {
                tools.Children.Add(Space(FileButton(file.Diff?"返回编辑":"显示更改",delegate {
                    file.Diff=!file.Diff;file.ReviewTop=0;DrawTabs();
                },file.Diff?TextInk:Secondary,file.Diff?SelectedFill:Raised,"diff"),5,0,4));
            } else if (file.Revision!=null) {
                var compare=FileButton(file.Diff?"隐藏更改":"显示更改",delegate {
                    file.Diff=!file.Diff;DrawTabs();
                },file.Diff?TextInk:Secondary,file.Diff?SelectedFill:Raised,"diff");
                tools.Children.Add(Space(compare,5,0,4));
            }
            tools.Children.Add(search);
            tools.Children.Add(Space(open,4));
            var top=Pair(title,tools);
            var toolbar=Box(null,0,BorderLine,Space(top,11,0,11));
            toolbar.BorderThickness=Gap(0,0,0,1);
            Put(body,toolbar);
            if (file.Alert!="") {
                var warning=Body(file.Alert,12.5,ProblemInk,19);
                Put(body,Box(Tint,0,null,Space(warning,12,7,12,7)),0,1);
            }
            if (text) Put(body,TextFileView(file,body),0,2);
            else if (!file.Disk.Exists) Put(body,CenterOf(Label("此文件已删除",14,Muted)),0,2);
            else Put(body,PreviewFile(file),0,2);
            AutomationProperties.SetName(body,path);
            return body;
        }
        FrameworkElement TextFileView(FileTab file,Grid body)
        {
            bool paired=file.Diff && (file.Editing || file.Revision!=null);
            shownDiff=paired;
            bool editing=file.Editing && !paired;
            var editor=new TextEditor {
                FontFamily=new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI"),FontSize=14.5,
                Foreground=Paint(TextInk),Background=Paint(Surface),IsReadOnly=!editing,ShowLineNumbers=false,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                WordWrap=false,Padding=Gap(0,8,0,9),AllowDrop=false
            };
            codeView=editor;
            editor.Options.EnableHyperlinks=false;editor.Options.EnableEmailHyperlinks=false;
            editor.Options.EnableTextDragDrop=false;editor.Options.IndentationSize=4;
            editor.Options.ShowBoxForControlCharacters=false;
            editor.TextArea.SelectionBrush=Paint(darkTheme?"#8879A7D6":"#804499EE");
            editor.TextArea.SelectionBorder=null;
            editor.TextArea.ContextMenu=TextActions(editor.IsReadOnly);
            editor.ContextMenuOpening+=delegate { editor.TextArea.Focus(); };
            editor.GotKeyboardFocus+=delegate { lastTextArea.Target=editor.TextArea; };
            AutomationProperties.SetName(editor,file.Relative);
            var view=editor.TextArea.TextView;
            var before=paired && !file.Editing?file.Revision.Before.Text:file.Disk.Text;
            var after=file.Editing?file.Draft.Text:paired?file.Revision.After.Text:before;
            editor.Document=editing?file.Draft:new TextDocument(after);
            var gutter=new ChangeNumbers(view,paired,Math.Max(editor.LineCount,paired?before.Count(value=>value=='\n')+1:1));
            editor.TextArea.LeftMargins.Insert(0,gutter);
            view.BackgroundRenderers.Add(gutter);
            string ext=IOPath.GetExtension(file.Name).ToLowerInvariant();
            if (ext!="" && ext!=".txt" && ext!=".log" && ext!=".csv")
                view.LineTransformers.Add(new CodeColors(ext));
            var positive=RawLabel("",12,AddInk,true);
            var negative=RawLabel("",12,RemoveInk,true);
            var count=Row(positive,Space(negative,7));
            var status=RawLabel(editing?Translate(file.Dirty?"未保存":"编辑"):file.Disk.Format,11.5,Muted);
            var actions=Row();
            var previous=ActionIcon("prevEdit","上一处更改",null,25,14);
            var next=ActionIcon("down","下一处更改",null,25,14);
            var jump=Row(previous,next);
            jump.Visibility=Visibility.Collapsed;
            var left=Prefix(Row(count,Space(jump,5)),Space(status,6));
            var bottom=Pair(left,actions);
            var footer=Box(null,0,BorderLine,Space(bottom,12,0,11));
            footer.Height=45;footer.BorderThickness=Gap(0,1);
            Put(body,footer,0,3);
            var center=Rows(0,-1);
            Put(center,editor,0,1);
            InstallCodeSearch(center,editor);
            var busy=Label("正在比较…",13,Muted);
            busy.IsHitTestVisible=false;
            busy.Visibility=paired?Visibility.Visible:Visibility.Collapsed;
            if (paired) editor.Visibility=Visibility.Hidden;
            Put(center,CenterOf(busy),0,1);
            int position=0,generation=0;
            bool ended=false;
            var timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(210) };
            DiffMap changes=null;
            Action<int> navigate=delegate(int delta) {
                if (changes==null || changes.Anchors.Count==0) return;
                position=(position+delta+changes.Anchors.Count)%changes.Anchors.Count;
                int line=changes.Anchors[position];
                editor.ScrollToLine(line);
                status.Text=(position+1)+" / "+changes.Anchors.Count;
            };
            previous.Click+=delegate { navigate(-1); };
            next.Click+=delegate { navigate(1); };
            Action restore=delegate {
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate {
                    if (ended || codeView!=editor) return;
                    if (!paired) {
                        editor.CaretOffset=Math.Max(0,Math.Min(file.Caret,editor.Document.TextLength));
                        editor.ScrollToVerticalOffset(file.Top);editor.ScrollToHorizontalOffset(file.Left);
                        if (editing && IsActive && !modalLayer.IsVisible) editor.Focus();
                    } else if (file.ReviewTop>0) editor.ScrollToVerticalOffset(file.ReviewTop);
                    else if (changes!=null && changes.Anchors.Count>0)
                        editor.ScrollToVerticalOffset(Math.Max(0,changes.Anchors[0]-5)*view.DefaultLineHeight);
                }));
            };
            Action compare=async delegate {
                timer.Stop();
                int version=++generation;
                string newest=editing?editor.Text:after;
                try {
                    var map=await Task.Run(()=>DiffMap.Compare(before,newest));
                    if (ended || generation!=version) return;
                    changes=map;
                    if (paired) {
                        editor.Document=new TextDocument(changes.Combined);
                        editor.Visibility=Visibility.Visible;busy.Visibility=Visibility.Collapsed;
                        jump.Visibility=changes.Anchors.Count>1?Visibility.Visible:Visibility.Collapsed;
                        status.Text=changes.Anchors.Count>1?"1 / "+changes.Anchors.Count:
                            Translate(file.Editing?"未保存":RevisionState(file.Revision));
                        restore();
                    }
                    gutter.Update(changes);
                    positive.Text="+"+changes.Added;
                    negative.Text="−"+changes.Removed;
                } catch (Exception) {
                    if (ended) return;
                    busy.Text=Translate("无法显示更改");busy.Visibility=Visibility.Visible;
                }
            };
            if (file.Editing) {
                actions.Children.Add(FileButton("取消",delegate { CancelEditing(file); }));
                var save=FileButton("保存",delegate { SaveDocument(file); },OnAccent,Accent,"save");
                actions.Children.Add(Space(save,6));
                save.IsEnabled=file.Dirty;
                if (editing) {
                    timer.Tick+=delegate { compare(); };
                    editor.TextChanged+=delegate {
                        if (ended) return;
                        generation++;
                        file.Dirty=file.Creating || editor.Text!=before;
                        status.Text=Translate(file.Dirty?"未保存":"编辑");
                        save.IsEnabled=file.Dirty;
                        if (paintFileBadges!=null) paintFileBadges();
                        timer.Stop();timer.Start();
                    };
                }
                if (file.Dirty || paired) compare();
            } else {
                if (file.Disk.TextFile && !file.Book.AttachmentOnly) actions.Children.Add(FileButton("编辑",delegate { StartEditing(file); }));
                if (file.Book.AttachmentOnly) actions.Children.Add(Label("只读",12,Muted));
                if (file.Revision!=null && file.Revision.Status==0 && paired) {
                    var reject=FileButton("拒绝",delegate { ResolveRevision(file,false); },RemoveInk,RemoveFill);
                    reject.IsEnabled=file.Disk.SameContent(file.Revision.After);
                    if (!reject.IsEnabled) Tip(reject,"文件已有后续修改，无法直接还原");
                    actions.Children.Add(Space(reject,6));
                    actions.Children.Add(Space(FileButton("接受",delegate { ResolveRevision(file,true); },AddInk,AddFill),6));
                }
                if (paired) compare();
            }
            if (!paired) restore();
            releaseEditor=delegate { ended=true;generation++;timer.Stop();openCodeSearch=null;editor.Document=null; };
            return center;
        }
        void InstallCodeSearch(Grid host,TextEditor editor)
        {
            var query=new TextBox();
            var field=Field(query,"在文件中查找","search");
            ((Border)field.Children[0]).Height=30;
            var count=RawLabel("",12,Muted);
            var up=ActionIcon("prevEdit","上一个匹配",null,27,15);
            var down=ActionIcon("down","下一个匹配",null,27,15);
            var close=ActionIcon("close","关闭查找",null,27,15);
            var strip=Space(Pair(field,Row(Space(count,7,0,5),up,down,close)),10,6,8,5);
            strip.Visibility=Visibility.Collapsed;Put(host,strip);
            Action dismiss=delegate { strip.Visibility=Visibility.Collapsed;editor.Focus(); };
            int index=-1;
            var positions=new List<int>();
            Action<int> find=delegate(int direction) {
                if (direction==0) {
                    positions.Clear();index=-1;
                    string text=editor.Text,term=query.Text;
                    if (term!="") {
                        for (int offset=0;offset<text.Length;) {
                            int match=text.IndexOf(term,offset,StringComparison.OrdinalIgnoreCase);
                            if (match<0) break;
                            positions.Add(match);offset=match+term.Length;
                        }
                    }
                }
                if (positions.Count==0) { count.Text=query.Text==""?"":"0 / 0";return; }
                index=(index+(direction==0?1:direction)+positions.Count)%positions.Count;
                int start=positions[index];
                if (start+query.Text.Length>editor.Document.TextLength) return;
                editor.Select(start,query.Text.Length);
                editor.ScrollToLine(editor.Document.GetLineByOffset(start).LineNumber);
                count.Text=(index+1)+" / "+positions.Count;
            };
            query.TextChanged+=delegate { find(0); };
            query.PreviewKeyDown+=delegate(object sender,KeyEventArgs args) {
                if (args.Key==Key.Return) { find(Keyboard.Modifiers==ModifierKeys.Shift?-1:1);args.Handled=true; }
                if (args.Key==Key.Escape) { dismiss();args.Handled=true; }
            };
            up.Click+=delegate { find(-1); };down.Click+=delegate { find(1); };close.Click+=delegate { dismiss(); };
            editor.TextChanged+=delegate { if (strip.IsVisible && editor.Document!=null) find(0); };
            openCodeSearch=delegate {
                strip.Visibility=Visibility.Visible;
                if (editor.SelectionLength>0 && editor.SelectionLength<160 && !editor.SelectedText.Contains("\n")) query.Text=editor.SelectedText;
                query.Focus();query.SelectAll();
            };
        }
    }
}
