using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace VoxBridge
{
    internal sealed partial class Interface
    {
        static readonly string UpdateHome=Path.Combine(VoxBridge.Clients.Home,"Updates");
        static readonly string ModeFile=Path.Combine(UpdateHome,"mode.txt");
        static readonly string LastCheck=Path.Combine(UpdateHome,"last-check.txt");
        static readonly Version Build=Assembly.GetExecutingAssembly().GetName().Version;
        string mode="check",updateMessage=L.Key("UpdateIdle");
        bool fetching,installing,replaced,backupInvalid;
        Version previous;
        UpdateInstall installer;
        ReleaseInfo release;
        byte[] pendingBytes;

        void BindUpdates()
        {
            if(live)
            {
                string saved=Appearance.Read(ModeFile);
                if(saved=="off" || saved=="auto") mode=saved;
                try
                {
                    string path=Assembly.GetExecutingAssembly().Location;
                    if(!new Uri(path).IsUnc && AssemblyName.GetAssemblyName(path).Name=="VoxBridge")
                        installer=new UpdateInstall(path,UpdateHome,Layout.Hash(UpdateInstall.ReadFile(path)));
                }
                catch(Exception){installer=null;}
            }
            Hook("CheckBuild",()=>CheckBuild(true));
            Hook("InstallBuild",delegate{
                if(!live || release==null || fetching || replaced || !CanSwitch) return;
                if(Confirm(L.Key("InstallBuild")+" "+release.Version.ToString(3),L.Key("UpdateConfirm"))) DownloadBuild(true);
            });
            Hook("RestoreBuild",delegate{
                if(!live || previous==null || fetching || replaced || !CanSwitch) return;
                if(Confirm(L.Key("PreviousBuild")+" "+previous.ToString(3),L.Key("RollbackConfirm"))) ApplyBuild(true);
            });
            Get<CheckBox>("DailySwitch").Click+=delegate {SaveMode(Get<CheckBox>("DailySwitch").IsChecked==true?"check":"off");};
            Get<CheckBox>("InstallSwitch").Click+=delegate {
                if(SaveMode(Get<CheckBox>("InstallSwitch").IsChecked==true?"auto":"check") &&
                    mode=="auto" && live && !fetching && release!=null) DownloadBuild(false);
            };
        }
        bool SaveMode(string next)
        {
            try
            {
                if(live) Appearance.Save(ModeFile,next);
                mode=next;
                if(mode!="auto" && pendingBytes!=null)
                {
                    pendingBytes=null;
                    updateMessage=L.Key("UpdateAvailable")+" "+release.Version.ToString(3);
                }
                return true;
            }
            catch(Exception){Toast(L.Key("SaveFailed"));return false;}
            finally {PaintUpdates();}
        }
        void ReadPrevious()
        {
            previous=null;
            backupInvalid=false;
            if(installer==null || replaced) return;
            try {previous=installer.Previous();}
            catch(Exception){backupInvalid=true;}
        }
        void PaintUpdates()
        {
            bool enabled=!fetching && !installing && !replaced;
            Btn("UpdatesBtn").Content=L.Text("AppUpdates")+(release==null || replaced?"":"  ·  "+release.Version.ToString(3));
            if(!panelOpen || !updatesPage) return;
            Set("CurrentBuild","VoxBridge "+Build.ToString(3)+"    ·    GitHub    /    Zzervyn / VoxBridge");
            Set("UpdateMessage",updateMessage+(backupInvalid?"  "+L.Key("BadBackup"):"")+
                (live && installer==null?"  "+L.Key("UpdateLocal"):""));
            Get<CheckBox>("DailySwitch").IsChecked=mode!="off";
            Get<CheckBox>("InstallSwitch").IsChecked=mode=="auto";
            Get<CheckBox>("DailySwitch").IsEnabled=!installing && !replaced;
            Get<CheckBox>("InstallSwitch").IsEnabled=mode!="off" && !installing && !replaced && (!live || installer!=null);
            Btn("CheckBuild").IsEnabled=enabled;
            Btn("InstallBuild").IsEnabled=enabled && release!=null && installer!=null;
            Btn("RestoreBuild").IsEnabled=enabled && previous!=null;
            Btn("RestoreBuild").Content=L.Text("PreviousBuild")+(previous==null?"":" "+previous.ToString(3));
            Btn("PanelBack").IsEnabled=!installing;
        }
        internal static bool CheckDue(string setting,string last,long now)
        {
            long ticks;
            if(setting=="off") return false;
            return !Int64.TryParse(last,out ticks) || ticks<=0 || ticks>now || now-ticks>=TimeSpan.TicksPerDay;
        }
        void CheckAtLaunch()
        {
            if(CheckDue(mode,Appearance.Read(LastCheck),DateTime.UtcNow.Ticks)) CheckBuild(false);
        }
        void NoteUpdate(string message,bool notify)
        {
            updateMessage=message;
            if(closing) return;
            PaintUpdates();
            if(notify && !(panelOpen && updatesPage)) Toast(message);
        }
        async void CheckBuild(bool manual)
        {
            if(!live || fetching || installing || closing || replaced) return;
            fetching=true;
            release=null;
            pendingBytes=null;
            NoteUpdate(L.Key("UpdateChecking"),false);
            try
            {
                var info=await Task.Run(()=>ReleaseInfo.Latest());
                if(closing || (!manual && mode=="off")) return;
                try {Appearance.Save(LastCheck,DateTime.UtcNow.Ticks.ToString());}
                catch(IOException){} catch(UnauthorizedAccessException){}
                if(!info.NewerThan(Build))
                {
                    NoteUpdate(L.Key("UpToDate"),false);
                    return;
                }
                release=info;
                NoteUpdate(L.Key("UpdateAvailable")+" "+release.Version.ToString(3),mode!="auto");
            }
            catch(Exception e){NoteUpdate(e is UserError?e.Message:L.Key("UpdateNetwork"),manual);}
            finally {fetching=false; if(!closing) PaintUpdates();}
            if(!closing && mode=="auto" && release!=null && installer!=null) DownloadBuild(false);
        }
        async void DownloadBuild(bool manual)
        {
            if(fetching || closing || installing || replaced || release==null || installer==null) return;
            fetching=true;
            NoteUpdate(L.Key("UpdateFetching"),false);
            try
            {
                var data=await Task.Run(()=>release.Download());
                if(closing) return;
                if(!manual && mode!="auto") {NoteUpdate(L.Key("UpdateAvailable")+" "+release.Version.ToString(3),false);return;}
                pendingBytes=data;
                NoteUpdate(L.Key("UpdateQueued"),false);
            }
            catch(Exception e){NoteUpdate(e is UserError?e.Message:L.Key("UpdateNetwork"),manual);}
            finally {fetching=false;if(!closing) PaintUpdates();}
            if(pendingBytes!=null && !closing && (manual || (panelOpen && updatesPage))) ApplyBuild(false);
        }
        bool TryAutoInstall()
        {
            if(pendingBytes==null || mode!="auto" || busy || monitoring || waiting || RestartPending || closing ||
                fetching || installing || onboarding || writing || !timer.IsEnabled) return false;
            ApplyBuild(false);
            return true;
        }
        async void ApplyBuild(bool rollback)
        {
            if(!live || !CanSwitch || replaced || fetching || closing || installer==null || (!rollback && pendingBytes==null)) return;
            if(rollback && mode=="auto" && !SaveMode("check")) return;
            installing=true;
            byte[] data=pendingBytes;
            pendingBytes=null;
            NoteUpdate(L.Key("UpdateApplying"),false);
            Get<Grid>("Page").IsEnabled=false;
            try
            {
                while(monitoring && !closing) await Task.Delay(50);
                if(busy || writing || RestartPending || closing) {NoteUpdate(L.Key("UpdateBusy"),true);return;}
                if(rollback) await Task.Run(()=>installer.Rollback());
                else await Task.Run(()=>installer.Install(data,release.Version,UpdateInstall.Probe));
                replaced=true;
                NoteUpdate(L.Key(rollback?"UpdateRolledBack":"UpdateInstalled")+" "+
                    (rollback?previous:release.Version).ToString(3)+". "+L.Key("UpdateNextRun"),true);
            }
            catch(Exception e)
            {
                if(mode=="auto") SaveMode("check");
                NoteUpdate(e is UserError?e.Message:L.Key("UpdateWriteFailed"),true);
            }
            finally
            {
                installing=false;
                Get<Grid>("Page").IsEnabled=true;
                PaintTools();
            }
        }
    }
}
