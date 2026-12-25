using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Net.NetworkInformation;

namespace VoxBridge
{
    internal static partial class Checks
    {
        static void Features()
        {
            string root=Path.Combine(Path.GetTempPath(),"VoxBridge.Features."+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var files=new List<string>();
                foreach(var channel in DiscordChannel.All)
                {
                    string dir=Directory.CreateDirectory(Path.Combine(root,"app-2.0.1")).FullName;
                    string path=Path.Combine(dir,channel.Exe);
                    File.WriteAllText(path,"fixture");
                    files.Add(path);
                    Assert(Clients.Latest(root,channel)==path && Clients.IsDiscord(Path.Combine(channel.Root,"app-2.0.1",channel.Exe),channel),
                        "Select "+channel.Label+" by executable");
                    Assert(DiscordChannel.All.Where(c=>c!=channel).All(c=>!Clients.IsDiscord(Path.Combine(channel.Root,"app-2.0.1",channel.Exe),c)),
                        "Other channels excluded for "+channel.Label);
                }
                Assert(files.Select(Backup.PathFor).Distinct().Count()==3 && Backup.PathFor(files[0]).EndsWith("app-2.0.1.backup"),"Separate backups, legacy Stable path");
                Assert(DiscordChannel.All.Select(c=>c.Options).Distinct().Count()==3 && DiscordChannel.Stable.Options.EndsWith("options.ini"),"Channel settings");
                Assert(Trusted.IsAmd64(typeof(Checks).Assembly.Location) && !Trusted.IsAmd64(files[0]),"Reject non-x64 clients before changing files");
                foreach(var c in DiscordChannel.All)
                {
                    string cache=Path.Combine(root,c.Stem,"Cache");
                    Directory.CreateDirectory(cache);
                    File.WriteAllText(Path.Combine(cache,"example"),c.Label);
                }
                Cache.ClearRoot(Path.Combine(root,DiscordChannel.Ptb.Stem),new CleanResult(),()=>false);
                Assert(DiscordChannel.All.All(c=>File.Exists(Path.Combine(root,c.Stem,"Cache","example"))==(c!=DiscordChannel.Ptb)),
                    "PTB cache change leaves Canary and Stable intact");
                Assert(DiscordChannel.Choose("PTB",c=>false)==DiscordChannel.Ptb && DiscordChannel.Choose(null,c=>c==DiscordChannel.Canary)==DiscordChannel.Canary &&
                    DiscordChannel.Choose("unexpected",c=>true)==DiscordChannel.Stable,"Remember missing client and auto-select installed channel");
                var rows=new List<Connections.Row>{
                    new Connections.Row{Pid=11,Port=10808,State=2,Local=true},new Connections.Row{Pid=12,Port=3128,State=2,Local=true}};
                var owners=new HashSet<int>{11};
                Func<int,string> image=pid=>pid==12?@"C:\RouteShift\RouteShift.exe":"Happ.exe";
                var other=NetworkContext.Detect(rows,owners,3128,"http=localhost:3128;https=127.0.0.1:3128",false,image);
                Assert(other.RouteShift && other.PortOwner=="RouteShift" && other.Proxy,"RouteShift owns a conflicting listener and Windows proxy");
                Assert(!NetworkContext.Detect(rows,owners,10808,"127.0.0.1:10808",false,image).Proxy,"Exclude Happ and unused proxy listeners");
                Assert(NetworkContext.Detect(rows,owners,10808,"",true,image).Proxy &&
                    !NetworkContext.Detect(rows,owners,10808,"",false,image).RouteShift,"Automatic configuration and unrelated listener");
                Assert(NetworkContext.Detect(rows,owners,10808,"proxy.example:8080",false,image).Proxy,"External proxy without capturing server name");
                Assert(NetworkContext.IsVpn(NetworkInterfaceType.Ppp,"WAN",true) && NetworkContext.IsVpn(NetworkInterfaceType.Ethernet,"WireGuard",true)
                    && !NetworkContext.IsVpn(NetworkInterfaceType.Tunnel,"Happ TUN",true) && !NetworkContext.IsVpn(NetworkInterfaceType.Tunnel,"VPN",false),"Active VPN markers only");
                var s=new Snapshot{Discord="discord",Happ="happ",Files=Layout.Preferred(10808),Test=new Probe{Socks=true,Udp=true,Port=10808},
                    Processes=1,Loaded=true,Context=other};
                var d=new Diagnostic{Tls=true,Dns=true,Stun=true,Route=s.Route};
                Assert(Advice.For(s,d,false,false).Key=="DiagReady","Healthy proxy is not a conflict");
                s.Context=new NetworkContext{Vpn=true};
                Assert(Advice.For(s,d,false,false).Action==Fix.Test,"VPN route changes invalidate earlier results");
                d.Route=s.Route;
                d.Tls=false;
                Assert(Advice.For(s,d,false,false).Action==Fix.Vpn,"Offer VPN review for TLS failure");
                s.Context=other;d.Tls=true;d.Route=s.Route;
                d.Stun=false;d.First=d.Second=Datagram.NoReply;
                Assert(Advice.For(s,d,false,false).Key=="DiagServer","Two missing STUN replies with working TLS");
                d.Tls=false;
                Assert(Advice.For(s,d,false,false).Action==Fix.Proxy,"Network conflict offers a review");
                d.Dns=false;
                Assert(Advice.For(s,d,false,false).Action==Fix.Network,"DNS failure takes priority");
                d.Route="stale";
                Assert(Advice.For(s,d,false,false).Action==Fix.Test,"Ignore stale network diagnosis");
                Assert(Advice.For(s,d,true,false).Action==Fix.Undo,"Pending recovery takes priority");
                s.Test=new Probe();s.Options.Known=s.Options.Occupied=true;
                Assert(Advice.For(s,null,false,false).Action==Fix.Connect,"Repair occupied port through existing checks");
                s.Test.AuthRequired=true;
                Assert(Advice.For(s,null,false,false).Action==Fix.Happ && !s.Options.CanRepair(s),"Do not remove proxy authentication");
                s.Test.AuthRequired=false;
                s.OtherClient=true;
                Assert(!s.Options.CanRepair(s) && Advice.For(s,null,false,false).Action==Fix.Happ,"Other active channel protects shared Happ settings");
            }
            finally {Directory.Delete(root,true);}
        }
    }
}
