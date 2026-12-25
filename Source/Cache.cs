using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace VoxBridge
{
    internal sealed class CleanResult
    {
        internal long Bytes;
        internal int Files,Skipped;
        internal bool Interrupted;
        internal string Summary
        {
            get
            {
                string amount=Bytes<1024*1024 ? L.Number(Bytes/1024.0,"0.#")+L.Key("Kb"):
                    Bytes<1024L*1024*1024?L.Number(Bytes/1048576.0,"0.#")+L.Key("Mb"):L.Number(Bytes/1073741824.0,"0.##")+L.Key("Gb");
                return (Interrupted?L.Key("ClearInterrupted"):Skipped==0?L.Key("Cleared"):L.Key("ClearedPartly"))+
                    L.Key("Freed")+amount+L.Key("FileCount")+Files+(Skipped>0?L.Key("Skipped")+Skipped:"");
            }
        }
    }

    // Only named Chromium/Electron caches belonging to Discord Stable. Never walk profile databases.
    internal static class Cache
    {
        static readonly string[] Names={
            "Cache","Code Cache","GPUCache","GPUPersistentCache","Media Cache","MediaCache",
            "DawnCache","DawnGraphiteCache","DawnWebGPUCache","GrShaderCache","ShaderCache",
            "GraphiteDawnCache","component_crx_cache","extensions_crx_cache","CacheStorage",
            @"Service Worker\CacheStorage",@"Service Worker\ScriptCache",@"Shared Dictionary\cache"
        };

        // Refuse to traverse any directory link, including links inside a cache.
        static bool Safe(string root,string path,CleanResult report)
        {
            string prefix=root+Path.DirectorySeparatorChar;
            string full=Path.GetFullPath(path);
            if(!full.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) || full.Length<=prefix.Length)
            {report.Skipped++;return false;}
            for(string p=full;!String.Equals(root,p,StringComparison.OrdinalIgnoreCase);p=Path.GetDirectoryName(p))
            {
                if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0){report.Skipped++;return false;}
            }
            return true;
        }

        static bool FsError(Exception e)
        {
            return e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException;
        }

        static void ClearFolder(string root,string path,CleanResult result,Func<bool> running,int depth)
        {
            if(result.Interrupted || !Directory.Exists(path)) return;
            try
            {
                if(depth>32 || !Safe(root,path,result)) return;
                if(depth==0 && running()){result.Interrupted=true;return;}
                foreach(string entry in Directory.EnumerateFileSystemEntries(path))
                {
                    if(result.Interrupted) return;
                    try
                    {
                        var attr=File.GetAttributes(entry);
                        if((attr&FileAttributes.ReparsePoint)!=0) {result.Skipped++;continue;}
                        if((attr&FileAttributes.Directory)!=0)
                        {
                            ClearFolder(root,entry,result,running,depth+1);
                            continue;
                        }
                        if(result.Files>0 && result.Files%128==0 && running()){result.Interrupted=true;return;}
                        long len=new FileInfo(entry).Length;
                        File.Delete(entry);
                        result.Files++;result.Bytes+=len;
                    }
                    catch(Exception e) {if(!FsError(e))throw;result.Skipped++;}
                }
                if(!result.Interrupted && !Directory.EnumerateFileSystemEntries(path).Any()) Directory.Delete(path,false);
            }
            catch(Exception e) {if(!FsError(e))throw;result.Skipped++;}
        }

        static void Profile(string root,string folder,CleanResult result,Func<bool> running)
        {
            foreach(var name in Names) ClearFolder(root,Path.Combine(folder,name),result,running,0);
            string web=Path.Combine(folder,"WebStorage");
            if(Directory.Exists(web) && Safe(root,web,result))
            {
                foreach(string store in Directory.EnumerateDirectories(web))
                {
                    string id=Path.GetFileName(store);
                    if(id.Length>0 && id.All(c=>c>='0' && c<='9') && Safe(root,store,result))
                        ClearFolder(root,Path.Combine(store,"CacheStorage"),result,running,0);
                }
            }
        }

        internal static void ClearRoot(string profile,CleanResult result,Func<bool> running)
        {
            if(!Directory.Exists(profile) || result.Interrupted) return;
            string root=Path.GetFullPath(profile).TrimEnd(Path.DirectorySeparatorChar);
            try
            {
                if((File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0)
                {result.Skipped++;return;}
                Profile(root,root,result,running);
                string partitions=Path.Combine(root,"Partitions");
                if(Directory.Exists(partitions) && Safe(root,partitions,result))
                    foreach(string part in Directory.EnumerateDirectories(partitions))
                        if(Safe(root,part,result)) Profile(root,part,result,running);
            }
            catch(Exception e){if(!FsError(e))throw;result.Skipped++;}
        }

        internal static CleanResult Clear()
        {
            var result=new CleanResult();
            if(Clients.DiscordBusy()) {result.Interrupted=true;return result;}
            ClearRoot(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"discord"),result,Clients.DiscordBusy);
            ClearRoot(Clients.Root,result,Clients.DiscordBusy);
            return result;
        }
    }
}
