using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Text.RegularExpressions;

namespace VoxBridge
{
    // Only application-authored errors can enter a user report. Native exceptions may contain local paths.
    internal sealed class UserError : IOException
    {
        internal UserError(string message):base(message){}
    }

    // Each preference is independent of the first-run wizard and startup settings.
    internal static class Appearance
    {
        internal static string Read(string path)
        {
            string saved=null;
            try
            {
                var file=new FileInfo(path);
                if(file.Exists && file.Length<=32) saved=File.ReadAllText(path).Trim();
            }
            catch(IOException){}
            catch(UnauthorizedAccessException){}
            return saved;
        }

        internal static void Save(string path,string value)
        {
            Backup.Save(path,Encoding.ASCII.GetBytes(value+"\r\n"));
        }
    }

    internal static class L
    {
        internal static readonly string[] Codes={"en","uk","ru"};
        static readonly string systemCode=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        static readonly Dictionary<string,string> english=Load("en");
        static Dictionary<string,string> current=english;
        internal static string Code {get; private set;}
        internal static CultureInfo Culture {get; private set;}
        internal static IEnumerable<KeyValuePair<string,string>> Entries {get{return current;}}
        static L(){Select("en");}

        internal static Dictionary<string,string> Load(string code)
        {
            var entries=new Dictionary<string,string>(StringComparer.Ordinal);
            using(var file=Assembly.GetExecutingAssembly().GetManifestResourceStream("Lang."+code))
            using(var reader=new StreamReader(file,new UTF8Encoding(false,true)))
            {
                string line;
                while((line=reader.ReadLine())!=null)
                {
                    if(String.IsNullOrWhiteSpace(line) || line.StartsWith("#")) continue;
                    int i=line.IndexOf('=');
                    if(i<1 || i==line.Length-1) throw new InvalidDataException("Invalid language entry in "+code);
                    entries.Add(line.Substring(0,i),line.Substring(i+1).Replace(@"\s"," ").Replace(@"\n","\n"));
                }
            }
            return entries;
        }

        internal static string Resolve(string saved,string system)
        {
            foreach(string code in Codes)
                if(String.Equals(saved,code,StringComparison.OrdinalIgnoreCase)) return code;
            foreach(string code in Codes)
                if(String.Equals(system,code,StringComparison.OrdinalIgnoreCase)) return code;
            return "en";
        }

        internal static string SavedLanguage()
        {
            return Read(Path.Combine(Clients.Home,"language.txt"),systemCode);
        }

        internal static string Read(string path,string system)
        {
            return Resolve(Appearance.Read(path),system);
        }

        internal static void Save(string path,string code)
        {
            if(Array.IndexOf(Codes,code)<0) throw new ArgumentException("Unknown language","code");
            Appearance.Save(path,code);
        }

        internal static void SaveSelection(){Save(Path.Combine(Clients.Home,"language.txt"),Code);}

        internal static void Select(string code)
        {
            code=Resolve(code,systemCode);
            var language=code=="en"?english:Load(code);
            Culture=CultureInfo.GetCultureInfo(code=="uk"?"uk-UA":code=="ru"?"ru-RU":"en-US");
            Thread.CurrentThread.CurrentUICulture=Culture;
            Thread.CurrentThread.CurrentCulture=Culture;
            current=language;
            Code=code;
        }

        internal static string Text(string key)
        {
            string value;
            return current.TryGetValue(key,out value)?value:english[key];
        }

        // Retain keys inside session events, diagnostics and errors until display.
        // Language changes then refresh old messages without repeating network calls.
        static readonly Regex reference=new Regex("\u001e([A-Za-z0-9]+)\u001f");
        internal static string Key(string key){return "\u001e"+key+"\u001f";}
        internal static string Number(double amount,string format)
        {
            return amount.ToString(format,CultureInfo.InvariantCulture).Replace(".",Key("Decimal"));
        }
        internal static string Render(string message)
        {
            if(String.IsNullOrEmpty(message) || message.IndexOf('\u001e')<0) return message;
            return reference.Replace(message,m=>Text(m.Groups[1].Value));
        }
    }
}
