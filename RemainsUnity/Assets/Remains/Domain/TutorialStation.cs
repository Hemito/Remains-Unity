namespace Remains.Domain
{
    // beginMtn. Время уровня идёт только на активной карте. Ожидание клика
    // не входит в две секунды работы терминала, поэтому после клика отсчёт новый.
    internal static class TutorialStation
    {
        internal const string Dialogue="begDialCP";
        internal const string Confirm="begDialCP:2";
        internal const int First=2,Second=First+60,Third=Second+60,Activating=Third+1,Ready=Activating+60;

        internal static bool Valid(int tick)=>tick is 0 or 1 or First or Second or Third or Activating or Ready;

        internal static int Page(int tick)=>tick switch
        {
            Second=>1,Third or Activating=>2,Ready=>3,_=>0
        };

        internal static bool Advance(CampaignMeeting scene,double time)
        {
            int before=scene.tick;
            if(scene.tick==First && time>=scene.started+Second/30d)scene.tick=Second;
            if(scene.tick==Second && time>=scene.started+Third/30d)scene.tick=Third;
            if(scene.tick==Activating && time>=scene.started+2)scene.tick=Ready;
            return scene.tick!=before;
        }

        internal static bool Acknowledge(CampaignState state,ActorState actor,double now)
        {
            if(actor is not {level:"begin",player:true,connected:true,down:false,health:>0} ||
                CampaignMeeting.Find(state,"begin") is not {tick:Third} scene ||
                CampaignProgress.Pending(state,"begin")!=Dialogue || !double.IsFinite(now) ||
                now<scene.started+Third/30d)return false;
            scene.started=now;
            scene.tick=Activating;
            return true;
        }
    }
}
