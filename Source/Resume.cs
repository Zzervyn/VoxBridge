using System;
using System.Threading.Tasks;

namespace VoxBridge
{
    internal sealed partial class Interface
    {
        // Only a successful stop by this operation gives us permission to reopen the client.
        Snapshot stopped;
        int stoppedAttempt;
        sealed class DeferredLaunch
        {
            internal Snapshot Previous;
            internal Layout Files;
            internal int Attempt;
            internal bool Cleanup,KeepFiles;
        }
        DeferredLaunch deferred;
        bool RestartPending {get{return deferred!=null;}}

        void SetAutomatic(bool value)
        {
            bool old=prefs.Auto;
            prefs.Auto=value;
            try {prefs.Save();}
            catch {prefs.Auto=old;throw;}
            finally {BindSwitches();}
        }

        async Task CloseForChange(Snapshot state,int attempt=0)
        {
            await Task.Run(()=>Clients.StopForRestart(state.ProcessSet,state.Channel));
            stopped=state;stoppedAttempt=attempt;
        }

        bool CanContinueRestart(Snapshot s)
        {
            return DateTime.UtcNow<=waitUntil && !closing && s.Discord==deferred.Previous.Discord &&
                !s.Running && !s.UnknownProcess && Layout.SameFiles(s.Files,deferred.Files) && !Backup.Pending(s.Discord);
        }

        Snapshot DeferRestart(Snapshot current,int attempt=0,bool cleanup=false,bool keepFiles=false)
        {
            if(stopped==null || closing) return current;
            deferred=new DeferredLaunch{Previous=stopped,Files=current.Files,Attempt=attempt,Cleanup=cleanup,KeepFiles=keepFiles};
            waitUntil=DateTime.UtcNow.AddSeconds(90);
            stopped=null;
            if(!CanContinueRestart(current))
            {
                CancelRestart(L.Key("ResumeCancelled"));
                return current;
            }
            waiting=false;
            resumePair=probeAfterDisconnect=true;
            stableSamples=0;candidateRoute="";
            report=null;
            exitIn=0;
            Log(L.Key("ResumePending"));
            return current;
        }

        void CancelRestart(string reason)
        {
            deferred=null;waiting=false;
            ClearFollow();
            Log(reason);
            Toast(reason);
        }

        static bool OriginalSession(Snapshot before,Snapshot current)
        {
            return !before.OtherVersion && before.Discord==current.Discord &&
                !current.Running && !current.UnknownProcess && !Backup.Pending(current.Discord) &&
                Layout.SameFiles(before.Files,current.Files) && (current.Files.Empty || current.Matches);
        }

        // Reopening never retries the failed change. The original error stays visible.
        async Task RestoreSession(Snapshot before)
        {
            try
            {
                var current=await Read();
                view=current;
                if(current.Running || closing) return;
                if(OriginalSession(before,current) && current.Matches)
                {
                    current=await TestProfile(current,false);
                    view=current;
                    if(!ValidRoute(current)) {Log(L.Key("ReopenSkipped"));return;}
                }
                if(OriginalSession(before,current) && !closing &&
                    !await Task.Run(()=>LaunchHealth.IsUpdating(channel) || Clients.DiscordBusy(channel)))
                {
                    await Task.Run(()=>Clients.OpenDiscord(current.Discord,0,current.Matches?current.Test.Port:0,channel));
                    Log(L.Key("Reopened"));
                    view=await Read();
                    return;
                }
            }
            catch(Exception) { /* Report the initial failure even if the client remains inaccessible. */ }
            Log(L.Key("ReopenSkipped"));
        }
    }
}
