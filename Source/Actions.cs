using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace VoxBridge
{
    internal sealed partial class Interface
    {
        enum Job { Refresh, Recheck, Prepare, Start, Restart, OpenHapp, Test, Remove, Undo, Clean }

        Stage Status(Snapshot s)
        {
            return Plan.Next(s,live && Backup.Pending(s.Discord));
        }

        void Primary()
        {
            if(RestartPending){CancelRestart(L.Key("ResumeCancelled"));Paint();return;}
            if(Blocked)
            {
                if(OfferServer) Run(Job.OpenHapp);
                else Run(resumePair?Job.Start:Job.Test);
                return;
            }
            if(view==null || startupProblem.Length>0 || resumePair){Run(Job.Start);return;}
            switch(Status(view))
            {
                case Stage.Ready: Run(Job.Test); return;
                case Stage.Restart:
                    if(Confirm(L.Key("RestartTitle"),
                        L.Key("RestartBody")))
                        Run(Job.Restart);
                    return;
                case Stage.Conflict: Get<RadioButton>("OptionsTab").IsChecked=true;return;
                default: Run(Job.Start); return;
            }
        }

        void Change(bool undo)
        {
            if(view==null || view.Discord==null) return;
            string body=undo?L.Key("RestoreBody"):
                L.Key("RemoveBody");
            body+=L.Key("RemoveNotice");
            if(view.Running) body+=L.Key("CallNotice");
            if(Confirm(undo?L.Key("RestoreTitle"):L.Key("RemoveTitle"),body))
                Run(undo?Job.Undo:Job.Remove);
        }

        void Progress(string label)
        {
            busyText=label;
            Paint();
        }

        async Task<Snapshot> Read()
        {
            int prior=hint;
            var n=await Task.Run(()=>{
                var state=Clients.Capture(prior,channel);
                // Exclude the first CLR network initialization from the local response chart.
                if(prior==0 && state.Test.Ready) state.Test=Socks.Check(state.Test.Port,700);
                return state;
            });
            if(n.Test.Ready) hint=n.Test.Port;
            return n;
        }

        async Task<Snapshot> Connect(Snapshot state)
        {
            var stage=Status(state);
            if(stage!=Stage.Waiting && stage!=Stage.NoUdp) return state;
            waiting=true;
            waitUntil=DateTime.UtcNow.AddSeconds(90);
            if(!state.Test.Ready && !state.Test.AuthRequired && state.Happ!=null)
            {
                Progress(L.Key("ConnectLast"));
                // Let an existing client finish its own startup before requesting a connection.
                if(state.HappOpen)
                {
                    await Task.Delay(1300);
                    state=await Read();
                }
                if(!state.Test.Ready && !state.Test.AuthRequired && !closing && state.Happ!=null)
                {
                    string path=state.Happ;
                    await Task.Run(()=>Clients.OpenHapp(path,true));
                    Log(L.Key("ConnectSent"));
                }
            }
            Progress(L.Key("WaitSocks"));
            for(int i=0;i<13 && !state.Test.Ready && !closing;i++)
            {
                await Task.Delay(850);
                state=await Read();
                if(state.Test.Socks && !state.Test.Udp && i>=2) break;
            }
            return state;
        }

        async Task<Snapshot> RestartCountdown(Snapshot state)
        {
            view=state;
            countdown=true;postponed=false;
            try
            {
                for(int i=8;i>0;i--)
                {
                    Progress(L.Key("RestartIn")+i+L.Key("Seconds"));
                    await Task.Delay(1000);
                    if(postponed || closing || !Window.IsVisible || Window.WindowState==WindowState.Minimized)
                    {
                        postponed=true;
                        if(!closing) Log(L.Key("Postponed"));
                        return state;
                    }
                }
                var current=await Read();
                if(current.Discord!=state.Discord || current.Test.Port!=state.Test.Port ||
                    current.ProcessSet!=state.ProcessSet || !Plan.CanScheduleRestart(current))
                {
                    postponed=true;
                    Log(L.Key("StateChanged"));
                }
                return current;
            }
            finally {countdown=false;}
        }

        async Task<Snapshot> StartPair(Snapshot state,bool restart)
        {
            state=await PrepareHapp(state);
            if(closing || !state.Test.Ready || Status(state)==Stage.Conflict || state.Discord==null)
            {
                if(!closing && !state.Test.Ready && state.Happ!=null)
                {
                    Log(state.Options.Info(state.Test));
                    if(state.Test.AuthRequired || state.Options.BrokenPort) waiting=false;
                }
                return state;
            }
            waiting=false;
            state=await TestProfile(state,true);
            if(closing || !ValidRoute(state)) return state;
            int attempt=0;
            bool cleanup=false;
            if(RestartPending)
            {
                if(!CanContinueRestart(state) || (deferred.KeepFiles && !state.Matches) ||
                    await Task.Run(()=>LaunchHealth.IsUpdating(channel)))
                {
                    CancelRestart(L.Key("ResumeCancelled"));
                    return state;
                }
                stopped=deferred.Previous;
                attempt=stoppedAttempt=deferred.Attempt;
                cleanup=deferred.Cleanup;
                deferred=null;
                Log(L.Key("ResumeVerified"));
            }
            Stage stage=Status(state);
            if(stage==Stage.Restart && !restart && Plan.CanScheduleRestart(state) &&
                Window.IsVisible && Window.WindowState!=WindowState.Minimized)
            {
                state=await RestartCountdown(state);
                if(postponed || closing || !ValidRoute(state)) return state;
                restart=true;
                stage=Status(state);
            }
            if(stage==Stage.Restart && restart)
            {
                if(await Task.Run(()=>LaunchHealth.IsUpdating(channel)))
                {
                    startupProblem=L.Key("Updating");
                    return state;
                }
                writing=true;
                Progress(L.Key("Restarting"));
                await Task.Run(()=>Trusted.Require(state.Happ,true));
                await CloseForChange(state);
                state=await Read();
                stage=Status(state);
                if(stopped.Discord!=state.Discord || !Layout.SameFiles(stopped.Files,state.Files))
                    throw new UserError(L.Key("DiscordChanged"));
                if(!ValidRoute(state)) return DeferRestart(state,0,true);
                if(state.Running || state.UnknownProcess) throw new UserError(L.Key("CloseTray"));
            }
            if(stage==Stage.NeedSetup)
            {
                Progress(L.Key("Applying"));
                writing=true;
                if(await Task.Run(()=>Backup.Change(state,state.Test.Port,false)))
                {
                    Log(L.Key("Applied"));
                    await CleanCache();
                }
                state=await Read();
                stage=Status(state);
            }
            else if(stage==Stage.Start && (cleanup || (restart && writing)))
            {
                writing=true;
                await CleanCache();
                state=await Read();
                stage=Status(state);
            }
            if(closing) return state;
            if(!ValidRoute(state)) return DeferRestart(state,attempt);
            if(stage!=Stage.Start && stage!=Stage.Ready) return state;
            return await Watch(state,stage==Stage.Start,true,attempt);
        }

        async Task CleanCache()
        {
            Progress(L.Key("Clearing"));
            try
            {
                var cleared=await Task.Run(()=>Cache.Clear(channel));
                Log(cleared.Summary);
                if(cleared.Interrupted || cleared.Skipped>0) Toast(cleared.Summary);
            }
            catch(Exception) {Log(L.Key("ClearFailed"));}
        }

        async Task<Snapshot> Modify(Snapshot state,Job job)
        {
            if(view==null || view.Discord!=state.Discord || state.UnknownProcess ||
                (state.Running && (!view.Running || view.ProcessSet!=state.ProcessSet)))
                throw new UserError(L.Key("DiscordChanged"));
            if(!Layout.SameFiles(view.Files,state.Files) && !(job==Job.Undo && Backup.Pending(state.Discord)))
                throw new UserError(L.Key("FilesChanged"));
            bool undo=job==Job.Undo;
            ClearFollow();
            report=null;
            waiting=false;
            if(await Task.Run(()=>LaunchHealth.IsUpdating(channel)))
                throw new UserError(L.Key("UpdateRetry"));
            writing=true;
            await Task.Run(()=>Trusted.Require(state.Discord,false));
            // Do not stop a client if its startup preference cannot be saved.
            bool disable=job!=Job.Clean && prefs.Auto;
            if(disable) SetAutomatic(false);
            try
            {
                if(state.Running)
                {
                    Progress(L.Key("Closing"));
                    await CloseForChange(state);
                }
                if(job!=Job.Clean)
                {
                    Progress(undo?L.Key("Restoring"):L.Key("Removing"));
                    await Task.Run(()=>Backup.Change(state,0,undo));
                    Log(undo?L.Key("Restored"):L.Key("Removed"));
                }
            }
            catch
            {
                if(disable)
                {
                    try {SetAutomatic(true);}
                    catch {Log(L.Key("AutoRestoreFailed"));}
                }
                throw;
            }
            await CleanCache();
            state=await Read();
            if(job!=Job.Remove && state.Files!=null && state.Files.Full && !state.Matches)
            {
                if(stopped!=null && !state.Test.Ready) return DeferRestart(state,0,false,true);
                Log(L.Key("ReopenSkipped"));
                Toast(L.Key("ReopenSkipped"));
                return state;
            }
            if(state.Discord==null || state.UnknownProcess || state.OtherVersion || state.Files==null ||
                !state.Files.Known || Backup.Pending(state.Discord))
                throw new UserError(L.Key("DiscordChanged"));
            state=await Watch(state,true,job!=Job.Remove && state.Matches);
            Toast(verifiedThisRun?L.Key("StartedDetails"):L.Key("SeeLog"));
            return state;
        }

        async void Run(Job action)
        {
            if(!live || closing || busy || panelOpen || installing) return;
            if(monitoring)
            {
                if(action==Job.Refresh) return;
                while(monitoring && !closing) await Task.Delay(100);
                if(busy || closing || panelOpen || installing) return;
            }
            bool passive=action==Job.Refresh;
            if(!passive) CancelExit();
            if(waiting && DateTime.UtcNow>waitUntil) waiting=false;
            if(RestartPending && (action==Job.Clean || action==Job.Remove || action==Job.Undo))
                CancelRestart(L.Key("ResumeCancelled"));
            if(!passive || waiting){startedDiscord=false; verifiedThisRun=false; cancelWatch=false; startupProblem="";}
            monitoring=passive;busy=!passive;
            checking=action==Job.Test;
            if(!passive) error="";
            if(checking)
            {
                Get<RadioButton>("TestsTab").IsChecked=true;
                report=null;
            }
            try
            {
                Exception failure;
                try
                {
                    if(!passive || view==null) Progress(L.Key("CheckingApps"));
                    var state=await Read();
                    if(closing) return;
                    if(RestartPending && !CanContinueRestart(state))
                    {
                        CancelRestart(L.Key("ResumeCancelled"));
                        Accept(state);
                        return;
                    }
                    if(passive && waiting && state.Test.Ready)
                    {
                        busy=true;monitoring=false;
                        action=Job.Start;
                        Log(L.Key("HappBack"));
                    }
                    else if(passive && ProfileChanged(state) && !onboarding)
                    {
                        busy=true;monitoring=false;
                        startedDiscord=verifiedThisRun=cancelWatch=false;startupProblem="";error="";
                        action=resumePair || RestartPending?Job.Start:Job.Recheck;
                        Log(L.Key("HappChanged"));
                    }
                    switch(action)
                    {
                        case Job.Prepare:
                            state=await PrepareHapp(state);
                            waiting=false;
                            if(state.Test.Ready) state=await TestProfile(state,false);
                            break;
                        case Job.Start:
                        case Job.Restart:
                            state=await StartPair(state,action==Job.Restart);
                            CompleteSetup(state);
                            break;
                        case Job.Test:
                        case Job.Recheck:
                            state=await TestProfile(state,resumePair);
                            break;
                        case Job.OpenHapp:
                            if(state.Happ!=null) await Task.Run(()=>Clients.OpenHapp(state.Happ,false));
                            break;
                        case Job.Undo:
                        case Job.Remove:
                        case Job.Clean:
                            state=await Modify(state,action);
                            break;
                    }
                    if(!closing) Accept(state);
                    return;
                }
                catch(Exception e) {failure=e;}
                await HandleFailure(action,failure);
            }
            finally
            {
                stopped=null;
                busy=checking=monitoring=writing=launching=false;
                lastSample=DateTime.UtcNow;
                if(!closing) Paint();
            }
        }

        async Task HandleFailure(Job action,Exception e)
        {
            if(e is PortChangedException && stopped!=null)
            {
                Snapshot current=null;
                try {current=await Read();}
                catch(Exception) { /* Fall back to the ordinary failure path. */ }
                if(current!=null && Layout.SameFiles(stopped.Files,current.Files))
                {
                    Accept(DeferRestart(current,stoppedAttempt,true));
                    return;
                }
            }
            string message=e is UserError || e is PortChangedException?e.Message:
                e is IOException?L.Key("FileError"):
                e is UnauthorizedAccessException?L.Key("AccessDenied"):
                e is System.Security.Cryptography.CryptographicException?L.Key("WrongUser"):
                L.Key("OperationFailed");
            if(RestartPending && action!=Job.Refresh) CancelRestart(L.Key("ResumeCancelled"));
            if(stopped!=null)
            {
                var previous=stopped;
                stopped=null;
                await RestoreSession(previous);
            }
            if(error!=message) Log(message);
            error=message;
            if(action!=Job.Refresh) Toast(message);
            if(action!=Job.Refresh) waiting=false;
            if(action==Job.Refresh) view=null;
        }

        internal void Accept(Snapshot s)
        {
            if(report!=null && (!s.Test.Ready || report.Port!=s.Test.Port || report.Route!=s.Route))
            {
                report=null;
                exitIn=0;
            }
            if(view!=null && view.Test.Ready && s.Test.Ready && view.Test.Port!=s.Test.Port)
                Log(L.Key("NewPort")+s.Test.Port+".");
            view=s;
            if(s.Ready && s.LargeWindow && !s.Hung && !s.UpdateWindow && !s.SmallWindow) {error="";startupProblem="";}
            history.Add(s.Test);
            string label=Blocked?report.UdpInfo:Summary(Status(s));
            if(previousStage!=label)
            {
                if(!Blocked) Log(label);
                previousStage=label;
            }
        }
    }
}
