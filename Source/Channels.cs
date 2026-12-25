using System;
using System.IO;
using System.Linq;

namespace VoxBridge
{
    internal sealed class DiscordChannel
    {
        internal static readonly DiscordChannel Stable=new DiscordChannel("Stable","Discord");
        internal static readonly DiscordChannel Ptb=new DiscordChannel("PTB","DiscordPTB");
        internal static readonly DiscordChannel Canary=new DiscordChannel("Canary","DiscordCanary");
        internal static readonly DiscordChannel[] All={Stable,Ptb,Canary};
        internal readonly string Label,Stem,Exe,Root,Profile,Options;

        DiscordChannel(string label,string stem)
        {
            Label=label;
            Stem=stem;
            Exe=stem+".exe";
            Root=Path.Combine(Clients.Local,stem);
            Profile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),stem.ToLowerInvariant());
            Options=Path.Combine(Clients.Home,label=="Stable"?"options.ini":"options-"+label.ToLowerInvariant()+".ini");
        }

        internal static DiscordChannel Choose(string saved,Func<DiscordChannel,bool> installed)
        {
            return All.FirstOrDefault(c=>c.Label==saved) ?? All.FirstOrDefault(installed) ?? Stable;
        }

        internal static string Selection {get{return Path.Combine(Clients.Home,"channel.txt");}}
        internal bool Installed()
        {
            try {return Clients.Latest(Root,this)!=null;}
            catch(IOException) {return false;}
            catch(UnauthorizedAccessException) {return false;}
        }
        internal static DiscordChannel Load()
        {
            string saved=Appearance.Read(Selection);
            if(saved==null)
            {
                var previous=All.FirstOrDefault(c=>File.Exists(c.Options));
                if(previous!=null) return previous;
            }
            return Choose(saved,c=>c.Installed());
        }
    }
}
