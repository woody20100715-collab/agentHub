using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace AgentHub
{
    internal partial class Desk
    {
        readonly Dictionary<Stage,Action> activityViews=new Dictionary<Stage,Action>();
        Action<Stage> detailActivity;
        Stage visibleStage;
        static string WorkPreview(string value)
        {
            var text=System.Text.RegularExpressions.Regex.Replace(LimitText(value,420),@"\s+"," ").Trim();
            text=System.Text.RegularExpressions.Regex.Replace(text,@"\*\*([^*]+)\*\*","$1");
            if (text.Length<=116) return text;
            return text.Substring(0,Char.IsHighSurrogate(text[115])?115:116).TrimEnd()+"…";
        }
        void RefreshStageDetails(Session session)
        {
            if (session!=active || closing || visibleStage==null || !modalLayer.IsVisible) return;
            if (session.Latest!=null && session.Latest.Steps.Contains(visibleStage)) ShowStage(visibleStage);
        }
        static string StepTime(Stage stage)
        {
            var ms=stage.State==StageState.Working && stage.Started!=default(DateTime)?
                Math.Max(0,(DateTime.UtcNow-stage.Started).TotalMilliseconds):stage.Elapsed;
            if (stage.State==StageState.Working)
                return ms<1000?Translate("刚刚"):ms<60000?Message("{0} 秒",Math.Floor(ms/1000)):Message("{0} 分 {1} 秒",Math.Floor(ms/60000),Math.Floor(ms/1000%60));
            return ms<=0?"":ms<1000?ms.ToString("0")+" ms":Message("{0} 秒",(ms/1000).ToString("0.#",CultureInfo.GetCultureInfo(EffectiveInterfaceLanguage())));
        }
        static string ActivityText(string value)
        {
            if (String.IsNullOrEmpty(value)) return value;
            foreach (string prefix in new[]{"思考摘要 · ","工作摘要 · ","已确认模型 "}) {
                if (!value.StartsWith(prefix,StringComparison.Ordinal)) continue;
                return Translate(prefix.TrimEnd(' ','·'))+" · "+value.Substring(prefix.Length);
            }
            return Translate(value);
        }
        static void RecordActivity(Stage stage,string message)
        {
            if (String.IsNullOrWhiteSpace(message) || stage.Activity.LastOrDefault()==message) return;
            if (stage.Activity.Count>=60) stage.Activity.RemoveAt(1);
            stage.Activity.Add(LimitText(message,620));
        }
        void ReportStep(Session session,Stage stage,string message)
        {
            if (Dispatcher.HasShutdownStarted || closing) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Normal,new Action(delegate {
                if (stage.State!=StageState.Working || closing) return;
                RecordActivity(stage,message);
                UpdateActivityViews(session,stage);
            }));
        }
        void UpdateActivityViews(Session session,Stage stage)
        {
            if (closing || session!=active || showingPreferences) return;
            Action refresh;
            if (activityViews.TryGetValue(stage,out refresh)) refresh();
            if (detailActivity!=null) detailActivity(stage);
        }
        FrameworkElement ActivityBlock(Stage stage,bool detail)
        {
            var holder=Stack();
            ProcessPanel panel=null;
            var title=Label("",12.5,Muted);
            var marker=Box();
            var header=Btn(Prefix(Space(marker,0,0,6),title),null,25,0,null,8);
            header.Padding=Inset(3,0);
            header.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            holder.Children.Add(header);
            bool expanded=detail || stage.ShowActivity;
            Action updateClock=delegate {
                string duration=StepTime(stage);
                bool hasSummary=stage.Activity.Any(item=>item.StartsWith("思考摘要",StringComparison.Ordinal));
                bool hasNote=stage.Activity.Any(item=>item.StartsWith("工作摘要",StringComparison.Ordinal));
                string label=stage.ClientTextLength>0?"思考过程":hasSummary?"思考摘要与进度":hasNote?"工作摘要与进度":stage.Activity.Contains("正在思考")?"思考与执行进度":"执行进度";
                if (stage.State==StageState.Working && !expanded && stage.ClientTextLength==0) {
                    string latest=stage.Activity.LastOrDefault();
                    label=latest!=null && latest.StartsWith("思考摘要",StringComparison.Ordinal)?"正在思考":latest??label;
                }
                title.Text=ActivityText(label)+(duration==""?"":"  ·  "+duration);
            };
            if (stage.State==StageState.Working) {
                var clock=new DispatcherTimer(DispatcherPriority.Background) { Interval=TimeSpan.FromSeconds(1) };
                clock.Tick+=delegate {
                    if (stage.State!=StageState.Working || closing) clock.Stop();
                    if (holder.IsVisible) updateClock();
                };
                holder.Loaded+=delegate { clock.Start(); };
                holder.Unloaded+=delegate { clock.Stop(); };
            }
            Action draw=delegate {
                if (marker.Tag==null || (bool)marker.Tag!=expanded) {
                    marker.Child=Icon(expanded?"down":"next",13,Muted);marker.Tag=expanded;
                }
                updateClock();
                AutomationProperties.SetName(header,Translate(expanded?"收起":"展开")+SentenceGap+Message("{0}的过程",stage.App.Name));
                AutomationProperties.SetItemStatus(header,Translate(expanded?"已展开":"已收起"));
                if (!expanded) {
                    if (panel!=null) panel.Frame.Visibility=Visibility.Collapsed;
                    return;
                }
                if (panel==null) {
                    panel=new ProcessPanel(this,stage,detail);
                    holder.Children.Add(Space(panel.Frame,1,3,1,6));
                }
                panel.Render();
            };
            header.Click+=delegate {
                expanded=!expanded;
                if (!detail) { stage.ShowActivity=expanded;SaveSoon(); }
                draw();
                if (expanded && !detail) Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate {
                    if (holder.IsVisible) holder.BringIntoView();
                }));
            };
            if (detail) {
                holder.Loaded+=delegate { detailActivity=delegate(Stage step) { if (step==stage) draw(); }; };
            } else activityViews[stage]=draw;
            draw();
            return holder;
        }
    }
}
