using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Security.Cryptography;
using System.Collections.Generic;

namespace VoxBridge
{
    internal sealed class Layout
    {
        internal static readonly string[] Names={"proxy.txt","force-proxy.dll","DWrite.dll"};
        internal static readonly string[] Hashes={null,
            "4D0E65B7B482006B5B63E2FBE475EC8AC2D4973CFCEACB546C745F4ECF9E0532",
            "E37DCA351CAB8789819CF6CAB818E159B03ABDE93B73D9CE4CD164C3D2203E6E"};
        internal readonly byte[][] Data=new byte[3][];
        internal string Problem="";
        internal int Port;
        internal bool Empty {get{return Data.All(b=>b==null) && Problem=="";}}
        internal bool Known {get{return Problem=="";}}
        internal bool Full {get{return Known && Data.All(b=>b!=null);}}
        internal bool Match(int port) {return Full && port>0 && Port==port;}

        internal static string Hash(byte[] data)
        {
            using(var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","");
        }

        internal static bool Equal(byte[] a,byte[] b)
        {
            return a==b || (a!=null && b!=null && a.SequenceEqual(b));
        }

        internal static bool SameFiles(Layout first,Layout second)
        {
            if(first==null || second==null || !first.Known || !second.Known) return false;
            for(int i=0;i<Names.Length;i++) if(!Equal(first.Data[i],second.Data[i])) return false;
            return true;
        }

        internal static byte[] Load(string folder,int i)
        {
            string path=Path.Combine(folder,Names[i]);
            if(Directory.Exists(path)) throw new UserError(L.Key("ExpectedFile")+Names[i]+L.Key("FoundFolder"));
            if(!File.Exists(path)) return null;
            var fi=new FileInfo(path);
            if((fi.Attributes&FileAttributes.ReparsePoint)!=0 || fi.Length>(i==0?8192:1024*1024))
                throw new UserError(L.Key("File")+Names[i]+L.Key("UnexpectedFile"));
            return File.ReadAllBytes(path);
        }

        static int LocalConfig(byte[] data)
        {
            var dict=new Dictionary<string,string>();
            foreach(string l in Encoding.UTF8.GetString(data).Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries))
            {
                string line=l.TrimEnd('\r');
                if(line=="") continue;
                int eq=line.IndexOf('=');
                if(eq<1 || !line.StartsWith("SOCKS5_PROXY_",StringComparison.Ordinal) || eq<14) return 0;
                string key=line.Substring(13,eq-13),val=line.Substring(eq+1);
                if(dict.ContainsKey(key)) return 0;
                if(key=="ADDRESS") {if(val!="127.0.0.1") return 0;}
                else if(key=="LOGIN" || key=="PASSWORD") { if(val!="" && val!="empty") return 0; }
                else if(key!="PORT") return 0;
                dict[key]=val;
            }
            int port;
            if(!dict.ContainsKey("ADDRESS") || !dict.ContainsKey("PORT") ||
                !int.TryParse(dict["PORT"],out port) || port<1 || port>65535 || port.ToString()!=dict["PORT"]) return 0;
            return port;
        }

        internal static Layout Read(string folder)
        {
            var state=new Layout();
            try
            {
                for(int i=0;i<3;i++)
                {
                    var value=state.Data[i]=Load(folder,i);
                    if(value==null) continue;
                    if(i==0)
                    {
                        state.Port=LocalConfig(value);
                        if(state.Port==0) state.Problem=L.Key("CustomSettings");
                    }
                    else if(Hash(value)!=Hashes[i])
                        state.Problem=Names[i]+L.Key("DifferentFile");
                }
                if(state.Data[0]!=null && state.Data[1]==null && state.Data[2]==null)
                    state.Problem=L.Key("ExistingProxy");
            }
            catch(UserError e) {state.Problem=e.Message;}
            catch(IOException) {state.Problem=L.Key("NoFileAccess");}
            catch(UnauthorizedAccessException) {state.Problem=L.Key("NoFileAccess");}
            return state;
        }

        internal static Layout Preferred(int port)
        {
            if(port<1 || port>65535) throw new ArgumentOutOfRangeException("port");
            var state=new Layout{Port=port};
            state.Data[0]=Encoding.ASCII.GetBytes("SOCKS5_PROXY_ADDRESS=127.0.0.1\r\nSOCKS5_PROXY_PORT="+port+"\r\n");
            for(int i=1;i<3;i++)
            {
                using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Payload."+Names[i]))
                using(var memory=new MemoryStream())
                {
                    if(stream==null) throw new UserError(L.Key("NoModule"));
                    stream.CopyTo(memory);
                    if(Hash(state.Data[i]=memory.ToArray())!=Hashes[i]) throw new UserError(L.Key("BrokenModule"));
                }
            }
            return state;
        }
    }

    internal sealed class PortChangedException : IOException
    {
        internal PortChangedException():base(L.Key("RetryPort")) {}
    }

    internal static class Backup
    {
        internal static void Save(string path,byte[] bytes)
        {
            string directory=Path.GetDirectoryName(path);
            Directory.CreateDirectory(directory);
            // Keep the temporary name short even for a long destination name.
            string temp=Path.Combine(directory,Path.GetRandomFileName());
            bool owned=false;
            try
            {
                using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    owned=true;
                    f.Write(bytes,0,bytes.Length);
                    f.Flush(true);
                }
                if(File.Exists(path)) File.Replace(temp,path,null);
                else File.Move(temp,path);
                owned=false;
            }
            finally { if(owned && File.Exists(temp)) File.Delete(temp); }
        }

        static byte[] Encode(Layout before,Layout after)
        {
            using(var ms=new MemoryStream())
            using(var bw=new BinaryWriter(ms))
            {
                bw.Write(1);
                foreach(var state in new[]{before,after})
                foreach(var bytes in state.Data)
                {
                    bw.Write(bytes==null?-1:bytes.Length);
                    if(bytes!=null) bw.Write(bytes);
                }
                bw.Flush();
                return ProtectedData.Protect(ms.ToArray(),null,DataProtectionScope.CurrentUser);
            }
        }

        static Layout[] Decode(string file)
        {
            var states=new[]{new Layout(),new Layout()};
            if(new FileInfo(file).Length>1024*1024) throw new UserError(L.Key("BackupUnreadable"));
            using(var ms=new MemoryStream(ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser)))
            using(var br=new BinaryReader(ms))
            {
                if(br.ReadInt32()!=1) throw new UserError(L.Key("BackupFormat"));
                foreach(var state in states)
                for(int i=0;i<3;i++)
                {
                    int n=br.ReadInt32();
                    if(n==-1) continue;
                    if(n<=0 || n>256*1024) throw new InvalidDataException();
                    var b=state.Data[i]=br.ReadBytes(n);
                    if(n!=b.Length || (i>0 && Layout.Hash(b)!=Layout.Hashes[i])) throw new InvalidDataException();
                }
            }
            return states;
        }

        static void Set(string folder,Layout from,Layout to,bool allowPartial,Action<int> onWrite)
        {
            // Validate every file before changing the first one. Never undo over another tool.
            Func<int,bool> needsWrite=i=>{
                byte[] curr=Layout.Load(folder,i);
                bool same=Layout.Equal(curr,to.Data[i]);
                if(!Layout.Equal(curr,from.Data[i]) && !(same && allowPartial))
                    throw new UserError(Layout.Names[i]+L.Key("ChangedElsewhere"));
                return !same;
            };
            for(int i=0;i<3;i++) needsWrite(i);
            foreach(var i in (to.Data[2]==null?new[]{2,1,0}:new[]{0,1,2}))
            {
                if(!needsWrite(i)) continue;
                string file=Path.Combine(folder,Layout.Names[i]);
                if(to.Data[i]==null) File.Delete(file); else Save(file,to.Data[i]);
                if(onWrite!=null) onWrite(i);
                if(!Layout.Equal(Layout.Load(folder,i),to.Data[i])) throw new UserError(L.Key("WriteFailed"));
            }
        }

        internal static void Recover(string folder,string path)
        {
            var old=Decode(path);
            Set(folder,old[1],old[0],true,null);
            File.Delete(path);
        }

        internal static void Commit(string folder,string path,Layout before,Layout next,Action<int> onWrite)
        {
            if(!before.Known) throw new UserError(before.Problem);
            string pending=path+".pending";
            if(File.Exists(pending)) throw new UserError(L.Key("UndoFirst"));
            byte[] data=Encode(before,next);
            Save(pending,data);
            try
            {
                Set(folder,before,next,false,onWrite);
                if(File.Exists(path)) File.Replace(pending,path,null);
                else File.Move(pending,path);
            }
            catch
            {
                try { Recover(folder,pending); }
                catch {throw new UserError(L.Key("UndoRequired"));}
                throw;
            }
        }
        internal static string PathFor(string exe)
        {
            string name=Path.GetFileNameWithoutExtension(exe);
            string prefix=name.Equals("Discord",StringComparison.OrdinalIgnoreCase)?"":name+"-";
            return Path.Combine(Clients.Home,prefix+Path.GetFileName(Path.GetDirectoryName(exe))+".backup");
        }

        internal static bool Pending(string exe)
        {
            return exe!=null && File.Exists(PathFor(exe)+".pending");
        }
        internal static bool Available(string exe)
        {
            return exe!=null && (Pending(exe) || File.Exists(PathFor(exe)));
        }

        internal static bool Change(Snapshot state,int port,bool restore)
        {
            string exe=state.Discord;
            if(!Clients.IsDiscord(exe,state.Channel) || !String.Equals(exe,Clients.Latest(state.Channel.Root,state.Channel),StringComparison.OrdinalIgnoreCase))
                throw new UserError(L.Key("VersionChanged"));
            Trusted.Require(exe,false);
            var folder=Path.GetDirectoryName(exe);
            string path=PathFor(exe);
            var now=Clients.Capture(port,state.Channel);
            if(now.Running || now.UnknownProcess || !String.Equals(now.Discord,exe,StringComparison.OrdinalIgnoreCase))
                throw new UserError(L.Key("CloseFirst"));
            if(restore)
            {
                Recover(folder,Pending(exe)?path+".pending":path);
                return true;
            }
            if(port>0)
            {
                if(!now.Test.Ready || now.Test.Port!=port) throw new PortChangedException();
                Trusted.Require(now.Happ,true);
            }
            if(!now.Files.Known) throw new UserError(now.Files.Problem);
            if(port==0 && now.Files.Empty || now.Files.Match(port)) return false;
            for(int i=0;i<3;i++)
                if(!Layout.Equal(now.Files.Data[i],state.Files.Data[i]))
                    throw new UserError(L.Key("FilesChanged"));
            Commit(folder,path,now.Files,port==0?new Layout():Layout.Preferred(port),null);
            return true;
        }
    }
}
