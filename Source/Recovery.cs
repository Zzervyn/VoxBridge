using System;
using System.IO;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace VoxBridge
{
    internal sealed partial class Interface
    {
        bool verifiedThisRun,startedDiscord;
        DateTime waitUntil;
        string startupProblem="";

        async Task<Health> WaitForDiscord(Snapshot initial,bool existing,int retry)
        {
            var elapsed=Stopwatch.StartNew();
            int stable=0;
            var state=initial;
            while(!closing && !cancelWatch)
            {
                int seconds=(int)elapsed.Elapsed.TotalSeconds;
                bool moving=await Task.Run(()=>LaunchHealth.IsUpdating(channel));
                var health=LaunchHealth.Assess(state,seconds,existing,moving);
                if(health==Health.Ready)
                {
                    if(existing || ++stable>=3) return health;
                }
                else
                {
                    stable=0;
                    if(health!=Health.Updating && health!=Health.Starting) return health;
                }
                Progress((health==Health.Updating?L.Key("Installing"):
                    state.UpdateWindow || state.SmallWindow?L.Key("CheckingUpdates"):
                    state.Hung?L.Key("AwaitDiscord"):retry==0?L.Key("VerifyingStart"):L.Key("RetryNumber")+retry+L.Key("OfTwo"))+"  ·  "+seconds+L.Key("Sec"));
                await Task.Delay(1500);
                if(closing || cancelWatch) break;
                state=await Read();
                view=state;
                history.Add(state.Test);
            }
            return Health.Starting;
        }

        // A watch exists only for this user-initiated run. No tasks survive process exit.
        async Task<Snapshot> Watch(Snapshot state,bool shouldLaunch,bool withProxy,int retries=0)
        {
            cancelWatch=false;
            bool cleared=retries>0;
            while(!closing && !cancelWatch)
            {
                bool wasOpen=state.Running;
                Health health=Health.Starting;
                if(shouldLaunch && !wasOpen)
                {
                    Progress(retries==0?L.Key("Starting"):L.Key("Alternate"));
                    try
                    {
                        if(!Clients.DiscordBusy(channel))
                        {
                            await Task.Run(()=>Clients.OpenDiscord(state.Discord,retries,withProxy?state.Test.Port:0,channel));
                            startedDiscord=true;
                            Log(retries==0?L.Key("Launch"):retries==1?L.Key("Relaunch"):L.Key("RetryUpdater"));
                        }
                    }
                    catch(System.ComponentModel.Win32Exception)
                    {
                        health=Health.Exited;
                        Log(L.Key("OpenFailed"));
                    }
                }
                stopped=null;
                writing=false;launching=true;view=state;
                if(health!=Health.Exited) health=await WaitForDiscord(state,wasOpen,retries);
                state=view;
                if(closing || cancelWatch) break;
                if(health==Health.Ready)
                {
                    if(withProxy && state.Test.Ready && report!=null && !ValidRoute(state))
                    {
                        state=await TestProfile(state,true);
                        if(!ValidRoute(state) || closing || cancelWatch) break;
                    }
                    if(!withProxy || state.Ready)
                    {
                        verifiedThisRun=true;
                        Log(L.Key("Responsive"));
                        break;
                    }
                    if(state.OtherVersion || !state.Matches || Status(state)==Stage.Restart)
                    {
                        Log(L.Key("ChangedAfterStart"));
                        break;
                    }
                    break;
                }
                if(health==Health.InUse && state.Ready)
                {
                    Log(L.Key("KeepOpen"));
                    break;
                }
                string why=LaunchHealth.Reason(health);
                Log(why);
                if(!LaunchHealth.MayRetry(state,health,retries,prefs.Repair))
                {
                    startupProblem=why+(state.UdpSockets>0?L.Key("ActiveSockets"):retries>=2?L.Key("NoRetries"):"");
                    break;
                }
                Progress(why+L.Key("CheckConnection"));
                if(withProxy)
                {
                    if(!state.Test.Ready) state=await PrepareHapp(state);
                    if(!state.Test.Ready){startupProblem=L.Key("CheckServer");break;}
                    if(!ValidRoute(state))
                    {
                        state=await TestProfile(state,true);
                        if(!ValidRoute(state) || closing || cancelWatch) break;
                    }
                    bool reachable=await Task.Run(()=>Socks.Updates(state.Test.Port));
                    Log(reachable?L.Key("UpdateServerOk"):L.Key("UpdateServerFailed"));
                    if(!reachable && health==Health.CheckUpdates && retries>0)
                    {
                        startupProblem=L.Key("UpdateServerChange");
                        break;
                    }
                }
                if(closing || cancelWatch) break;
                var previous=state;
                state=await Read();
                if(state.ProcessSet!=previous.ProcessSet && state.Running)
                {
                    startupProblem=L.Key("WaitProcesses");
                    break;
                }
                var current=LaunchHealth.Assess(state,60,false,await Task.Run(()=>LaunchHealth.IsUpdating(channel)));
                if(current==Health.Ready) continue;
                if(!LaunchHealth.MayRetry(state,current,retries,prefs.Repair) || (withProxy && !ValidRoute(state)) ||
                    (!wasOpen && current==Health.Exited && state.OtherVersion))
                {
                    startupProblem=L.Key("SkipRestart");
                    break;
                }
                if(closing || cancelWatch) break;
                writing=true;launching=false;
                Progress(L.Key("Recovering"));
                if(state.Running)
                {
                    await CloseForChange(state,retries+1);
                    state=await Read();
                    if(state.Running || state.UnknownProcess) {startupProblem=L.Key("DiscordBusy");break;}
                }
                if(withProxy && !ValidRoute(state)) return DeferRestart(state,retries+1,!cleared);
                bool filesChanged=false;
                if(withProxy && ValidRoute(state) && Status(state)==Stage.NeedSetup)
                {
                    filesChanged=await Task.Run(()=>Backup.Change(state,state.Test.Port,false));
                    if(filesChanged) Log(L.Key("Reapplied"));
                }
                if(!cleared || filesChanged)
                {
                    await CleanCache();cleared=true;
                }
                state=await Read();
                if(withProxy && !ValidRoute(state)) return DeferRestart(state,retries+1);
                if(withProxy && Status(state)!=Stage.Start)
                {
                    startupProblem=L.Key("CheckBefore");
                    break;
                }
                shouldLaunch=true;retries++;
            }
            launching=false;writing=false;
            if(cancelWatch && !closing) Log(L.Key("UserStopped"));
            if(startupProblem.Length>0) Log(startupProblem);
            return state;
        }

        void CompleteSetup(Snapshot state)
        {
            if(!state.Ready || !verifiedThisRun || closing || cancelWatch) return;
            bool first=firstRun || !prefs.Done;
            if(first)
            {
                prefs.Done=true;
                prefs.Save();
                firstRun=false;
                Log(L.Key("SetupComplete"));
                Toast(L.Key("AllReady"));
            }
            if((first || startedDiscord) && prefs.ExitAfterStart && Get<RadioButton>("OverviewTab").IsChecked==true)
                exitIn=8;
        }
    }
}
