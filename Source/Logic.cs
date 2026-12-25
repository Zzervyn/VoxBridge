using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace VoxBridge
{
    internal sealed class Preferences
    {
        internal bool Done, Auto=true, Repair=true, ExitAfterStart=true;
        readonly string pathName;
        internal Preferences(DiscordChannel channel=null){pathName=(channel??DiscordChannel.Stable).Options;}
        internal static Preferences Load(DiscordChannel channel)
        {
            var path=channel.Options;
            if(!File.Exists(path)) return new Preferences(channel);
            var lines=File.ReadAllLines(path);
            return new Preferences(channel) {Done=lines.Contains("Done=1"),Auto=lines.Contains("Auto=1"),
                Repair=!lines.Contains("Repair=0"),ExitAfterStart=!lines.Contains("Exit=0")};
        }
        internal void Save()
        {
            Backup.Save(pathName,System.Text.Encoding.ASCII.GetBytes("Done="+(Done?"1":"0")+"\r\nAuto="+(Auto?"1":"0")+
                "\r\nRepair="+(Repair?"1":"0")+"\r\nExit="+(ExitAfterStart?"1":"0")+"\r\n"));
        }
    }

    internal enum Stage { NoHapp, NoDiscord, Waiting, NoUdp, Conflict, NeedSetup, Restart, Start, Verifying, Ready }
    internal static class Plan
    {
        internal static bool CanScheduleRestart(Snapshot s)
        {
            return Next(s,false)==Stage.Restart && s.UdpSockets==0 && !s.Matches &&
                !s.OtherVersion && !s.UnknownProcess && !s.UpdateWindow && s.Inspected;
        }

        internal static Stage Next(Snapshot s,bool pending)
        {
            if(s.Discord==null) return Stage.NoDiscord;
            if(pending || !s.Files.Known || s.UnknownProcess) return Stage.Conflict;
            if(s.Happ==null) return Stage.NoHapp;
            if(!s.Test.Socks) return Stage.Waiting;
            if(!s.Test.Udp) return Stage.NoUdp;
            if(s.OtherVersion || (s.Running && !s.Matches)) return Stage.Restart;
            if(!s.Matches) return Stage.NeedSetup;
            if(!s.Running) return Stage.Start;
            if(s.Loaded) return Stage.Ready;
            return s.Inspected?Stage.Restart:Stage.Verifying;
        }
    }

    internal sealed class History
    {
        internal readonly List<double> Series=new List<double>();
        internal int Total, Success;
        internal double Sum, Min=double.MaxValue, Max;
        internal DateTime Since=DateTime.Now;
        internal void Add(Probe sample)
        {
            if(sample.Port==0 && Total==0) return;
            Total++;
            Series.Add(sample.Ready?sample.Ms:-1);
            if(Series.Count>60) Series.RemoveAt(0);
            if(!sample.Ready) return;
            Success++; Sum+=sample.Ms; Min=Math.Min(Min,sample.Ms); Max=Math.Max(Max,sample.Ms);
        }
        internal static string Duration(TimeSpan span)
        {
            if(span.TotalHours>=1) return ((int)span.TotalHours)+L.Key("Hours")+span.Minutes+L.Key("Minutes");
            return ((int)span.TotalMinutes).ToString("00")+":"+span.Seconds.ToString("00");
        }
        internal static string Delay(double value)
        {
            return value<0.05?"<"+0.1.ToString("0.0",L.Culture):value.ToString(value<10?"0.0":"0",L.Culture);
        }
    }
}
