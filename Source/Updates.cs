using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace VoxBridge
{
    [DataContract]
    internal sealed class ReleaseInfo
    {
        const string Api="https://api.github.com/repos/Zzervyn/VoxBridge/releases/latest";
        const string Assets="https://github.com/Zzervyn/VoxBridge/releases/download/";
        internal const int Limit=16*1024*1024;
        [DataMember(Name="tag_name",IsRequired=true)] string tag {get;set;}
        [DataMember(Name="draft",IsRequired=true)] bool draft {get;set;}
        [DataMember(Name="prerelease",IsRequired=true)] bool prerelease {get;set;}
        [DataMember(Name="assets",IsRequired=true)] Asset[] assets {get;set;}
        internal Version Version {get;private set;}
        Asset exe,sums;

        [DataContract]
        sealed class Asset
        {
            [DataMember(Name="name",IsRequired=true)] internal string Name {get;set;}
            [DataMember(Name="size",IsRequired=true)] internal int Size {get;set;}
            [DataMember(Name="browser_download_url",IsRequired=true)] internal string Url {get;set;}
            [DataMember(Name="digest")] internal string Digest {get;set;}
            internal bool Matches(byte[] bytes)
            {
                return bytes.Length==Size && String.Equals(Digest,"sha256:"+Layout.Hash(bytes),StringComparison.OrdinalIgnoreCase);
            }
        }

        static UserError Invalid(){return new UserError(L.Key("UpdateInvalid"));}
        internal static bool Allowed(Uri uri)
        {
            if(uri.Scheme!=Uri.UriSchemeHttps || !uri.IsDefaultPort || uri.UserInfo.Length!=0) return false;
            return uri.Host=="github.com" || uri.Host=="release-assets.githubusercontent.com" ||
                uri.Host=="objects.githubusercontent.com" || uri.AbsoluteUri==Api;
        }

        static byte[] Fetch(string address,int limit)
        {
            Uri uri=new Uri(address);
            var elapsed=Stopwatch.StartNew();
            for(int hop=0;hop<=4;hop++)
            {
                if(!Allowed(uri) || elapsed.Elapsed.TotalSeconds>25) throw Invalid();
                var request=(HttpWebRequest)WebRequest.Create(uri);
                request.UserAgent="VoxBridge/"+Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
                request.AllowAutoRedirect=false;
                request.Timeout=9000;request.ReadWriteTimeout=9000;
                request.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
                using(var response=(HttpWebResponse)request.GetResponse())
                {
                    if((int)response.StatusCode>=300 && (int)response.StatusCode<400)
                    {
                        string next=response.Headers["Location"];
                        if(String.IsNullOrEmpty(next)) throw Invalid();
                        uri=new Uri(uri,next);
                        continue;
                    }
                    if(response.StatusCode!=HttpStatusCode.OK || response.ContentLength>limit) throw Invalid();
                    using(var body=response.GetResponseStream())
                    using(var buffer=new MemoryStream())
                    {
                        byte[] chunk=new byte[16384];
                        int n;
                        while((n=body.Read(chunk,0,chunk.Length))>0)
                        {
                            if(buffer.Length+n>limit || elapsed.Elapsed.TotalSeconds>30) throw Invalid();
                            buffer.Write(chunk,0,n);
                        }
                        return buffer.ToArray();
                    }
                }
            }
            throw Invalid();
        }

        Asset Require(string name,int max)
        {
            var matches=assets.Where(a=>a!=null && String.Equals(a.Name,name,StringComparison.OrdinalIgnoreCase)).ToArray();
            if(matches.Length!=1) throw Invalid();
            var a1=matches[0];
            if(a1.Name!=name || a1.Url!=Assets+tag+"/"+name || a1.Size<1 || a1.Size>max ||
                a1.Digest==null || a1.Digest.Length!=71 || !a1.Digest.StartsWith("sha256:",StringComparison.Ordinal) ||
                !a1.Digest.Substring(7).All(Uri.IsHexDigit)) throw Invalid();
            return a1;
        }

        internal static ReleaseInfo Parse(byte[] bytes)
        {
            ReleaseInfo r;
            try
            {
                using(var input=new MemoryStream(bytes))
                    r=(ReleaseInfo)new DataContractJsonSerializer(typeof(ReleaseInfo)).ReadObject(input);
            }
            catch(SerializationException){throw Invalid();}
            Version number;
            if(r==null || r.draft || r.prerelease || r.assets==null || String.IsNullOrEmpty(r.tag) ||
                !Version.TryParse(r.tag.Substring(1),out number) || number.Build<0 || number.Revision!=-1 ||
                r.tag!="v"+number.ToString(3)) throw Invalid();
            r.Version=new Version(number.Major,number.Minor,number.Build,0);
            r.exe=r.Require("VoxBridge.exe",Limit);
            r.sums=r.Require("SHA256SUMS.txt",65536);
            return r;
        }

        internal bool NewerThan(Version current){return Version>current;}
        internal static ReleaseInfo Latest(){return Parse(Fetch(Api,1024*1024));}
        internal void Verify(byte[] file,byte[] checks)
        {
            if(!exe.Matches(file) || !sums.Matches(checks)) throw Invalid();
            var entries=Encoding.ASCII.GetString(checks).Split('\n').Select(l=>l.TrimEnd('\r'))
                .Where(l=>l.EndsWith("  VoxBridge.exe",StringComparison.OrdinalIgnoreCase)).ToArray();
            if(entries.Length!=1 || !entries[0].Equals(Layout.Hash(file)+"  VoxBridge.exe",StringComparison.OrdinalIgnoreCase))
                throw Invalid();
        }
        internal byte[] Download()
        {
            byte[] checks=Fetch(sums.Url,sums.Size);
            byte[] bytes=Fetch(exe.Url,exe.Size);
            Verify(bytes,checks);
            return bytes;
        }
    }

    // One protected rollback record per installation and installed hash.
    // The old record survives until the new EXE passes its isolated startup probe.
    internal sealed class UpdateInstall
    {
        readonly string file,folder,expected;
        internal string Record {get{return RecordFor(expected);}}
        internal UpdateInstall(string path,string directory,string hash)
        {
            file=Path.GetFullPath(path);
            folder=directory;
            expected=hash;
        }
        byte[] Entropy(string hash){return Encoding.UTF8.GetBytes(file.ToUpperInvariant()+"|"+hash);}
        string RecordFor(string hash)
        {
            return Path.Combine(folder,Layout.Hash(Entropy(hash)).Substring(0,32)+".previous");
        }
        internal static byte[] ReadFile(string path)
        {
            var info=new FileInfo(path);
            if(!info.Exists || info.Length<1 || info.Length>ReleaseInfo.Limit+65536 ||
                (info.Attributes&FileAttributes.ReparsePoint)!=0) throw new UserError(L.Key("UpdateChanged"));
            return File.ReadAllBytes(path);
        }
        byte[] Current()
        {
            byte[] bytes=ReadFile(file);
            if(Layout.Hash(bytes)!=expected) throw new UserError(L.Key("UpdateChanged"));
            return bytes;
        }
        byte[] RestoreData()
        {
            return ProtectedData.Unprotect(ReadFile(Record),Entropy(expected),DataProtectionScope.CurrentUser);
        }
        internal Version Previous()
        {
            if(!File.Exists(Record)) return null;
            byte[] bytes=RestoreData();
            return CheckImage(bytes);
        }
        static Version ImageVersion(string path)
        {
            AssemblyName name=AssemblyName.GetAssemblyName(path);
            if(name.Name!="VoxBridge" || name.ProcessorArchitecture!=ProcessorArchitecture.Amd64)
                throw new UserError(L.Key("UpdateInvalid"));
            return name.Version;
        }
        Version CheckImage(byte[] data)
        {
            string path=Stage(data);
            try {return ImageVersion(path);}
            finally {File.Delete(path);}
        }
        string Stage(byte[] data)
        {
            string path=Path.Combine(Path.GetDirectoryName(file),Path.GetRandomFileName()+".tmp");
            bool created=false;
            try
            {
                using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    created=true;
                    output.Write(data,0,data.Length);
                    output.Flush(true);
                }
                return path;
            }
            catch {if(created) File.Delete(path);throw;}
        }
        void Replace(byte[] data,string before,Version required)
        {
            string path=Stage(data);
            try
            {
                if(ImageVersion(path)!=required || !Layout.Equal(data,ReadFile(path))) throw new UserError(L.Key("UpdateInvalid"));
                if(Layout.Hash(ReadFile(file))!=before) throw new UserError(L.Key("UpdateChanged"));
                File.Replace(path,file,null);
            }
            finally {if(File.Exists(path)) File.Delete(path);}
        }
        static void Forget(string path)
        {
            try {File.Delete(path);} catch(IOException){} catch(UnauthorizedAccessException){}
        }
        internal static bool Probe(string path)
        {
            using(var child=Process.Start(new ProcessStartInfo(path,"--verify-update"){
                UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(path)}))
            {
                if(child.WaitForExit(12000)) return child.ExitCode==0;
                try {child.Kill();child.WaitForExit(2000);} catch(InvalidOperationException){}
                return false;
            }
        }
        internal void Install(byte[] data,Version version,Func<string,bool> probe)
        {
            byte[] prior=Current();
            var old=ImageVersion(file);
            if(version<=old || CheckImage(data)!=version) throw new UserError(L.Key("UpdateInvalid"));
            string after=Layout.Hash(data);
            string backup=RecordFor(after);
            Backup.Save(backup,ProtectedData.Protect(prior,Entropy(after),DataProtectionScope.CurrentUser));
            try
            {
                Replace(data,expected,version);
                bool ok;
                try {ok=Layout.Hash(ReadFile(file))==after && probe(file);}
                catch(Exception){ok=false;}
                if(!ok)
                {
                    try {Replace(prior,after,old);}
                    catch(Exception){throw new UserError(L.Key("UpdateRecoveryFailed"));}
                    throw new UserError(L.Key("UpdateRecovered"));
                }
                Forget(Record);
            }
            catch
            {
                if(File.Exists(file) && Layout.Hash(ReadFile(file))==expected) Forget(backup);
                throw;
            }
        }
        internal void Rollback()
        {
            Current();
            byte[] prior=RestoreData();
            var old=CheckImage(prior);
            if(old>=ImageVersion(file)) throw new UserError(L.Key("UpdateInvalid"));
            Replace(prior,expected,old);
            Forget(Record);
        }
    }
}
