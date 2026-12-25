using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Runtime.InteropServices;

namespace VoxBridge
{
    // IP Helper gives PIDs without running netstat or reading packet contents.
    internal static class Connections
    {
        [DllImport("iphlpapi.dll")]
        static extern int GetExtendedTcpTable(IntPtr table, ref int size, bool sort, int family, int tableClass, int reserved);
        [DllImport("iphlpapi.dll")]
        static extern int GetExtendedUdpTable(IntPtr table, ref int size, bool sort, int family, int tableClass, int reserved);

        internal sealed class Row
        {
            public int Pid, State, Port, PeerPort;
            public bool Local, PeerLocal;
        }

        static int Port(IntPtr p, int offset)
        {
            return (Marshal.ReadByte(p,offset)<<8) + Marshal.ReadByte(p,offset+1);
        }

        internal static List<Row> Read(bool udp)
        {
            int size = 0;
            IntPtr mem = IntPtr.Zero;
            try
            {
                for (int attempt=0;attempt<5;attempt++)
                {
                    int result = udp ? GetExtendedUdpTable(mem,ref size,false,2,1,0) :
                                      GetExtendedTcpTable(mem,ref size,false,2,5,0);
                    if (result==122 && size>0 && size<64*1024*1024)
                    {
                        if (mem!=IntPtr.Zero) { Marshal.FreeHGlobal(mem); mem=IntPtr.Zero; }
                        size+=4096;
                        mem=Marshal.AllocHGlobal(size);
                        continue;
                    }
                    if (result!=0 || mem==IntPtr.Zero) break;
                    int count=Marshal.ReadInt32(mem);
                    int stride=udp?12:24;
                    if (count<0 || count>(size-4)/stride) break;
                    var rows=new List<Row>(count);
                    for (int i=0;i<count;i++)
                    {
                        IntPtr p=IntPtr.Add(mem,4+i*stride);
                        int addr=Marshal.ReadInt32(p,udp?0:4);
                        rows.Add(new Row {
                            Pid=Marshal.ReadInt32(p,stride-4),
                            State=udp?0:Marshal.ReadInt32(p), Port=Port(p,udp?4:8),
                            Local=addr==0 || addr==0x0100007f, PeerLocal=!udp && Marshal.ReadInt32(p,12)==0x0100007f,
                            PeerPort=udp?0:Port(p,16)
                        });
                    }
                    return rows;
                }
                throw new UserError(L.Key("NoConnections"));
            }
            finally { if (mem!=IntPtr.Zero) Marshal.FreeHGlobal(mem); }
        }

        internal static int[] Listeners(IEnumerable<Row> rows, HashSet<int> owners,int previous)
        {
            return rows.Where(r=>r.State==2 && r.Local && owners.Contains(r.Pid) && r.Port>0)
                .Select(r=>r.Port).Distinct().OrderBy(n=>n==previous?0:n==10808?1:n==1080?2:3)
                .ThenBy(n=>n).ToArray();
        }
    }

    internal sealed class Probe
    {
        internal bool Socks, Udp, AuthRequired;
        internal double Ms;
        internal int Port;
        internal string Error="";
        internal bool Ready { get {return Socks && Udp;} }
    }

    internal enum Datagram { Untested, Confirmed, NoReply, DnsError, RelayError }
    internal enum RouteState { Working, TryAnotherServer, Dns, Local, Inconclusive, Offline }
    internal sealed class Diagnostic
    {
        internal bool Dns, Tls, Stun;
        internal string Route="",Provider="";
        internal Datagram First,Second;
        internal RouteState Verdict
        {
            get
            {
                if(Stun) return RouteState.Working;
                if(First==Datagram.RelayError || Second==Datagram.RelayError) return RouteState.Local;
                if(!Dns || (First==Datagram.DnsError && Second==Datagram.DnsError)) return RouteState.Dns;
                if(!Tls) return RouteState.Offline;
                return First==Datagram.NoReply && Second==Datagram.NoReply ?
                    RouteState.TryAnotherServer : RouteState.Inconclusive;
            }
        }
        internal string DnsInfo=L.Key("Untested"), TlsInfo=L.Key("Untested"), UdpInfo=L.Key("Untested");
        internal DateTime Time;
        internal int Port;
        internal double UdpMs, TlsMs;
        internal bool Ok { get { return Dns && Tls && Stun; } }
    }

    internal static class Socks
    {
        const string DiscordHost="discord.com", StunHost="stun.cloudflare.com", OtherStun="stun.l.google.com";

        internal static byte[] Exact(Stream stream,int size)
        {
            var data=new byte[size];
            int pos=0;
            while(pos<size)
            {
                int n=stream.Read(data,pos,size-pos);
                if (n==0) throw new EndOfStreamException(L.Key("Disconnected"));
                pos+=n;
            }
            return data;
        }

        static NetworkStream Hello(TcpClient client,int port,int timeout)
        {
            client.NoDelay=true;
            client.ReceiveTimeout=client.SendTimeout=timeout;
            var t=client.ConnectAsync(IPAddress.Loopback,port);
            if(!t.Wait(timeout)) throw new TimeoutException();
            var stream=client.GetStream();
            stream.Write(new byte[]{5,1,0},0,3);
            byte[] hello=Exact(stream,2);
            if(hello[0]!=5) throw new InvalidDataException(L.Key("NoSocks"));
            if(hello[1]!=0) throw new AuthenticationException(L.Key("AuthNeeded"));
            return stream;
        }

        static byte[] Command(byte cmd, IPAddress ip, int port)
        {
            byte[] arg=new byte[]{5,cmd,0,1,0,0,0,0,(byte)(port>>8),(byte)port};
            Array.Copy(ip.GetAddressBytes(),0,arg,4,4);
            return arg;
        }

        static IPEndPoint Request(NetworkStream s,byte cmd,IPAddress ip,int port,string host=null)
        {
            byte[] b=Command(cmd,ip,port);
            if(host!=null)
            {
                var name=System.Text.Encoding.ASCII.GetBytes(host);
                b=new byte[]{5,1,0,3,(byte)name.Length}.Concat(name).Concat(new[]{(byte)(port>>8),(byte)port}).ToArray();
            }
            s.Write(b,0,b.Length);
            var head=Exact(s,4);
            if(head[0]!=5 || head[2]!=0) throw new InvalidDataException(L.Key("InvalidSocks"));
            if(head[1]!=0) throw new InvalidDataException((cmd==3?L.Key("DeniedUdp"):L.Key("DeniedTcp"))+L.Key("Code")+head[1]+").");
            if(head[3]!=1) throw new InvalidDataException(L.Key("NeedIpv4"));
            var address=new IPAddress(Exact(s,4));
            byte[] p=Exact(s,2);
            int relayPort=(p[0]<<8)+p[1];
            if(cmd==3 && (relayPort==0 || (!address.Equals(IPAddress.Loopback) && !address.Equals(IPAddress.Any))))
                throw new InvalidDataException(L.Key("NoUdpAddress"));
            return new IPEndPoint(address.Equals(IPAddress.Any)?IPAddress.Loopback:address,relayPort);
        }

        internal static Probe Check(int port,int timeout)
        {
            var p=new Probe{Port=port};
            try
            {
                using(var c=new TcpClient(AddressFamily.InterNetwork))
                {
                    var clock=Stopwatch.StartNew();
                    var s=Hello(c,port,timeout);
                    p.Socks=true;
                    Request(s,3,IPAddress.Any,0);
                    p.Udp=true;
                    p.Ms=clock.Elapsed.TotalMilliseconds;
                }
            }
            catch(Exception e)
            {
                p.AuthRequired=e is AuthenticationException;
                p.Error=e is InvalidDataException || p.AuthRequired?e.Message:p.Socks?L.Key("NoUdpConfirm"):L.Key("NoLocalSocks");
            }
            return p;
        }

        internal static Probe Select(int[] ports,Func<int,Probe> check)
        {
            var best=new Probe();
            foreach(int port in ports)
            {
                var response=check(port);
                if(response.Ready) return response;
                if(response.Socks || best.Port==0 || (response.AuthRequired && !best.Socks)) best=response;
            }
            return best;
        }

        static IPAddress Resolve(string host)
        {
            var job=Dns.GetHostAddressesAsync(host);
            if(!job.Wait(3500)) throw new TimeoutException();
            var address=job.Result.FirstOrDefault(a=>a.AddressFamily==AddressFamily.InterNetwork &&
                !IPAddress.IsLoopback(a) && !a.Equals(IPAddress.Any));
            if(address==null) throw new IOException();
            return address;
        }

        internal static bool Updates(int port)
        {
            const string server="updates.discord.com";
            try
            {
                using(var c=new TcpClient(AddressFamily.InterNetwork))
                {
                    var ns=Hello(c,port,3600);
                    Request(ns,1,IPAddress.Any,443,server);
                    using(var ssl=new SslStream(ns,false))
                        return ssl.AuthenticateAsClientAsync(server,null,SslProtocols.Tls12,false).Wait(4500);
                }
            }
            catch {return false;}
        }

        static void CheckTls(Diagnostic d)
        {
            try
            {
                var addr=Resolve(DiscordHost);
                d.Dns=true;
                d.DnsInfo=L.Key("Ipv4Ok");
                using(var c=new TcpClient(AddressFamily.InterNetwork))
                {
                    var timer=Stopwatch.StartNew();
                    var ns=Hello(c,d.Port,4500);
                    Request(ns,1,addr,443);
                    using(var ssl=new SslStream(ns,false))
                    {
                        var handshake=ssl.AuthenticateAsClientAsync(DiscordHost,null,SslProtocols.Tls12,false);
                        if (!handshake.Wait(5000)) throw new TimeoutException();
                        d.Tls=true;
                        d.TlsMs=timer.Elapsed.TotalMilliseconds;
                        d.TlsInfo=L.Key("TlsHapp")+d.TlsMs.ToString("0")+L.Key("Ms");
                    }
                }
            }
            catch(Exception ex)
            {
                if(!d.Dns) { d.DnsInfo=L.Key("NoIpv4"); d.TlsInfo=L.Key("WaitingDns"); }
                else d.TlsInfo=ex is InvalidDataException ? ex.Message : L.Key("NoTls");
            }
        }

        internal static byte[] Binding(IPAddress addr,int port=3478)
        {
            var req=new byte[30];
            var header=Command(0,addr,port);
            header[0]=0;
            Array.Copy(header,req,10);
            req[11]=1;
            req[14]=0x21; req[15]=0x12; req[16]=0xa4; req[17]=0x42;
            byte[] tx=new byte[12];
            using(var rng=RandomNumberGenerator.Create()) rng.GetBytes(tx);
            Array.Copy(tx,0,req,18,12);
            return req;
        }

        internal static bool IsReply(byte[] req, byte[] reply)
        {
            if(reply==null || reply.Length<30 || req.Length!=30 || reply[10]!=1 || reply[11]!=1 ||
                30+reply[12]*256+reply[13]!=reply.Length || reply[13]%4!=0) return false;
            for(int i=0;i<30;i++)
                if((i<10 || i>=14) && req[i]!=reply[i]) return false;
            return true;
        }

        // Send only to the loopback relay. Each endpoint gets a new UDP association.
        internal static Datagram ProbeStun(int port,bool fallback,out double delay)
        {
            delay=0;
            IPAddress remote;
            try {remote=Resolve(fallback?OtherStun:StunHost);}
            catch {return Datagram.DnsError;}
            try
            {
                using(var c=new TcpClient(AddressFamily.InterNetwork))
                using(var udp=new UdpClient(new IPEndPoint(IPAddress.Loopback,0)))
                {
                    var ns=Hello(c,port,2100);
                    var relay=Request(ns,3,IPAddress.Any,0);
                    udp.Connect(relay);
                    for(int i=0;i<2;i++)
                    {
                        var packet=Binding(remote,fallback?19302:3478);
                        udp.Client.ReceiveTimeout=i==0?1300:2100;
                        var timer=Stopwatch.StartNew();
                        udp.Send(packet,packet.Length);
                        IPEndPoint from=null;
                        try
                        {
                            var response=udp.Receive(ref from);
                            if(IsReply(packet,response))
                            {
                                delay=timer.Elapsed.TotalMilliseconds;
                                return Datagram.Confirmed;
                            }
                        }
                        catch(SocketException e)
                        {
                            if(e.SocketErrorCode!=SocketError.TimedOut) return Datagram.RelayError;
                        }
                    }
                    return Datagram.NoReply;
                }
            }
            catch {return Datagram.RelayError;}
        }

        static void CheckStun(Diagnostic d)
        {
            d.First=ProbeStun(d.Port,false,out d.UdpMs);
            if(d.First!=Datagram.Confirmed)
                d.Second=ProbeStun(d.Port,true,out d.UdpMs);
            d.Stun=d.First==Datagram.Confirmed || d.Second==Datagram.Confirmed;
            if(d.Stun)
            {
                d.Provider=d.First==Datagram.Confirmed?"Cloudflare":"Google";
                d.UdpInfo=L.Key("StunHapp")+d.Provider+"  ·  "+d.UdpMs.ToString("0")+L.Key("Ms");
            }
        }

        internal static Diagnostic Run(int port)
        {
            var d=new Diagnostic{Port=port};
            Task.WaitAll(Task.Run(()=>CheckTls(d)),Task.Run(()=>CheckStun(d)));
            switch(d.Verdict)
            {
                case RouteState.TryAnotherServer: d.UdpInfo=L.Key("SwitchUdp");break;
                case RouteState.Local: d.UdpInfo=L.Key("LocalUdpError");break;
                case RouteState.Offline: d.UdpInfo=L.Key("OfflineBoth");break;
                case RouteState.Dns: d.UdpInfo=L.Key("DnsError");break;
                case RouteState.Inconclusive: d.UdpInfo=L.Key("NotEnoughData");break;
            }
            d.Time=DateTime.Now;
            return d;
        }
    }
}
