using System;
using System.IO;
using System.Text;
using System.Windows.Threading;

namespace AgentHub
{
    internal partial class Desk
    {
        sealed class DshDisplayReader
        {
            const string Start="dsh: reasoning:";
            readonly Action<string> output;
            readonly StringBuilder prefix=new StringBuilder(), visible=new StringBuilder(), errors=new StringBuilder();
            bool accepting,atStart=true,hasText,skipLine,divider;

            public DshDisplayReader(Action<string> sink) { output=sink; }

            void Plain(char current)
            {
                if (accepting && !skipLine) {
                    if (divider) { visible.Append('\n');divider=false; }
                    visible.Append(current);
                    hasText=true;
                } else if (!skipLine) {
                    errors.Append(current);
                    if (errors.Length>32000) errors.Remove(0,8000);
                }
                if (current=='\n') { atStart=true;skipLine=false; }
            }
            void ResolvePrefix()
            {
                string text=prefix.ToString();
                prefix.Clear();
                atStart=false;
                if (text.StartsWith("dsh: ",StringComparison.Ordinal)) accepting=false;
                if (text.StartsWith("(node:",StringComparison.Ordinal) ||
                    text.StartsWith("node:internal/",StringComparison.Ordinal)) skipLine=true;
                foreach (char current in text) Plain(current);
            }
            void Accept(char current)
            {
                if (!atStart) { Plain(current);return; }
                prefix.Append(current);
                string text=prefix.ToString();
                if (text==Start+"\n" || text==Start+"\r\n") {
                    prefix.Clear();accepting=true;divider=hasText;return;
                }
                if (Start.StartsWith(text,StringComparison.Ordinal) || text==Start+"\r" ||
                    ("(node:".StartsWith(text,StringComparison.Ordinal) && text.Length<6) ||
                    ("node:internal/".StartsWith(text,StringComparison.Ordinal) && text.Length<14)) return;
                ResolvePrefix();
            }
            void Publish()
            {
                if (visible.Length==0) return;
                output(visible.ToString());visible.Clear();
            }
            public string Read(StreamReader source)
            {
                var buffer=new char[2048];
                int count;
                while ((count=source.Read(buffer,0,buffer.Length))>0) {
                    for (int index=0;index<count;index++) Accept(buffer[index]);
                    Publish();
                }
                if (prefix.Length>0) ResolvePrefix();
                Publish();
                return errors.ToString();
            }
        }

        sealed class DshDisplay:IDisposable
        {
            readonly StringBuilder pending=new StringBuilder();
            readonly DispatcherTimer timer=new DispatcherTimer(DispatcherPriority.Background);
            readonly Stage step;
            readonly Action refresh;
            bool closed;

            public DshDisplay(Stage stage,Action onChange)
            {
                step=stage;refresh=onChange;
                step.LiveText=new StringBuilder();
                timer.Interval=TimeSpan.FromMilliseconds(95);
                timer.Tick+=delegate { Flush(); };
                timer.Start();
            }
            public void Append(string value)
            {
                lock (pending) { if (!closed) pending.Append(value); }
            }
            void Flush()
            {
                lock (pending) {
                    if (pending.Length==0) return;
                    if (step.LiveText.Length==0) RecordActivity(step,"正在思考");
                    step.LiveText.Append(pending.ToString());pending.Clear();
                }
                refresh();
            }
            public void Dispose()
            {
                timer.Stop();
                lock (pending) { closed=true; }
                Flush();
                step.ClientText=step.LiveText.ToString();
                step.LiveText=null;
            }
        }
    }
}
