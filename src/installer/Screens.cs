using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace AgentHubSetup
{
    internal sealed partial class SetupWindow
    {
        const double margin=42;
        const double formWidth=376;
        TextBlock Caption(string caption,double top,double size=14,string tone="Sub",bool center=false)
        {
            var label=Text(caption,size,tone);
            label.TextWrapping=TextWrapping.Wrap;
            label.TextAlignment=center?TextAlignment.Center:TextAlignment.Left;
            label.TextTrimming=TextTrimming.None;
            label.LineHeight=size*1.57;
            return Place(pages,label,margin,top,formWidth);
        }
        void Heading(string title,string subtitle,double top=83)
        {
            var heading=Text(T(title),language==2?24:28,"Ink",true);
            Place(pages,heading,margin,top,formWidth,43);
            Caption(T(subtitle),top+49,14.5);
        }
        void MainAction(string key,Action action,bool arrow=true)
        {
            var label=Text(T(key),15,"Contrast",true);
            UIElement content=arrow?(UIElement)Row(label,Space(Symbol("arrow",17,"Contrast"),10)):label;
            primary=ControlButton(T(key),content,action,14);
            primary.Background=Tone("Ink");
            if (dark) primary.Resources["Hover"]=Solid("#17000000");
            else primary.Resources["Hover"]=Solid("#24FFFFFF");
            Place(pages,primary,margin,385,formWidth,48);
        }
        void Secondary(string key,Action action)
        {
            var option=ControlButton(T(key),Text(T(key),13.5,"Sub"),action);
            Place(pages,option,135,443,190,33);
        }
        void Badge(string icon,bool alert=false)
        {
            var badge=new Border { Width=52,Height=52,CornerRadius=new CornerRadius(26),Background=Tone("Card"),
                BorderBrush=Tone("Line"),BorderThickness=new Thickness(1),Child=Symbol(icon,26,alert?"Problem":"Ink") };
            Place(pages,badge,margin,87,52,52);
        }
        void DrawLocation(double top,bool edit)
        {
            var label=Text(T("Folder"),14,"Ink",true);
            Place(pages,label,margin,top,180,24);
            if (edit) {
                var size=Text(String.Format(T("Size"),PackageEngine.RequiredMegabytes),12.5,"Hint");
                size.TextAlignment=TextAlignment.Right;
                Place(pages,size,margin+178,top,formWidth-178,24);
            }
            var row=new Grid { Margin=new Thickness(14,0,13,0) };
            var folder=Symbol("folder",18);
            folder.HorizontalAlignment=HorizontalAlignment.Left;row.Children.Add(folder);
            var value=Text(path,13.5);
            value.Measure(new Size(Double.PositiveInfinity,32));
            if (value.DesiredSize.Width>formWidth-90) {
                string suffix=Path.GetFileName(path);
                string cursor=Path.GetDirectoryName(path);
                string prefix=Path.GetPathRoot(path)+@"…\";
                value.Text=prefix+suffix;
                while (cursor!=null && cursor.Length>3) {
                    string longer=Path.GetFileName(cursor)+"\\"+suffix;
                    value.Text=prefix+longer;
                    value.Measure(new Size(Double.PositiveInfinity,32));
                    if (value.DesiredSize.Width>formWidth-90) { value.Text=prefix+suffix;break; }
                    suffix=longer;
                    cursor=Path.GetDirectoryName(cursor);
                }
            }
            value.Margin=new Thickness(30,0,28,0);
            row.Children.Add(value);
            var trailing=Symbol(edit?"more":"external",17);
            trailing.HorizontalAlignment=HorizontalAlignment.Right;row.Children.Add(trailing);
            var choose=ControlButton(T(edit?"Change":"PathOpen"),row,delegate {
                if (edit) Browse();
                else RevealFolder();
            },12);
            choose.ToolTip=path;
            choose.Background=Tone("Card");
            choose.BorderBrush=Tone("Line");choose.BorderThickness=new Thickness(1);
            choose.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            AutomationProperties.SetHelpText(choose,path);
            Place(pages,choose,margin,top+33,formWidth,46);
        }
        void DrawWelcome()
        {
            if (installation.Newer) {
                Badge("check");Heading("Manage","Newer",164);
                MainAction("Exit",Close,false);
                return;
            }
            if (installation.Installed) {
                Heading(installation.Upgrade?"Upgrade":"Manage",installation.Upgrade?"UpgradeHint":"ManageHint");
                DrawLocation(203,false);
                if (warning!="") Caption(T(warning),306,13.5,"Problem");
                MainAction(installation.Upgrade?"UpgradeNow":"Repair",delegate { Start(installation.Upgrade?SetupJob.Upgrade:SetupJob.Repair); });
                if (!installation.Upgrade) Secondary("Remove",delegate { page=Screen.Confirm;RenderPage(); });
                else Secondary("Cancel",Close);
                return;
            }
            Heading("Install","Intro");
            DrawLocation(194,true);
            var shortcut=new CheckBox { Content=Text(T("Shortcut"),14,"Sub"),IsChecked=desktop };
            AutomationProperties.SetName(shortcut,T("Shortcut"));
            shortcut.Checked+=delegate { desktop=true; };
            shortcut.Unchecked+=delegate { desktop=false; };
            Place(pages,shortcut,margin,287,formWidth,31);
            if (warning!="") Caption(T(warning),329,13,"Problem");
            MainAction("Start",delegate { Start(SetupJob.Install); });
            Caption(T("Local"),448,12.5,"Hint",true);
        }
        void Welcome()
        {
            warning="";problem="";percent=0;stopping=false;
            installation=Installation.Read();
            if (installation.Installed) { path=installation.DirectoryPath;desktop=installation.Desktop; }
            page=Screen.Welcome;
            RenderPage();
        }
        void Browse()
        {
            try {
                string selected=ChooseParent(Path.GetDirectoryName(path),T("Choose"));
                if (String.IsNullOrWhiteSpace(selected)) return;
                var parent=new DirectoryInfo(selected);
                string proposal=String.Equals(parent.Name,Release.Name,StringComparison.OrdinalIgnoreCase)
                    ?parent.FullName:Path.Combine(parent.FullName,Release.Name);
                PackageEngine.ValidateFolder(proposal,false);
                path=proposal;
                warning="";
            } catch (InstallIssue error) { warning=error.Key; }
            catch (Exception) { warning="BadPath"; }
            RenderPage();
        }
        void RevealFolder()
        {
            try {
                if (!Directory.Exists(path)) throw new DirectoryNotFoundException();
                using (var process=Process.Start(new ProcessStartInfo { FileName=path,UseShellExecute=true,Verb="open" })) {}
            } catch (Exception) { MessageBox.Show(this,T("BadPath"),"agentHub",MessageBoxButton.OK,MessageBoxImage.Warning); }
        }
        void DrawRemoval()
        {
            Badge("alert",true);Heading("Confirm","ConfirmHint",157);
            MainAction("RemoveNow",delegate { Start(SetupJob.Remove); },false);
            Secondary("Cancel",Welcome);
        }
        void DrawProgress()
        {
            string current=job==SetupJob.Install?"Installing":job==SetupJob.Repair?"Repairing":job==SetupJob.Upgrade?"Upgrading":"Removing";
            Heading(current,"BusyHint",118);
            phaseText=Place(pages,Text(T(progressPhase),13.5,"Sub"),margin,243,formWidth-61,26);
            percentText=Text(percent+"%",14,"Ink",true);
            percentText.TextAlignment=TextAlignment.Right;
            Place(pages,percentText,margin+formWidth-60,243,60,26);
            var track=new Border { Background=Tone("Line"),CornerRadius=new CornerRadius(4) };
            Place(pages,track,margin,281,formWidth,7);
            meter=new Border { Background=Tone("Ink"),CornerRadius=new CornerRadius(4) };
            Place(pages,meter,margin,281,formWidth*percent/100,7);
            if (!stopping) Secondary("Cancel",StopSetup);
            else phaseText.Text=T("Stopping");
        }
        void UpdateProgress(int amount,string phase)
        {
            if (page!=Screen.Working) return;
            percent=amount;progressPhase=phase;
            phaseText.Text=T(stopping?"Stopping":phase);
            percentText.Text=amount+"%";
            double width=formWidth*amount/100;
            if (SystemParameters.ClientAreaAnimation)
                meter.BeginAnimation(WidthProperty,new DoubleAnimation(meter.Width,width,TimeSpan.FromMilliseconds(120)));
            else meter.Width=width;
        }
        void StopSetup()
        {
            if (stopping || worker==null || worker.Finalizing) return;
            stopping=true;worker.Cancel();
            RenderPage();
        }
        async void Start(SetupJob operation)
        {
            if (worker!=null) return;
            job=operation;stopping=false;percent=0;errorCode=0;progressPhase=job==SetupJob.Remove?"Removing":"Preparing";
            page=Screen.Working;RenderPage();
            var engine=new PackageEngine(job,path,desktop,delegate(int value,string phase) {
                if (!Dispatcher.HasShutdownStarted)
                    Dispatcher.BeginInvoke(DispatcherPriority.Normal,new Action(delegate { UpdateProgress(value,phase); }));
            });
            worker=engine;
            try {
                await Task.Run(()=>engine.Execute());
                restart=engine.RestartNeeded;
                UpdateProgress(100,progressPhase);
                await Task.Delay(160);
                page=Screen.Completed;
            } catch (OperationCanceledException) {
                problem="Stopped";page=Screen.Failed;
            } catch (InstallIssue issue) {
                problem=issue.Key;errorCode=issue.Code;page=Screen.Failed;
            } catch (UnauthorizedAccessException) {
                problem="BadPath";page=Screen.Failed;
            } catch (Exception) {
                problem="Native";page=Screen.Failed;
            } finally {
                worker=null;
                RenderPage();
            }
        }
        uint errorCode;
        void DrawFailure()
        {
            if (problem=="Stopped") {
                Badge("minus");Heading("Stopped","Keep",157);
                MainAction("Back",Welcome,false);Secondary("Exit",Close);
                return;
            }
            Badge("alert",true);Heading("Failed",problem,157);
            if (errorCode!=0) Caption("Windows Installer  ·  "+errorCode,299,12.5,"Hint");
            MainAction("Back",Welcome,false);
            Secondary("Exit",Close);
        }
        void DrawFinish()
        {
            Badge("check");
            bool removed=job==SetupJob.Remove;
            string heading=removed?"Removed":job==SetupJob.Repair?"Repaired":job==SetupJob.Upgrade?"Updated":"Ready";
            Heading(heading,restart?"Restart":removed?"Keep":"GoHint",152);
            if (removed || restart) MainAction("Finish",Close,false);
            else {
                DrawLocation(245,false);
                MainAction("Go",Launch);
                Secondary("Later",Close);
            }
        }
        void Launch()
        {
            try {
                if (Installation.InUse(null)) {
                    MessageBox.Show(this,T("AlreadyOpen"),"agentHub",MessageBoxButton.OK,MessageBoxImage.Information);
                    return;
                }
                var start=new ProcessStartInfo { FileName=Path.Combine(path,"agentHub.exe"),WorkingDirectory=path,UseShellExecute=false };
                using (var process=Process.Start(start)) {}
                Close();
            } catch (Exception) {
                problem="VerifyFailed";page=Screen.Failed;RenderPage();
            }
        }
    }
}
