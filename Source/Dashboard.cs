using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VoxBridge
{
    internal sealed partial class Interface
    {
        static string Summary(Stage stage)
        {
            switch(stage)
            {
                case Stage.NoDiscord: return L.Key("NoDiscord");
                case Stage.NoHapp: return L.Key("NoHapp");
                case Stage.Waiting: return L.Key("WaitHapp");
                case Stage.NoUdp: return L.Key("NoUdp");
                case Stage.Conflict: return L.Key("NeedsCheck");
                case Stage.NeedSetup: return L.Key("SetupDiscord");
                case Stage.Restart: return L.Key("NeedsRestart");
                case Stage.Start: return L.Key("DiscordClosed");
                case Stage.Verifying: return L.Key("CheckModule");
                default: return L.Key("ViaHapp");
            }
        }

        string Explanation(Stage stage)
        {
            switch(stage)
            {
                case Stage.NoDiscord: return L.Key("InstallDiscord");
                case Stage.NoHapp: return L.Key("InstallHapp");
                case Stage.Waiting: return waiting?L.Key("ChooseServer"):L.Key("ConnectServer");
                case Stage.NoUdp: return L.Key("UdpDenied");
                case Stage.Conflict: return view.UnknownProcess?L.Key("ProcessDenied"):
                    (live && Backup.Pending(view.Discord))?L.Key("RollbackHint"):view.Files.Problem;
                case Stage.NeedSetup: return L.Key("ReadyToSetup");
                case Stage.Restart: return view.OtherVersion?L.Key("NewVersion"):L.Key("RestartHint");
                case Stage.Start: return L.Key("LaunchReady");
                case Stage.Verifying: return L.Key("ModulePending");
                default: return ValidRoute(view)?L.Key("Confirmed"):L.Key("LocalReady");
            }
        }

        void Card(string name,string title,string note,string color)
        {
            Set(name+"State",title); Set(name+"Note",note);Dot(name+"Light",color);
            Text(name+"Note").ToolTip=L.Render(note);
        }

        void Paint()
        {
            PaintTools();
            PaintAdvice();
            bool has=view!=null,ready=has && view.Ready;
            Stage stage=has?Status(view):Stage.Waiting;
            bool failed=!String.IsNullOrEmpty(error);
            bool testWarning=report!=null && !report.Ok;
            string label=busy?L.Key("CheckingBadge"):failed?L.Key("ErrorBadge"):!has?L.Key("SearchingBadge"):ready && !testWarning?L.Key("ActiveBadge"):
                (stage==Stage.Waiting || stage==Stage.Start || stage==Stage.NeedSetup)?L.Key("WaitingBadge"):L.Key("AttentionBadge");
            string color=busy?Purple:failed?Red:ready && !testWarning?Green:Orange;
            string action=busy?L.Key("PleaseWait"):!has?L.Key("Retry"):stage==Stage.Ready?L.Key("CheckNetwork"):stage==Stage.Restart?L.Key("RestartDiscord"):
                stage==Stage.Conflict?L.Key("OpenSettings"):stage==Stage.NoDiscord || stage==Stage.NoHapp || stage==Stage.Verifying?L.Key("Rescan"):
                stage==Stage.Start?L.Key("StartDiscord"):stage==Stage.NeedSetup?L.Key("SetupStart"):L.Key("ConnectHapp");
            string info=busy?busyText:failed?error:!has?L.Key("FindingApps"):
                testWarning && ready?L.Key("NetworkIssues"):Explanation(stage);
            bool disabled=has && !prefs.Auto && view.Files!=null && view.Files.Empty && !failed && !busy;
            if(disabled)
            {
                label=L.Key("PausedBadge"); color=Neutral; info=L.Key("AutoOff");
                action=L.Key("EnableProxy");
            }
            if(countdown){action=L.Key("Postpone");label=L.Key("SetupBadge");color=Orange;}
            if(launching){label=L.Key("LaunchBadge");action=L.Key("StopCheck");}
            if(exitIn>0){info=L.Key("ExitIn")+exitIn+L.Key("KeepDiscord");action=L.Key("Stay");}
            Set("Heading",countdown?L.Key("RestartHeading"):disabled?L.Key("ProxyDisabled"):!has || busy?L.Key("ViaHapp"):Summary(stage));
            if(!busy && !failed && has)
            {
                if(view.Test.AuthRequired || (!view.Test.Ready && view.Options.BrokenPort))
                {
                    Set("Heading",view.Test.AuthRequired?L.Key("CheckSocks"):L.Key("PortConflict"));
                    info=view.Options.Info(view.Test); action=L.Key("CheckAgain"); color=Orange;label=L.Key("HappSettingsBadge");
                }
                else if(Blocked)
                {
                    label=L.Key("HappCheckBadge");color=Orange;
                    Set("Heading",OfferServer?L.Key("UdpBlocked"):report.Verdict==RouteState.Dns?L.Key("CheckDns"):L.Key("UdpTimeout"));
                    info=OfferServer?L.Key("ServerRetry"):report.UdpInfo;
                    action=OfferServer?L.Key("SwitchInHapp"):L.Key("CheckAgain");
                }
            }
            if(startupProblem.Length>0 && !busy)
            {
                Set("Heading",L.Key("CheckStartup"));
                label=L.Key("AttentionBadge"); color=Orange; info=startupProblem;
                action=L.Key("RetryStartup");
            }
            if(RestartPending && !busy)
            {
                if(!Blocked)
                {
                    Set("Heading",L.Key("WaitHapp"));
                    label=L.Key("WaitingBadge");info=L.Key("ResumePending");color=Orange;
                }
                action=L.Key("CancelRestart");
            }
            Dot("Signal",color); Tint("Badge",color); Set("Badge",label);
            Set("Subheading",info); Text("Subheading").ToolTip=L.Render(info);
            Set("ActionLabel",action);
            Set("Footer",busy?busyText:failed?error:(waiting || RestartPending) && !ready?L.Key("WaitingConnection"):L.Key("LocalInterval"));
            Text("Footer").ToolTip=Text("Footer").Text;
            Dot("FooterLight",color);
            Btn("MainAction").IsEnabled=!busy || countdown || launching;
            Btn("TestBtn").IsEnabled=!busy && (!RestartPending || Blocked);
            Btn("TestBtn").Content=L.Render(checking?L.Key("Testing"):L.Key("RunTests"));
            Active("ServerBtn",OfferServer && !busy);
            Set("HappAction",OfferServer?(RestartPending?L.Key("SwitchServer"):L.Key("Retry")):stage==Stage.NoUdp?L.Key("SwitchServer"):L.Key("OpenHapp"));
            Active("ExternalIcon",!OfferServer || RestartPending);
            Btn("HappBtn").IsEnabled=!busy && has && view.Happ!=null;
            Btn("UndoBtn").IsEnabled=!busy && has && live && Backup.Available(view.Discord);
            Btn("CleanBtn").IsEnabled=!busy && has && view.Discord!=null && !view.UnknownProcess && view.Files.Known;
            Btn("RemoveBtn").IsEnabled=!busy && has && view.Files!=null && view.Files.Known && !view.Files.Empty &&
                !(live && Backup.Pending(view.Discord));
            Get<CheckBox>("AutoSwitch").IsEnabled=!busy;
            Get<CheckBox>("RepairSwitch").IsEnabled=!busy;
            Get<CheckBox>("ExitSwitch").IsEnabled=!busy;
            if(onboarding)
            {
                bool foundH=has && view.Happ!=null,foundD=has && view.Discord!=null;
                Dot("WizardDot0",foundH?Green:Orange);Dot("WizardDot1",foundD?Green:Orange);
                Set("WizardState0",!has?L.Key("FindingHapp"):!foundH?L.Key("NoHapp"):view.Test.Ready?"SOCKS5  ·  127.0.0.1:"+view.Test.Port:L.Key("FoundHapp"));
                Set("WizardState1",!has?L.Key("FindingDiscord"):!foundD?L.Key("NoStable"):L.Key("DiscordWindows")+view.Version);
                Set("WizardNote0",foundH?view.Test.Ready?L.Key("SocksOnStart"):view.Options.BrokenPort?L.Key("PortConflictFound"):L.Key("ActiveProfile"):L.Key("OpenInstallHapp"));
                Set("WizardNote1",!foundD?L.Key("InstallDesktop"):!view.Files.Known?L.Key("FileConflict"):view.Matches?L.Key("ModulesReady"):view.Files.Empty?L.Key("ModulesPlanned"):L.Key("RestorePlanned"));
                Btn("SetupBtn").Content=L.Render(foundH && foundD?L.Key("SetupStart"):L.Key("Rescan"));
                Btn("SetupBtn").IsEnabled=!busy && (has || failed);
            }
            if(!has)
            {
                if(failed)
                {
                    Card("Happ",L.Key("NoData"),L.Key("CheckFailed"),Orange);
                    Card("Proxy",L.Key("NoData"),L.Key("CheckFailed"),Orange);
                    Card("Discord",L.Key("NoData"),L.Key("CheckFailed"),Orange);
                    Set("Latency","—");Set("TcpCount","—");Set("UdpCount","—");
                }
                return;
            }
            var p=view.Test;
            bool running=view.Running;
            string endpoint=p.Socks?"127.0.0.1:"+p.Port:L.Key("FindingPort");
            Card("Happ",p.Socks?L.Key("Connected"):view.HappOpen?L.Key("Open"):view.Happ!=null?L.Key("NotRunning"):L.Key("NotFound"),
                p.Socks?endpoint:view.HappOpen?L.Key("WaitingProxy"):view.Happ!=null?L.Key("CanStart"):L.Key("InstallClient"),p.Socks?Green:Orange);
            Card("Proxy",Blocked?L.Key("Unconfirmed"):ValidRoute(view)?L.Key("Verified"):p.Ready?L.Key("SocksReady"):p.Socks?L.Key("TcpOnly"):L.Key("Offline"),
                Blocked?OfferServer?L.Key("SwitchHint"):L.Key("OpenDiagnostics"):ValidRoute(view)?report.Provider+"  ·  "+report.UdpMs.ToString("0")+L.Key("Ms"):
                p.Ready?L.Key("LocalUdp"):p.Error.Length>0?p.Error:L.Key("AwaitHapp"),Blocked?Orange:ValidRoute(view)?Green:p.Ready?Purple:Orange);
            Text("ProxyState").ToolTip=L.Render(view.Options.Info(p));
            Card("Discord",view.Loaded?L.Key("ModuleActive"):running?L.Key("Running"):view.Discord!=null?L.Key("NotRunning"):L.Key("NotFound"),
                view.Discord!=null?L.Key("Version")+view.Version:L.Key("StableNeeded"),view.Loaded?Green:running?Orange:Neutral);
            Text("HappState").ToolTip=view.Happ;
            Text("DiscordState").ToolTip=view.Discord;
            Set("FilesState",view.Files==null?L.Key("NoDiscord"):!view.Files.Known?L.Key("ConflictDetected"):
                view.Files.Full?L.Key("InstalledPort")+view.Files.Port:view.Files.Empty?L.Key("NotInstalled"):L.Key("Incomplete"));
            Set("Latency",p.Ready?History.Delay(p.Ms)+L.Key("Ms"):L.Key("NoLatency"));
            Set("Mean",history.Success==0?"—":History.Delay(history.Sum/history.Success)+L.Key("Ms"));
            Set("Checks",history.Total==0?"—":history.Success+" / "+history.Total);
            Set("TcpCount",running?view.Tcp.ToString():"—");
            Text("TcpCount").ToolTip=L.Render(L.Key("SocksCount")+view.SocksTcp);
            Set("UdpCount",running?view.UdpSockets.ToString():"—");
            DrawPlot(); RenderTests();
        }

        void DrawPlot()
        {
            var plot=Get<Image>("Plot");
            var box=Get<Grid>("PlotBox");
            if(box.ActualWidth<72 || box.ActualHeight<32) return;
            double top;
            plot.Source=Artwork.Plot(history.Series,box.ActualWidth-49,box.ActualHeight-22,light,out top);
            Set("TopTick",top.ToString("0.#")); Set("MidTick",(top*.5).ToString("0.#"));
            Set("ChartStart",history.Total<=60?L.Key("SessionStart"):L.Key("LastChecks"));
            Active("PlotInfo",history.Series.Count<2);
            Set("PlotInfo",history.Total==0?L.Key("WaitingProxy"):L.Key("Collecting"));
        }

        void CheckLine(int n,string body,string mark,string color)
        {
            Set("TestLine"+n,body); Text("TestLine"+n).ToolTip=L.Render(body);
            Set("TestValue"+n,mark); Tint("TestValue"+n,color);Dot("TestDot"+n,color);
        }
        void Result(int n,string s,bool ok)
        {
            if(report!=null) CheckLine(n,s,ok?L.Key("Success"):L.Key("Review"),ok?Green:Orange);
            else CheckLine(n,checking?L.Key("CheckingNow"):L.Key("RunNetwork"),checking?L.Key("Checking"):L.Key("NoData"),checking?Purple:Neutral);
        }

        void RenderTests()
        {
            var p=view.Test;
            CheckLine(0,view.Files==null?L.Key("ClientMissing"):!view.Files.Known?view.Files.Problem:
                !view.Files.Full?L.Key("FixFiles"):!view.Matches?L.Key("AwaitPort")+view.Files.Port:
                view.Loaded?L.Key("FilesLoaded"):L.Key("FilesWaiting"),
                view.Ready?L.Key("Active"):view.Matches?L.Key("Ready"):L.Key("Review"),view.Ready?Green:Orange);
            CheckLine(1,view.Options.Info(p),p.Ready?L.Key("Available"):L.Key("Offline"),p.Ready?Green:Orange);
            var d=report??new Diagnostic();
            Result(2,d.DnsInfo,d.Dns); Result(3,d.TlsInfo,d.Tls); Result(4,d.UdpInfo,d.Stun);
            Set("LastTest",report==null?"":L.Key("TestedAt")+report.Time.ToString("HH:mm:ss"));
        }

        internal void Log(string text)
        {
            string stamp=DateTime.Now.ToString("HH:mm:ss");
            lines.Insert(0,new Entry{Stamp=stamp,Message=text});
            AddRow(stamp,text);
            if(lines.Count>80){lines.RemoveAt(80);Get<StackPanel>("LogItems").Children.RemoveAt(80);}
        }
        void AddRow(string stamp,string text)
        {
            var row=new Grid{Margin=new Thickness(0,2,0,4)};
            row.Children.Add(new TextBlock{Text=stamp,Foreground=Artwork.Ink(Neutral),FontSize=12,FontFamily=new FontFamily("Consolas")});
            row.Children.Add(new TextBlock{Text=L.Render(text),Foreground=(Brush)Window.Resources["Brush.LogText"],FontSize=13,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(80,0,16,0)});
            var stack=Get<StackPanel>("LogItems");
            stack.Children.Insert(0,row);
        }
        internal string ReportText()
        {
            var b=new StringBuilder("VoxBridge 1.4.0  ·  "+DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss")+"\r\n");
            if(view!=null)
            {
                b.AppendLine("Discord "+channel.Label+" "+view.Version+"  ·  "+Summary(Status(view)));
                b.AppendLine(Text("EnvironmentInfo").Text);
                b.AppendLine(Text("AdviceTitle").Text+"  ·  "+Text("AdviceDetail").Text);
            }
            foreach(string k in new[]{"HappState","HappNote","ProxyState","DiscordState","Latency","Checks","Mean","TcpCount","UdpCount"})
            {
                string name=k=="TcpCount"?L.Key("TcpHapp"):k=="UdpCount"?L.Key("DiscordSockets"):k=="Mean"?L.Key("Mean"):
                    k=="Latency"?L.Key("Latency"):k=="Checks"?L.Key("PassedChecks"):k=="HappState"?"Happ":k=="HappNote"?L.Key("Proxy"):k=="ProxyState"?"SOCKS5":"Discord";
                b.AppendLine(name+"  "+Text(k).Text);
            }
            b.AppendLine(Text("LastTest").Text);
            for(int i=0;i<5;i++) b.AppendLine(Text("TestLine"+i).Text+"  ·  "+Text("TestValue"+i).Text);
            foreach(var entry in lines.Take(14)) b.AppendLine(entry.Stamp+"  "+entry.Message);
            return L.Render(b.ToString()).Replace(Clients.Local,"%LOCALAPPDATA%").Replace(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"%USERPROFILE%");
        }
        void CopyReport()
        {
            try {Clipboard.SetText(ReportText());Toast(L.Key("Copied"));}
            catch {Toast(L.Key("ClipboardBusy"));}
        }
    }
}
