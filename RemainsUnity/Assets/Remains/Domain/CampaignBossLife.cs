using Remains.Content;

namespace Remains.Domain
{
    // UnitBossAlicorn.die breaks the shield. UnitBossNecr.die changes phase.
    public static class CampaignBossLife
    {
        public static bool HasSecondPhase(string type)=>type is "bossalicorn" or "bossnecr";
        public static bool Dissolved(ActorState actor)=>actor is {down:true,health:0} &&
            actor.creature?.secondPhase==true && HasSecondPhase(actor.actorType);

        public static bool BeginSecondPhase(ActorState actor)
        {
            if(!HasSecondPhase(actor.actorType) || actor.creature?.secondPhase==true)return false;
            var mind=actor.creature??=new NpcCreatureState();
            mind.secondPhase=true;
            if(actor.actorType=="bossnecr")(mind.necromancer??=new NecromancerCombat()).Revive();
            if(mind.alicorn!=null)
            {
                mind.alicorn.phase=0;
                mind.alicorn.ticks=10;
                mind.alicorn.cooldown=0;
            }
            var maximum=actor.factoryEnemy?.maxHealth??CreatureCatalog.Load().Require(actor.actorType).spawn.InitialHealth;
            actor.health=maximum-.1f;
            actor.attackBusy=false;
            actor.attackCooldown=10f/30;
            return true;
        }
    }
}
