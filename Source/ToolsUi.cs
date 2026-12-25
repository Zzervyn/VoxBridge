using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Threading.Tasks;

namespace VoxBridge
{
    internal sealed partial class Interface
    {
        bool panelOpen,openingPanel,updatesPage;
        readonly bool[] available=new bool[DiscordChannel.All.Length];
        bool CanSwitch {get{return !busy && !writing && !RestartPending && !installing;}}

        void BindTools()
        {
            foreach(string name in new[]{"CardChannel","WizardChannel","OptionsChannel"})
                Hook(name,()=>OpenTools(false));
            foreach(var item in DiscordChannel.All)
                Hook("Pick"+item.Label,()=>SelectClient(item));
            Hook("UpdatesBtn",()=>OpenTools(true));
            Hook("PanelBack",CloseTools);
            Hook("FixBtn",ApplyFix);
            BindUpdates();
            Window.PreviewKeyDown+=(sender,e)=>{
                if(e.Key==Key.Escape && panelOpen && !installing && Get<Border>("LanguageMenu").Visibility!=Visibility.Visible)
                {
                    CloseTools();
                    e.Handled=true;
                }
            };
        }
        async void OpenTools(bool updates)
        {
            if(openingPanel || panelOpen || !CanSwitch || closing) return;
            CancelExit();
            openingPanel=true;
            try
            {
                while(monitoring && !closing) await Task.Delay(50);
                if(!CanSwitch || closing) return;
                updatesPage=updates;
                panelOpen=true;
                if(updates) ReadPrevious();
                else
                {
                    for(int i=0;i<available.Length;i++)
                        available[i]=!live || DiscordChannel.All[i].Installed();
                }
                PanelVisible(true);
                PaintTools();
                Btn("PanelBack").Focus();
            }
            finally {openingPanel=false;}
        }
        void PanelVisible(bool show)
        {
            foreach(string name in new[]{"Overview","Diagnostics","Options","Welcome","Tabs"})
                Get<UIElement>(name).IsEnabled=!show;
            Active("Toast",false);
            Active("ToolsPanel",show);
            Active("UpdatePage",show && updatesPage);
            Active("ChannelPage",show && !updatesPage);
        }
        void CloseTools()
        {
            if(!panelOpen || installing) return;
            panelOpen=false;
            PanelVisible(false);
            lastSample=DateTime.MinValue;
        }
        void SelectClient(DiscordChannel selected)
        {
            if(!panelOpen || updatesPage || !CanSwitch || monitoring || closing) return;
            if(channel==selected){CloseTools();return;}
            try
            {
                var next=live?Preferences.Load(selected):new Preferences();
                if(live)
                {
                    if(!selected.Installed()){Toast(L.Key("InstallDiscord"));return;}
                    Appearance.Save(DiscordChannel.Selection,selected.Label);
                }
                channel=selected;
                prefs=next;
            }
            catch(Exception){Toast(L.Key("SaveFailed"));return;}
            CloseTools();
            ClearFollow();
            history=new History();
            lines.Clear();
            Get<StackPanel>("LogItems").Children.Clear();
            hint=0;
            waiting=firstRun=startedDiscord=verifiedThisRun=cancelWatch=postponed=false;
            previousStage=error=startupProblem="";
            report=null;
            view=null;
            onboarding=!prefs.Done && !monitorOnly;
            BindSwitches();
            Active("Welcome",onboarding);
            Active("Tabs",!onboarding);
            Get<RadioButton>("OverviewTab").IsChecked=true;
            foreach(string name in new[]{"Happ","Discord","Proxy"}) Card(name,L.Key("CheckPending"),L.Key("SearchApp"),Neutral);
            Text("DiscordState").ToolTip=Text("HappState").ToolTip=Text("ProxyState").ToolTip=null;
            foreach(string name in new[]{"Latency","Checks","Mean","TcpCount","UdpCount","FilesState"}) Set(name,"—");
            Set("Session",L.Key("SessionZero"));Set("LastTest","");
            for(int i=0;i<5;i++) CheckLine(i,L.Key("Pending"),"—",Neutral);
            DrawPlot();Paint();
            Run(Job.Refresh);
        }
        void PaintTools()
        {
            foreach(string name in new[]{"CardChannel","WizardChannel","OptionsChannel"})
            {
                Btn(name).Content="Discord "+channel.Label+"  ▾";
                Btn(name).IsEnabled=CanSwitch;
            }
            Btn("UpdatesBtn").IsEnabled=CanSwitch;
            PaintUpdates();
            if(!panelOpen) return;
            Set("PanelTitle",L.Key(updatesPage?"AppUpdates":"ChooseClient"));
            if(updatesPage) return;
            for(int i=0;i<available.Length;i++)
            {
                var c=DiscordChannel.All[i];
                bool selected=c==channel;
                Btn("Pick"+c.Label).IsEnabled=available[i] || selected;
                Btn("Pick"+c.Label).Background=(System.Windows.Media.Brush)Window.Resources[selected?"Brush.Selected":"Brush.Button"];
                Set("State"+c.Label,!available[i]?L.Key("NotFound"):selected?L.Key("SelectedClient"):L.Key("Available"));
                Tint("State"+c.Label,!available[i]?Neutral:selected?Purple:Green);
            }
        }

        Advice Diagnosis()
        {
            return Advice.For(view,report,view!=null && live && Backup.Pending(view.Discord),startupProblem.Length!=0);
        }
        void PaintAdvice()
        {
            var a=Diagnosis();
            string title=L.Key(a.Key);
            Set("AdviceTitle",busy?L.Key("CheckingNow"):title);
            Tint("AdviceTitle",busy || a.Key=="DiagUntested"?Purple:a.Key=="DiagReady"?Green:Orange);
            Set("AdviceDetail",busy?busyText:a.Detail);
            Set("EnvironmentInfo",view==null?"":view.Context.Summary);
            Text("EnvironmentInfo").ToolTip=Text("EnvironmentInfo").Text;
            string label;
            switch(a.Action)
            {
                case Fix.Choose: label="ChooseClient";break;
                case Fix.Undo: label="Undo";break;
                case Fix.Settings: label="OpenSettings";break;
                case Fix.Happ: label="OpenHapp";break;
                case Fix.Connect: label=a.Key=="DiagPort" || a.Key=="PortConflict"?"FixPort":"ConnectHapp";break;
                case Fix.Start: label=a.Key=="SetupDiscord"?"SetupStart":a.Key=="DiagStartup"?"RetryStartup":"StartDiscord";break;
                case Fix.Restart: label="RestartDiscord";break;
                case Fix.Proxy: label="ReviewProxy";break;
                case Fix.Vpn: label="ReviewVpn";break;
                case Fix.Network: label="ReviewNetwork";break;
                case Fix.Test: label="CheckAgain";break;
                default: label="Rescan";break;
            }
            Btn("FixBtn").Content=L.Text(label);
            Active("FixBtn",!busy && !RestartPending && !(OfferServer && a.Key=="DiagServer") && a.Action!=Fix.Test);
        }
        void ApplyFix()
        {
            if(!live || busy || panelOpen || closing || RestartPending) return;
            var a=Diagnosis();
            switch(a.Action)
            {
                case Fix.Choose: OpenTools(false);break;
                case Fix.Undo: Change(true);break;
                case Fix.Settings: Get<RadioButton>("OptionsTab").IsChecked=true;break;
                case Fix.Happ: Run(Job.OpenHapp);break;
                case Fix.Connect: Run(Job.Prepare);break;
                case Fix.Start: Run(Job.Start);break;
                case Fix.Restart:
                    if(Confirm(L.Key("RestartTitle"),L.Key("RestartBody"))) Run(Job.Restart);
                    break;
                case Fix.Proxy:
                case Fix.Vpn:
                case Fix.Network:
                    try
                    {
                        string page=a.Action==Fix.Proxy?"network-proxy":a.Action==Fix.Vpn?"network-vpn":"network-status";
                        using(Process.Start(new ProcessStartInfo("ms-settings:"+page){UseShellExecute=true})){}
                    }
                    catch(Exception){Toast(L.Key("WindowsSettingsFailed"));}
                    break;
                case Fix.Test: Run(Job.Test);break;
                default: Run(Job.Refresh);break;
            }
        }
    }
}
