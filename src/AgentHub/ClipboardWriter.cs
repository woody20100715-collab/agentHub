using System;
using System.Windows;
using System.Windows.Threading;

namespace AgentHub
{
    internal static class ClipboardWriter
    {
        const int MaxAttempts = 12;
        const int RetryMilliseconds = 55;

        internal static void Copy(Dispatcher dispatcher, string text, Func<bool> isCurrent, Action<bool> completed)
        {
            if (dispatcher == null) throw new ArgumentNullException("dispatcher");
            if (text == null) text = String.Empty;
            if (isCurrent == null) isCurrent = delegate { return true; };
            if (completed == null) completed = delegate { };

            int attempt = 0;
            DispatcherTimer timer = null;
            Action tryCopy = null;
            tryCopy = delegate
            {
                if (!isCurrent())
                {
                    if (timer != null) timer.Stop();
                    return;
                }

                attempt++;
                try
                {
                    var data = new DataObject();
                    data.SetData(DataFormats.UnicodeText, text);
                    Clipboard.SetDataObject(data, true);
                    if (timer != null) timer.Stop();
                    completed(true);
                    return;
                }
                catch (Exception)
                {
                    if (attempt >= MaxAttempts)
                    {
                        if (timer != null) timer.Stop();
                        completed(false);
                        return;
                    }
                    if (timer == null)
                    {
                        timer = new DispatcherTimer(DispatcherPriority.Input, dispatcher);
                        timer.Interval = TimeSpan.FromMilliseconds(RetryMilliseconds);
                        timer.Tick += delegate { tryCopy(); };
                    }
                    if (!timer.IsEnabled) timer.Start();
                }
            };

            if (dispatcher.CheckAccess()) tryCopy();
            else dispatcher.BeginInvoke(DispatcherPriority.Input, tryCopy);
        }
    }
}
