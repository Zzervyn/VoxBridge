using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Win32;

namespace VoxBridge
{
    internal sealed class HappOptions
    {
        internal const string Root=@"Software\Happ\OrganizationDefaults\Preferences";
        internal const string Ports=Root+@"\allowConnectionFromLAN";
        internal const string Name="Socks5Port";
        internal int Socks=10808, Http=10809;
        internal bool Known, Lan, Tun, SystemProxy, HttpOn, Occupied, CoreRunning, HasListeners, PortStored;
        bool readOnlyPorts;
        internal int Owner;
        internal string Marker="";
        internal string Mode { get {return !Known?L.Key("LocalProxy"):Tun?SystemProxy?L.Key("TunProxy"):"TUN":SystemProxy?L.Key("Proxy"):L.Key("LocalProxy");} }
        internal bool BrokenPort
        {
            get {return Known && (Socks<1 || Socks>65535 || Occupied ||
                        ((HttpOn || SystemProxy) && Socks==Http));}
        }
        internal bool CanRepair(Snapshot s)
        {
            return BrokenPort && !readOnlyPorts && !s.Test.Socks && !s.Test.AuthRequired && !CoreRunning && !HasListeners &&
                !Tun && !Lan && s.UdpSockets==0 && !s.UnknownProcess && !s.OtherClient && s.Happ!=null;
        }
        internal string Info(Probe p)
        {
            if(p.Ready)
                return Mode+"  ·  127.0.0.1:"+p.Port+(Known && Socks!=p.Port?L.Key("DetectedPort"):"  ·  SOCKS5 + UDP");
            if(p.AuthRequired) return L.Key("AuthEnabled");
            if(p.Socks) return L.Key("AssociateDenied");
            if(BrokenPort) return L.Key("PortInvalid");
            if(Tun) return L.Key("NeedLocal");
            return L.Key("PortUnavailable");
        }
        static bool Flag(RegistryKey k,string name)
        {
            if(k==null) return false;
            string v=Convert.ToString(k.GetValue(name,""));
            return v=="1" || String.Equals(v,"true",StringComparison.OrdinalIgnoreCase);
        }
        static bool ParsePort(object value,int fallback,out int port)
        {
            port=fallback;
            if(value==null) return true;
            if(value is int){port=(int)value;return true;}
            return value is string && Int32.TryParse(((string)value).Trim(),
                System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out port);
        }

        internal void ReadPorts(object socks,object http)
        {
            // Different Happ versions use different registry types. Only edit known DWORD settings.
            readOnlyPorts=(socks!=null && !(socks is int)) || (http!=null && !(http is int));
            int local,web;
            if(!ParsePort(socks,10808,out local) || !ParsePort(http,10809,out web)) return;
            Socks=local;Http=web;Known=true;PortStored=socks!=null;
        }
        internal static HappOptions Read()
        {
            var a=new HappOptions();
            try
            {
                using(var root=Registry.CurrentUser.OpenSubKey(Root))
                {
                    if(root==null) return a;
                    // Retain only an in-memory marker, never a server name, subscription or address.
                    string id=Convert.ToString(root.GetValue("lastServerGuid",""));
                    if(id.Length>0) a.Marker=Layout.Hash(Encoding.UTF8.GetBytes(id));
                    a.Lan=Flag(root,"allowConnectionFromLAN");
                    using(var k=root.OpenSubKey("AdvancedSettings"))
                    {
                        a.Tun=Flag(k,"tun");
                        a.SystemProxy=Flag(k,"systemProxy");
                    }
                    using(var k=root.OpenSubKey("Inbounds")) a.HttpOn=Flag(k,"httpEnabled");
                    using(var k=root.OpenSubKey("allowConnectionFromLAN"))
                    {
                        if(k==null) return a;
                        a.ReadPorts(k.GetValue(Name),k.GetValue("HTTPPort"));
                    }
                }
            }
            catch { a.Known=false; }
            return a;
        }

        internal void Bind(List<Connections.Row> rows,HashSet<int> owners,int actual)
        {
            foreach(var r in rows.Where(row=>row.Local && row.State==2))
            {
                if(owners.Contains(r.Pid))
                {
                    HasListeners=true;
                    if(r.Port==actual) Owner=r.Pid;
                }
                else if(r.Port==Socks) Occupied=true;
            }
        }

        internal int ChoosePort(Func<int,bool> available)
        {
            foreach(int n in new[]{10808,1080,2080,10810,10811,10812,10813,10814,10815,10816})
                if(n!=Socks && n!=Http && available(n)) return n;
            return 0;
        }
    }

    // Only the existing desktop preference for the local SOCKS5 port can be changed.
    // The operation is conditional on both the previous value and the current application state.
    internal sealed class PortEdit
    {
        internal int Old,Next;
        internal bool Existed;
        internal bool Matches(object value,bool undo)
        {
            if(undo) return value is int && (int)value==Next;
            if(!Existed) return value==null;
            return value is int && (int)value==Old;
        }
        internal static bool Free(int n)
        {
            try
            {
                using(var socket=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp))
                {
                    socket.ExclusiveAddressUse=true;
                    socket.Bind(new IPEndPoint(IPAddress.Loopback,n));
                }
                return true;
            }
            catch {return false;}
        }
        static string FileName {get{return Path.Combine(Clients.Home,"happ-port.backup");}}
        internal bool Write(bool undo)
        {
            using(var key=Registry.CurrentUser.OpenSubKey(HappOptions.Ports,true))
            {
                if(key==null || !Matches(key.GetValue(HappOptions.Name),undo)) return false;
                if(!undo)
                {
                    if(!Free(Next)) return false;
                    Backup.Save(FileName,Encoding.ASCII.GetBytes("Socks5Port="+(Existed?Old.ToString():"default")+
                        "\r\nNewPort="+Next+"\r\n"));
                }
                if(undo && !Existed) key.DeleteValue(HappOptions.Name,false);
                else key.SetValue(HappOptions.Name,undo?Old:Next,RegistryValueKind.DWord);
                return true;
            }
        }
        internal static PortEdit Apply(Snapshot s)
        {
            if(s.HappOpen || !s.Options.CanRepair(s)) return null;
            Trusted.Require(s.Happ,true);
            var info=FileVersionInfo.GetVersionInfo(s.Happ);
            if(info.FileMajorPart!=4 || info.FileMinorPart!=8) return null;
            int port=s.Options.ChoosePort(Free);
            if(port==0) return null;
            var edit=new PortEdit{Old=s.Options.Socks,Next=port,Existed=s.Options.PortStored};
            return edit.Write(false)?edit:null;
        }
    }
}
