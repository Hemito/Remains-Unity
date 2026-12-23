using UnityEngine;

namespace Remains.Domain
{
    // UnitGutsy.attack. Расстояния проверяются по осям. Начатая очередь продолжается за границей.
    public static class GutsyAttack
    {
        public const string Flame="weapon:robofire:grade:0";
        public const string Defender="gutsy1-roboplasma2";
        public static bool Model(string type)=>type is "gutsy-roboplasma" or "gutsy-roboplasma2" or Defender;
        public static bool Armed(ActorState actor)=>actor is {player:false} && Model(actor.actorType);
        public static float DamageFactor(ActorState actor)=>(actor.actorType==Defender?2:1)*
            FactoryEnemyScaling.TurretDamageFactor(actor.factoryEnemy?.enemyLevel??0);

        public static void Choose(RaiderMind mind,int frames,ActorState actor,System.Random random,ref RaiderIntent intent)
        {
            const float px=RaiderLegs.Px;
            float dx=Mathf.Abs(mind.point.x-actor.x),dy=Mathf.Abs(mind.point.y-actor.y-Anatomy.Movement(actor).height);
            if(dx<100*px && dy<80*px)intent.bodyHit=1;
            if(mind.burst<=0)
            {
                if(dx>=300*px || dy>=300*px) {intent.shoot=random.NextDouble()<.1;return;}
                mind.burst=Mathf.RoundToInt((.8f+.4f*(float)random.NextDouble())*frames);
            }
            if(mind.burst>frames*.25f && !(actor.creature?.flameReload>0))intent.spit=Flame;
            mind.burst--;
        }

        public static bool AdvanceReload(ActorState actor,float dt)
        {
            if(actor.creature is not {flameReload:>0} state)return false;
            state.flameReload=Mathf.Max(0,state.flameReload-dt);
            if(state.flameReload>0)return false;
            actor.revision++;
            return true;
        }

        // Отдельный магазин встроенного оружия. Расход только после успешной подготовки выстрела.
        public static void Consume(ActorState actor,int capacity,float reload)
        {
            var state=actor.creature??=new NpcCreatureState();
            actor.revision++;
            if(++state.flameSpent<capacity)return;
            state.flameSpent=0;
            state.flameReload=reload;
        }
    }
}
