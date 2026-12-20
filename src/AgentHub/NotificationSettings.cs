using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace AgentHub
{
    internal partial class Desk
    {
        enum CompletionMode { Unfocused, Always, Never }
        enum AlertTone { Default, Ding, Chimes, Chord, Silent }
        sealed class NotificationOptions
        {
            public CompletionMode Completion=CompletionMode.Unfocused;
            public bool Permissions=true, Questions=true, ClientMessages=true;
            public AlertTone Tone=AlertTone.Default;
            public void Validate()
            {
                if (!Enum.IsDefined(typeof(CompletionMode),Completion)) Completion=CompletionMode.Unfocused;
                if (!Enum.IsDefined(typeof(AlertTone),Tone)) Tone=AlertTone.Default;
            }
        }
        NotificationOptions notificationOptions=new NotificationOptions();
        static readonly string[] CompletionLabels={ "仅在后台时","始终","从不" };
        static readonly string[] ToneLabels={ "默认","轻响","风铃","和弦","静音" };

        void AddNotificationPreferences(StackPanel panel)
        {
            var settings=notificationOptions;
            panel.Children.Add(Subtitle("选择协作过程中需要提醒你的事项"));
            panel.Children.Add(GroupTitle("桌面通知"));
            panel.Children.Add(NotificationRow("协作完成","选择团队交付本轮结果后何时提醒你",
                NotificationChoice(CompletionLabels,(int)settings.Completion,delegate(int choice) {
                    settings.Completion=(CompletionMode)choice;
                })));
            panel.Children.Add(NotificationRow("权限申请","客户端申请操作权限或访问受限时提醒你",
                NotificationToggle(settings.Permissions,enabled=>settings.Permissions=enabled)));
            panel.Children.Add(NotificationRow("客户端提问","客户端需要你补充信息才能继续时提醒你",
                NotificationToggle(settings.Questions,enabled=>settings.Questions=enabled)));
            panel.Children.Add(NotificationRow("反馈请求与任务异常","客户端征求你的意见或任务执行失败时提醒你",
                NotificationToggle(settings.ClientMessages,enabled=>settings.ClientMessages=enabled)));
            panel.Children.Add(NotificationRow("通知提示音","选择提醒声音，静音时仍显示桌面通知",
                NotificationChoice(ToneLabels,(int)settings.Tone,delegate(int choice) {
                    settings.Tone=(AlertTone)choice;
                    PreviewTone(settings.Tone);
                }),false));
        }
        static FrameworkElement NotificationRow(string name,string description,FrameworkElement editor,bool separator=true)
        {
            var copy=Stack(Label(name,13,TextInk,true),Space(Body(description,12.5,Muted,19),0,4));
            copy.VerticalAlignment=VerticalAlignment.Center;
            AutomationProperties.SetName(editor,Translate(name));
            AutomationProperties.SetHelpText(editor,Translate(description));
            var row=Pair(Space(copy,0,12,14,12),editor);
            row.MinHeight=68;
            return Stack(row,separator?Rule():null);
        }
        Button NotificationToggle(bool enabled,Action<bool> update)
        {
            var thumb=Dot(ToggleKnob,15);
            thumb.Margin=Inset(2.5,0);
            var button=Btn(thumb,null,20,32,null,10);
            button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            Action paint=delegate {
                thumb.HorizontalAlignment=enabled?HorizontalAlignment.Right:HorizontalAlignment.Left;
                thumb.Background=Paint(enabled?ToggleKnob:darkTheme?TextInk:ToggleKnob);
                button.Background=Paint(enabled?ToggleColor:darkTheme?StrongLine:"#ACAFB3");
                AutomationProperties.SetItemStatus(button,Translate(enabled?"已开启":"已关闭"));
            };
            button.Click+=delegate { enabled=!enabled;update(enabled);paint();SaveSoon(); };
            paint();
            return button;
        }
        Button NotificationChoice(string[] labels,int selected,Action<int> changed)
        {
            var caption=Label(labels[selected],12.5,TextInk,true);
            var button=Btn(Row(caption,Space(Icon("down",13,Secondary,1.8),6)),null,28,0,darkTheme?"#1F2021":Surface,10,BorderLine);
            button.Padding=Gap(11,0,9);
            button.MinWidth=70;
            AutomationProperties.SetItemStatus(button,Translate(labels[selected]));
            button.Click+=delegate {
                var choices=Stack();
                var entries=new Button[labels.Length];
                for (int index=0;index<labels.Length;index++) {
                    int target=index;
                    var tick=Icon("check",15,TextInk,2);
                    tick.Visibility=target==selected?Visibility.Visible:Visibility.Hidden;
                    var line=Pair(Label(labels[target],13,TextInk,target==selected),tick);
                    var option=entries[target]=Btn(line,delegate {
                        CloseOverlay();
                        selected=target;caption.Text=Translate(labels[selected]);
                        AutomationProperties.SetItemStatus(button,Translate(labels[selected]));
                        changed(selected);SaveSoon();button.Focus();
                    },32,0,target==selected?SelectedFill:null,9);
                    option.Padding=Inset(10,0);
                    option.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                    AutomationProperties.SetName(option,Translate(labels[target]));
                    AutomationProperties.SetItemStatus(option,target==selected?"已选中":"未选中");
                    option.PreviewKeyDown+=delegate(object sender,KeyEventArgs args) {
                        int next=target;
                        switch (args.Key) {
                            case Key.Up: next=(target+labels.Length-1)%labels.Length;break;
                            case Key.Down: next=(target+1)%labels.Length;break;
                            case Key.Home: next=0;break;
                            case Key.End: next=labels.Length-1;break;
                            default:return;
                        }
                        entries[next].Focus();args.Handled=true;
                    };
                    choices.Children.Add(option);
                }
                Pop(button,choices,labels==CompletionLabels?205:153,false,true);
                if (Keyboard.IsKeyDown(Key.Enter) || Keyboard.IsKeyDown(Key.Space) || Keyboard.IsKeyDown(Key.Down))
                    entries[selected].Focus();
                var menu=menuLayer;
                menu.KeyDown+=delegate(object sender,KeyEventArgs args) {
                    if (args.Key==Key.Down || args.Key==Key.Up) { entries[selected].Focus();args.Handled=true; }
                };
            };
            button.PreviewKeyDown+=delegate(object sender,KeyEventArgs args) {
                if (args.Key==Key.Down) { args.Handled=true;button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
            };
            return button;
        }
    }
}
