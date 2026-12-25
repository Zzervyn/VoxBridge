using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Linq;

namespace VoxBridge
{
    internal enum Health { Starting, Ready, Exited, CheckUpdates, Slow, NotResponding, Updating, StillUpdating, InUse }
    internal static class LaunchHealth
    {
        [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left,Top,Right,Bottom; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rect r);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);

        // Discord's language is independent of the VoxBridge interface.
        internal static bool IsUpdateTitle(string title)
        {
            string text=(title??"").ToLowerInvariant();
            return text.Contains("checking for updates") || text.Contains("discord updater") ||
                text.Contains("discord ptb updater") || text.Contains("discord canary updater") ||
                text.Contains("update failed") || text.Contains("проверка обновлений") ||
                text.Contains("проверяем обновления") || text.Contains("не удалось обновить") ||
                text.Contains("перевірка оновлень") || text.Contains("перевіряємо оновлення") ||
                text.Contains("не вдалося оновити");
        }

        internal static void ObserveWindow(Snapshot s,Process p)
        {
            try
            {
                IntPtr handle=p.MainWindowHandle;
                Rect r;
                if(handle==IntPtr.Zero || !GetWindowRect(handle,out r))return;
                double scale=1;
                try {scale=Math.Max(1,GetDpiForWindow(handle)/96.0);} catch(EntryPointNotFoundException) {}
                if(IsHungAppWindow(handle)) s.Hung=true;
                if(IsUpdateTitle(p.MainWindowTitle)) s.UpdateWindow=true;
                if(IsIconic(handle) || (r.Right-r.Left>=560*scale && r.Bottom-r.Top>=330*scale)) s.LargeWindow=true;
                else s.SmallWindow=true;
            }
            catch {}
        }

        // Read a bounded tail of the updater's own log. No renderer logs, window titles or URLs are saved.
        internal static bool IsProgress(string tail)
        {
            string[] lines=tail.Split('\n');
            for(int i=lines.Length-1;i>=0;i--)
            {
                var s=lines[i].ToLowerInvariant();
                if(s.Contains("up to date") || s.Contains("update finished") || s.Contains("update completed") ||
                   s.Contains("update failed") || s.Contains("stopping phoenix updater") || s.Contains("requesting manifest")) return false;
                if(s.Contains("downloading") || s.Contains("downloaded") || s.Contains("applying update") ||
                    s.Contains("installing") || s.Contains("extracting") || s.Contains("patching") ||
                    s.Contains("writing package") || s.Contains("unpacking")) return true;
            }
            return false;
        }

        internal static bool IsUpdating(DiscordChannel channel)
        {
            try
            {
                string log=Path.Combine(channel.Profile,"logs",channel.Stem+"_updater_rCURRENT.log");
                if(!File.Exists(log)) log=Path.Combine(channel.Profile,"logs","Discord_updater_rCURRENT.log");
                if(!File.Exists(log) || File.GetLastWriteTimeUtc(log)<DateTime.UtcNow.AddSeconds(-50)) return false;
                using(var fs=new FileStream(log,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                {
                    fs.Position=Math.Max(0,fs.Length-12288);
                    using(var reader=new StreamReader(fs,Encoding.UTF8)) return IsProgress(reader.ReadToEnd());
                }
            } catch {return false;}
        }

        internal static Health Assess(Snapshot s,int seconds,bool existing,bool progressing)
        {
            bool hidden=existing && !s.SmallWindow && s.Processes>=4 && s.Tcp>0;
            if(s.Running && (s.LargeWindow || hidden) && !s.UpdateWindow && !s.Hung)
                return Health.Ready;
            if(progressing) return seconds>=120?Health.StillUpdating:Health.Updating;
            if(!s.Running) return seconds>=12?Health.Exited:Health.Starting;
            if(s.UdpSockets>0 && !s.UpdateWindow && !s.Hung && s.Processes>=4) return Health.InUse;
            if(s.Hung && seconds>=25) return Health.NotResponding;
            if((s.UpdateWindow || s.SmallWindow) && seconds>=45) return Health.CheckUpdates;
            if(seconds>=60) return Health.Slow;
            return Health.Starting;
        }

        internal static bool MayRetry(Snapshot s,Health state,int retries,bool enabled)
        {
            if(!enabled || retries>=2 || s.UnknownProcess || s.OtherVersion || s.UdpSockets!=0 ||
                s.Discord==null || s.Files==null || !s.Files.Known) return false;
            return state==Health.Exited || state==Health.CheckUpdates || state==Health.Slow || state==Health.NotResponding;
        }

        internal static string Reason(Health h)
        {
            switch(h)
            {
                case Health.Exited:return L.Key("LaunchFailed");
                case Health.CheckUpdates:return L.Key("UpdateStuck");
                case Health.Slow:return L.Key("NoWindow");
                case Health.NotResponding:return L.Key("NoResponse");
                case Health.StillUpdating:return L.Key("UpdateContinues");
                case Health.InUse:return L.Key("PossibleCall");
                default:return L.Key("AwaitWindow");
            }
        }
    }
}
