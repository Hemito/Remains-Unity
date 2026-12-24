using System;

namespace Remains.Domain
{
    [Serializable]
    public sealed class TunnelFlashlight : Remains.Serialization.ExtensibleState
    {
        public float x,y;
        public bool collected;
        public double pickedAt;

        internal static TunnelFlashlight For(CampaignState state,ActorState actor)=>
            actor?.level=="begin" && state?.tunnelFlashlights!=null && state.tunnelFlashlights.TryGetValue(actor.id,out var lamp)?lamp:null;

        internal static void Place(CampaignState state,ActorState actor)
        {
            if(actor.level!="begin" || state?.training!=true || For(state,actor)!=null ||
                actor.inventory.Exists(i=>i.definition==LightTestItems.Flashlight))return;
            (state.tunnelFlashlights??=new()).Add(actor.id,new TunnelFlashlight {x=actor.x+1.6f,y=actor.y});
        }

        internal bool TryCollect(CampaignState state,ActorState actor,double now)
        {
            if(collected || For(state,actor)!=this || TunnelOpening.Protected(state,actor) ||
                (!TunnelOpening.Playing(state,actor) && !state.conversations.Contains(TunnelOpening.Dialogue)) ||
                Math.Abs(actor.x-x)>.75f || Math.Abs(actor.y-y)>1.2f)return false;
            var item=actor.inventory.Find(i=>i.definition==LightTestItems.Flashlight)
                ??InventoryStacks.Add(actor,SharedInventory.Create(LightTestItems.Flashlight,1));
            if(!HeldItemSelection.Select(actor,item.id,out var reason))
                throw new InvalidOperationException($"Фонарик в тоннеле: {actor.id}, {item.id}, {reason}");
            if(ItemShortcuts.Get(actor,"5")==null && !actor.weaponShortcuts.Exists(s=>s.item==item.id) &&
                !ItemShortcuts.Assign(actor,"5",item.id,out reason))
                throw new InvalidOperationException($"Быстрый слот фонарика: {actor.id}, {item.id}, {reason}");
            collected=true;
            pickedAt=now;
            return true;
        }
    }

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
