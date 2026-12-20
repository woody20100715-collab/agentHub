using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using IOPath=System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {

        void ExploreWorkPath(string directory,string expectedId,string file="")
        {
            try {
                using (var root=new BoundFolder(directory)) {
                    if (expectedId!="" && !root.Matches(directory,expectedId)) { Notice("原工作目录已变化");return; }
                    var explorer=IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
                    string arguments=QuoteArg(root.Path);
                    if (file!="") {
                        string actual;
                        string target=IOPath.Combine(root.Path,file);
                        if (IOPath.IsPathRooted(file) || !BoundFolder.CheckFile(target,root.Path,out actual) || !SameFolder(file,actual)) {
                            Notice("原文件已移动或不在本轮工作目录内");return;
                        }
                        arguments="/select,"+QuoteArg(target);
                    }
                    using (var process=Process.Start(new ProcessStartInfo {
                        FileName=explorer,Arguments=arguments,UseShellExecute=true
                    })) { }
                }
            } catch (Exception) { Notice("无法打开原工作文件夹，请检查路径"); }
        }
        FrameworkElement FolderRecord(Turn turn)
        {
            string folder=turn.WorkPath;
            var changed=turn.Steps.SelectMany(stage=>stage.WorkFiles).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var button=Btn(Pair(Prefix(Space(Icon("folder",15,Secondary),0,0,7),
                RawLabel(turn.TemporaryOutput?Translate("本轮临时文件夹"):FolderName(folder),12.5,Secondary,true)),Label("打开目录",12.5,LinkText)),delegate {
                    ExploreWorkPath(folder,turn.FolderId);
                },29,0,null,8,null,folder);
            button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            button.Padding=Inset(5,0);
            AutomationProperties.SetName(button,"打开本轮工作文件夹");
            var list=Stack(button);
            if (changed.Length!=0) {
                var confirmed=turn.Steps.SelectMany(stage=>stage.VerifiedFiles).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                string changeLabel=confirmed.Length==0?"目录内文件变化":
                    Message("已核实 {0} 个写入文件",confirmed.Length)+(changed.Length>confirmed.Length?" · "+Translate("另有其他文件变化"):"");
                list.Children.Add(Space(Label(changeLabel,12,confirmed.Length==0?Muted:Passed),5,4,0,1));
                foreach (string relative in changed.Take(3)) {
                    var step=turn.Steps.LastOrDefault(item=>item.WorkFiles.Contains(relative,StringComparer.OrdinalIgnoreCase));
                    list.Children.Add(FileRecordButton(folder,turn.FolderId,relative,step,true));
                }
                if (changed.Length>3) {
                    var all=Btn(Label(Message("查看全部 {0} 个文件",changed.Length),12.5,LinkText,true),delegate {
                        var items=Stack();
                        foreach(var name in changed) {
                            var step=turn.Steps.LastOrDefault(item=>item.WorkFiles.Contains(name,StringComparer.OrdinalIgnoreCase));
                            items.Children.Add(FileRecordButton(folder,turn.FolderId,name,step));
                        }
                        Dialog("文件更改",items,null,520);
                    },28);
                    list.Children.Add(LeftOf(Space(all,5,3)));
                }
            } else if (!turn.Running && turn.Writable && turn.Steps.Any(stage=>stage.FileNote!="")) {
                list.Children.Add(Space(Body(turn.Steps.First(stage=>stage.FileNote!="").FileNote,12.5,Muted,19),5,2,5,3));
            }
            return list;
        }
        readonly Dictionary<string,Task<ReviewBook>> loadingReviews=new Dictionary<string,Task<ReviewBook>>(StringComparer.OrdinalIgnoreCase);
        async Task<ReviewBook> ReadRecordedChanges(string folder,string identity)
        {
            string key=identity+"|"+folder;
            ReviewBook book;
            if (fileBooks.TryGetValue(key,out book)) return book;
            Task<ReviewBook> reading;
            if (loadingReviews.TryGetValue(key,out reading)) return await reading;
            string state=statePath;
            reading=Task.Run(()=>new ReviewBook(folder,identity,state));
            loadingReviews[key]=reading;
            try {
                var loaded=await reading;
                if (fileBooks.TryGetValue(key,out book)) return book;
                return loaded;
            } finally { loadingReviews.Remove(key); }
        }
        async void ShowRecordedCounts(Button line,StackPanel numbers,string folder,string identity,string name,Stage step)
        {
            if (step==null) return;
            FileLineCounts counts;
            if (step.LineCounts==null) step.LineCounts=new Dictionary<string,FileLineCounts>(StringComparer.OrdinalIgnoreCase);
            if (!step.LineCounts.TryGetValue(name,out counts)) {
                long ticks;
                if (String.IsNullOrEmpty(identity) || step.FileRevisions==null || !step.FileRevisions.TryGetValue(name,out ticks)) return;
                try {
                    var book=await ReadRecordedChanges(folder,identity);
                    var change=book.Changes.FirstOrDefault(item=>item.Ticks==ticks && SameFolder(item.Name,name));
                    if (change==null || closing) return;
                    counts=await Task.Run(()=>DiffMap.CountChanges(change));
                    if (counts==null || closing) return;
                    step.LineCounts[name]=counts;
                    SaveSoon();
                } catch (Exception) { return; }
            }
            if (counts==null) return;
            numbers.Children.Add(Space(RawLabel("+"+counts.Added,12,AddInk,true),8));
            numbers.Children.Add(Space(RawLabel("−"+counts.Removed,12,RemoveInk,true),6));
            string description=Message("新增 {0} 行，删除 {1} 行",counts.Added,counts.Removed);
            AutomationProperties.SetHelpText(line,description);
            line.ToolTip=IOPath.Combine(folder,name)+"\n"+description;
        }
        Button FileRecordButton(string folder,string identity,string name,Stage step,bool inline=false)
        {
            var numbers=Row();
            double size=inline?12.5:13;
            int slash=Math.Max(name.LastIndexOf('\\'),name.LastIndexOf('/'));
            var leaf=RawLabel(name.Substring(slash+1),size,Secondary);
            var path=RawLabel(slash<0?"":name.Substring(0,slash),size,Muted);
            var separator=RawLabel(slash<0?"":name.Substring(slash,1),size,Muted);
            var title=LeftOf(Pair(Pair(path,Row(separator,leaf)),numbers));
            var textArea=Overlay(title);
            Action fit=delegate {
                double available=Math.Max(0,textArea.ActualWidth-numbers.ActualWidth);
                leaf.Measure(new Size(Double.PositiveInfinity,26));
                bool showParent=slash>=0 && available>=leaf.DesiredSize.Width+30;
                path.Visibility=separator.Visibility=showParent?Visibility.Visible:Visibility.Collapsed;
                leaf.MaxWidth=available;
            };
            textArea.SizeChanged+=delegate { fit(); };
            numbers.SizeChanged+=delegate { fit(); };
            var label=Prefix(Space(FileGlyph(name,inline?14:15),0,0,6),textArea);
            var action=inline?(FrameworkElement)Label("查看文件",12.5,LinkText):Icon("next",14,Muted);
            var line=Btn(Pair(label,Space(action,8)),
                delegate { OpenRecordedFile(folder,identity,name,step); },inline?27:31,0,null,8,null,IOPath.Combine(folder,name));
            line.Padding=Inset(inline?5:7,0);line.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            AutomationProperties.SetName(line,Translate("查看文件")+" "+name);
            ShowRecordedCounts(line,numbers,folder,identity,name,step);
            return line;
        }
    }
}
