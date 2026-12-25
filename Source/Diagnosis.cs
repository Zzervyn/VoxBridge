using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Net.NetworkInformation;
using Microsoft.Win32;

namespace VoxBridge
{
    // Keep only signals that help decide the next action. No proxy credentials, URLs or adapter names.
    internal sealed class NetworkContext
    {
        internal bool RouteShift,Proxy,Vpn,Incomplete;
        internal string PortOwner="";
        string configuration="";
        internal string Marker
        {
            get {return (RouteShift?"R":"")+(Proxy?"P":"")+(Vpn?"V":"")+configuration;}
        }
        internal string Summary
        {
            get
            {
                var parts=new List<string>();
                if(RouteShift) parts.Add("RouteShift");
                if(Proxy) parts.Add(L.Key("OtherProxy"));
                if(Vpn) parts.Add("VPN");
                if(Incomplete) parts.Add(L.Key("PartialScan"));
                return parts.Count==0?L.Key("NoOverlap"):String.Join("  ·  ",parts);
            }
        }

        internal static bool IsVpn(NetworkInterfaceType kind,string name,bool up)
        {
            if(!up || name.IndexOf("Happ",StringComparison.OrdinalIgnoreCase)>=0) return false;
            if(kind==NetworkInterfaceType.Ppp) return true;
            return new[]{"VPN","WireGuard","Wintun","TAP-Windows","Tailscale","TUN Adapter","TUN Tunnel","ZeroTier"}
                .Any(n=>name.IndexOf(n,StringComparison.OrdinalIgnoreCase)>=0) ||
                (kind==NetworkInterfaceType.Tunnel && !new[]{"Teredo","ISATAP","6TO4"}.Any(n=>name.IndexOf(n,StringComparison.OrdinalIgnoreCase)>=0));
        }

        static int LocalPort(string entry)
        {
            string value=entry.Substring(entry.IndexOf('=')+1).Trim();
            Uri uri;
            if(!value.Contains("://")) value="http://"+value;
            return Uri.TryCreate(value,UriKind.Absolute,out uri) &&
                (uri.Host=="127.0.0.1" || uri.Host=="localhost") ? uri.Port : -1;
        }

        internal static NetworkContext Detect(IEnumerable<Connections.Row> rows,HashSet<int> owners,int socks,
            string server,bool pac,Func<int,string> image)
        {
            var result=new NetworkContext{Proxy=pac};
            var listeners=rows.Where(r=>r.Local && r.State==2).ToLookup(r=>r.Port);
            foreach(string proxy in server.Split(new[]{';',' ','\t'},StringSplitOptions.RemoveEmptyEntries))
            {
                var matches=listeners[LocalPort(proxy)];
                if(matches.Any() && matches.All(r=>owners.Contains(r.Pid))) continue;
                result.Proxy=true;
                if(matches.Any(r=>!owners.Contains(r.Pid) && String.Equals(Path.GetFileName(image(r.Pid)),"RouteShift.exe",StringComparison.OrdinalIgnoreCase)))
                    result.RouteShift=true;
            }
            foreach(var r in listeners[socks].Where(r=>!owners.Contains(r.Pid)))
            {
                string name=Path.GetFileNameWithoutExtension(image(r.Pid));
                if(String.Equals(name,"RouteShift",StringComparison.OrdinalIgnoreCase))
                {
                    result.RouteShift=true; result.PortOwner="RouteShift"; break;
                }
                // Do not include arbitrary process names or paths in copied reports.
                result.PortOwner=L.Key("OtherApp");
            }
            return result;
        }

        internal static NetworkContext Read(List<Connections.Row> rows,HashSet<int> owners,HappOptions options)
        {
            string proxy="";
            bool pac=false,partial=false;
            try
            {
                using(var k=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings"))
                {
                    if(k!=null)
                    {
                        if(Convert.ToString(k.GetValue("ProxyEnable",0))=="1") proxy=Convert.ToString(k.GetValue("ProxyServer",""));
                        pac=!String.IsNullOrWhiteSpace(k.GetValue("AutoConfigURL","") as string);
                    }
                }
            } catch(Exception){partial=true;}
            NetworkContext result;
            try {result=Detect(rows,owners,options.Known?options.Socks:0,proxy,pac,Clients.Image);}
            catch(Exception){result=new NetworkContext();partial=true;}
            result.Incomplete=partial;
            try
            {
                var ids=NetworkInterface.GetAllNetworkInterfaces().Where(n=>IsVpn(n.NetworkInterfaceType,
                    n.Name+" "+n.Description,n.OperationalStatus==OperationalStatus.Up)).Select(n=>n.Id).OrderBy(id=>id).ToArray();
                result.Vpn=ids.Length>0;
                if(result.Vpn || result.Proxy)
                    result.configuration=Layout.Hash(System.Text.Encoding.UTF8.GetBytes(proxy+"|"+pac+"|"+String.Join(",",ids)));
            } catch(Exception){result.Incomplete=true;}
            return result;
        }
    }

    internal enum Fix { Test, Retry, Choose, Undo, Happ, Connect, Start, Restart, Network, Proxy, Vpn, Settings }
    internal sealed class Advice
    {
        internal readonly string Key,Detail;
        internal readonly Fix Action;
        Advice(string key,Fix action,string detail=null)
        {
            Key=key; Action=action; Detail=detail??L.Key(key+"Hint");
        }

        internal static Advice For(Snapshot s,Diagnostic d,bool pending,bool startupIssue)
        {
            if(s==null) return new Advice("DiagScan",Fix.Retry);
            var stage=Plan.Next(s,pending);
            if(stage==Stage.NoDiscord) return new Advice("DiagClient",Fix.Choose,L.Key("InstallDiscord"));
            if(s.UnknownProcess) return new Advice("DiagUnknown",Fix.Retry,L.Key("ProcessDenied"));
            if(pending) return new Advice("DiagPending",Fix.Undo,L.Key("RollbackHint"));
            if(stage==Stage.Conflict) return new Advice("DiagFiles",Fix.Settings,s.Files.Problem);
            if(stage==Stage.NoHapp) return new Advice("NoHapp",Fix.Retry,L.Key("InstallHapp"));
            if(s.Test.AuthRequired) return new Advice("DiagAuth",Fix.Happ,L.Key("KeepAuth"));
            if(!s.Test.Socks && s.Options.BrokenPort)
            {
                bool repair=s.Options.CanRepair(s);
                string owner=s.Options.Occupied?s.Options.Socks+"  ·  "+s.Context.PortOwner+"   ": "";
                return new Advice(s.Options.Occupied?"DiagPort":"PortConflict",repair?Fix.Connect:Fix.Happ,
                    owner+L.Key(repair?"DiagRepairHint":s.OtherClient?"DiagSharedHint":"DiagPortHint"));
            }
            if(stage==Stage.NoUdp) return new Advice("DiagLocal",Fix.Happ,L.Key("UdpDenied"));
            if(stage==Stage.Waiting) return new Advice("DiagOffline",s.HappOpen?Fix.Happ:Fix.Connect,L.Key("ConnectServer"));
            if(d!=null && d.Route==s.Route && !d.Ok)
            {
                if(!d.Dns || d.Verdict==RouteState.Dns) return new Advice("DiagDns",Fix.Network);
                if(d.Verdict==RouteState.Local) return new Advice("DiagLocal",Fix.Happ);
                if(d.Verdict==RouteState.TryAnotherServer) return new Advice("DiagServer",Fix.Happ);
                if(!d.Tls && (s.Context.Proxy || s.Context.Vpn))
                    return new Advice("DiagRoute",s.Context.Proxy?Fix.Proxy:Fix.Vpn);
                return !d.Tls?new Advice("DiagTls",Fix.Happ):new Advice("DiagUdp",Fix.Test);
            }
            if(stage==Stage.Restart) return new Advice("NeedsRestart",Fix.Restart,s.OtherVersion?L.Key("NewVersion"):L.Key("RestartHint"));
            if(startupIssue || s.Hung) return new Advice("DiagStartup",Fix.Start);
            if(s.UpdateWindow) return new Advice("DiagUpdating",Fix.Retry,L.Key("WaitUpdate"));
            if(stage==Stage.NeedSetup) return new Advice("SetupDiscord",Fix.Start,L.Key("ReadyToSetup"));
            if(stage==Stage.Start) return new Advice("DiscordClosed",Fix.Start,L.Key("LaunchReady"));
            if(stage==Stage.Verifying) return new Advice("CheckModule",Fix.Retry,L.Key("ModulePending"));
            if(d==null || d.Route!=s.Route) return new Advice("DiagUntested",Fix.Test);
            return new Advice("DiagReady",Fix.Test);
        }
    }
}
