using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace VoxBridge
{
    internal static class Trusted
    {
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        class WinFile
        {
            public int Size=Marshal.SizeOf(typeof(WinFile));
            public string Path;
            public IntPtr File, Subject;
        }
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        class WinData
        {
            public int Size=Marshal.SizeOf(typeof(WinData));
            public IntPtr Policy, Client;
            public int Ui=2, Revocation=0, Choice=1;
            public IntPtr File;
            public int StateAction=0;
            public IntPtr StateData, Url;
            public int Flags=0x1000, Context=0;
            public IntPtr Signature;
        }
        [DllImport("wintrust.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int WinVerifyTrust(IntPtr hwnd,ref Guid action,[In,Out] WinData data);

        // The bundled Discord modules are native AMD64 DLLs. A signed x86 client is still incompatible.
        internal static bool IsAmd64(string path)
        {
            using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete))
            using(var r=new BinaryReader(f))
            {
                if(f.Length<64 || r.ReadUInt16()!=0x5A4D) return false;
                f.Position=60;
                uint offset=r.ReadUInt32();
                if(offset>f.Length-6) return false;
                f.Position=offset;
                return r.ReadUInt32()==0x4550 && r.ReadUInt16()==0x8664;
            }
        }

        internal static void Require(string path, bool happ)
        {
            string target=happ?"Happ":"Discord";
            if(!File.Exists(path) || (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0 ||
                !(happ?Path.GetFileName(path).Equals("Happ.exe",StringComparison.OrdinalIgnoreCase):
                    DiscordChannel.All.Any(c=>c.Exe.Equals(Path.GetFileName(path),StringComparison.OrdinalIgnoreCase))))
                throw new UserError(L.Key("Missing")+target+L.Key("InstallOfficial"));
            if(!happ && !IsAmd64(path)) throw new UserError(L.Key("ClientX64"));
            Guid action=new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
            var file=new WinFile{Path=path};
            IntPtr mem=Marshal.AllocHGlobal(file.Size);
            try
            {
                Marshal.StructureToPtr(file,mem,false);
                if(WinVerifyTrust(new IntPtr(-1),ref action,new WinData{ File=mem })==0)
                {
                    using(var cert=new X509Certificate2(X509Certificate.CreateFromSignedFile(path)))
                    {
                        var name=cert.GetNameInfo(X509NameType.SimpleName,false);
                        if(name.Equals(happ?"Flyfrog LLC":"Discord Inc.",StringComparison.OrdinalIgnoreCase)) return;
                    }
                }
            }
            finally
            {
                Marshal.DestroyStructure(mem,typeof(WinFile));
                Marshal.FreeHGlobal(mem);
            }
            throw new UserError(L.Key("VerifySignature")+target+L.Key("CheckUpdates"));
        }
    }

    internal sealed class Snapshot
    {
        internal DiscordChannel Channel=DiscordChannel.Stable;
        internal NetworkContext Context=new NetworkContext();
        internal bool OtherClient;
        internal string Happ, Discord, RunningPath;
        internal bool HappOpen, Loaded, Inspected, OtherVersion, UnknownProcess;
        internal bool LargeWindow, SmallWindow, Hung, UpdateWindow;
        internal string ProcessSet="";
        internal HappOptions Options=new HappOptions();
        internal string Route
        {
            get {return Channel.Label+"/"+Options.Marker+"/"+Options.Owner+"/"+Test.Port+"/"+Context.Marker;}
        }
        internal int Processes, Tcp, SocksTcp, UdpSockets;
        internal Probe Test=new Probe();
        internal Layout Files;
        internal bool Running {get {return Processes>0;}}
        internal bool Matches {get{return Test.Ready && Files!=null && Files.Match(Test.Port);}}
        internal bool Ready { get {return Matches && Running && Loaded && !OtherVersion;} }
        internal string Version
        {
            get {return Discord==null?"":Path.GetFileName(Path.GetDirectoryName(Discord)).Substring(4);}
        }
    }

    internal static class Clients
    {
        internal static readonly string Local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        internal static readonly string Home=Path.Combine(Local,"VoxBridge");
        static readonly int CurrentSession=Process.GetCurrentProcess().SessionId;
        static readonly string[] CoreNames={"Happ","xray","sing-box","happd","happ-core","happ-xray"};
        static readonly StringComparison Ignore=StringComparison.OrdinalIgnoreCase;
        static string recentHapp;

        [DllImport("kernel32.dll",SetLastError=true)]
        static extern IntPtr OpenProcess(int access,bool inherit,int id);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool QueryFullProcessImageName(IntPtr process,int flags,StringBuilder name,ref int length);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);

        internal static string Image(int pid)
        {
            IntPtr handle=OpenProcess(4096,false,pid);
            if(handle==IntPtr.Zero) return null;
            try
            {
                int n=2048;
                var b=new StringBuilder(n);
                return QueryFullProcessImageName(handle,0,b,ref n)?b.ToString():null;
            }
            finally { CloseHandle(handle); }
        }

        static string GoodPath(string path)
        {
            try
            {
                if(!String.IsNullOrWhiteSpace(path) && !path.StartsWith(@"\\") && Path.IsPathRooted(path)
                    && String.Equals(Path.GetFileName(path),"Happ.exe",Ignore) && File.Exists(path))
                    return Path.GetFullPath(path);
            } catch {}
            return null;
        }

        internal static string RegisteredHapp(string value)
        {
            if(String.IsNullOrWhiteSpace(value)) return null;
            string entry=value.Trim();
            // The executable path itself may contain spaces and commas. Never reuse arguments.
            if(entry[0]=='"')
            {
                int end=entry.IndexOf('"',1);
                if(end<2 || (end+1<entry.Length && entry[end+1]!=',' && !Char.IsWhiteSpace(entry[end+1])))
                    return null;
                return GoodPath(entry.Substring(1,end-1));
            }
            int i=entry.IndexOf("Happ.exe",Ignore);
            if(i<0) return null;
            int length=i+8;
            if(length<entry.Length && entry[length]!=',' && !Char.IsWhiteSpace(entry[length])) return null;
            return GoodPath(entry.Substring(0,length));
        }

        static string DiscoverHapp()
        {
            string found=GoodPath(recentHapp);
            if(found!=null) return found;
            try
            {
                string cmd=Registry.GetValue(@"HKEY_CLASSES_ROOT\happ\shell\open\command","","") as string;
                found=RegisteredHapp(cmd);
            } catch {}
            if(found!=null) return found;
            foreach(var hive in new[]{Registry.CurrentUser,Registry.LocalMachine})
            {
                try
                {
                    using(var key=hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\Happ.exe"))
                    {
                        if(key!=null) found=RegisteredHapp(key.GetValue("") as string);
                        if(found!=null) return found;
                    }
                }
                catch(System.Security.SecurityException) {}
                catch(UnauthorizedAccessException) {}
                catch(IOException) {}
            }
            foreach(var hive in new[]{Registry.CurrentUser,Registry.LocalMachine})
            foreach(var path in new[]{@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                                       @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"})
            try
            {
                using(var keys=hive.OpenSubKey(path))
                {
                    if(keys==null) continue;
                    foreach(string name in keys.GetSubKeyNames())
                    using(var key=keys.OpenSubKey(name))
                    {
                        if(key==null || !Convert.ToString(key.GetValue("DisplayName","")).StartsWith("Happ",Ignore)) continue;
                        string loc=Convert.ToString(key.GetValue("InstallLocation","")).Trim('"');
                        if(!String.IsNullOrEmpty(loc)) found=GoodPath(Path.Combine(loc,"Happ.exe"));
                        if(found==null) found=RegisteredHapp(Convert.ToString(key.GetValue("DisplayIcon","")));
                        if(found!=null) return found;
                    }
                }
            } catch {}
            foreach(string dir in new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                 Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),Local,Path.Combine(Local,"Programs")})
            {
                found=GoodPath(Path.Combine(dir,"Happ","Happ.exe"));
                if(found!=null) return found;
            }
            return null;
        }

        internal static string Latest(string root,DiscordChannel channel=null)
        {
            channel=channel??DiscordChannel.Stable;
            if(!Directory.Exists(root) || (File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0) return null;
            Version selected=null;
            try
            {
                string file=Path.Combine(root,"install-state","app.toml");
                if(File.Exists(file) && new FileInfo(file).Length<=4096)
                {
                    foreach(var line in File.ReadAllLines(file))
                    {
                        // A numeric slot may be quoted with either TOML quote style.
                        // A comment cannot be part of a version number.
                        string setting=line.Split('#')[0];
                        int eq=setting.IndexOf('=');
                        if(eq<1 || setting.Substring(0,eq).Trim()!="next") continue;
                        string value=setting.Substring(eq+1).Trim();
                        if(value.Length>=2 && (value[0]=='"' || value[0]=='\'') && value[0]==value[value.Length-1])
                            value=value.Substring(1,value.Length-2);
                        Version.TryParse(value,out selected);
                    }
                }
            }
            catch(IOException) {} catch(UnauthorizedAccessException) {}
            Version max=null;
            string result=null;
            foreach(var dir in Directory.GetDirectories(root,"app-*"))
            {
                Version v;
                if(!Version.TryParse(Path.GetFileName(dir).Substring(4),out v)) continue;
                if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0) continue;
                string exe=Path.Combine(dir,channel.Exe);
                if(!File.Exists(exe) || (File.GetAttributes(exe)&FileAttributes.ReparsePoint)!=0) continue;
                if(selected!=null && selected==v) return exe;
                if(max==null || v>max)
                { result=exe; max=v; }
            }
            return result;
        }

        internal static bool IsDiscord(string path,DiscordChannel channel)
        {
            if(String.IsNullOrEmpty(path) || !String.Equals(Path.GetFileName(path),channel.Exe,Ignore)) return false;
            string folder=Path.GetDirectoryName(path);
            Version v;
            return String.Equals(Path.GetDirectoryName(folder),channel.Root,Ignore) && Path.GetFileName(folder).StartsWith("app-",Ignore)
                && Version.TryParse(Path.GetFileName(folder).Substring(4),out v);
        }

        static HashSet<int> FindHapp(Snapshot state)
        {
            var owners=new HashSet<int>();
            var candidates=new Dictionary<int,string>();
            foreach(string name in CoreNames)
            foreach(var p in Process.GetProcessesByName(name))
            using(p)
            {
                try
                {
                    if(p.SessionId!=CurrentSession && p.SessionId!=0) continue;
                    string path=Image(p.Id);
                    if(String.IsNullOrEmpty(path)) continue;
                    candidates[p.Id]=path;
                    if(name=="Happ" && p.SessionId==CurrentSession)
                    {
                        state.Happ=GoodPath(path);
                        state.HappOpen=state.Happ!=null;
                    }
                } catch {}
            }
            if(state.Happ==null) state.Happ=DiscoverHapp();
            if(state.Happ!=null)
            {
                recentHapp=state.Happ;
                string folder=Path.GetDirectoryName(state.Happ)+Path.DirectorySeparatorChar;
                foreach(var kv in candidates)
                    if(kv.Value.StartsWith(folder,Ignore))
                    {
                        owners.Add(kv.Key);
                        var name=Path.GetFileNameWithoutExtension(kv.Value);
                        if(!name.Equals("Happ",Ignore) && !name.Equals("happd",Ignore)) state.Options.CoreRunning=true;
                    }
            }
            return owners;
        }

        static HashSet<int> FindDiscord(Snapshot state)
        {
            var pids=new HashSet<int>();
            var channel=state.Channel;
            foreach(var p in Process.GetProcessesByName(channel.Stem))
            using(p)
            {
                try
                {
                    if(p.SessionId!=CurrentSession) continue;
                    string path=Image(p.Id);
                    if(path==null){ state.UnknownProcess=true; continue; }
                    if(!IsDiscord(path,channel)){state.UnknownProcess=true;continue;}
                    pids.Add(p.Id);
                    LaunchHealth.ObserveWindow(state,p);
                    state.RunningPath=path;
                    if(!path.Equals(state.Discord,Ignore)) state.OtherVersion=true;
                    if(state.Loaded) continue;
                    string dll=Path.Combine(Path.GetDirectoryName(path),"force-proxy.dll");
                    foreach(ProcessModule module in p.Modules)
                    {
                        if(String.Equals(module.FileName,dll,Ignore)) { state.Loaded=true; break; }
                    }
                    state.Inspected=true;
                } catch {}
            }
            state.Processes=pids.Count;
            state.ProcessSet=String.Join(",",pids.OrderBy(id=>id));
            return pids;
        }

        internal static Snapshot Capture(int hint,DiscordChannel channel=null)
        {
            channel=channel??DiscordChannel.Stable;
            var s=new Snapshot{Channel=channel,Discord=Latest(channel.Root,channel),Options=HappOptions.Read()};
            if(s.Discord!=null) s.Files=Layout.Read(Path.GetDirectoryName(s.Discord));
            var owners=FindHapp(s);
            var pids=FindDiscord(s);
            var rows=Connections.Read(false);
            int pref=s.Options.Known?s.Options.Socks:hint!=0?hint:s.Files!=null?s.Files.Port:0;
            int[] ports=Connections.Listeners(rows,owners,pref);
            s.Test=Socks.Select(ports,n=>Socks.Check(n,550));
            s.Options.Bind(rows,owners,s.Test.Port);
            s.Context=NetworkContext.Read(rows,owners,s.Options);
            if(s.Options.BrokenPort) s.OtherClient=DiscordChannel.All.Any(c=>c!=channel && DiscordBusy(c));
            if(s.Running)
            {
                foreach(var r in rows.Where(row=>row.State==5 && row.PeerLocal && pids.Contains(row.Pid)))
                {
                    if(ports.Contains(r.PeerPort)) s.Tcp++;
                    if(s.Test.Ready && r.PeerPort==s.Test.Port) s.SocksTcp++;
                }
                s.UdpSockets=Connections.Read(true).Count(row=>pids.Contains(row.Pid));
            }
            return s;
        }

        internal static void OpenHapp(string file,bool connect)
        {
            Trusted.Require(file,true);
            using(Process.Start(new ProcessStartInfo(file,connect?"happ://connect":"happ://open"){
                WorkingDirectory=Path.GetDirectoryName(file),UseShellExecute=false })) {}
        }

        internal static void CloseIdleHapp(Snapshot state)
        {
            if(!state.HappOpen || !state.Options.CanRepair(state)) return;
            Trusted.Require(state.Happ,true);
            var info=FileVersionInfo.GetVersionInfo(state.Happ);
            if(info.FileMajorPart!=4 || info.FileMinorPart!=8) return;
            using(Process.Start(new ProcessStartInfo(state.Happ,"happ://close"){
                WorkingDirectory=Path.GetDirectoryName(state.Happ),UseShellExecute=false })) {}
        }

        internal static void OpenDiscord(string file,int alternative,int port,DiscordChannel channel)
        {
            if(!IsDiscord(file,channel) || !String.Equals(file,Latest(channel.Root,channel),Ignore)) throw new UserError(L.Key("NewVersionRetry"));
            Trusted.Require(file,false);
            string launchFile=file;
            string rootLauncher=Path.Combine(channel.Root,channel.Exe);
            if(alternative==2 && File.Exists(rootLauncher))
            {
                Trusted.Require(rootLauncher,false);
                launchFile=rootLauncher;
            }
            var start=new ProcessStartInfo(launchFile){WorkingDirectory=Path.GetDirectoryName(file),UseShellExecute=false};
            if(alternative>0 && port>0)
                start.Arguments="--proxy-server=socks5://127.0.0.1:"+port;
            foreach(string k in new[]{"ADDRESS","PORT","LOGIN","PASSWORD","TIMEOUT"})
                start.EnvironmentVariables.Remove("SOCKS5_PROXY_"+k);
            using(Process.Start(start)) {}
        }

        internal static bool DiscordBusy(DiscordChannel channel)
        {
            bool busy=false;
            foreach(var process in Process.GetProcessesByName(channel.Stem))
            using(process)
            {
                try
                {
                    if(process.SessionId!=CurrentSession) continue;
                    // Treat a process with an unreadable or unfamiliar path as busy, too.
                    busy=true;
                }
                catch(InvalidOperationException) {}
            }
            return busy;
        }

        // Restrict restarts to the exact Discord processes observed before this operation.
        internal static void StopForRestart(string expected,DiscordChannel channel)
        {
            var list=new List<Process>();
            try
            {
                foreach(var p in Process.GetProcessesByName(channel.Stem))
                {
                    if(p.SessionId==CurrentSession && IsDiscord(Image(p.Id),channel)) list.Add(p);
                    else p.Dispose();
                }
                if(String.Join(",",list.Select(p=>p.Id).OrderBy(id=>id))!=expected)
                    throw new UserError(L.Key("ProcessesChanged"));
                foreach(var path in list.Select(p=>Image(p.Id)).Where(path=>IsDiscord(path,channel)).Distinct()) Trusted.Require(path,false);
                if(LaunchHealth.IsUpdating(channel)) throw new UserError(L.Key("WaitUpdate"));
                foreach(var p in list) try { if(!p.HasExited) p.CloseMainWindow(); } catch(InvalidOperationException) {}
                if(list.Count>0) Thread.Sleep(1250);
                foreach(var p in list)
                {
                    try { if(!p.HasExited && IsDiscord(Image(p.Id),channel)) p.Kill(); } catch(InvalidOperationException) {}
                }
                foreach(var p in list) try {p.WaitForExit(2200);} catch(InvalidOperationException) {}
            }
            finally {foreach(var p in list) p.Dispose();}
        }
    }
}
