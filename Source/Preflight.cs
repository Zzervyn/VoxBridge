using System;
using System.Threading.Tasks;

namespace VoxBridge
{
    internal sealed partial class Interface
    {
        bool resumePair,probeAfterDisconnect;
        string lastRoute="",candidateRoute="";
        int stableSamples;
        bool OfferServer
        {
            get {return report!=null && report.Verdict==RouteState.TryAnotherServer;}
        }
        bool Blocked
        {
            get {return report!=null && !report.Stun;}
        }

        // A new profile can reuse the previous port. Require two stable observations before resuming.
        internal bool ProfileChanged(Snapshot state)
        {
            if(lastRoute.Length==0 && !RestartPending) return false;
            if(!state.Test.Ready)
            {
                probeAfterDisconnect=true;candidateRoute="";stableSamples=0;
                return false;
            }
            if(state.Route==lastRoute && !probeAfterDisconnect)
            {
                candidateRoute="";stableSamples=0;
                return false;
            }
            if(candidateRoute!=state.Route) {candidateRoute=state.Route;stableSamples=1;return false;}
            return ++stableSamples>=2;
        }

        void ClearFollow()
        {
            resumePair=probeAfterDisconnect=false;
            stableSamples=0;lastRoute=candidateRoute="";
        }

        async Task<Snapshot> PrepareHapp(Snapshot state)
        {
            if(state.Test.Ready || state.Happ==null || state.Discord==null ||
                Status(state)==Stage.Conflict) return state;
            if(state.Test.AuthRequired)
            {
                Log(L.Key("KeepAuth"));
                return state;
            }
            if(!state.Options.CanRepair(state))
            {
                if(state.Options.BrokenPort && !state.Test.Socks)
                    Log(L.Key("KeepMode"));
                return await Connect(state);
            }

            // Only a signed, idle client with a demonstrably broken port is eligible.
            Progress(L.Key("CheckPort"));
            await Task.Delay(750);
            var fresh=await Read();
            if(closing || !fresh.Options.CanRepair(fresh) || state.Options.Socks!=fresh.Options.Socks ||
                state.Route!=fresh.Route) return fresh;
            var wasOpen=fresh.HappOpen;
            if(wasOpen)
            {
                await Task.Run(()=>Clients.CloseIdleHapp(fresh));
                for(int n=0;n<8 && fresh.HappOpen && !closing;n++)
                {
                    await Task.Delay(450);
                    fresh=await Read();
                }
            }
            if(closing || fresh.HappOpen || !fresh.Options.CanRepair(fresh)) return fresh;
            writing=true;
            PortEdit edit=null;
            bool verified=false;
            try
            {
                edit=await Task.Run(()=>PortEdit.Apply(fresh));
                if(edit==null)
                {
                    Log(L.Key("KeepPort"));
                    return await Connect(fresh);
                }
                Log(L.Key("TryPort")+edit.Next+".");
                fresh=await Connect(await Read());
                verified=fresh.Test.Ready && fresh.Test.Port==edit.Next;
                if(verified) Log(L.Key("AcceptPort"));
                return fresh;
            }
            finally
            {
                try
                {
                    if(edit!=null && !verified)
                    {
                        bool reverted=edit.Write(true);
                        Log(reverted?L.Key("RevertPort"):
                            L.Key("PortChanged"));
                    }
                }
                finally{writing=false;}
            }
        }

        async Task<Snapshot> TestProfile(Snapshot state,bool resume)
        {
            view=state;report=null;
            if(!state.Test.Ready)
            {
                if(!resume) Toast(state.Options.Info(state.Test));
                return state;
            }
            Progress(L.Key("TestRoute"));
            string expected=state.Route;
            var result=await Task.Run(()=>Socks.Run(state.Test.Port));
            var now=await Read();
            if(closing)return now;
            resumePair=resume;
            lastRoute=expected;
            stableSamples=0;candidateRoute="";
            probeAfterDisconnect=!now.Test.Ready;
            if(!now.Test.Ready || expected!=now.Route)
            {
                Log(L.Key("RetryRoute"));
                return now;
            }
            result.Route=expected;
            report=result;
            if(result.Stun)
            {
                resumePair=false;
                Log(result.UdpInfo);
                if(!result.Ok) Log(L.Key("CheckTls"));
            }
            else
            {
                Log(result.UdpInfo);
                if(OfferServer) Log(L.Key("PickOther"));
            }
            return now;
        }

        bool ValidRoute(Snapshot state)
        {
            return state.Test.Ready && report!=null && report.Stun && report.Route==state.Route;
        }
    }
}
