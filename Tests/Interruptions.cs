using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace VoxBridge
{
    internal sealed partial class Interface
    {
        static bool failWrite,leavePending,pendingChange,failPrefs,savedAuto,dropAfterStop,dropAfterWrite,dropOnCommit;

        async Task RunOne(Job action)
        {
            Run(action);
            for(int i=0;(busy || monitoring) && i<1200;i++) await Task.Delay(10);
            if(busy || monitoring) throw new TimeoutException(action.ToString());
        }

        void ResetSession()
        {
            channel=expectedClient=DiscordChannel.Stable;
            failWrite=failPrefs=leavePending=pendingChange=dropAfterStop=dropAfterWrite=dropOnCommit=false;
            failedStun=dnsFault=switchDuringProbe=rejectEdit=false;
            calls.Clear();probes=failCount=0;
            port=preference=10808;
            selection="initial";installed=Layout.Preferred(port);
            running=online=true;simulated=Health.Ready;
            prefs.Done=prefs.Auto=savedAuto=prefs.Repair=true;
            prefs.ExitAfterStart=false;
            BindSwitches();
            view=Clients.Capture(0);
        }

        async Task FailChange(Job operation,bool auto,bool wasRunning,bool pending)
        {
            prefs.Auto=savedAuto=auto;BindSwitches();running=wasRunning;view=Clients.Capture(0);
            failWrite=true;leavePending=pending;
            await RunOne(operation);
            Checks.Verify(prefs.Auto==auto && savedAuto==auto && Get<CheckBox>("AutoSwitch").IsChecked==auto,
                "Failed "+operation+" preserves the saved and displayed launch preference");
            Checks.Verify(running==(wasRunning && !pending) && installed.Full && error.Length>0,
                "Restore the previous session only after a safe rollback");
            Expected(!wasRunning?"":pending?"stop":"stop start0");
        }

        async Task Drop(bool afterWrite)
        {
            port=19572;
            dropAfterStop=!afterWrite;dropAfterWrite=afterWrite;
            await RunOne(Job.Restart);
            dropAfterStop=dropAfterWrite=false;
            Checks.Verify(!running && !online,"Do not launch while Happ is disconnected");
            Expected(afterWrite?"stop install clean":"stop");
        }

        async Task Poll(int count)
        {
            for(int i=0;i<count;i++) await RunOne(Job.Refresh);
        }

        async Task Reconnect(bool afterWrite,bool changeRoute)
        {
            await Drop(afterWrite);
            if(changeRoute){selection="new";port=21770;}
            online=true;
            await Poll(1);
            Checks.Verify(!running,"Reconnection must stabilize before startup");
            await Poll(4);
            Checks.Verify(verifiedThisRun || view.Ready,"Discord restarts after a brief interruption");
            Checks.Verify(view.Ready && installed.Match(port) && ValidRoute(view) && probes==2,
                "Verify the current route once before launch and avoid duplicate probes");
            Expected(afterWrite && !changeRoute?"start0":"install clean start0");
        }

        async Task Interruptions()
        {
            var failures=new List<string>();
            Func<string,Func<Interface,Task>,Task> scenario=async (name,run)=>{
                var ui=new Interface(true);
                ui.ResetSession();
                try {await run(ui);}
                catch(Exception e){failures.Add(name+" - "+e.Message);}
                finally {ui.Window.Close();}
            };
            await scenario("remove",u=>u.FailChange(Job.Remove,true,true,false));
            await scenario("targeted port repair",async u=>{
                online=false;running=false;preference=0;
                await u.RunOne(Job.Refresh);
                Checks.Verify(u.Btn("FixBtn").Content.ToString()==L.Text("FixPort"),"Diagnosis offers a port repair");
                await u.RunOne(Job.Prepare);
                Expected("edit Happ");
                Checks.Verify(!running && !u.waiting && u.ValidRoute(u.view),"Port repair retests UDP without launching Discord");
            });
            await scenario("undo with launch disabled",u=>u.FailChange(Job.Undo,false,true,false));
            await scenario("already closed",u=>u.FailChange(Job.Remove,true,false,false));
            await scenario("pending rollback",u=>u.FailChange(Job.Remove,true,true,true));
            await scenario("settings write",async u=>{
                failPrefs=true;
                await u.RunOne(Job.Remove);
                Checks.Verify(running && u.prefs.Auto && savedAuto && u.error.Length>0,
                    "Unwritable preferences must not close Discord or change Auto");
                Expected("");
            });
            await scenario("cancellation",async u=>{
                await u.Drop(false);
                u.Click("MainAction");
                online=true;await u.Poll(4);
                Checks.Verify(!running && !u.resumePair,"Cancellation prevents later launch");
                Expected("");
            });
            await scenario("external config change",async u=>{
                await u.Drop(false);
                installed=Layout.Preferred(19200);online=true;
                await u.Poll(4);
                Checks.Verify(!running && installed.Match(19200) && !u.resumePair,
                    "Do not overwrite a change made while waiting for Happ");
                Expected("");
            });
            await scenario("updating",async u=>{
                await u.Drop(false);
                simulated=Health.StillUpdating;online=true;
                await u.Poll(4);
                Checks.Verify(!running && !u.resumePair,"Respect update starting during reconnection");
                Expected("");
            });
            await scenario("disconnected during repair",async u=>{
                simulated=Health.CheckUpdates;dropAfterStop=true;
                await u.RunOne(Job.Start);
                Expected("updates stop");
                dropAfterStop=false;online=true;
                await u.Poll(4);
                Checks.Verify(u.view.Ready && u.ValidRoute(u.view),"Resume interrupted recovery after UDP returns");
                Expected("clean start1");
            });
            await scenario("manual file change",async u=>{
                installed=Layout.Preferred(23888);
                await u.RunOne(Job.Remove);
                Checks.Verify(running && installed.Match(23888) && savedAuto,"Do not uninstall files changed after confirmation");
                Expected("");
            });
            await scenario("cancel while disconnected during cleanup",async u=>{
                dropAfterStop=true;
                await u.RunOne(Job.Clean);
                Checks.Verify(!running,"Do not reopen an installed proxy without Happ after clearing the cache");
                u.Click("MainAction");
                online=true;dropAfterStop=false;await u.Poll(4);
                Expected("stop clean");
            });
            await scenario("port lost before writing",async u=>{
                port=21555;dropOnCommit=true;
                await u.RunOne(Job.Restart);
                Checks.Verify(!running && installed.Match(10808),"Interrupted commit preserves previous files");
                Expected("stop");
                dropOnCommit=false;online=true;await u.Poll(4);
                Checks.Verify(u.view.Ready && u.ValidRoute(u.view),"Resume if the port disappears at the last pre-write check");
                Expected("install clean start0");
            });
            await scenario("same port",u=>u.Reconnect(false,false));
            await scenario("new port",u=>u.Reconnect(false,true));
            await scenario("after file change",u=>u.Reconnect(true,false));
            await scenario("no UDP",async u=>{
                await u.Drop(false);
                online=true;failedStun=true;
                await u.Poll(4);
                Checks.Verify(u.OfferServer && !running && probes==2,"Reconnection without UDP stays paused");
                Checks.Verify(u.Text("HappAction").Text==L.Text("SwitchServer"),"Offer a server change while a restart is pending");
                failedStun=false;selection="working";
                await u.Poll(4);
                Checks.Verify(u.view.Ready && probes==3,"Recover when a working server replaces the failed one");
                Expected("install clean start0");
            });
            await scenario("timeout",async u=>{
                await u.Drop(false);
                u.waitUntil=DateTime.UtcNow.AddSeconds(-1);
                await u.Poll(1);online=true;
                await u.Poll(4);
                Checks.Verify(!running && !u.waiting && !u.resumePair,"No delayed launch after timeout");
                Expected("");
            });
            await scenario("manual launch",async u=>{
                await u.Drop(false);running=online=true;
                await u.Poll(4);
                Checks.Verify(running && !u.resumePair,"Do not restart a client reopened by its user");
                Expected("");
            });
            if(failures.Count>0) throw new Exception(String.Join(Environment.NewLine,failures));
        }
    }
}
