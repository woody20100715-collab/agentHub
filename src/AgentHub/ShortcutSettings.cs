using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace AgentHub
{
    internal partial class Desk
    {
        sealed class ShortcutEditor
        {
            public ShortcutEntry Entry;
            public KeyChord Candidate;
            public Border Field;
            public TextBlock Status;
            public Button Save,Clear,Reset;
        }
        ShortcutEditor shortcutEditor;

        void ShortcutPreferences(StackPanel panel)
        {
            panel.Children.Add(Subtitle("点击右侧快捷键即可修改。保存后在本应用中生效。"));
            var reset=Press("恢复全部默认",ConfirmShortcutReset,false,null,30);
            reset.IsEnabled=shortcutEntries.Any(entry=>!entry.Current.Same(entry.Default));
            panel.Children.Add(Space(Pair(Label("应用",14,TextInk,true),reset),0,24,0,10));
            panel.Children.Add(Rule());
            foreach (var entry in shortcutEntries) {
                var item=entry;
                string keys=item.Current.Label();
                var label=Label(keys==""?"未设置":keys,12.5,keys==""?Muted:TextInk,true);
                var button=Btn(Row(label,Space(Icon("pen",13,Muted,1.65),9)),delegate { EditShortcut(item); },29,0,Tint,11);
                button.Padding=Inset(11,0);
                Tip(button,Message("修改「{0}」的快捷键",Translate(item.Title)));
                AutomationProperties.SetItemStatus(button,keys==""?Translate("未设置"):keys);
                AutomationProperties.SetAcceleratorKey(button,item.Current.Label("+"));
                var title=Label(item.Title,13.5,TextInk,true);
                var row=Pair(title,button);
                panel.Children.Add(Space(row,0,8,0,8));
                panel.Children.Add(Rule());
            }
        }
        void ConfirmShortcutReset()
        {
            var confirm=Press("恢复默认",delegate {
                foreach (var entry in shortcutEntries) entry.Current=entry.Default;
                SaveShortcutChanges();
            },true);
            Dialog("恢复全部默认快捷键",Body("所有自定义键位和已清除的快捷键都会恢复为初始设置。",14,Secondary,22),
                RightOf(Row(Press("取消",CloseOverlay),Space(confirm,9))),422);
        }
        void SaveShortcutChanges()
        {
            SaveSoon();
            Redraw();
        }
        void EditShortcut(ShortcutEntry entry)
        {
            var editor=new ShortcutEditor { Entry=entry,Candidate=entry.Current };
            var current=entry.Current.Label();
            var heading=Pair(Label(entry.Title,14,TextInk,true),Label(Translate("当前")+"  "+(current==""?Translate("未设置"):current),13,Muted));
            editor.Field=Box(Tint,15,StrongLine);
            editor.Field.Height=74;
            editor.Field.Focusable=true;
            editor.Field.FocusVisualStyle=null;
            AutomationProperties.SetName(editor.Field,"录入新快捷键");
            editor.Field.MouseLeftButtonDown+=delegate { editor.Field.Focus(); };
            editor.Status=Body("",13,Secondary,20);
            editor.Status.MinHeight=40;
            editor.Clear=Btn(Label("清除",13.5,Secondary),delegate { ShowChord(editor,new KeyChord()); },32);
            editor.Reset=Btn(Label("恢复默认",13.5,Secondary),delegate { ShowChord(editor,entry.Default); },32);
            editor.Clear.Padding=editor.Reset.Padding=Inset(8,0);
            AutomationProperties.SetName(editor.Clear,"清除快捷键");
            AutomationProperties.SetName(editor.Reset,"恢复默认");
            editor.Reset.ToolTip=Translate("默认")+"  "+entry.Default.Label();
            editor.Save=Press("保存",ApplyShortcut,true);
            var footer=Pair(Row(editor.Clear,Space(editor.Reset,3)),Row(Press("取消",CloseOverlay),Space(editor.Save,9)));
            Dialog("编辑快捷键",Stack(heading,Space(editor.Field,0,14,0,12),editor.Status),footer,470);
            shortcutEditor=editor;
            ShowChord(editor,entry.Current,true);
        }
        void ShowChord(ShortcutEditor editor,KeyChord chord,bool initial=false)
        {
            editor.Candidate=chord;
            var keys=Row();
            string error=ShortcutError(editor.Entry,chord);
            if (initial || chord.Main==Key.None) {
                keys.Children.Add(Label(initial?"请按下新的快捷键":"未设置快捷键",15,Muted));
            } else {
                foreach (var key in chord.Label("\t").Split('\t')) {
                    if (keys.Children.Count>0) keys.Children.Add(Space(Label("+",14,Muted),7,0,7));
                    var keycap=Box(Raised,9,StrongLine,Label(key,14,TextInk,true));
                    keycap.Padding=Inset(11,5);
                    keys.Children.Add(keycap);
                }
            }
            editor.Field.Child=CenterOf(keys);
            editor.Field.BorderBrush=Paint(error==""?StrongLine:ProblemInk);
            editor.Status.Foreground=Paint(error==""?Secondary:ProblemInk);
            bool changed=!chord.Same(editor.Entry.Current);
            editor.Status.Text=Translate(error!=""?error:
                initial?"按住 Ctrl 或 Alt 搭配其他键，也可直接使用功能键。按 Esc 取消。":
                !changed?"与当前快捷键相同，请尝试其他组合。":
                chord.Main==Key.None?"保存后将取消此快捷键，仍可点击界面上的按钮。":"按 Enter 保存，或直接按下其他组合键。");
            editor.Save.IsEnabled=error=="" && changed;
            editor.Clear.IsEnabled=chord.Main!=Key.None;
            editor.Reset.IsEnabled=!chord.Same(editor.Entry.Default);
            AutomationProperties.SetItemStatus(editor.Field,chord.Label()+" "+editor.Status.Text);
            editor.Field.Focus();
        }
        void ApplyShortcut()
        {
            var editor=shortcutEditor;
            if (editor==null || !editor.Save.IsEnabled || ShortcutError(editor.Entry,editor.Candidate)!="") return;
            editor.Entry.Current=editor.Candidate;
            SaveShortcutChanges();
        }
        bool RecordShortcut(Key key,ModifierKeys modifiers,bool repeated)
        {
            if (key==Key.Tab && (modifiers==ModifierKeys.None || modifiers==ModifierKeys.Shift)) return false;
            if (repeated || IsModifierKey(key) || key==Key.None) return true;
            if (modifiers==ModifierKeys.None) {
                if (key==Key.Escape) { CloseOverlay();return true; }
                if ((key==Key.Return || key==Key.Space) && Keyboard.FocusedElement is Button) return false;
                if (key==Key.Return) { ApplyShortcut();return true; }
                if (key==Key.Back || key==Key.Delete) { ShowChord(shortcutEditor,new KeyChord());return true; }
            }
            ShowChord(shortcutEditor,new KeyChord(key,modifiers));
            return true;
        }
    }
}
