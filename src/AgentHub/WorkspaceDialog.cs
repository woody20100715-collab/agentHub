using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace AgentHub
{
    internal partial class Desk
    {
        sealed class FolderChoice
        {
            public string Path;
            public bool Automatic,Remember;
            public FolderChoice(string path,bool automatic)
            {
                Path=path;Automatic=automatic;
            }
            public void Select(string path,bool automatic)
            {
                Path=path;Automatic=automatic;Remember=false;
            }
        }
        bool ApplyFolder(FolderChoice choice,bool preference)
        {
            string reason;
            if (!ReadyFolder(choice.Path,choice.Automatic,false,out reason)) {
                Notice(reason);return false;
            }
            if (preference) {
                if (!choice.Automatic && choice.Path=="") return false;
                SetPreferredFolder(choice.Automatic?"":choice.Path);
                CloseOverlay();
                ShowSection(category);
                return true;
            }
            if (active.Run!=null) { Notice("任务进行中，本轮工作文件夹已锁定");return false; }
            if (!SameFolder(active.Directory,choice.Path)) {
                if (active.Tabs.Dirty) { Notice("请先保存或放弃当前编辑");return false; }
                active.Tabs.Current=null;active.Tabs.Open.Clear();active.Tabs.Tree=false;
                SelectFileRoot(active.Tabs,null);
            }
            if (choice.Remember && !choice.Automatic && choice.Path!="") SetPreferredFolder(choice.Path);
            active.Directory=choice.Path;active.AutomaticFolder=choice.Automatic;
            foreach (var file in active.Files) file.CopyForRun=NeedsAttachmentCopy(file,choice.Path);
            SaveSoon();Redraw();FocusInput();
            return true;
        }
        static Button FolderOption(string title,string icon,Action action)
        {
            var content=Row(Space(Icon(icon,16,Secondary),0,0,7),Label(title,13,TextInk,true));
            var button=Btn(content,action,35,0,null,10,BorderLine);
            button.HorizontalContentAlignment=HorizontalAlignment.Center;
            AutomationProperties.SetName(button,Translate(title));
            return button;
        }
        static void SelectOption(Button button,bool selected)
        {
            button.Background=Paint(selected?SelectedFill:Surface);
            button.BorderBrush=Paint(selected?HoverLine:BorderLine);
            AutomationProperties.SetItemStatus(button,Translate(selected?"已选中":"未选中"));
        }
        void WorkspaceOptions()
        {
            if (active.Run!=null) { Notice("本轮工作文件夹已锁定，任务结束后可更改");return; }
            ShowFolderOptions(new FolderChoice(active.Directory,active.AutomaticFolder),false);
        }
        void DefaultFolderOptions()
        {
            ShowFolderOptions(new FolderChoice(DefaultFolder,preferredFolder==""),true);
        }
        void ShowFolderOptions(FolderChoice choice,bool preference)
        {
            var path=Body("",13,Secondary,20);
            var note=Body("",12.5,Muted,19);
            var modes=preference?Columns(-1,-1):Columns(-1,-1,-1);
            string standard=preference?documentsWorkspace:DefaultFolder;
            bool windowsDefault=preference || preferredFolder=="";
            Action refresh=null;
            Action browse=delegate {
                try {
                    string selection=BrowseForWorkspace(InitialBrowseFolder(choice.Path),
                        preference?"选择新对话的默认文件夹":"选择本次对话的工作文件夹");
                    if (selection==null) return;
                    if (!LocalFolder(selection)) { Notice("请选择可用的本地文件夹");return; }
                    choice.Select(NormalFolder(selection),false);
                    refresh();
                } catch (Exception) { Notice("无法访问所选文件夹，请重新选择"); }
            };
            var useDefault=FolderOption(preference?"跟随系统文档":"默认文件夹","folder",delegate {
                choice.Select(standard,windowsDefault);refresh();
            });
            var custom=FolderOption("自选文件夹","plus",browse);
            var temporary=FolderOption("临时文件夹","clock",delegate { choice.Select("",false);refresh(); });
            Put(modes,Space(useDefault,0,0,4));
            Put(modes,Space(custom,4,0,preference?0:4),1);
            if (!preference) Put(modes,Space(temporary,4),2);

            var pick=Press("浏览",browse,false,null,30);
            pick.Padding=Inset(12,0);
            var location=Box(Subtle,12,BorderLine,Pair(Prefix(Space(Icon("folder",17,Secondary),0,0,9),path),Space(pick,12)));
            location.Padding=Gap(14,10,10,10);

            var remember=LeftOf(Btn(null,delegate { choice.Remember=!choice.Remember;refresh(); },28,0,null,6));
            AutomationProperties.SetName(remember,"设为新对话的默认文件夹");
            var controls=Stack(modes,Space(location,0,12),Space(note,1,7));
            if (!preference) {
                controls.Children.Add(Space(remember,0,5));
                controls.Children.Add(Space(Label("文件权限",14,TextInk,true),0,16,0,6));
                controls.Children.Add(Body("执行者每轮都可以在此文件夹中创建和修改文件。决策者和监督者只读。",12.5,Muted,20));
            }
            var save=Press(preference?"保存":"确定",delegate { ApplyFolder(choice,preference); },true);
            var check=Press("权限检查",delegate {
                if (ApplyFolder(choice,false)) ShowFolderAccess();
            },false,"shield",32);
            check.ToolTip="可选。仅手动检查时调用客户端测试读写，可能消耗额度。发送任务无需检查。";
            var proof=Press("验证写入目录",delegate {
                if (ApplyFolder(choice,false)) ShowDirectoryProof();
            },false,"folder",32);
            proof.ToolTip="让 Claude Desktop 和 WorkBuddy 各自回报目录并通过本地回调试写一个临时文件。";
            proof.Padding=check.Padding=Inset(11,0);
            refresh=delegate {
                bool standardChosen=choice.Automatic==windowsDefault && SameFolder(choice.Path,standard);
                bool temp=!choice.Automatic && choice.Path=="";
                bool useCustom=!standardChosen && !temp;
                SelectOption(useDefault,standardChosen);
                SelectOption(custom,useCustom);
                SelectOption(temporary,temp);
                path.Text=Translate(FolderCaption(choice.Path,choice.Automatic));
                path.ToolTip=temp?null:choice.Path;
                pick.Visibility=temp?Visibility.Collapsed:Visibility.Visible;
                string reason;
                bool valid=ReadyFolder(choice.Path,choice.Automatic,false,out reason);
                note.Foreground=Paint(valid?Muted:ProblemInk);
                note.Text=Translate(!valid?reason:preference?"新对话将使用这个位置，已有任务的工作文件夹保持不变。":
                    temp?"每轮使用独立的临时目录。请及时将生成的文件移到常用位置。":
                    choice.Automatic?"跟随 Windows 的“文档”位置，首次发送时创建。悬停查看完整路径。":
                    standardChosen?"新对话默认使用这个文件夹，可在「设置 → 常规」中修改。":
                    "这个文件夹只用于当前对话，也可以设为默认。");
                save.IsEnabled=valid;
                check.IsEnabled=valid && !temp && active.Run==null && checking==null && folderChecking==null;
                proof.IsEnabled=check.IsEnabled && CanWriteHere(choice.Path);
                remember.Visibility=!preference && useCustom?Visibility.Visible:Visibility.Collapsed;
                var mark=Box(choice.Remember?Accent:null,4,choice.Remember?Accent:HoverLine);
                mark.Height=mark.Width=15;
                if (choice.Remember) mark.Child=Icon("check",12,OnAccent,2.6);
                remember.Content=Row(Space(mark,1,0,7),Label("设为新对话的默认文件夹",12.5,Secondary));
                AutomationProperties.SetItemStatus(remember,Translate(choice.Remember?"已勾选":"未勾选"));
            };
            refresh();
            var buttons=Row(Press("取消",CloseOverlay),Space(save,9));
            FrameworkElement footer=preference?(FrameworkElement)RightOf(buttons):Pair(LeftOf(Row(check,Space(proof,8))),buttons);
            Dialog(preference?"新对话的默认文件夹":"工作文件夹",controls,footer,preference?528:languageColumn==0?551:660);
        }

        FrameworkElement WorkspaceButton()
        {
            bool temp=!active.AutomaticFolder && active.Directory=="";
            string shortName=temp?"临时文件夹":active.Directory==""?"请选择文件夹":
                active.AutomaticFolder?FolderCaption(active.Directory,true):FolderName(active.Directory);
            string hint=temp?"本轮使用临时文件夹":active.Directory==""?"无法定位系统文档":active.Directory;
            string color=PhotoVisible?GlassSecondary:Secondary;
            var legend=RawLabel(temp || active.Directory=="" || active.AutomaticFolder?Translate(shortName):shortName,12.5,color,true);
            var button=LeftOf(Btn(Pair(Prefix(Space(Icon("folder",15,color),0,0,6),legend),Space(Icon("down",13,color),5)),
                WorkspaceOptions,26,0,null,9,null,hint));
            button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            button.Padding=Inset(5,0);
            AutomationProperties.SetName(button,"工作文件夹与权限");
            var permission=Label(temp || CanWriteHere(active.Directory)?"执行者可写":"请选择目录",12,PhotoVisible?GlassSecondary:Muted);
            permission.ToolTip="每轮自动允许执行者写入工作文件夹，实际访问受客户端和 Windows 权限限制。";
            var strip=Pair(button,Space(permission,7,0,5));
            if (PhotoVisible) {
                var tray=Box(null,14,BorderLine,strip);
                tray.Padding=Inset(5,1);
                FrostCard(tray,.65);
                return tray;
            }
            return strip;
        }
    }
}
