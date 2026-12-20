using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Input;

namespace AgentHub
{
    internal partial class Desk
    {
        enum Shortcut { NewChat,SearchChats,Sidebar,Graph,Settings,SearchSettings,Back }

        struct KeyChord
        {
            public Key Main;
            public ModifierKeys Modifiers;
            public KeyChord(Key key,ModifierKeys modifiers)
            {
                Main=key;
                Modifiers=modifiers;
            }
            public bool Same(KeyChord other)
            {
                return Main==other.Main && Modifiers==other.Modifiers;
            }
            public string Label(string separator=" + ")
            {
                var parts=new List<string>();
                if ((Modifiers & ModifierKeys.Control)!=0) parts.Add("Ctrl");
                if ((Modifiers & ModifierKeys.Alt)!=0) parts.Add("Alt");
                if ((Modifiers & ModifierKeys.Shift)!=0) parts.Add("Shift");
                if (Main!=Key.None) parts.Add(KeyCaption(Main));
                return String.Join(separator,parts);
            }
        }

        sealed class ShortcutEntry
        {
            public readonly Shortcut Command;
            public readonly string Title;
            public readonly KeyChord Default;
            public KeyChord Current;
            public ShortcutEntry(Shortcut command,string title,Key key,ModifierKeys modifiers=ModifierKeys.Control)
            {
                Command=command;
                Title=title;
                Default=Current=new KeyChord(key,modifiers);
            }
        }
        readonly ShortcutEntry[] shortcutEntries={
            new ShortcutEntry(Shortcut.NewChat,"新建对话",Key.N),
            new ShortcutEntry(Shortcut.SearchChats,"搜索对话",Key.K),
            new ShortcutEntry(Shortcut.Sidebar,"切换侧栏",Key.B),
            new ShortcutEntry(Shortcut.Graph,"切换标签页",Key.G),
            new ShortcutEntry(Shortcut.Settings,"设置",Key.OemComma),
            new ShortcutEntry(Shortcut.SearchSettings,"搜索设置",Key.F),
            new ShortcutEntry(Shortcut.Back,"返回应用",Key.Escape,ModifierKeys.None)
        };

        static string KeyCaption(Key key)
        {
            if (key>=Key.D0 && key<=Key.D9) return ((int)key-(int)Key.D0).ToString();
            if (key>=Key.NumPad0 && key<=Key.NumPad9) return "Num "+((int)key-(int)Key.NumPad0);
            switch (key) {
                case Key.Escape:return "Esc";
                case Key.Return:return "Enter";
                case Key.Back:return "Backspace";
                case Key.OemComma:return ",";
                case Key.OemPeriod:return ".";
                case Key.OemMinus:return "-";
                case Key.OemPlus:return "=";
                case Key.OemQuestion:return "/";
                case Key.OemSemicolon:return ";";
                case Key.OemQuotes:return "'";
                case Key.OemTilde:return "\u0060";
                case Key.OemOpenBrackets:return "[";
                case Key.OemCloseBrackets:return "]";
                case Key.OemPipe:return "\\";
                case Key.OemBackslash:return "OEM 102";
                case Key.Add:return "Num +";
                case Key.Subtract:return "Num -";
                case Key.Divide:return "Num /";
                case Key.Multiply:return "Num *";
                case Key.Decimal:return "Num .";
                case Key.PageDown:return "PgDn";
                case Key.PageUp:return "PgUp";
                case Key.Left:return "←";
                case Key.Right:return "→";
                case Key.Up:return "↑";
                case Key.Down:return "↓";
                default:return key.ToString();
            }
        }
        static bool IsModifierKey(Key key)
        {
            return key==Key.LeftCtrl || key==Key.RightCtrl || key==Key.LeftAlt || key==Key.RightAlt ||
                key==Key.LeftShift || key==Key.RightShift || key==Key.LWin || key==Key.RWin;
        }
        static string BindingError(Shortcut command,KeyChord chord)
        {
            var key=chord.Main;
            var modifiers=chord.Modifiers;
            if ((modifiers & ~(ModifierKeys.Control|ModifierKeys.Shift|ModifierKeys.Alt))!=0)
                return "请使用 Ctrl、Alt 或 Shift，不使用 Windows 键。";
            if (key==Key.None && modifiers==ModifierKeys.None) return "";
            if (command==Shortcut.Back && key==Key.Escape && modifiers==ModifierKeys.None) return "";
            if (key==Key.Escape || key==Key.Tab || (key==Key.F4 && (modifiers & ModifierKeys.Alt)!=0) ||
                (key==Key.Delete && (modifiers & (ModifierKeys.Control|ModifierKeys.Alt))==(ModifierKeys.Control|ModifierKeys.Alt)))
                return "这是系统或窗口保留键，请换一个组合。";
            if (key==Key.Return) return "回车键用于发送或换行，请换一个组合。";
            if (modifiers==ModifierKeys.Control && (key==Key.C || key==Key.X || key==Key.V ||
                key==Key.A || key==Key.Z || key==Key.Y || key==Key.Insert))
                return "这是文本编辑快捷键，请换一个组合。";
            if (key>=Key.F1 && key<=Key.F24) return "";
            if ((modifiers & (ModifierKeys.Control|ModifierKeys.Alt))==0)
                return "请同时按住 Ctrl 或 Alt，也可直接使用功能键。";
            if ((key>=Key.A && key<=Key.Z) || (key>=Key.D0 && key<=Key.D9) ||
                (key>=Key.NumPad0 && key<=Key.Divide) || (key>=Key.OemSemicolon && key<=Key.OemTilde) ||
                (key>=Key.OemOpenBrackets && key<=Key.OemQuotes) || key==Key.OemBackslash ||
                (key>=Key.PageUp && key<=Key.Down) || key==Key.Insert || key==Key.Delete || key==Key.Back) return "";
            return "请使用字母、数字、标点、方向键或功能键。";
        }
        string ShortcutError(ShortcutEntry entry,KeyChord chord)
        {
            string error=BindingError(entry.Command,chord);
            if (error!="" || chord.Main==Key.None) return error;
            var conflict=shortcutEntries.FirstOrDefault(other=>other!=entry && other.Current.Same(chord));
            return conflict==null?"":Message("已用于「{0}」，请换一个组合。",Translate(conflict.Title));
        }
        sealed class StoredShortcut
        {
            public int Main,Modifiers;
        }
        Dictionary<string,StoredShortcut> SaveShortcuts()
        {
            return shortcutEntries.Where(entry=>!entry.Current.Same(entry.Default))
                .ToDictionary(entry=>entry.Command.ToString(),entry=>new StoredShortcut {
                    Main=(int)entry.Current.Main,Modifiers=(int)entry.Current.Modifiers
                });
        }
        void LoadShortcuts(Dictionary<string,StoredShortcut> saved)
        {
            if (saved==null || saved.Count==0) return;
            var assigned=new List<KeyChord>();
            foreach (var entry in shortcutEntries) {
                StoredShortcut record;
                var value=entry.Default;
                if (saved.TryGetValue(entry.Command.ToString(),out record) && record!=null) {
                    var candidate=new KeyChord((Key)record.Main,(ModifierKeys)record.Modifiers);
                    if (BindingError(entry.Command,candidate)=="") value=candidate;
                }
                if (value.Main!=Key.None && assigned.Any(other=>other.Same(value))) return;
                assigned.Add(value);
            }
            for (int index=0;index<assigned.Count;index++) shortcutEntries[index].Current=assigned[index];
        }
        string ShortcutLabel(Shortcut command,string separator="+")
        {
            return shortcutEntries.First(entry=>entry.Command==command).Current.Label(separator);
        }
        string ShortcutHint(string title,Shortcut command)
        {
            string keys=ShortcutLabel(command);
            return keys.Length==0?Translate(title):Translate(title)+"  "+keys;
        }
        bool HandleShortcut(Key key,ModifierKeys modifiers,bool repeated)
        {
            if (shortcutEditor!=null) return RecordShortcut(key,modifiers,repeated);
            if (key==Key.Escape && modifiers==ModifierKeys.None) {
                if (dictation!=null && menuLayer==null && !modalLayer.IsVisible) { CancelVoice();return true; }
                if (typeChooser!=null) { CloseTypeChooser();return true; }
                if (modalLayer.IsVisible) { LeaveModels();return true; }
                if (menuLayer!=null) { CloseOverlay();return true; }
                if (showingPreferences) {
                    if (archiveQuery!=null && archiveQuery.Text.Length>0) { archiveQuery.Clear();archiveQuery.Focus();return true; }
                    if (settingQuery!=null && settingQuery.Text.Length>0) { settingQuery.Clear();return true; }
                }
            }
            if (modalLayer.IsVisible || key==Key.None || IsModifierKey(key)) return false;
            var chord=new KeyChord(key,modifiers);
            var match=shortcutEntries.FirstOrDefault(entry=>entry.Current.Same(chord));
            if (match==null) return false;
            if (showingPreferences) {
                if (match.Command==Shortcut.Back) { if (!repeated) ReturnHome();return true; }
                if (match.Command!=Shortcut.SearchSettings && match.Command!=Shortcut.SearchChats) return false;
                if (repeated) return true;
                if (menuLayer!=null) CloseOverlay();
                TextBox target=match.Command==Shortcut.SearchSettings && archiveQuery!=null && archiveQuery.IsVisible?archiveQuery:settingQuery;
                if (target==null) return false;
                target.Focus();target.SelectAll();return true;
            }
            if (match.Command==Shortcut.SearchSettings || match.Command==Shortcut.Back) return false;
            if (repeated) return true;
            switch (match.Command) {
                case Shortcut.NewChat: NewSession(); break;
                case Shortcut.SearchChats: Search(); break;
                case Shortcut.Sidebar: ToggleSidebar(); break;
                case Shortcut.Graph: ToggleGraph(); break;
                case Shortcut.Settings: Settings(); break;
                default: return false;
            }
            return true;
        }
    }
}
