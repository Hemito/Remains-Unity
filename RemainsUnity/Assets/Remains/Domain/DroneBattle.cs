using System;
using System.Collections.Generic;
using Remains.Content;
using UnityEngine;

namespace Remains.Domain
{
    // One clock per encounter. Summons and ordnance remain host decisions when NPC ownership changes.
    [Serializable]
    public sealed class DroneBattle
    {
        public int ticks,attack=100,emit=120,rocket,burst,throwDelay,serial,shots,throws;
        public List<string> children=new();
        public double remainder;
        public bool Step(WorldState world,ActorState boss,ActorState player,double elapsed,Func<AttackEvent,bool> launch,
            Func<int,string> spawn,System.Random random)
        {
            if(boss.down || boss.health<=0 || player.down || !player.connected || player.level!=boss.level || elapsed<=0)return false;
            remainder+=elapsed*30;
            bool changed=false;
            while(remainder>=1-1e-8)
            {
                remainder-=1;
                ticks++;
                if(rocket>0)rocket--;
                if(throwDelay>0)throwDelay--;
                if(--attack<=0)
                {
                    attack=random.Next(40,100);
                    if(random.Next(2)==0)
                    {
                        if(rocket<=0)
                        {
                            var gun=WeaponCatalog.Get(DroneCombat.Rocket);
                            var origin=boss.Position+Vector2.up*(Anatomy.Movement(boss).height*.5f);
                            var aim=player.Position+Vector2.up*(Anatomy.Movement(player).height*.5f);
                            var shot=new AttackEvent {id=boss.id+":rocket:"+(++shots),attacker=boss.id,level=boss.level,
                                sourceOwner=player.owner,weapon=gun.id,originX=origin.x,originY=origin.y,endX=aim.x,endY=aim.y,
                                factoryEnemy=FactoryEnemyScaling.Capture(boss.factoryEnemy)};
                            ProjectileLaunch.PrepareOwnerLaunch(shot,gun,(float)random.NextDouble(),(float)random.NextDouble());
                            if(!launch(shot))throw new InvalidOperationException("Повтор ракеты "+shot.id);
                            rocket=Mathf.RoundToInt(gun.cooldown*30);
                        }
                    }
                    else burst=3;
                }
                if(burst>0 && throwDelay<=0)
                {
                    world.grenades.Add(StickyGrenades.Create(boss,player,DroneCombat.Grenade,++throws,1.6f,45,0,random));
                    throwDelay=10;burst--;changed=true;
                }
                if(emit>0)emit--;
                if(emit!=0)continue;
                children.RemoveAll(id=>world.Find(id) is not {health:>0});
                if(children.Count>=5)continue;
                children.Add(spawn(++serial));
                emit=500;
                changed=true;
            }
            return changed;
        }
    }
}
