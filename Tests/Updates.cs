using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Linq;

namespace VoxBridge
{
    internal static partial class Checks
    {
        static void Reject(Action run,string name)
        {
            bool refused=false;
            try {run();} catch(Exception){refused=true;}
            Assert(refused,name);
        }

        static string AssetJson(string file,byte[] data)
        {
            return "{\"name\":\""+file+"\",\"size\":"+data.Length+",\"digest\":\"sha256:"+Layout.Hash(data).ToLowerInvariant()+
                "\",\"browser_download_url\":\"https://github.com/Zzervyn/VoxBridge/releases/download/v1.4.0/"+file+"\"}";
        }
        static string ReleaseJson(byte[] exe,byte[] sums)
        {
            return "{\"tag_name\":\"v1.4.0\",\"draft\":false,\"prerelease\":false,\"assets\":["+
                AssetJson("VoxBridge.exe",exe)+","+AssetJson("SHA256SUMS.txt",sums)+"]}";
        }
        static void UpdateCases()
        {
            var data=Encoding.ASCII.GetBytes("sample fixture");
            var sums=Encoding.ASCII.GetBytes(Layout.Hash(data).ToLowerInvariant()+"  VoxBridge.exe\r\n");
            string json=ReleaseJson(data,sums);
            Func<string,ReleaseInfo> parse=s=>ReleaseInfo.Parse(Encoding.UTF8.GetBytes(s));
            var release=parse(json);
            Assert(release.NewerThan(new Version(1,3,9,0)) && !release.NewerThan(new Version(1,4,0,0)) &&
                !release.NewerThan(new Version(1,5,0,0)),"Newer stable version only");
            release.Verify(data,sums);
            Assert(ReleaseInfo.Allowed(new Uri("https://release-assets.githubusercontent.com/a")) &&
                !ReleaseInfo.Allowed(new Uri("https://github.com.attacker.invalid/a")) &&
                !ReleaseInfo.Allowed(new Uri("http://github.com/a")) &&
                !ReleaseInfo.Allowed(new Uri("https://github.com:9090/a")),"HTTPS asset redirect allowlist");
            Reject(()=>release.Verify(new byte[data.Length],sums),"EXE tamper detection");
            Reject(()=>release.Verify(data,new byte[sums.Length]),"Checksum list tamper detection");
            var wrong=Encoding.ASCII.GetBytes(Layout.Hash(data)+"  VoxBridge-other.exe\r\n");
            Reject(()=>parse(ReleaseJson(data,wrong)).Verify(data,wrong),"Exact checksum entry required");
            var repeated=sums.Concat(sums).ToArray();
            Reject(()=>parse(ReleaseJson(data,repeated)).Verify(data,repeated),"Duplicate checksums rejected");
            foreach(string changed in new[]{json.Replace("false","true"),json.Replace("1.4.0","1.4.0-rc"),json.Replace("1.4.0","01.4.0"),
                json.Replace("Zzervyn","someone"),json.Replace("sha256:","md5:"),json.Replace("SHA256SUMS.txt","VoxBridge.exe"),
                json.Replace("size\":"+data.Length,"size\":2147483647"),json.Replace("tag_name","title")})
                Reject(()=>parse(changed),"Reject invalid release metadata");
        }

        static void UpdateFiles(string fixture)
        {
            string root=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"VoxBridge.Update."+Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                string app=Path.Combine(root,"portable app.exe");
                byte[] original=File.ReadAllBytes(fixture);
                byte[] next=File.ReadAllBytes(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"VoxBridge.exe"));
                File.WriteAllBytes(app,original);
                var installer=new UpdateInstall(app,root,Layout.Hash(original));
                var version=AssemblyName.GetAssemblyName(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"VoxBridge.exe")).Version;
                Reject(()=>installer.Install(next,new Version(2,0,0,0),path=>true),"Tag and downloaded binary must match");
                Reject(()=>installer.Install(original,version,path=>true),"Refuse mismatched version");
                Reject(()=>installer.Install(next,version,path=>false),"Failed startup probe rolls back");
                Assert(Layout.Equal(original,File.ReadAllBytes(app)),"Previous file intact after failed startup");
                Reject(()=>installer.Install(next,version,path=>{throw new IOException();}),"Launch exception triggers rollback");
                Assert(Layout.Equal(original,File.ReadAllBytes(app)),"Previous file intact after launch exception");
                using(var guard=File.Open(app,FileMode.Open,FileAccess.Read,FileShare.Read))
                    Reject(()=>installer.Install(next,version,path=>true),"Locked target stays intact");
                Assert(Layout.Equal(original,File.ReadAllBytes(app)),"Previous file intact after failed replace");
                installer.Install(next,version,UpdateInstall.Probe);
                var updated=new UpdateInstall(app,root,Layout.Hash(next));
                Assert(Layout.Equal(next,File.ReadAllBytes(app)) && updated.Previous()!=null,"Verified replacement and rollback available");
                Reject(()=>installer.Install(next,version,path=>true),"Stale process cannot overwrite a new version");
                var record=File.ReadAllBytes(updated.Record);
                File.WriteAllBytes(updated.Record,new byte[record.Length]);
                Reject(()=>updated.Rollback(),"Reject corrupt rollback data");
                Assert(Layout.Equal(next,File.ReadAllBytes(app)),"Corrupt backup leaves current version intact");
                File.WriteAllBytes(updated.Record,record);
                updated.Rollback();
                Assert(Layout.Equal(original,File.ReadAllBytes(app)) && !File.Exists(updated.Record),"Rollback restores exact executable");
                Assert(Directory.GetFiles(root,"*.tmp").Length==0,"No leftover staging files");
            }
            finally {Directory.Delete(root,true);}
        }
    }
}
