using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace VoxBridge
{
    internal static partial class Checks
    {
        static void Throws(Action test,string name)
        {
            bool raised=false;
            try {test();} catch(Exception){raised=true;}
            Assert(raised,name);
        }

        static string Sample(string folder,string rel)
        {
            string file=Path.Combine(folder,rel);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file,"marker",Encoding.ASCII);
            return file;
        }

        static void FilesAndCache()
        {
            string parent=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-data"));
            string name=Path.GetRandomFileName();
            string scratch=Path.Combine(parent,name);
            if(Directory.Exists(scratch)) throw new IOException("Test directory already in use.");
            scratch=Directory.CreateDirectory(scratch).FullName;
            try
            {
                var language=Path.Combine(scratch,"language.txt");
                Assert(L.Read(language,"uk")=="uk" && L.Read(language,"de")=="en","Default based on UI language");
                L.Save(language,"uk");
                Assert(L.Read(language,"ru")=="uk","Language survives restart");
                string theme=Path.Combine(scratch,"theme.txt");
                Appearance.Save(theme,"light");
                Assert(Appearance.Read(theme)=="light" && L.Read(language,"en")=="uk","Independent theme and language settings");
                Appearance.Save(theme,"dark");
                Assert(Appearance.Read(theme)=="dark","Returning to dark theme");
                L.Save(language,"en");
                Assert(L.Read(language,"uk")=="en","Replace saved language");
                Throws(()=>L.Save(language,"oops"),"Reject unsupported language");
                Assert(L.Read(language,"ru")=="en","Invalid selection preserves previous choice");
                File.WriteAllText(language,"invalid");
                Assert(L.Read(language,"ru")=="ru","Damaged preferences fall back to system language");
                File.WriteAllText(language,new string('x',100));
                Assert(L.Read(language,"es")=="en","Oversize preference ignored");
                var deep=scratch;
                // The destination fits legacy Win32 paths. Appending a GUID would exceed MAX_PATH.
                while(deep.Length<228) deep=Path.Combine(deep,"profile");
                var longPath=Path.Combine(deep,"language.txt");
                L.Save(longPath,"ru");
                L.Save(longPath,"en");
                Assert(L.Read(longPath,"uk")=="en","Atomic preference replacement near the Windows path limit");
                var happ=Sample(scratch,@"Проксі, desktop\Happ.exe");
                Assert(Clients.RegisteredHapp("\""+happ+"\",0")==happ && Clients.RegisteredHapp(happ)==happ,
                    "Happ installation paths with Unicode, spaces and commas");
                Assert(Clients.RegisteredHapp("\""+happ+"\" \"%1\"")==happ,
                    "Extract the registered executable without arguments");
                Assert(Clients.RegisteredHapp(happ+".old")==null && Clients.RegisteredHapp("Happ.exe")==null &&
                    Clients.RegisteredHapp("\""+happ)==null,"Reject an ambiguous or incomplete registration");
                var known=Layout.Preferred(10808);
                var alt=Layout.Preferred(20000);
                string exe=Sample(scratch,@"app-1.0.100\Discord.exe");
                Sample(scratch,@"app-1.0.97\Discord.exe");
                Sample(scratch,@"app-broken\Discord.exe");
                Sample(scratch,@"app-1.2.0\Partial");
                Assert(Clients.Latest(scratch)==exe,"Version sorting, broken versions and partial updates");
                var choice=Sample(scratch,@"install-state\app.toml");
                File.WriteAllText(choice,"next = \"1.0.97\"");
                Assert(Clients.Latest(scratch).EndsWith(@"app-1.0.97\Discord.exe"),"Active slot wins over staging directory");
                File.WriteAllText(choice,"next = '1.0.97'  # active slot");
                Assert(Clients.Latest(scratch).EndsWith(@"app-1.0.97\Discord.exe"),"Quoted TOML slot with trailing comment");
                File.WriteAllText(choice,"next = \"1.1.91\"");
                Assert(Clients.Latest(scratch)==exe,"Fallback when selected update is incomplete");
                string root=Path.GetDirectoryName(exe);
                string file=Path.Combine(root,"proxy.txt");
                string force=Path.Combine(root,"force-proxy.dll");
                string dw=Path.Combine(root,"DWrite.dll");
                string back=Path.Combine(scratch,"profile","restore.bin");
                var empty=Layout.Read(root);
                Assert(empty.Empty,"Fresh install");
                Backup.Commit(root,back,empty,known,null);
                Assert(Layout.Read(root).Match(10808),"Apply modules");
                Assert(!Encoding.ASCII.GetString(File.ReadAllBytes(back)).Contains("SOCKS5_PROXY_ADDRESS"),"DPAPI protected snapshot");
                Assert(!File.ReadAllText(file).Contains("PASSWORD"),"No credentials on disk");
                Backup.Commit(root,back,Layout.Read(root),alt,null);
                Assert(Layout.Read(root).Match(20000),"Change local endpoint");
                Backup.Recover(root,back);
                Assert(Layout.Read(root).Match(10808) && !File.Exists(back),"Undo port switch");
                Backup.Commit(root,back,known,empty,null);
                Assert(Layout.Read(root).Empty,"Remove all three installed files");
                Backup.Recover(root,back);
                Assert(Layout.Read(root).Match(10808),"Restore after uninstall");
                File.Delete(dw);
                var previous=Layout.Read(root);
                Assert(previous.Known && !previous.Full,"Original installer residue");
                Backup.Commit(root,back,previous,known,null);
                Backup.Recover(root,back);
                Assert(!File.Exists(dw) && File.Exists(file) && File.Exists(force),"Exact partial state restored");
                File.AppendAllText(file,"SOCKS5_PROXY_LOGIN=empty\r\nSOCKS5_PROXY_PASSWORD=empty\r\n");
                Assert(Layout.Read(root).Known,"Recognize original empty placeholders");
                File.WriteAllBytes(file,known.Data[0]);
                Backup.Commit(root,back,previous,known,null);
                foreach(var line in new[]{"SOCKS5_PROXY_ADDRESS=malformed","SOCKS5_PROXY_LOGIN=alice",
                    "SOCKS5_PROXY_PASSWORD=dummy","SOCKS5_PROXY_PORT=123","USER_SETTING=1"})
                {
                    File.WriteAllBytes(file,known.Data[0]);
                    File.AppendAllText(file,line+"\r\n");
                    var custom=Layout.Read(root);
                    Assert(!custom.Known,"Keep custom or duplicate setting "+line.Split('=')[0]);
                }
                Throws(()=>Backup.Recover(root,back),"Refuse undo over new configuration");
                File.WriteAllBytes(file,known.Data[0]);
                File.WriteAllText(dw,"foreign");
                var stranger=Layout.Read(root);
                Throws(()=>Backup.Commit(root,back,stranger,empty,null),"Refuse foreign DLL");
                Assert(File.ReadAllText(dw)=="foreign","Foreign file unchanged");
                File.WriteAllBytes(dw,known.Data[2]);
                foreach(int i in new[]{0,1,2})
                {
                    Throws(()=>Backup.Commit(root,back,known,empty,n=>{if(n==i)throw new IOException();}),"Simulate interrupted removal at file "+i);
                    Assert(Layout.Read(root).Match(10808) && !File.Exists(back+".pending"),"Atomic recovery at file "+i);
                }
                File.Move(back,back+".pending");
                Throws(()=>Backup.Commit(root,back,known,empty,null),"Block write with interrupted transaction");
                Backup.Recover(root,back+".pending");
                Assert(!File.Exists(dw),"Recover pending transaction");
                Throws(()=>Layout.Preferred(0),"Invalid port");
                Throws(()=>Layout.Preferred(65536),"Out of range port");

                string profile=Path.Combine(scratch,"sample");
                var temporary=new[]{@"Cache\Cache_Data\tmp",@"Code Cache\js\tmp",@"Code Cache\wasm\tmp",
                    @"GPUCache\tmp",@"GPUPersistentCache\DawnGraphiteCache\tmp",@"Service Worker\CacheStorage\tmp",
                    @"Service Worker\ScriptCache\tmp",@"WebStorage\3\CacheStorage\tmp",@"Shared Dictionary\cache\tmp",
                    @"ShaderCache\tmp",@"component_crx_cache\tmp",@"DawnGraphiteCache\tmp",@"DawnWebGPUCache\tmp",
                    @"GrShaderCache\tmp",@"Partitions\one\Cache\tmp",@"Media Cache\tmp"}.Select(p=>Sample(profile,p)).ToList();
                var keep=new[]{@"Network\Cookies",@"Local Storage\leveldb\key",@"IndexedDB\data",@"Session Storage\store",
                    @"WebStorage\3\IndexedDB\x",@"WebStorage\Word\CacheStorage\item",@"Service Worker\Database\data",@"UserCache\x",
                    @"logs\one",@"settings.json",@"blob_storage\incomplete",@"Partitions\one\Local Storage\entry"}.Select(p=>Sample(profile,p)).ToList();
                var paused=new CleanResult();
                Cache.ClearRoot(profile,paused,()=>true);
                Assert(paused.Interrupted && temporary.All(File.Exists),"Busy client stops cleanup");
                var cleared=new CleanResult();
                using(var lockFile=File.Open(temporary[2],FileMode.Open,FileAccess.Read,FileShare.None))
                    Cache.ClearRoot(profile,cleared,()=>false);
                Assert(cleared.Skipped>0 && cleared.Files==temporary.Count-1 && File.Exists(temporary[2]),"Locked file retained and reported");
                var retry=new CleanResult();
                Cache.ClearRoot(profile,retry,()=>false);
                Assert(retry.Files==1 && retry.Bytes==6 && temporary.All(t=>!File.Exists(t)),"Retry and file count");
                Assert(keep.All(File.Exists),"Preserve authorization, preferences, databases and unrelated directories");
                var again=new CleanResult();
                Cache.ClearRoot(profile,again,()=>false);
                Assert(again.Files==0 && again.Skipped==0,"Idempotent cache cleanup");
            }
            finally
            {
                if(Path.GetDirectoryName(scratch)==parent && new DirectoryInfo(scratch).Name==name)
                    Directory.Delete(scratch,true);
            }
        }

        static Probe Fake(byte[] first, byte[] reply,bool split)
        {
            var server=new TcpListener(IPAddress.Loopback,0);
            server.Start();
            int port=((IPEndPoint)server.LocalEndpoint).Port;
            var work=Task.Run(()=>{
                using(var conn=server.AcceptTcpClient())
                {
                    var s=conn.GetStream();
                    conn.ReceiveTimeout=1200;
                    Socks.Exact(s,3);
                    s.Write(first,0,first.Length);
                    if(reply==null)return;
                    var associate=Socks.Exact(s,10);
                    if(associate[0]!=5 || associate[1]!=3) throw new Exception("Bad UDP request");
                    int half=split?2:reply.Length;
                    s.Write(reply,0,half);
                    if(split)
                    {
                        Thread.Sleep(30);
                        s.Write(reply,half,reply.Length-half);
                    }
                }
            });
            try {var p=Socks.Check(port,750);work.Wait(1800);return p;}
            finally {server.Stop();}
        }
        static void Protocol()
        {
            var noAuth=new byte[]{5,0};
            Assert(Fake(noAuth,new byte[]{5,0,0,1,127,0,0,1,31,9},true).Ready,"Fragmented reply");
            Assert(!Fake(new byte[]{72,84},null,false).Socks,"HTTP is not SOCKS");
            Assert(!Fake(new byte[]{5,2},null,false).Socks,"Incompatible authentication");
            Assert(!Fake(noAuth,new byte[]{5,7,0,1},false).Ready,"UDP refused");
            Assert(!Fake(noAuth,new byte[]{5,0,0,1,12},false).Ready,"Truncated reply");
            Assert(!Fake(noAuth,new byte[]{5,0,0,1,192,168,0,1,10,20},true).Ready,"Reject non-local relay");
            Assert(!Fake(noAuth,new byte[]{5,0,0,1,127,0,0,1,0,0},false).Ready,"Reject empty UDP port");
            var req=Socks.Binding(IPAddress.Parse("192.0.2.1"));
            var reply=(byte[])req.Clone();reply[10]=1;
            Assert(Socks.IsReply(req,reply),"STUN matching response");
            reply[23]^=1;
            Assert(!Socks.IsReply(req,reply),"Reject unrelated STUN");
            Assert(!Socks.IsReply(req,new byte[20]),"Reject short UDP data");
            var rows=new[]{
                new Connections.Row{State=2,Local=true,Pid=4,Port=10808},
                new Connections.Row{State=2,Local=true,Pid=71,Port=9900},
                new Connections.Row{State=2,Local=false,Pid=71,Port=1111},
                new Connections.Row{State=2,Local=true,Pid=71,Port=20534},
                new Connections.Row{State=5,Local=true,Pid=71,Port=234}};
            var list=Connections.Listeners(rows,new HashSet<int>{71},20534);
            Assert(list.SequenceEqual(new int[]{20534,9900}),"Happ process and listener ownership only");
            var chosen=Socks.Select(list,n=>new Probe{Port=n,Socks=true,Udp=n==9900});
            Assert(chosen.Port==9900,"Prefer working UDP over previous port");
        }

        static void HappCases()
        {
            var s=new Snapshot{Happ="Happ",Options=new HappOptions{Known=true, Socks=10808,Http=10809}};
            var a=s.Options;
            var textPorts=new HappOptions();
            textPorts.ReadPorts("20999","20999");textPorts.SystemProxy=true;
            Assert(textPorts.Socks==20999 && textPorts.BrokenPort && !textPorts.CanRepair(s),
                "Recognize text ports for diagnostics without rewriting them as DWORD");
            var unsupported=new HappOptions();
            unsupported.ReadPorts(0,new byte[]{1,2});
            Assert(!unsupported.CanRepair(s),"Do not edit unrecognized registry formats");
            Assert(!a.BrokenPort && !a.CanRepair(s),"Do not touch a normal Happ configuration");
            a.Bind(new List<Connections.Row>{new Connections.Row{Pid=11,Port=10808,Local=true,State=2}},new HashSet<int>{31},0);
            Assert(a.Occupied && a.CanRepair(s),"Local port conflict with an unrelated process");
            Assert(a.ChoosePort(n=>n==2080)==2080 && a.ChoosePort(n=>false)==0,"Choose a free non-HTTP port or stop");
            a.Lan=true;Assert(!a.CanRepair(s),"Do not expose a new LAN listener");a.Lan=false;
            a.Tun=true;Assert(!a.CanRepair(s),"Do not disrupt a tunnel");a.Tun=false;
            a.CoreRunning=true;Assert(!a.CanRepair(s),"Do not close a live core");a.CoreRunning=false;
            s.UdpSockets=1;Assert(!a.CanRepair(s),"Do not interrupt Discord UDP");s.UdpSockets=0;
            s.Test.AuthRequired=true;Assert(!a.CanRepair(s),"Do not disable authentication");s.Test.AuthRequired=false;
            a.Occupied=false;a.Socks=0;Assert(a.CanRepair(s),"Invalid SOCKS port");
            a.Socks=a.Http;a.SystemProxy=true;Assert(a.CanRepair(s),"HTTP/SOCKS port overlap");
            a.Socks=23000;Assert(!a.CanRepair(s),"Keep custom port");
            a.Socks=-1;s.Test.Socks=true;s.Test.Udp=true;Assert(!a.CanRepair(s),"Trust working local SOCKS5 over a stale preference");
            var copy=new PortEdit{Old=10809,Next=10808,Existed=true};
            Assert(copy.Matches(10809,false) && copy.Matches(10808,true) && !copy.Matches(10809,true) &&
                !copy.Matches(11000,false) && !copy.Matches(12000,true),"Conditional write and rollback preserve concurrent edits");
            copy.Existed=false;
            Assert(copy.Matches(null,false) && !copy.Matches(10808,false),"Preserve absence of default value");
            var d=new Diagnostic{Tls=true,Dns=true,First=Datagram.NoReply,Second=Datagram.NoReply};
            Assert(d.Verdict==RouteState.TryAnotherServer,"Two independent UDP failures and working TLS suggest switching");
            d.Second=Datagram.Confirmed;d.Stun=true;Assert(d.Verdict==RouteState.Working,"Accept fallback even if the primary STUN endpoint is blocked");
            d.Stun=false;d.Second=Datagram.DnsError;Assert(d.Verdict==RouteState.Inconclusive,"Missing DNS on only one STUN endpoint");
            d.Second=Datagram.RelayError;Assert(d.Verdict==RouteState.Local,"Local relay error is not a server problem");
            d.Tls=false;d.Second=Datagram.NoReply;Assert(d.Verdict==RouteState.Offline,"No TLS and UDP is not proof of UDP filtering");
            d.Dns=false;Assert(d.Verdict==RouteState.Dns,"Differentiate DNS failure");
            var tcpRows=new List<Connections.Row>{new Connections.Row{Local=true,State=2,Pid=900,Port=11080}};
            var o=new HappOptions{Socks=11080,Known=true};
            o.Bind(tcpRows,new HashSet<int>{900},11080);
            Assert(o.Owner==900 && o.HasListeners && !o.Occupied,"Happ's own listener is not a conflict");
            var packet=Socks.Binding(IPAddress.Parse("192.0.2.2"),19302);
            Assert(packet[8]*256+packet[9]==19302,"Fallback uses an independent UDP port");
        }
        static void Logic()
        {
            var s=new Snapshot();
            Assert(Plan.Next(s,false)==Stage.NoDiscord,"No Discord");
            s.Discord="discord";s.Files=new Layout();
            Assert(Plan.Next(s,false)==Stage.NoHapp,"No Happ");
            s.Happ="happ";
            Assert(Plan.Next(s,false)==Stage.Waiting,"Wait for proxy");
            s.Test=new Probe{Socks=true,Port=1099};
            Assert(Plan.Next(s,false)==Stage.NoUdp,"Do not launch without UDP");
            s.Test.Udp=true;
            Assert(Plan.Next(s,false)==Stage.NeedSetup,"Set up only after check");
            s.Processes=3;
            Assert(Plan.Next(s,false)==Stage.Restart,"Already running and needs work");
            Assert(!Plan.CanScheduleRestart(s),"No automatic restart if the process cannot be inspected");
            s.Inspected=true;
            Assert(Plan.CanScheduleRestart(s),"Idle automatic restart");
            s.UpdateWindow=true;
            Assert(!Plan.CanScheduleRestart(s),"No automatic module change during Discord update check");
            s.UpdateWindow=false;
            s.UdpSockets=1;
            Assert(!Plan.CanScheduleRestart(s),"No automated interruption of a potential call");
            s.UdpSockets=0;
            s.Files=Layout.Preferred(1099);s.Loaded=true;
            Assert(Plan.Next(s,false)==Stage.Ready,"No action on matching session");
            Assert(Plan.Next(s,true)==Stage.Conflict,"Pending rollback takes priority");
            s.OtherVersion=true;
            Assert(Plan.Next(s,false)==Stage.Restart,"Detect parallel versions");
            Assert(!LaunchHealth.MayRetry(s,Health.Slow,0,true),"Do not stop overlapping Discord versions");
            s.OtherVersion=false; s.Processes=0;s.Loaded=false;
            Assert(Plan.Next(s,false)==Stage.Start,"Installed and closed");
            Assert(LaunchHealth.Assess(s,11,false,false)==Health.Starting && LaunchHealth.Assess(s,12,false,false)==Health.Exited,"No process threshold");
            s.Processes=3;s.SmallWindow=true;
            Assert(LaunchHealth.Assess(s,44,false,false)==Health.Starting && LaunchHealth.Assess(s,45,false,false)==Health.CheckUpdates,"Stalled splash screen");
            Assert(LaunchHealth.Assess(s,70,false,true)==Health.Updating && LaunchHealth.Assess(s,125,false,true)==Health.StillUpdating,"Respect ongoing update");
            s.SmallWindow=false;
            Assert(LaunchHealth.Assess(s,60,false,false)==Health.Slow,"No window threshold");
            s.LargeWindow=true;s.Hung=true;
            Assert(LaunchHealth.Assess(s,25,false,false)==Health.NotResponding,"Hung window");
            s.Hung=false;
            Assert(LaunchHealth.Assess(s,4,false,false)==Health.Ready,"Usable window");
            s.UpdateWindow=true;
            Assert(LaunchHealth.Assess(s,47,false,false)==Health.CheckUpdates,"Explicit updater window");
            s.UpdateWindow=false;s.LargeWindow=false;s.Tcp=1;s.Processes=6;
            Assert(LaunchHealth.Assess(s,2,true,false)==Health.Ready && LaunchHealth.Assess(s,2,false,false)==Health.Starting,"Existing session in tray vs first launch");
            Assert(LaunchHealth.MayRetry(s,Health.CheckUpdates,1,true) && !LaunchHealth.MayRetry(s,Health.Exited,2,true),"Bounded repair");
            Assert(!LaunchHealth.MayRetry(s,Health.StillUpdating,0,true) && !LaunchHealth.MayRetry(s,Health.Slow,0,false),"No repair for download or user opt-out");
            s.UdpSockets=1;
            Assert(!LaunchHealth.MayRetry(s,Health.NotResponding,0,true),"Preserve live UDP sessions");
            Assert(LaunchHealth.IsProgress("Requesting manifest\nDownloading package\n") && !LaunchHealth.IsProgress("Installing\nAlready up to date."),"Most recent updater event");
            var stats=new History();
            for(int i=1;i<=200;i++) stats.Add(new Probe{Socks=true,Udp=i%2==0,Ms=i,Port=1});
            Assert(stats.Total==200 && stats.Success==100 && stats.Series.Count==60 && stats.Sum==10100,"Bounded statistics");
        }
    }
}
