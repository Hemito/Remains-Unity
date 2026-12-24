using System;
using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    // One volley per boss, independent of the number of players and NPC owner changes.
    [Serializable]
    public sealed class UltraOrdnance
    {
        public const string Level="core:back:1",Arena="arena:bossultra1";
        internal const string ArenaBoss=Arena+":0,0:bossultra1F1";
        public const string Rocket="weapon:robomlau2:grade:0",Gas="weapon:robogas:grade:0",Grenade="item:roboplagr";
        public int volley,serial,spins,firstSpin;
        public double next,until;
        public float aimX,aimY;
        public UltraCombat.Attack kind;

        internal static bool Step(WorldState world,string level,double now,Func<AttackEvent,bool> launch,System.Random random)
        {
            string id=level switch {
                Level=>CampaignKeys.Ultra,Arena=>ArenaBoss,
                _=>throw new ArgumentException("Нет арены Ультра-стража на уровне "+level)
            };
            var boss=world.Find(id);
            if(boss is not {health:>0,down:false} || boss.level!=level || boss.stunRemaining>0 ||
                boss.creature?.ultra is not {phase:UltraCombat.Phase.Burst} mind || mind.GunActive ||
                string.IsNullOrEmpty(boss.target))return false;
            var target=world.Find(boss.target);
            if(target is not {health:>0,down:false} || target.level!=level || target.player && !target.connected || target==boss)return false;
            var state=level==Level
                ? (world.campaign.ultraOrdnance??=new UltraOrdnance())
                : (world.trials[level].ultraOrdnance??=new UltraOrdnance());
            return state.Advance(world,boss,target,mind,now,launch,random);
        }

        bool Advance(WorldState world,ActorState boss,ActorState target,UltraCombat mind,double now,
            Func<AttackEvent,bool> launch,System.Random random)
        {
            if(mind.volley>volley)
            {
                volley=mind.volley;
                kind=mind.attack;
                next=now;
                int count=Math.Min(mind.ticks,UltraCombat.Duration(kind,random))+1;
                until=now+count/30d;
                if(kind==UltraCombat.Attack.Grenades)
                {
                    firstSpin=spins+1;
                    spins+=count;
                }
                if(!mind.hasSight)
                {
                    Debug.LogWarning($"Ультра-страж {boss.id}, залп {volley} ({kind}) без точки прицела. Восстановлена по цели {target.id}.");
                    mind.LockSight(target);
                }
                aimX=mind.sightX;
                aimY=mind.sightY;
            }
            if(volley!=mind.volley || kind!=mind.attack || now+1e-7<next || next>=until-1e-7)return false;
            var gun=WeaponCatalog.Get(kind==UltraCombat.Attack.Grenades?Grenade:kind==UltraCombat.Attack.Gas?Gas:Rocket);
            // UnitBossUltra.setWeaponPos. Rocket, gas and WThrow share the mount.
            var origin=boss.Position+Vector2.up*(110f/50);
            bool spawned=false;
            if(gun.cooldown<=0)throw new InvalidOperationException("Нет интервала атаки "+gun.id);
            while(next<=now+1e-7 && next<until-1e-7)
            {
                if(kind==UltraCombat.Attack.Grenades)
                {
                    // WThrow.forceRot advances 0.1 radians per tick, with inverted Y in Unity.
                    var bomb=StickyGrenades.Create(boss,target,Grenade,++serial,1.6f,18,0,random,
                        -.1f*firstSpin,12,origin,new Vector2(aimX,aimY));
                    firstSpin+=Mathf.RoundToInt(gun.cooldown*30);
                    world.grenades.Add(bomb);
                    spawned=true;
                }
                else
                {
                    var shot=new AttackEvent {id=boss.id+":ordnance:"+(++serial),attacker=boss.id,level=boss.level,
                        sourceOwner=boss.owner,weapon=gun.id,originX=origin.x,originY=origin.y,endX=aimX,endY=aimY,
                        factoryEnemy=FactoryEnemyScaling.Capture(boss.factoryEnemy)};
                    ProjectileLaunch.PrepareOwnerLaunch(shot,gun,(float)random.NextDouble(),(float)random.NextDouble());
                    if(!launch(shot))throw new InvalidOperationException("Повтор выстрела Ультра-стража "+shot.id);
                }
                next+=gun.cooldown;
            }
            return spawned;
        }
    }
}
