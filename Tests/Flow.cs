// Test-only substitutes for the UI's OS operations, never included by the release build.
using System;
using System.IO;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace VoxBridge
{
    internal sealed partial class Interface
    {
        static readonly List<string> calls=new List<string>();
        static Layout installed;
        static bool running,online;
        static int failCount;
        static Health simulated;
        static int port=10808;
        static int preference=10808;
        static bool rejectEdit;
        static bool failedStun;
        static int probes;
        static bool dnsFault;
        static string selection="initial";
        static bool switchDuringProbe;
        static DiscordChannel expectedClient=DiscordChannel.Stable;
        static void CheckClient(DiscordChannel actual)
        {
            if(actual!=expectedClient) throw new Exception("Unexpected client "+actual.Label);
        }
        static class Clients
        {
            public static string Local { get {return VoxBridge.Clients.Local;} }
            public static Snapshot Capture(int hint,DiscordChannel channel=null)
            {
                channel=channel??DiscordChannel.Stable;
                CheckClient(channel);
                return new Snapshot{Channel=channel,Discord=Path.Combine(@"C:\fixture",channel.Stem,"app-1.0.0",channel.Exe),Happ="Happ.exe",Inspected=true,
                    HappOpen=online,Options=new HappOptions{Marker=selection,Owner=77,Socks=preference,Known=true},Test=online?new Probe{Port=port,Socks=true,Udp=true,Ms=.7}:new Probe(),
                    Processes=running?5:0,Files=installed,Loaded=running && installed.Full,
                    LargeWindow=running && simulated==Health.Ready,SmallWindow=simulated==Health.CheckUpdates};
            }
            public static void OpenHapp(string file,bool connect){calls.Add("Happ");online=true;}
            public static void CloseIdleHapp(Snapshot state) {throw new Exception("Unexpected Happ shutdown");}
            public static bool DiscordBusy(DiscordChannel channel){CheckClient(channel);return running;}
            public static void StopForRestart(string expected,DiscordChannel channel){CheckClient(channel);calls.Add("stop");running=false;simulated=Health.Ready;
                if(dropAfterStop) online=false;}
            public static void OpenDiscord(string file,int alternative,int proxy,DiscordChannel channel)
            {
                CheckClient(channel);
                if(Path.GetFileName(file)!=channel.Exe) throw new Exception("Unexpected executable");
                calls.Add("start"+alternative);
                if(failCount>0){failCount--;running=false;simulated=Health.Exited;}
                else {running=true;simulated=Health.Ready;}
            }
        }
        sealed class PortEdit
        {
            public int Next,Old;
            public static PortEdit Apply(Snapshot s)
            {
                if(s.HappOpen || !s.Options.CanRepair(s)) throw new Exception("Unsafe port edit");
                var test=new PortEdit{Old=preference,Next=2080};
                calls.Add("edit");
                preference=test.Next;
                if(!rejectEdit) port=preference;
                return test;
            }
            public bool Write(bool undo)
            {
                if(!undo || preference!=Next) return false;
                calls.Add("revert"); preference=Old;return true;
            }
        }
        static class Backup
        {
            public static bool Available(string exe){return true;}
            public static bool Pending(string exe){return pendingChange;}
            public static bool Change(Snapshot s,int newPort,bool restore)
            {
                CheckClient(s.Channel);
                if(running) throw new Exception("Changing files of a running app");
                if(dropOnCommit){online=false;throw new PortChangedException();}
                if(failWrite)
                {
                    if(leavePending) pendingChange=true;
                    throw new IOException("Fixture write failure");
                }
                if(dropAfterWrite) online=false;
                calls.Add(restore?"undo":newPort==0?"remove":"install");
                installed=restore?Layout.Preferred(port):newPort>0?Layout.Preferred(newPort):new Layout();return true;
            }
        }
        static class Cache
        {
            public static CleanResult Clear(DiscordChannel channel)
            {
                CheckClient(channel);
                if(running) throw new Exception("Unexpected live cache cleanup");
                calls.Add("clean");return new CleanResult{Files=6,Bytes=1600};
            }
        }
        static class Trusted {public static void Require(string file,bool happ){}}
        static class LaunchHealth
        {
            public static bool IsUpdating(DiscordChannel channel){CheckClient(channel);return simulated==Health.StillUpdating;}
            public static Health Assess(Snapshot s,int t,bool existing,bool progress){return simulated;}
            public static string Reason(Health h){return VoxBridge.LaunchHealth.Reason(h);}
            public static bool MayRetry(Snapshot s,Health h,int n,bool enabled){return VoxBridge.LaunchHealth.MayRetry(s,h,n,enabled);}
        }
        sealed class Preferences
        {
            public Preferences(DiscordChannel channel=null){}
            public bool Auto=true,Done,Repair=true,ExitAfterStart=true;
            public static Preferences Load(DiscordChannel channel){return new Preferences();}
            public void Save()
            {
                if(failPrefs) throw new IOException("Fixture settings failure");
                savedAuto=Auto;
            }
        }
        static class Socks
        {
            public static Probe Check(int p,int timeout){return new Probe{Port=p,Socks=true,Udp=true};}
            public static bool Updates(int p){calls.Add("updates");return true;}
            public static Diagnostic Run(int p)
            {
                probes++;
                if(switchDuringProbe) selection="third";
                return new Diagnostic{Port=p,Time=DateTime.Now,Dns=!dnsFault,Tls=!dnsFault,
                    Stun=!failedStun,First=failedStun?Datagram.NoReply:Datagram.Confirmed,
                    Second=failedStun?Datagram.NoReply:Datagram.Untested};
            }
        }

        static void Expected(string flow)
        {
            string actual=String.Join(" ",calls);
            Checks.Verify(flow==actual,"Workflow: "+(flow.Length==0?"idle":flow)+" (observed "+actual+")");calls.Clear();
        }
        async Task Scenarios()
        {
            installed=new Layout();online=false;running=false;preference=0;port=10808;
            var configured=await PrepareHapp(Clients.Capture(0));
            Checks.Verify(preference==2080 && configured.Test.Ready && configured.Test.Port==2080,"Automatic port correction and verified local UDP");
            Expected("edit Happ");
            online=false;preference=0;rejectEdit=true;port=10808;
            configured=await PrepareHapp(Clients.Capture(0));
            Checks.Verify(preference==0 && configured.Test.Port==10808,"Rollback when Happ selects another port");
            Expected("edit Happ revert");
            rejectEdit=false;preference=10808;waiting=false;
            installed=new Layout();online=true;running=false;simulated=Health.Ready;
            failedStun=true;
            var stopped=await StartPair(Clients.Capture(0),false);
            Checks.Verify(OfferServer && resumePair && probes==1 && !running && installed.Empty,"No installation when UDP is unreachable");
            Expected("");
            Paint();
            Checks.Verify(Text("ActionLabel").Text==L.Text("SwitchInHapp") && Text("ProxyState").Text==L.Text("Unconfirmed"),"Actionable server suggestion");
            installed=Layout.Preferred(port);running=true;
            stopped=await StartPair(Clients.Capture(0),true);
            Checks.Verify(OfferServer && !verifiedThisRun && running,"Bad UDP does not terminate a live client");
            Expected("");
            dnsFault=true;
            stopped=await StartPair(Clients.Capture(0),false);
            Checks.Verify(Blocked && !OfferServer && report.Verdict==RouteState.Dns,"No server blame for DNS failure");
            dnsFault=false;failedStun=false;
            selection="second";
            var next=Clients.Capture(0);
            Checks.Verify(!ProfileChanged(next) && ProfileChanged(next) && stopped.Test.Port==next.Test.Port,"Recognize server switch on the same local port after two samples");
            switchDuringProbe=true;
            stopped=await StartPair(next,false);
            Checks.Verify(report==null && !ValidRoute(stopped) && resumePair,"Discard results for a previous profile");
            switchDuringProbe=false;
            await StartPair(Clients.Capture(0),false);
            Checks.Verify(!Blocked && ValidRoute(Clients.Capture(0)) && !resumePair,"Revalidate and resume after switching");
            Checks.Verify(!ProfileChanged(Clients.Capture(0)) && !ProfileChanged(Clients.Capture(0)),"No repeated external probes on a stable connection");
            Expected("");
            installed=new Layout();online=false;running=false;simulated=Health.Ready;verifiedThisRun=false;
            var state=await StartPair(Clients.Capture(0),false);
            CompleteSetup(state);
            Expected("Happ install clean start0");
            Checks.Verify(state.Ready && prefs.Done && exitIn==8,"Wizard completion and automatic exit");
            CancelExit();
            state=await StartPair(Clients.Capture(0),false); Expected("");
            port=19572;
            state=await StartPair(Clients.Capture(0),true); Expected("stop install clean start0");
            view=state;state=await Modify(state,Job.Remove); Expected("stop remove clean start0");
            Checks.Verify(!state.Files.Full && !prefs.Auto,"Uninstall leaves auto mode disabled");
            view=state;state=await Modify(state,Job.Undo); Expected("stop undo clean start0");
            view=state;state=await Modify(state,Job.Clean); Expected("stop clean start0");
            simulated=Health.CheckUpdates;
            state=await StartPair(Clients.Capture(0),false); Expected("updates stop clean start1");
            running=false; failCount=1;
            state=await StartPair(Clients.Capture(0),false);Expected("start0 updates clean start1");
            running=false;failCount=3;
            state=await StartPair(Clients.Capture(0),false);Expected("start0 updates clean start1 updates start2");
            Checks.Verify(startupProblem.Length>0,"Unrecoverable startup has visible explanation");
            running=true;simulated=Health.StillUpdating;
            state=await StartPair(Clients.Capture(0),false);Expected("");
            simulated=Health.CheckUpdates;prefs.Repair=false;
            state=await StartPair(Clients.Capture(0),false);Expected("");
            foreach(var client in new[]{DiscordChannel.Ptb,DiscordChannel.Canary})
            {
                ResetSession();
                channel=expectedClient=client;
                installed=new Layout();
                running=false;
                await RunOne(Job.Start);
                Expected("install clean start0");
                Checks.Verify(view.Channel==client && view.Ready && ValidRoute(view),"Setup and launch "+client.Label);
                await RunOne(Job.Remove);
                Expected("stop remove clean start0");
                Checks.Verify(view.Channel==client && view.Files.Empty,"Remove modules only for "+client.Label);
                channel=expectedClient=DiscordChannel.Stable;
            }
            Window.Close();
        }
        internal static void RunFlows(bool interruptions)
        {
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var ui=new Interface(true);
            ui.channel=expectedClient=DiscordChannel.Stable;
            Exception failure=null;
            app.Dispatcher.BeginInvoke(new Action(async delegate {
                try
                {
                    if(interruptions) await ui.Interruptions();
                    else await ui.Scenarios();
                }
                catch(Exception e){failure=e;}
                finally {app.Shutdown();}
            }));
            app.Run();
            if(failure!=null) throw failure;
        }
    }
}
