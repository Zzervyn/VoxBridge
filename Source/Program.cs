using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Collections.Generic;

namespace VoxBridge
{
    internal static class Program
    {
        [STAThread]
        internal static void Main(string[] args)
        {
            if(args.Length==1 && args[0]=="--verify-update")
            {
                Environment.ExitCode=1;
                try
                {
                    L.Select(L.SavedLanguage());
                    var probe=new Application();
                    var window=new Interface(false).Window;
                    window.Measure(new Size(916,706));
                    window.Close();
                    probe.Shutdown();
                    Environment.ExitCode=0;
                }
                catch(Exception){Environment.ExitCode=1;}
                return;
            }
            bool first;
            using(var owner=new Mutex(true,@"Local\VoxBridge.Desktop.1",out first))
            using(var show=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\VoxBridge.Show.1"))
            {
                if(!first){show.Set();return;}
                try
                {
                    L.Select(L.SavedLanguage());
                    var app=new Application();
                    var ui=new Interface(true);
                    ui.monitorOnly=args.Contains("--monitor");
                    var handle=ThreadPool.RegisterWaitForSingleObject(show,delegate {
                        app.Dispatcher.BeginInvoke(new Action(ui.Restore));
                    },null,Timeout.Infinite,false);
                    try
                    {
                        ui.Window.ContentRendered+=delegate {ui.Start();};
                        app.Run(ui.Window);
                    }
                    finally {handle.Unregister(null);}
                }
                catch(Exception e)
                {
                    MessageBox.Show(L.Text("AppFailed")+"(0x"+e.GetBaseException().HResult.ToString("X8")+")","VoxBridge",MessageBoxButton.OK,MessageBoxImage.Error);
                }
                finally{owner.ReleaseMutex();}
            }
        }
    }

    internal sealed partial class Interface
    {
        internal readonly Window Window;
        readonly bool live;
        DiscordChannel channel=DiscordChannel.Stable;
        Preferences prefs;
        History history=new History();
        sealed class Entry {internal string Stamp, Message;}
        readonly List<Entry> lines=new List<Entry>();
        readonly DispatcherTimer timer=new DispatcherTimer();
        readonly DispatcherTimer notice=new DispatcherTimer();
        bool onboarding,firstRun;
        int exitIn;
        bool launching;
        bool cancelWatch;
        Snapshot view;
        Diagnostic report;
        bool started,closing,busy,checking,monitoring,waiting,writing,initSettings;
        internal bool monitorOnly;
        bool countdown,postponed;
        int hint;
        string error="",busyText=L.Key("Discover");
        string previousStage="";
        DateTime lastSample;
        internal T Get<T>(string name) where T:class {return (T)Window.FindName(name);}
        TextBlock Text(string name) {return Get<TextBlock>(name);}
        Button Btn(string name){return Get<Button>(name);}
        void Set(string name,string text){Text(name).Text=L.Render(text);}
        void Active(string name,bool value){Get<UIElement>(name).Visibility=value?Visibility.Visible:Visibility.Collapsed;}
        void Tint(string name,string color){Text(name).Foreground=Artwork.Ink(color);}
        void Dot(string name,string color){Get<System.Windows.Shapes.Ellipse>(name).Fill=Artwork.Ink(color);}
        void Hook(string name,Action action){Btn(name).Click+=delegate {action();};}

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);

        internal Interface(bool production)
        {
            live=production;
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Layout.xaml"))
                Window=(Window)XamlReader.Load(stream);
            using(var icon=Assembly.GetExecutingAssembly().GetManifestResourceStream("VoxBridge.ico"))
            {
                var decoder=new IconBitmapDecoder(icon,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                Window.Icon=decoder.Frames.OrderBy(f=>Math.Abs(f.PixelWidth-64)).First();
                Get<Image>("Logo").Source=Window.Icon;
            }
            BindTheme();
            if(live) channel=DiscordChannel.Load();
            try {prefs=live?Preferences.Load(channel):new Preferences();}
            catch {prefs=new Preferences(channel){Auto=false,Repair=false,ExitAfterStart=false}; error=L.Key("PrefsFailed");}
            Window.SourceInitialized+=delegate
            {
                int corner=2;
                try {DwmSetWindowAttribute(new WindowInteropHelper(Window).Handle,33,ref corner,4);} catch {}
            };
            var screen=SystemParameters.WorkArea;
            Window.MaxHeight=Math.Max(500,screen.Height);
            Window.MaxWidth=Math.Max(720,screen.Width);
            if(screen.Height<640) {Window.MinHeight=Math.Max(480,screen.Height-12); Window.Height=Window.MinHeight;}
            if(screen.Width<810) {Window.MinWidth=Math.Max(680,screen.Width-12); Window.Width=Window.MinWidth;}
            if(Window.Height>screen.Height) Window.Height=screen.Height;
            if(Window.Width>screen.Width) Window.Width=screen.Width;

            Get<RadioButton>("OverviewTab").Checked+=delegate {Page(0);};
            Get<RadioButton>("TestsTab").Checked+=delegate {Page(1);};
            Get<RadioButton>("OptionsTab").Checked+=delegate {Page(2);};
            Hook("SetupBtn",AcceptSetup);
            Hook("SkipBtn",delegate {onboarding=false; Active("Welcome",false);Active("Tabs",true);});
            Hook("MinBtn",()=>Window.WindowState=WindowState.Minimized);
            Hook("MaxBtn",()=>Window.WindowState=Window.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized);
            Hook("CloseBtn",Window.Close);
            Hook("MainAction",delegate {if(exitIn>0){CancelExit();return;} if(launching){cancelWatch=true;return;} if(countdown) {postponed=true;return;} Primary();});
            Hook("HappBtn",()=>Run(OfferServer && !RestartPending?(resumePair?Job.Start:Job.Test):Job.OpenHapp));
            Hook("ServerBtn",()=>Run(Job.OpenHapp));
            Hook("TestBtn",()=>Run(RestartPending?Job.Start:Job.Test));
            Hook("CopyBtn",CopyReport);
            Hook("UndoBtn",()=>Change(true));
            Hook("RemoveBtn",()=>Change(false));
            Hook("CleanBtn",delegate {
                if(Confirm(L.Key("ClearTitle"),L.Key("ClearBody")))
                    Run(Job.Clean);
            });
            BindTools();
            BindLanguage();
            BindSwitches();
            foreach(string k in new[]{"Auto","Repair","Exit"})
                Get<CheckBox>(k+"Switch").Click+=SaveOption;
            Get<Grid>("PlotBox").SizeChanged+=delegate {DrawPlot();};
            Window.SizeChanged+=delegate {
                var scale=Math.Min(1,Math.Min(Window.ActualHeight/619.0,Window.ActualWidth/793.0));
                if(scale<=0) return;
                var page=Get<Grid>("Page");
                if(Math.Abs(page.LayoutTransform.Value.M11-scale)>.001)
                    page.LayoutTransform=scale>=1?Transform.Identity:new ScaleTransform(scale,scale);
            };

            Window.StateChanged+=delegate {
                if(!live) return;
                bool max=Window.WindowState==WindowState.Maximized;
                Btn("MaxBtn").Content=max?"\uE923":"\uE922";
                Get<Border>("Outer").Padding=max?new Thickness(7):new Thickness(0);
            };
            Window.Closing+=(sender,e)=>{
                if(writing || installing) {e.Cancel=true; Toast(L.Key("Finishing")); return;}
                closing=true; timer.Stop();notice.Stop();
            };
            timer.Interval=TimeSpan.FromSeconds(1);
            timer.Tick+=delegate {
                if(installing || panelOpen || openingPanel) return;
                if(TryAutoInstall()) return;
                Set("Session",L.Key("Session")+History.Duration(DateTime.Now-history.Since));
                if(exitIn>0)
                {
                    if(--exitIn<=0){Window.Close();return;}
                    Paint();return;
                }
                if(!busy && !monitoring && (DateTime.UtcNow-lastSample).TotalSeconds>=(waiting || RestartPending || Blocked || candidateRoute.Length>0?3:5))
                    Run(Job.Refresh);
            };
            notice.Interval=TimeSpan.FromSeconds(5);
            notice.Tick+=delegate {notice.Stop();Active("Toast",false);};
        }

        internal void Start()
        {
            if(started || !live) return;
            started=true;
            onboarding=!prefs.Done && !monitorOnly;
            Active("Welcome",onboarding); Active("Tabs",!onboarding);
            if(monitorOnly) Log(L.Key("MonitorOnly"));
            timer.Start();
            if(!onboarding && !monitorOnly) CheckAtLaunch();
            Run(!onboarding && prefs.Auto && !monitorOnly?Job.Start:Job.Refresh);
        }

        void AcceptSetup()
        {
            if(view==null || view.Happ==null || view.Discord==null)
            {
                Run(Job.Refresh);return;
            }
            firstRun=true;
            onboarding=false;
            Active("Welcome",false);Active("Tabs",true);
            prefs.Auto=true;
            prefs.Repair=Get<CheckBox>("WizardRepair").IsChecked==true;
            prefs.ExitAfterStart=Get<CheckBox>("WizardExit").IsChecked==true;
            BindSwitches();
            Run(Job.Start);
        }

        void CancelExit()
        {
            if(exitIn<=0) return;
            exitIn=0;
            Paint();
        }

        internal void Restore()
        {
            if(closing) return;
            CancelExit();
            Window.WindowState=WindowState.Normal; Window.Show(); Window.Activate();
            lastSample=DateTime.MinValue;
        }

        void BindSwitches()
        {
            initSettings=true;
            Get<CheckBox>("AutoSwitch").IsChecked=prefs.Auto;
            Get<CheckBox>("RepairSwitch").IsChecked=prefs.Repair;
            Get<CheckBox>("ExitSwitch").IsChecked=prefs.ExitAfterStart;
            Get<CheckBox>("WizardRepair").IsChecked=prefs.Repair;
            Get<CheckBox>("WizardExit").IsChecked=prefs.ExitAfterStart;
            initSettings=false;
        }

        void SaveOption(object sender,RoutedEventArgs e)
        {
            if(!live || initSettings) return;
            bool oldAuto=prefs.Auto,oldRepair=prefs.Repair,oldExit=prefs.ExitAfterStart;
            try
            {
                prefs.Auto=Get<CheckBox>("AutoSwitch").IsChecked==true;
                prefs.Repair=Get<CheckBox>("RepairSwitch").IsChecked==true;
                prefs.ExitAfterStart=Get<CheckBox>("ExitSwitch").IsChecked==true;
                prefs.Save();
                if(!prefs.Auto)
                {
                    if(RestartPending) CancelRestart(L.Key("ResumeCancelled"));
                    waiting=false;resumePair=false;
                }
                Toast(L.Key("Saved"));
            }
            catch {prefs.Auto=oldAuto;prefs.Repair=oldRepair;prefs.ExitAfterStart=oldExit; BindSwitches(); Toast(L.Key("SaveFailed"));}
        }

        void Page(int id)
        {
            CancelExit();
            Active("Overview",id==0); Active("Diagnostics",id==1); Active("Options",id==2);
            Active("Toast",false);
            if(id==0) DrawPlot();
        }
        void Toast(string message)
        {
            notice.Stop();toastMessage=message;Set("ToastText",message);Active("Toast",true);
            if(live) notice.Start();
        }
    }
}
