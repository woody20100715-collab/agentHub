using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;
using IOPath=System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        string exportFolder="",lastExport="",transferStatus="";
        Session lastImported;
        bool transferBusy,writingImport,closeAfterTransfer,transferError;
        bool OnTransferPage { get { return showingPreferences && category=="导入导出"; } }
        string ChatExportFolder {
            get {
                if (exportFolder!="") return exportFolder;
                string documents=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments,Environment.SpecialFolderOption.DoNotVerify);
                return String.IsNullOrEmpty(documents)?"":IOPath.Combine(documents,"agentHub备份");
            }
        }
        void TransferPreferences(StackPanel panel)
        {
            var available=sessions.Where(HasArchiveContent).ToArray();
            int archived=available.Count(chat=>chat.Archived);
            string total=available.Length==0?"有消息、草稿或附件后即可导出。":
                Message("共 {0} 条对话",available.Length)+(archived==0?"":Message("，含 {0} 条归档",archived))+Translate("。也可在对话菜单中单独导出。");
            panel.Children.Add(Subtitle("将聊天保存为 JSON 文件，在另一台电脑的 agentHub 中导入。"));
            panel.Children.Add(GroupTitle("对话"));
            var load=Press("选择文件",ChooseChatFile,false,"inbox",32);
            load.IsEnabled=!transferBusy;
            panel.Children.Add(SettingRow("导入对话","先预览，再合并。自动跳过重复对话，保留本机记录。",load));
            var save=Press("一键导出",delegate { ExportChats(null); },true,"outbox",32);
            save.IsEnabled=!transferBusy && available.Length!=0;
            panel.Children.Add(SettingRow("导出全部对话",total,save));
            var choose=Press("更改",ChooseExportLocation,false,"folder",32);
            choose.IsEnabled=!transferBusy;
            string destination=ChatExportFolder;
            var location=SettingRow("保存位置",destination==""?"请选择导出文件夹":
                exportFolder==""?"文档  ›  agentHub备份":destination,choose);
            if (destination!="") location.ToolTip=destination;
            panel.Children.Add(location);
            if (transferStatus!="") {
                var status=Body(transferStatus,13,transferError?ProblemInk:Secondary,20);
                var file=lastExport;
                if (file!="") {
                    var locate=Press("打开文件夹",delegate { LocateExport(file); },false,null,30);
                    panel.Children.Add(Space(Pair(Space(status,0,0,12),locate),0,15));
                } else if (lastImported!=null && sessions.Contains(lastImported)) {
                    var restored=lastImported;
                    var open=Press(restored.Archived?"查看归档":"打开对话",delegate {
                        if (restored.Archived) ShowSection("已归档的聊天");
                        else OpenRestoredChat(restored);
                    },false,null,30);
                    panel.Children.Add(Space(Pair(Space(status,0,0,12),open),0,15));
                } else panel.Children.Add(Space(status,0,15));
            }
            panel.Children.Add(GroupTitle("迁移说明"));
            panel.Children.Add(Space(Body("文件为明文，包含聊天内容、协作记录和未发送的草稿，请妥善保管。",13,Secondary,21),0,13));
            panel.Children.Add(Space(Body("附件仅保留文件名。导入后使用本机工作文件夹和客户端，不会复制登录信息或自动执行任务。",13,Muted,21),0,5));
        }
        void ChooseExportLocation()
        {
            if (transferBusy) return;
            try {
                var chosen=BrowseForWorkspace(InitialBrowseFolder(ChatExportFolder),"选择对话导出文件夹");
                if (String.IsNullOrEmpty(chosen)) return;
                exportFolder=chosen;
                transferStatus=lastExport="";
                lastImported=null;
                SaveSoon();
                ShowSection("导入导出");
            } catch (Exception) { Notice("无法选择文件夹，请重试"); }
        }
        void LocateExport(string file)
        {
            try {
                if (!File.Exists(file)) { Notice("导出的文件已经移动或删除");return; }
                string explorer=IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
                using (var process=Process.Start(new ProcessStartInfo(explorer,"/select,"+QuoteArg(file)) { UseShellExecute=true })) { }
            } catch (Exception) { Notice("无法打开保存位置"); }
        }
        void ChooseChatFile()
        {
            if (transferBusy) return;
            try {
                var picker=new OpenFileDialog {
                    Title=Translate("导入对话"),Filter=Translate("agentHub 对话文件 (*.json)")+"|*.json",
                    InitialDirectory=InitialBrowseFolder(ChatExportFolder),CheckFileExists=true,Multiselect=false
                };
                if (picker.ShowDialog(this)==true) ImportChats(picker.FileName);
            } catch (Exception) { Notice("无法选择对话文件，请重试"); }
        }
        void StartTransfer(string message)
        {
            transferBusy=true;
            lastExport="";
            lastImported=null;
            transferStatus=message;
            transferError=false;
            if (OnTransferPage) ShowSection(category);
        }
        void FinishTransfer(string message,bool error=false)
        {
            transferBusy=false;
            transferStatus=message;
            transferError=error;
            if (closeAfterTransfer) {
                closeAfterTransfer=false;
                Dispatcher.BeginInvoke(new Action(ExitApplication));
                return;
            }
            if (OnTransferPage) ShowSection(category);
            else if (lastExport!="") {
                string path=lastExport;
                ActionNotice("已导出对话","打开文件夹",delegate { LocateExport(path); });
            } else if (message!="") Notice(message);
        }
        async void ExportChats(Session single)
        {
            if (transferBusy) { Notice("正在处理对话文件，请稍候");return; }
            if (single!=null && (!sessions.Contains(single) || !HasArchiveContent(single))) return;
            string folder=ChatExportFolder;
            if (folder=="") { Notice("请先在「导入导出」中选择保存位置");return; }
            StartTransfer("正在导出对话…");
            try {
                var selected=single==null?sessions.Where(HasArchiveContent):new [] { single };
                var data=selected.Select(SaveChat).ToArray();
                lastExport=await Task.Run(()=>WriteChatFile(folder,data));
                FinishTransfer(Message("已导出 {0} 条对话",data.Length)+"  ·  "+IOPath.GetFileName(lastExport));
            } catch (InvalidDataException error) { FinishTransfer(error.Message,true); }
            catch (InvalidOperationException) { FinishTransfer("对话内容过大，请从对话菜单单独导出。",true); }
            catch (Exception) { FinishTransfer("导出失败，请检查保存位置、剩余空间和写入权限。",true); }
        }
        async void ImportChats(string path)
        {
            if (transferBusy) return;
            if (statePath=="") { FinishTransfer("当前无法保存本地记录，未导入对话。",true);return; }
            StartTransfer("正在读取文件并检查重复对话…");
            try {
                var existing=sessions.Where(HasArchiveContent).Select(SaveChat).ToArray();
                var data=await Task.Run(()=>PrepareImport(path,existing));
                if (closeAfterTransfer || !OnTransferPage) { FinishTransfer("");return; }
                if (data.Chats.Count==0) {
                    FinishTransfer(data.Duplicates!=0?Message("未新增对话，已跳过 {0} 条重复记录。",data.Duplicates):"没有可导入的非空对话。");
                    return;
                }
                BindImportedChats(data);
                FinishTransfer("");
                ReviewImport(data,IOPath.GetFileName(path));
            } catch (InvalidDataException error) { FinishTransfer(error.Message,true); }
            catch (UnauthorizedAccessException) { FinishTransfer("没有读取该文件的权限。",true); }
            catch (IOException) { FinishTransfer("文件无法读取，请检查位置或稍后再试。",true); }
            catch (Exception) { FinishTransfer("对话文件格式错误或文件已损坏，未导入任何记录。",true); }
        }
        void ReviewImport(ChatImport data,string filename)
        {
            var list=Stack();
            int archived=data.Chats.Count(chat=>chat.Archived);
            var heading=RawLabel(filename,13,Muted);
            heading.ToolTip=filename;
            string count=Message("将新增 {0} 条对话",data.Chats.Count);
            if (archived>0) count+=Message("，含 {0} 条归档",archived);
            if (data.Duplicates>0) count+=Message("，跳过 {0} 条重复记录",data.Duplicates);
            if (data.Empty>0) count+=Message("，跳过 {0} 条空对话",data.Empty);
            var details=Stack(heading,Space(Body(count+SentenceEnd,14,TextInk,22),0,10,0,12),Rule(),list);
            foreach (var chat in data.Chats.Take(6)) {
                string description=chat.Items.Count==0?"草稿":Message("{0} 轮对话",chat.Items.Count);
                var row=Pair(Space(RawLabel(ArchiveTitle(chat),13.5,TextInk),0,0,10),Label(description,12.5,Muted));
                list.Children.Add(Space(Prefix(Space(Icon(chat.Archived?"archive":"chat",15,Muted),0,0,9),row),0,10,0,2));
            }
            if (data.Chats.Count>6) list.Children.Add(Space(Label(Message("另有 {0} 条对话",data.Chats.Count-6),13,Muted),0,9));
            details.Children.Add(Space(Rule(),0,12));
            string note=Translate("保留已有记录，使用本机默认工作文件夹。");
            if (data.Adjusted>0) note+=SentenceGap+Message("有 {0} 条对话会按本机配置调整分工或模型。",data.Adjusted);
            if (data.Attachments>0) note+=SentenceGap+Translate("附件只保留文件名，使用时请重新添加。");
            details.Children.Add(Space(Body(note,13,Secondary,20),0,12));
            var confirm=Press("确认导入",delegate { CommitImport(data); },true);
            Dialog("导入对话",details,RightOf(Row(Press("取消",CloseOverlay),Space(confirm,9))),502);
        }
        async void CommitImport(ChatImport data)
        {
            if (transferBusy || data.Chats.Count==0 || !OnTransferPage || !modalLayer.IsVisible) return;
            CloseOverlay();
            StartTransfer("正在保存导入的对话…");
            var combined=new List<Session>(sessions);
            combined.AddRange(data.Chats);
            bool saved=false;
            string failure="保存失败，原有对话未更改。请检查磁盘空间和写入权限。";
            writingImport=true;
            front.IsEnabled=false;
            try {
                saved=await QueueStateSave(combined,active,false);
            } catch (InvalidOperationException) { failure="合并后超出本地存储容量，未更改原有对话。"; }
            catch (Exception) { }
            finally { writingImport=false;front.IsEnabled=true; }
            if (!saved) { FinishTransfer(failure,true);return; }
            sessions.AddRange(data.Chats);
            lastImported=data.Chats.FirstOrDefault(chat=>!chat.Archived)??data.Chats[0];
            string summary=Message("已导入 {0} 条对话",data.Chats.Count);
            if (data.Duplicates>0) summary+=Message("，跳过 {0} 条重复记录",data.Duplicates);
            FinishTransfer(summary+SentenceEnd);
        }
    }
}
