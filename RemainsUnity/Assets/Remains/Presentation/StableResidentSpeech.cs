using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Presentation
{
    // Cosmetic, per observer. No speech affects quests or who owns the NPC.
    internal sealed class StableResidentSpeech
    {
        private readonly Dictionary<int,List<StableResidentView>> groups=new();
        private List<StableResidentView> current;
        private int room=-1;
        private double time;

        internal void Add(int index,StableResidentView view)
        {
            if(!groups.TryGetValue(index,out var list))groups.Add(index,list=new());
            list.Add(view);
        }

        internal void Step(RoomWindowIndex rooms,RoomLayout layout,ActorState viewer,float delta)
        {
            if(viewer.level!=layout.id || delta<=0)return;
            time+=delta*30d;
            int index=rooms.Nearest(viewer.Position);
            if(index!=room)
            {
                if(current!=null)foreach(var resident in current)resident.Hide();
                room=index;
                groups.TryGetValue(index,out current);
            }
            if(current!=null)foreach(var resident in current)resident.Observe(viewer,layout,(long)time);
        }

        internal static int Count(bool child,bool greeting,string language)
        {
            if(child)return greeting?9:language=="uk"?19:17;
            if(language=="uk")return greeting?38:42;
            return greeting?27:31;
        }

        internal static string Key(bool child,bool greeting,int number)=>
            $"replic[0]/rep:{(child?"child":"stabpon")}[{(greeting?1:0)}]/r[{number}]";

        internal static bool Filtered(bool child,bool greeting,int number,string language)=>
            !child && !greeting && (number is >=11 and <=13 || language=="uk" && number==31);

        // UnitPonPon.control checks approach when the remaining timer is 3 mod 60.
        internal sealed class Clock
        {
            private readonly Func<double> random;
            private long due,approach;
            private bool greeted;
            public Clock(Func<double> random)
            {
                this.random=random;
                Schedule(0,0);
            }
            private void Schedule(long tick,int minimum)
            {
                due=tick+minimum+(int)(random()*1500);
                approach=tick+1+(due-tick-4+60)%60;
            }
            public bool TrySpeak(long tick,Vector2 offset,out bool greeting)
            {
                greeting=false;
                if(!greeted && tick>=approach && tick<due)
                {
                    approach+=((tick-approach)/60+1)*60;
                    greeting=Mathf.Abs(offset.x)<4f && Mathf.Abs(offset.y)<1.2f;
                    if(greeting)greeted=true;
                }
                if(!greeting && tick<due)return false;
                Schedule(tick,1000);
                return true;
            }
        }
    }
}
