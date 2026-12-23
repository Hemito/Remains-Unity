using System;

namespace Remains.Presentation
{
    // The sample continues during a slow frame. Only a paused level stops its clock.
    internal struct CombatVoiceTiming
    {
        internal const int Limit=64,NormalPriority=128,TailPriority=200;
        readonly double duration;
        readonly bool shot;
        double end,pausedAt;
        internal bool Paused { get; private set; }

        internal CombatVoiceTiming(double start,double duration,bool shot,bool paused)
        {
            this.duration=duration;
            this.shot=shot;
            end=start+duration;
            pausedAt=start;
            Paused=paused;
        }

        internal void Pause(double now,bool pause)
        {
            if(pause==Paused)return;
            if(pause)pausedAt=now;
            else end+=now-pausedAt;
            Paused=pause;
        }

        internal bool Finished(double now)=>(Paused?pausedAt:now)>=end;
        internal bool Tail(double now)=>shot && !Paused && end-now<=duration/3;

        // A quieter, further decayed gunshot gives up its slot first.
        // Keep new transients, ambient loops, reloads and other cues intact.
        internal double Cost(double now,float gain)
        {
            if(Finished(now))return -1;
            if(!Tail(now))return double.PositiveInfinity;
            return gain*Math.Max(0,end-now)/duration;
        }
    }
}
