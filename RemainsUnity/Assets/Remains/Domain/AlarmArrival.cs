using UnityEngine;

namespace Remains.Domain
{
    // Location.enemySpawn → Unit.emergence(30). До окончания появления боец не выполняет тактику.
    internal static class AlarmArrival
    {
        const string Mode="alarm-arrival";
        internal static void Begin(ActorState actor,double late)
        {
            if(late>=1)return;
            var mind=actor.creature??=new NpcCreatureState();
            mind.mode=Mode;
            mind.timer=Mathf.Clamp01(1-(float)late);
        }

        internal static float Glow(ActorState actor)=>!actor.down && actor.creature is {mode:Mode} mind?
            Mathf.Clamp01(mind.timer)*30f/31:0;

        internal static bool Step(ActorState actor,float dt,out bool publish)
        {
            publish=false;
            if(actor.creature is not {mode:Mode} mind)return false;
            int previous=Mathf.CeilToInt(mind.timer*10);
            mind.timer=Mathf.Max(0,mind.timer-dt);
            if(mind.timer<.00001f){mind.timer=0;mind.mode=null;}
            publish=mind.timer==0 || Mathf.CeilToInt(mind.timer*10)!=previous;
            return true;
        }
    }
}
