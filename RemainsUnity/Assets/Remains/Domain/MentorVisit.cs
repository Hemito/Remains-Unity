using System;

namespace Remains.Domain
{
    // GameData.stablePi0. После подтверждения dialMen1 Script.step в том же
    // такте снова запрещает управление. Отсюда считаем время до dialMen2.
    internal static class MentorVisit
    {
        internal const string Level="pi",First="dialMen1",Second="dialMen2";
        internal const int FirstLine=3,Interlude=4,SecondLine=5;
        internal const int Fade=1,Message=61,Reveal=121,Clear=181,Continue=182;

        internal static bool BeginInterlude(CampaignState state,string level,string dialogue,double? time)
        {
            if(level!=Level || dialogue!=First || CampaignMeeting.Find(state,level) is not {} scene)return false;
            if(scene.tick!=FirstLine || time is not double now || !double.IsFinite(now) || now<scene.started+FirstLine/30d)
                throw new InvalidOperationException("Неверное время подтверждения первой беседы в Стойле Пи.");
            scene.started=now;
            scene.tick=Interlude;
            return true;
        }

        internal static bool Advance(CampaignState state,CampaignMeeting scene,double now)
        {
            if(scene.tick!=Interlude || Tick(scene,now)<Continue)return false;
            state.pending.Add(Level,Second);
            scene.tick=SecondLine;
            return true;
        }

        internal static bool Valid(CampaignState state,CampaignMeeting scene,string pending)=>
            state.conversations.Contains(First) && !state.conversations.Contains(Second) &&
            !state.completed.Contains("storyHome") && state.conversations.Contains("dialWat3") &&
            (scene.tick==Interlude && pending==null || scene.tick==SecondLine && pending==Second);

        internal static CampaignMeeting Active(CampaignState state,ActorState actor)=>
            actor is {level:Level,player:true,down:false,health:>0} &&
            CampaignMeeting.Find(state,Level) is {tick:>=Interlude} scene?scene:null;

        internal static int Tick(CampaignMeeting scene,double now)
        {
            if(!double.IsFinite(now))throw new InvalidOperationException("Не заданы часы Стойла Пи.");
            int first=scene.tick==SecondLine?Continue:0;
            return (int)Math.Clamp(Math.Floor((now-scene.started)*30+1e-7),first,Message+250);
        }

        // Camera.step меняет непрозрачность на 3 % за такт.
        internal static float Darkness(int tick)=>tick>=Clear?0:Math.Clamp(
            tick<Reveal?(tick-Fade+1)*3:100-(tick-Reveal+1)*3,0,100)/100f;
    }
}
