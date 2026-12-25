using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace VoxBridge
{
    internal static partial class Checks
    {
        static int count;
        static void Assert(bool ok,string name)
        {
            if(!ok) throw new Exception("Test failed: "+name);
            Console.WriteLine("OK "+name); count++;
        }

        static void Live(bool network)
        {
            var s=Clients.Capture(0);
            Console.WriteLine("Network: "+L.Render(s.Context.Summary)+" / "+L.Render(L.Key(Advice.For(s,null,false,false).Key)));
            Console.WriteLine("Happ {0}, Discord {1} loaded {2} known {3} config {4}, TCP {5}, UDP {6}",
              s.Happ!=null,s.Version,s.Loaded,s.Files!=null && s.Files.Known,s.Files==null?0:s.Files.Port,s.Tcp,s.UdpSockets);
            Console.WriteLine("SOCKS {0} UDP {1}, port {2}, {3} ms stage {4}",s.Test.Socks,s.Test.Udp,s.Test.Port,s.Test.Ms,Plan.Next(s,false));
            if(s.Happ!=null) Trusted.Require(s.Happ,true);
            if(s.Discord!=null) Trusted.Require(s.Discord,false);
            Console.WriteLine("Signature verification passed");
            if(network && s.Test.Ready)
            {
                var d=Socks.Run(s.Test.Port);
                Console.WriteLine("Happ settings: "+L.Render(s.Options.Info(s.Test))+", known="+s.Options.Known+", valid port="+(!s.Options.BrokenPort)+", owner="+(s.Options.Owner!=0));
                double fallback;
                d.Route=s.Route;
                var advice=Advice.For(s,d,false,false);
                Console.WriteLine(L.Render(L.Key(advice.Key)+" / "+advice.Detail));
                Console.WriteLine("Secondary endpoint via Happ: "+Socks.ProbeStun(s.Test.Port,true,out fallback)+" / "+fallback+" ms");
                Console.WriteLine("Update TLS over Happ: "+Socks.Updates(s.Test.Port));
                Console.WriteLine(L.Render("Live: "+d.DnsInfo+" / "+d.TlsInfo+" / "+d.UdpInfo));
            }
        }

        [STAThread]
        static int Main(string[] args)
        {
            Console.OutputEncoding=Encoding.UTF8;
            var language=args.FirstOrDefault(a=>a.StartsWith("--lang="));
            L.Select(language==null?"ru":language.Substring(7));
            try
            {
                if(args.Contains("--github"))
                {
                    var r=ReleaseInfo.Latest();
                    var bytes=r.Download();
                    Console.WriteLine("Verified GitHub release "+r.Version+" / "+bytes.Length+" bytes / "+Layout.Hash(bytes));
                }
                else if(args.Contains("--live")) Live(args.Contains("--net"));
                else {
                    RunCases();
                    var fixture=args.FirstOrDefault(a=>a.StartsWith("--upgrade="));
                    if(fixture!=null) UpdateFiles(fixture.Substring(10));
#if WITH_UI
                    if(args.Contains("--package")) VerifyPackage();
                    if(args.Contains("--flows") || args.Contains("--interruptions")) Interface.RunFlows(args.Contains("--interruptions"));
                    if(args.Contains("--render")) Render(args);
#endif
                    Console.WriteLine("Passed "+count+" tests.");
                }
                return 0;
            } catch(Exception ex){Console.WriteLine(L.Render(ex.ToString())); return 1;}
        }
        internal static void Verify(bool result,string name) {Assert(result,name);}
        static void RunCases()
        {
            Assert(Layout.Preferred(10808).Full,"Embedded resources and hashes");
            var english=L.Load("en");
            foreach(string code in L.Codes)
            {
                var entries=L.Load(code);
                Assert(english.Count==entries.Count && english.Keys.All(k=>entries.ContainsKey(k) &&
                    !String.IsNullOrWhiteSpace(entries[k])),"Complete language catalog "+code);
            }
            Assert(L.Render(L.Key("Hours")+5+L.Key("Minutes"))==L.Text("Hours")+5+L.Text("Minutes"),"Retained messages");
            Assert(History.Delay(0.01)==(L.Code=="en"?"<0.1":"<0,1"),"Decimal separator for sub-millisecond results");
            Assert(LaunchHealth.IsUpdateTitle("Перевіряємо оновлення…") && LaunchHealth.IsUpdateTitle("Проверка обновлений") &&
                LaunchHealth.IsUpdateTitle("Checking for updates") && !LaunchHealth.IsUpdateTitle("Discord"),"Updater independent of UI language");
            FilesAndCache();
            Protocol();
            Logic();
            HappCases();
            Features();
            UpdateCases();
        }
    }
}
