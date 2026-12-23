using System;
using UnityEngine;

namespace Remains.Domain
{
    // UnitBossNecr.control uses frame counters at 30 Hz, including the preparation of a burst.
    [Serializable]
    public sealed class NecromancerCombat
    {
        public const string Bolt="weapon:necrbullet:grade:0";
        public enum Phase { Waiting,Running,Burst,Protect,Reviving }
        public enum Ward { None,Shadow,Invisible }
        public Phase phase;
        public Ward ward;
        public int ticks=80,attackDelay=150,defenseDelay=200,wardLeft,shotDelay,attacks=-1,nextWard=1,direction;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int invocation,invocationKind;
        public int curseDelay=150,curseCount;
        public double remainder;
        public const int RevivalTicks=90,BurstTicks=140;
        public static bool Recovering(ActorState actor)=>actor?.actorType=="bossnecr" && actor.creature?.necromancer?.phase==Phase.Reviving;
        public static bool Shadow(ActorState actor)=>actor?.actorType=="bossnecr" && actor.creature?.necromancer?.ward==Ward.Shadow;
        public static bool Active(CampaignState state,ActorState actor)=>actor.id!=CampaignProgress.Mchavi ||
            state==null || state.conversations.Contains("dialMinst1");

        public void Hurt(float damage)
        {
            if(phase==Phase.Waiting)phase=Phase.Running;
            if(defenseDelay<=0 && phase!=Phase.Protect && phase!=Phase.Burst)
            {
                phase=Phase.Protect;
                ticks=30;
            }
            attackDelay-=(int)(damage/30);
            curseDelay-=(int)(damage/40);
        }

        // UnitBossNecr.control uses turnX on a wall contact while running away.
        public void TurnFromWall(ActorState actor,float impactX)
        {
            if(phase!=Phase.Running || direction*impactX<=0)return;
            direction=-direction;
            actor.facing=direction;
        }

        public void Revive()
        {
            ward=Ward.None;
            wardLeft=0;
            phase=Phase.Reviving;
            remainder=0;
            ticks=RevivalTicks;
        }

        // Unit.timerDie runs independently of the AI counters. The second health bar is reserved until die().
        public bool AdvanceRevival(float elapsed)
        {
            if(phase!=Phase.Reviving || ticks<=0 || ticks>RevivalTicks)
                throw new InvalidOperationException($"Некорректный переход Мчави: {phase}, осталось {ticks}.");
            remainder+=elapsed*30;
            int frames=Math.Min(ticks,(int)remainder);
            remainder-=frames;
            ticks-=frames;
            if(ticks>0)return false;
            phase=Phase.Waiting;
            ticks=10;
            return true;
        }

        void Protect(ActorState actor)
        {
            defenseDelay=600;
            if(nextWard==0)
            {
                float max=actor.factoryEnemy?.maxHealth??Content.CreatureCatalog.Load().Require(actor.actorType).spawn.InitialHealth;
                actor.health=Mathf.Min(max,actor.health+max*.1f);
            }
            else
            {
                ward=nextWard==1?Ward.Shadow:Ward.Invisible;
                wardLeft=250;
                if(ward==Ward.Shadow)attackDelay=5;
            }
            nextWard=(nextWard+1)%3;
        }

        public bool Step(ActorState actor,ActorState target,float elapsed,System.Random random,out bool jump,out bool drop)
        {
            jump=drop=false;
            bool fire=false;
            if(direction==0)direction=actor.facing<0?-1:1;
            remainder+=elapsed*30;
            while(remainder>=1)
            {
                remainder--;
                if(wardLeft>0 && --wardLeft<=1)ward=Ward.None;
                if(defenseDelay>0)defenseDelay--;
                if(shotDelay>0)shotDelay--;
                if(curseDelay>0)curseDelay--;
                else
                {
                    curseCount++;
                    curseDelay=(int)((.2+1.6*random.NextDouble())*(actor.creature?.secondPhase==true?220:300));
                }
                if(phase!=Phase.Burst && phase!=Phase.Protect)
                {
                    if(attackDelay>0)attackDelay--;
                    else
                    {
                        attacks++;
                        if(attacks%2==0)
                        {
                            if(ward!=Ward.Shadow && target!=null)
                            {
                                phase=Phase.Burst;ticks=BurstTicks;
                                actor.vx*=.5f;
                                ward=Ward.None;wardLeft=0;
                            }
                            else attacks++;
                        }
                        if(attacks%2==1)
                        {
                            invocation=attacks;
                            invocationKind=attacks%(actor.creature?.secondPhase==true?8:6);
                        }
                        attackDelay=(int)((.7+.6*random.NextDouble())*350);
                    }
                }
                int away=target==null?direction:target.x>actor.x?-1:1;
                if(ticks>0)ticks--;
                else
                {
                    if(phase==Phase.Protect){Protect(actor);phase=Phase.Waiting;}
                    if(phase==Phase.Waiting)
                    {
                        phase=Phase.Running;
                        direction=random.NextDouble()<.8?away:-away;
                    }
                    else
                    {
                        if(random.NextDouble()<.5)direction=away;
                        phase=random.NextDouble()<.7?Phase.Running:Phase.Waiting;
                    }
                    if(phase==Phase.Running)
                    {
                        jump=random.NextDouble()<.3;
                        drop=random.NextDouble()<.3;
                    }
                    ticks=random.Next(40,140);
                }
                if(phase==Phase.Running && ticks%10==1 && target!=null &&
                    Mathf.Abs(target.y-actor.y)<1.6f && Mathf.Abs(target.x-actor.x)<8)direction=away;
                if(phase!=Phase.Burst)continue;
                actor.vx*=.7f;
                if(target!=null)direction=-away;
                if(ticks<120 && shotDelay==0 && target!=null)
                {
                    fire=true;
                    shotDelay=Mathf.RoundToInt(Content.WeaponCatalog.Get(Bolt).cooldown*30);
                }
            }
            return fire;
        }
    }
}
