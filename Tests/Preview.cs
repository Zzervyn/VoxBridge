using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VoxBridge
{
    internal static partial class Checks
    {
        static void Render(string[] args)
        {
            var app=new Application();
            long now=DateTime.UtcNow.Ticks;
            Assert(!Interface.CheckDue("off",null,now) && Interface.CheckDue("check",null,now) &&
                !Interface.CheckDue("auto",(now-1).ToString(),now) &&
                Interface.CheckDue("auto",(now-TimeSpan.TicksPerDay).ToString(),now) &&
                Interface.CheckDue("check",(now+1).ToString(),now),"Daily update limit and clock changes");
            var ui=new Interface(false);
            bool light=args.Contains("--light");
            if(light) ui.Click("ThemeBtn");
            var view=ui.Get<Border>("Outer");
            var dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"previews",L.Code+(light?"-light":""));
            Directory.CreateDirectory(dir);
            var s=new Snapshot{
                Discord=@"C:\Demo\Discord\app-1.0.9000\Discord.exe",Happ=@"C:\Demo\Happ\Happ.exe",
                Test=new Probe{Socks=true,Udp=true,Port=10808,Ms=1.2},HappOpen=true,Files=Layout.Preferred(10808),
                Processes=5,Inspected=true,Loaded=true,LargeWindow=true,Tcp=14,SocksTcp=12,UdpSockets=2};
            foreach(double delay in new[]{1.2,1.3,1.1,1.4,1.2,2.1,2.4,1.8,1.3,1.6,1.5,1.8,1.4,1.3,1.2,1.5,1.1,1.4})
            {
                s.Test.Ms=delay;
                ui.Accept(s);
            }
            ui.TestPreview(new Diagnostic{Port=10808,Time=DateTime.Now,Dns=true,Tls=true,Stun=true,Provider="Cloudflare",UdpMs=42,
                DnsInfo=L.Key("Ipv4Ok"),TlsInfo=L.Key("TlsHapp")+"98"+L.Key("Ms"),
                UdpInfo=L.Key("StunHapp")+"Cloudflare  ·  42"+L.Key("Ms")});
            int[] sizes=args.Contains("--small")?new[]{792,618}:new[]{914,704};
            var size=new Size(sizes[0],sizes[1]);
            Action<string> save=name=>{
                view.Measure(size);view.Arrange(new Rect(size));view.UpdateLayout();
                ui.RefreshPreview();view.Measure(size);view.Arrange(new Rect(size));view.UpdateLayout();
                var result=new RenderTargetBitmap(sizes[0],sizes[1],96,96,PixelFormats.Pbgra32);
                result.Render(view);
                var encoder=new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(result));
                using(var fs=File.Create(Path.Combine(dir,name+(args.Contains("--small")?"-sm":"")+".png"))) encoder.Save(fs);
            };
            save("main");
            ui.Click("LanguageBtn");save("language");
            ui.Click("Choose"+L.Code);
            ui.CheckLanguages();
            ui.CheckTheme(light);
            ui.CheckDialog();
            var original=ui.ReportForCheck();
            ui.ShowFailure(s);save("udp-failed");
            ui.Get<RadioButton>("TestsTab").IsChecked=true;save("udp-results");
            ui.Get<RadioButton>("OverviewTab").IsChecked=true;
            ui.ResetPreview(original);
            ui.ShowWizard(true);save("welcome");ui.ShowWizard(false);
            ui.Get<RadioButton>("TestsTab").IsChecked=true;save("tests");
            s.Context=new NetworkContext{Proxy=true,RouteShift=true};
            ui.TestPreview(new Diagnostic{Port=10808,Time=DateTime.Now,Dns=true,Tls=false,Stun=true,Provider="Cloudflare",UdpMs=42,
                DnsInfo=L.Key("Ipv4Ok"),TlsInfo=L.Key("DiagTls"),UdpInfo=L.Key("StunHapp")+"Cloudflare  ·  42"+L.Key("Ms")});
            save("route-conflict");
            Assert(ui.Get<Button>("FixBtn").Content.ToString()==L.Text("ReviewProxy") && ui.ReportText().Contains("RouteShift"),
                "Proxy review action and redacted network context");
            s.Context=new NetworkContext();
            ui.ResetPreview(original);
            ui.Get<RadioButton>("OptionsTab").IsChecked=true;save("settings");
            ui.Click("UpdatesBtn");save("updates");ui.Click("PanelBack");
            ui.Click("OptionsChannel");save("channels");ui.Click("PanelBack");
            ui.CheckUpdateControls();
            ui.Get<RadioButton>("OverviewTab").IsChecked=true;
            s.Processes=5; s.Inspected=true;s.Files=Layout.Preferred(s.Test.Ready?s.Test.Port:10808);s.Loaded=true;
            ui.Accept(s);save("ready-layout");
            s.Test=new Probe();s.Loaded=false;s.HappOpen=false;
            ui.Accept(s);save("disconnected");
            ui.ShowWaiting(s);save("reconnect");
            ui.Click("MainAction");
            s.Processes=5;
            s.Test=new Probe{Socks=true,Udp=true,Port=22080,Ms=1};
            ui.Accept(s);save("restart");
            Assert(!ui.ReportText().Contains(Clients.Local),"Report redaction");
            ui.CheckClientChoice();
            ui.Window.Close();app.Shutdown();
        }
    }

    internal sealed partial class Interface
    {
        internal void Click(string name){Btn(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
        internal void CheckUpdateControls()
        {
            Click("UpdatesBtn");
            var daily=Get<CheckBox>("DailySwitch");
            var install=Get<CheckBox>("InstallSwitch");
            Checks.Verify(daily.IsChecked==true && install.IsChecked==false && !Btn("RestoreBuild").IsEnabled,
                "Check only by default and do not offer rollback without a backup");
            daily.IsChecked=false;
            daily.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Checks.Verify(mode=="off" && !install.IsEnabled,"Turning off update checks disables auto-install");
            daily.IsChecked=true;
            daily.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            install.IsChecked=true;
            install.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Checks.Verify(mode=="auto" && install.IsChecked==true,"Opt in to automatic updates");
            Click("PanelBack");
        }
        internal void CheckClientChoice()
        {
            Click("CardChannel");
            Click("PickPTB");
            Checks.Verify(channel==DiscordChannel.Ptb && view==null && report==null && history.Total==0 && onboarding && lines.Count==0,
                "Channel change resets samples, messages and checks");
            Click("WizardChannel");
            Click("PickCanary");
            Checks.Verify(channel==DiscordChannel.Canary && Btn("WizardChannel").Content.ToString().Contains("Canary"),
                "Canary in first-run wizard");
        }
        internal void CheckDialog()
        {
            var dialog=CreateDialog(L.Key("RemoveTitle"),L.Key("RemoveBody")+L.Key("CallNotice"));
            var box=(StackPanel)dialog.Content;
            var row=(StackPanel)box.Children[1];
            var cancel=(Button)row.Children[0];
            var accept=(Button)row.Children[1];
            box.Measure(new Size(460,400));box.Arrange(new Rect(0,0,460,400));box.UpdateLayout();
            Checks.Verify(dialog.Title==L.Text("RemoveTitle") && ((TextBlock)box.Children[0]).Text.Contains(L.Text("CallNotice")) &&
                accept.Content.ToString()==L.Text("Continue") && cancel.Content.ToString()==L.Text("Cancel") &&
                !accept.IsDefault && cancel.IsCancel,"Localized confirmation with safe default");
            Checks.Verify(accept.Background==Window.Resources["Brush.Primary"] && cancel.Foreground==Window.Resources["Brush.ButtonText"],
                "Confirmation follows current theme");
            dialog.Close();
        }
        internal void CheckTheme(bool expected)
        {
            var code=L.Code;
            var saved=report;
            int samples=history.Total;
            var canvas=(SolidColorBrush)Window.Background;
            Checks.Verify(expected==light && (canvas.Color.R>128)==light,"Initial window palette");
            Click("ThemeBtn");
            Checks.Verify(light!=expected && Window.Background!=canvas && L.Code==code &&
                report==saved && samples==history.Total,"Theme updates without losing language, samples or report");
            Click("ThemeBtn");
            Checks.Verify(expected==light && Btn("ThemeBtn").ToolTip.ToString()==L.Text(light?"UseDark":"UseLight"),
                "Theme toggle and localized tooltip");
        }
        internal void CheckLanguages()
        {
            string original=L.Code;
            var saved=report;
            int samples=history.Total;
            bool? repair=Get<CheckBox>("WizardRepair").IsChecked;
            var cache=new CleanResult{Bytes=1536,Files=3};
            string cleared=cache.Summary;
            ShowWizard(true);
            foreach(string code in L.Codes.Concat(new[]{original}))
            {
                Click("LanguageBtn");
                Checks.Verify(Get<Border>("LanguageMenu").Visibility==Visibility.Visible,"Language picker opens");
                Click("Choose"+code);
                Checks.Verify(L.Code==code && Text("LanguageCode").Text==code.ToUpperInvariant() &&
                    Get<Border>("LanguageMenu").Visibility==Visibility.Collapsed,"Language selected "+code);
                Checks.Verify(Get<RadioButton>("TestsTab").Content.ToString()==L.Text("Diagnostics") &&
                    Btn("CopyBtn").Content.ToString()==L.Text("CopyReport") &&
                    Btn("SetupBtn").Content.ToString()==L.Text("SetupStart"),"Localized controls "+code);
                Checks.Verify(Btn("MinBtn").ToolTip.ToString()==L.Text("Minimize") &&
                    System.Windows.Automation.AutomationProperties.GetName(Get<CheckBox>("AutoSwitch"))==L.Text("AutoLaunch"),
                    "Tooltips and accessible names "+code);
                Checks.Verify(L.Render(cleared).Contains((code=="en"?"1.5":"1,5")+L.Text("Kb")),
                    "Stored cache sizes use selected language "+code);
                var output=ReportText();
                Checks.Verify(output.Contains(L.Text("Confirmed")) && output.Contains(L.Text("StunHapp")) &&
                    output.Contains(L.Text("Ipv4Ok")) && !output.Contains("\u001e") && !output.Contains("\u001f"),
                    "Re-render existing log and results "+code);
                Checks.Verify(history.Total==samples && saved==report && onboarding &&
                    Get<CheckBox>("WizardRepair").IsChecked==repair,"Language switch preserves state "+code);
            }
            ShowWizard(false);
        }
        internal void ShowWaiting(Snapshot state)
        {
            stopped=new Snapshot{Discord=state.Discord,Files=state.Files,Processes=5};
            state.Processes=0;
            Accept(DeferRestart(state));
            Paint();
            Checks.Verify(Text("ActionLabel").Text==L.Text("CancelRestart") && Btn("MainAction").IsEnabled,
                "Pending restart offers cancellation");
        }
        internal void RefreshPreview(){Paint();DrawPlot();}
        internal void ShowWizard(bool show){onboarding=show;Active("Welcome",show);Active("Tabs",!show);Paint();}
        internal Diagnostic ReportForCheck(){return report;}
        internal void ResetPreview(Diagnostic d){report=d;}
        internal void ShowFailure(Snapshot s)
        {
            report=new Diagnostic{Route=s.Route,Time=DateTime.Now,Dns=true,Tls=true,Port=s.Test.Port,
                DnsInfo=L.Key("Ipv4Ok"),TlsInfo=L.Key("TlsHapp")+"98"+L.Key("Ms"),
                UdpInfo=L.Key("SwitchUdp"),First=Datagram.NoReply,Second=Datagram.NoReply};
        }
        internal void TestPreview(Diagnostic d){d.Route=view.Route;report=d;Log(d.Ok?L.Key("Confirmed"):L.Key("NetworkIssues"));}
    }
}
