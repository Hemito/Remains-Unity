using System;
using UnityEngine;
using Random=System.Random;

namespace Remains.Domain
{
    // One clock belongs to the boss, including across owner changes. Weapons, hits and
    // locomotion still go through their normal action controllers.
    [Serializable]
    public sealed class ChiefCombat
    {
        public const string Carbine="bossraider1-carbine",Flamer="bossraider2-flamer";
        public const int MaxDrones=8;
        public const string FlamerArena="arena:bossraider1",CarbineArena="arena:bossraider2";
        public enum Phase { Waiting,Rush,Aim,Burst,Slam,Release }
        public Phase phase;
        public int remaining=80,burst,jumpDelay,turnDelay,direction,drones,quakes;
        public float startY;
        public static bool IsChief(string type)=>type is Carbine or Flamer;
        public static string Encounter(string level)=>level switch
        {
            "nio:back:1"=>CampaignKeys.Chief,"raiders"=>CampaignSearch.Butch,
            FlamerArena=>FlamerArena+":0,0:bossraider1F1",
            CarbineArena=>CarbineArena+":0,0:bossraider2F1",
            _=>null
        };

        // Durations and attack moments from UnitBossRaider.control and attack, in 30 Hz ticks.
        void Start(Phase next,Random random)
        {
            phase=next;
            remaining=phase is Phase.Rush or Phase.Burst?random.Next(150,250):30;
        }

        public RaiderIntent Decide(ActorState actor,RaiderSettings settings,RaiderSenses senses,
            float targetSpeed,bool wall,bool grounded,Random random,bool spent)
        {
            var intent=new RaiderIntent();
            if(direction==0) {direction=actor.facing<0?-1:1;startY=actor.y;}
            if(!senses.sees && !senses.known)return intent;
            if(remaining>0)remaining--;
            else Start(phase==Phase.Release?Phase.Rush:phase+1,random);
            if(jumpDelay>0)jumpDelay--;
            var delta=(senses.sees?senses.target:senses.knownPoint)-actor.Position-Vector2.up*2;
            float distance2=delta.sqrMagnitude;
            intent.dropThrough=delta.y < -3.2f;
            if(phase==Phase.Waiting)return intent;
            if(phase is Phase.Aim or Phase.Burst && (distance2<16 || spent))phase=Phase.Rush;
            if(phase==Phase.Rush || phase is Phase.Aim or Phase.Burst && Mathf.Abs(delta.x)>settings.holdDistance)
            {
                if(remaining%15==1 && Mathf.Abs(delta.x)>2 && random.NextDouble()<.5)direction=delta.x>0?1:-1;
                if(wall && (delta.x*direction<0 || --turnDelay<0))
                {
                    direction=-direction;
                    turnDelay=random.Next(5,25);
                }
                intent.move=direction;intent.run=phase==Phase.Rush;
                if(grounded && jumpDelay==0)
                {
                    if(startY-actor.y>=.8f || actor.actorType==Flamer && delta.y>2)intent.jump=1;
                    else if(wall && delta.y>=-.8f && random.NextDouble()<.5)intent.jump=.5f;
                    if(intent.jump>0)
                    {
                        jumpDelay=random.Next(30,80);
                        intent.jumpPush=direction*settings.acceleration*2;
                    }
                }
            }
            else if(phase is Phase.Aim or Phase.Burst)direction=delta.x>0?1:-1;
            switch(phase)
            {
                case Phase.Rush:
                    if(senses.sees)intent.bodyHit=Mathf.Abs(actor.vx-targetSpeed)>4.8f?1:.5f;
                    break;
                case Phase.Burst:
                    if(burst<=0)burst=Mathf.RoundToInt((.8f+.4f*(float)random.NextDouble())*settings.burstFrames);
                    intent.shoot=burst-- > settings.burstFrames*.25f && senses.sees && !spent;
                    break;
                case Phase.Slam:
                    if(remaining==5)quakes++;
                    break;
                case Phase.Release:
                    if(remaining==5 && actor.actorType==Carbine && drones<MaxDrones)drones++;
                    intent.shoot=senses.sees && !spent && random.NextDouble()<.02;
                    if(senses.sees && distance2<4 && random.NextDouble()<.1)intent.bodyHit=Mathf.Abs(actor.vx)>4.8f?1:.5f;
                    break;
            }
            return intent;
        }
    }
}
