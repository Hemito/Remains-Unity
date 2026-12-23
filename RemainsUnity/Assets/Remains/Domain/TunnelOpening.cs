using System;

namespace Remains.Domain
{
    // GameData.beginBeg. Команда без t занимает один шаг Script.step.
    internal static class TunnelOpening
    {
        internal const string Dialogue="begDial",Rise="res";
        internal const int Message=4,Fade=64,First=65,Second=185,Stand=245,Third=305,Control=365,Walk=396;

        internal static bool Playing(CampaignState state,ActorState actor)=>
            state?.lesson?.dialogue==Dialogue && actor is {player:true,level:"begin",down:false,health:>0};

        internal static bool Protected(CampaignState state,ActorState actor)=>
            Playing(state,actor) && state.lesson.phase==TunnelLesson.Phase.Starting;

        internal static int Tick(TunnelLesson lesson,double now)
        {
            if(!double.IsFinite(now))throw new InvalidOperationException("Не задано время вступления в тоннелях.");
            return Math.Clamp((int)Math.Floor((now-lesson.started)*30+1e-7),0,Walk);
        }

        internal static bool Advance(CampaignState state,double now)
        {
            int tick=Tick(state.lesson,now);
            if(tick>=Walk)
            {
                state.conversations.Add(Dialogue);
                state.lesson=null;
                return true;
            }
            if(tick<Control || state.lesson.phase!=TunnelLesson.Phase.Starting)return false;
            state.lesson.phase=TunnelLesson.Phase.Walking;
            return true;
        }

        internal static float Darkness(int tick)=>Math.Clamp(50+Fade-tick,0,50)/50f;
        internal static int Line(int tick)=>tick<First?-1:tick<Second?0:tick<Third?1:2;

        // body_res_479 останавливается на кадре 98. Индексы в игровом банке начинаются с нуля.
        internal static bool EyesClosed(int frame)=>frame<12 || frame is >=22 and <25;

        internal static ActorState Project(ActorState actor,int tick)
        {
            float elapsed=tick<Stand?0:(tick-Stand)/30f;
            var shown=actor.PresentationCopy(actor.Position,actor.BodyPosition,default,elapsed,false);
            shown.weapon=null;
            shown.pose=tick<Stand?"down":Rise;
            return shown;
        }
    }
}
