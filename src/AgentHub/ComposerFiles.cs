using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace AgentHub
{
    internal partial class Desk
    {
        readonly Func<IDataObject> pasteSource=Clipboard.GetDataObject;
        Action updateAttachments;

        bool EditorReady(TextBox editor)
        {
            return editor!=null && editor==input && editor.IsEnabled && editor.IsVisible && !editor.IsReadOnly &&
                opening==null && !closing && !showingPreferences && !modalLayer.IsVisible && menuLayer==null && dictation==null;
        }
        static bool HasFileDrop(IDataObject data)
        {
            return data!=null && data.GetDataPresent(DataFormats.FileDrop,false);
        }
        void EnableFilePaste(TextBox editor,FrameworkElement composer)
        {
            // A text-only TextBox normally disables Paste for a file list before Pasting is raised.
            CommandManager.AddPreviewCanExecuteHandler(editor,delegate(object sender,CanExecuteRoutedEventArgs args) {
                if (args.Command!=ApplicationCommands.Paste || !EditorReady(editor)) return;
                try {
                    if (!HasFileDrop(pasteSource())) return;
                    args.CanExecute=true;
                    args.Handled=true;
                } catch (ExternalException) { }
            });
            CommandManager.AddPreviewExecutedHandler(editor,delegate(object sender,ExecutedRoutedEventArgs args) {
                if (args.Command==ApplicationCommands.Paste && EditorReady(editor) && PasteFiles(editor)) args.Handled=true;
            });
            composer.AllowDrop=true;
            DragEventHandler over=delegate(object sender,DragEventArgs args) {
                try { if (!HasFileDrop(args.Data)) return; }
                catch (ExternalException) { args.Effects=DragDropEffects.None;args.Handled=true;return; }
                args.Effects=EditorReady(editor)?(args.AllowedEffects & DragDropEffects.Copy):DragDropEffects.None;
                args.Handled=true;
            };
            composer.PreviewDragEnter+=over;
            composer.PreviewDragOver+=over;
            composer.PreviewDrop+=delegate(object sender,DragEventArgs args) {
                over(sender,args);
                if (!args.Handled || args.Effects!=DragDropEffects.Copy) return;
                if (!ReadDroppedFiles(editor,args.Data)) args.Effects=DragDropEffects.None;
            };
        }
        bool PasteFiles(TextBox editor)
        {
            try {
                var data=pasteSource();
                if (!HasFileDrop(data)) return false;
                ReadDroppedFiles(editor,data);
            } catch (ExternalException) { Notice("无法访问剪贴板，请关闭占用剪贴板的程序后重试"); }
            return true;
        }
        bool ReadDroppedFiles(TextBox editor,IDataObject data)
        {
            try {
                return AddAttachments(editor,data.GetData(DataFormats.FileDrop,false) as string[]);
            } catch (Exception) { Notice("无法访问此附件，请选择普通的本地文件");return false; }
        }
        void ChooseFile()
        {
            var editor=input;
            try {
                var dialog=new OpenFileDialog { Title=Translate("选择本轮任务的附件"),Filter=Translate("所有文件")+"|*.*",
                    InitialDirectory=InitialBrowseFolder(active.Directory),Multiselect=true,CheckFileExists=true };
                if (dialog.ShowDialog(this)==true) AddAttachments(editor,dialog.FileNames);
            } catch (Exception) { Notice("无法访问此附件，请选择普通的本地文件"); }
        }
        bool AddAttachments(TextBox editor,string[] paths)
        {
            if (!EditorReady(editor)) return false;
            if (paths==null || paths.Length==0) { Notice(Translate("无法访问此附件，请选择普通的本地文件"));return false; }
            var files=active.Files.ToList();
            try {
                foreach (var path in paths) {
                    if (!IsDrivePath(path) || !OnLocalDrive(path)) throw new IOException();
                    if (Directory.Exists(path)) { Notice(Translate("请选择文件，文件夹可在下方设为工作目录"));return false; }
                    var file=DescribeFile(path);
                    file.CopyForRun=NeedsAttachmentCopy(file,active.Directory);
                    int index=files.FindIndex(old=>SameFolder(old.Location,file.Location));
                    if (index<0) index=files.FindIndex(old=>String.IsNullOrEmpty(old.Location) && SameFolder(old.Name,file.Name));
                    if (index<0) files.Add(file);
                    else files[index]=file;
                }
            } catch (Exception) { Notice(Translate("无法访问此附件，请选择普通的本地文件"));return false; }
            active.SetFiles(files);
            AttachmentsChanged();
            return true;
        }
        static bool NeedsAttachmentCopy(Attachment file,string directory)
        {
            return !String.IsNullOrEmpty(file.Location) && (directory=="" || !InFolder(file.Location,directory));
        }
        void AttachmentsChanged()
        {
            SaveSoon();
            if (updateAttachments!=null) updateAttachments();
            input.Focus();
        }
        FrameworkElement AttachmentTray(Action refreshSend)
        {
            var files=new WrapPanel();
            var list=Scroll(files);
            list.MaxHeight=92;
            var hint=Body("外部附件将在发送时临时复制到工作文件夹。",12,Muted,18);
            var tray=Stack(list,Space(hint,3,1,4,6));
            AutomationProperties.SetAutomationId(tray,"composer.attachments");
            updateAttachments=delegate {
                files.Children.Clear();
                foreach (var file in active.Files) files.Children.Add(Space(FileChip(file,true),0,0,6,6));
                tray.Visibility=active.File==null?Visibility.Collapsed:Visibility.Visible;
                hint.Visibility=active.Directory!="" && active.Files.Any(file=>file.CopyForRun)?Visibility.Visible:Visibility.Collapsed;
                list.ScrollToEnd();
                refreshSend();
            };
            updateAttachments();
            return tray;
        }
    }
}
