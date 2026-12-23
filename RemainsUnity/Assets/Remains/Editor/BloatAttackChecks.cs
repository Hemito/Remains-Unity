using System;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class BloatAttackChecks
    {
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Блотспрайты, атаки. "+detail);
        }

        public static void CheckBite(ActorState original)
        {
            var actor=StateJson.Copy(original);
            var room=new RoomLayout {id=actor.level,left=-10,right=10,bottom=-5,top=10,
                platforms=new[]{new RoomSurface {x=-10,y=-1,width=20,height=1}}};
            RoomSurfaces.Prepare(room);
            actor.Position=Vector2.up;
            var target=new ActorState {id="visitor",actorType="pony",anatomy="pony",player=true,connected=true,level=actor.level,
                health=100,Position=Vector2.up+Vector2.right*.3f};
            BloatCombat.Bite(actor,target);
            actor=StateJson.Copy(actor);
            target.x+=.6f;
            Check(BloatCombat.Follow(actor,target,room,1f/30) && Mathf.Abs(actor.x-target.x)<.001f,"преследование после укуса");
            target.x+=2.1f;
            Check(!BloatCombat.Follow(actor,target,room,1f/30),"дальность укуса");
            target.x=actor.x;
            Check(!BloatCombat.Follow(actor,target,room,1f/30),"повтор без укуса");
            BloatCombat.Bite(actor,target);
            BloatCombat.Release(actor);
            Check(!BloatCombat.Follow(actor,target,room,1f/30),"отбрасывание");
        }

        public static void CheckShooter(ActorState original)
        {
            var actor=StateJson.Copy(original);
            var shot=BloatCombat.Weapon(actor.actorType);
            if(actor.actorType=="bloat7")
            {
                Check(shot==null && !CreatureSpells.Allows(actor,BloatCombat.Spit),"стрельба детёныша");
                return;
            }
            var room=new RoomLayout {id=actor.level,left=-10,right=10,bottom=-5,top=10,
                platforms=new[]{new RoomSurface {x=-10,y=-1,width=20,height=1}}};
            actor.Position=Vector2.up;
            var target=new ActorState {id="visitor",actorType="pony",player=true,connected=true,level=actor.level,
                health=100,Position=Vector2.right*1.6f};
            var random=new System.Random(104);
            var mind=(actor.creature??=new NpcCreatureState()).bloat=new BloatCombat();
            actor.creature.mode="dash";
            Check(!mind.Step(actor,2,true,random),"плевок при рывке");
            actor.creature.mode="approach";
            Check(!mind.Step(actor,2,false,random),"нет видимости");
            Check(CreatureSpells.Active(null,actor,shot) && !CreatureSpells.Allows(target,shot),"допуск "+shot);
            int fired=0,previous=-90;
            var definition=WeaponCatalog.Get(shot);
            for(int t=0;t<400;t++)
            {
                if(!mind.Step(actor,1f/30,true,random))continue;
                Check(t-previous>=(shot is BloatCombat.Spit or BloatCombat.Pink?60:90),"интервал "+shot);
                previous=t;
                var attack=CreatureSpells.Shot(actor,target,shot,room);
                Check(attack!=null,"прицел "+shot);
                attack.sourceOwner="owner";
                RangedShotPreparation.ValidateOwner(attack,actor,"world",definition,new SmoothWeaponRecoilRule());
                ProjectileLaunch.PrepareOwnerLaunch(attack,definition,.5f,.5f);
                var copy=StateJson.Copy(attack);
                RangedShotPreparation.ValidateReceived(copy,"world");
                ProjectileLaunch.Create(copy,definition);
                if(++fired==1){actor=StateJson.Copy(actor);mind=actor.creature.bloat;}
            }
            Check(fired>=3,"стрельба "+shot);
            if(shot==BloatCombat.Pink)
            {
                Check(definition.damage==15 && definition.damageType==DamageTypes.Pink && definition.wallBlockDamage==10 &&
                    definition.cooldown==2 && string.IsNullOrEmpty(definition.impactBlast),"розовый плевок");
                return;
            }
            if(shot==BloatCombat.Spit){Check(definition.damage==5 && string.IsNullOrEmpty(definition.impactBlast),"плевок");return;}
            CheckCloud(actor,target,shot,room);
        }

        public static void CheckCloud(ActorState actor,ActorState target,string shot,RoomLayout room)
        {
            var definition=WeaponCatalog.Get(shot);
            bool pink=shot==ZombieBrain.Pink,acid=shot==BloatCombat.Acid;
            var effect=WeaponCatalog.Get(definition.impactBlast);
            Check(effect.damage==(acid?20:pink?25:15) && effect.range==4 && effect.id==(acid?GasPulse.Acid:pink?GasPulse.Pink:GasPulse.Venom),"профиль "+shot);
            var cloud=new GasPulse {started=35,impact=new AttackEvent {id="impact:test",attacker=actor.id,level=actor.level,
                weapon=effect.id,originX=1,originY=1,endX=1,endY=1}};
            int count=0;
            for(int tick=0;tick<150;tick++)
            {
                double now=35+tick/30d;
                var attack=cloud.Take(now);
                Check((attack!=null)==(tick==0 || tick<=109 && tick%10==9),"импульс "+tick);
                if(attack==null)continue;
                Check(cloud.Take(now)==null && GasPulse.Cloud(attack)==(!acid || count>0),"повтор "+tick);
                if(++count==5)cloud=StateJson.Copy(cloud);
                if(!GasPulse.Cloud(attack))continue;
                var damage=new DamageReceiver(new PrototypeDamageRule());
                var explosion=new ExplosionState {attack=attack,stationary=true};
                explosion.players.Add(target.id);
                foreach(var pos in new[]{Vector2.right,Vector2.one,Vector2.right*6})
                {
                    var copy=StateJson.Copy(target);copy.Position=pos;
                    Check(GrenadeRules.Resolve(copy,explosion,damage,attack.End,room) &&
                        !GrenadeRules.Resolve(copy,explosion,damage,attack.End,room) &&
                        (copy.health<100)==(pos.x<5 && (!acid || pos.y==0)),"контакт "+tick+" "+pos+" HP "+copy.health);
                }
            }
            Check(count==12,"количество импульсов "+count);
            var world=new WorldState {actors={target},gasClouds=new(){cloud}};
            ExplosionRules.Record(world,cloud.impact,Array.Empty<string>(),true);
            world=StateJson.Copy(world);
            ExplosionRules.Collect(world);
            Check(world.explosions.Count==1 && !world.gasClouds[0].Due(60),"потерян ожидающий контакт");
            world.Find(target.id).resolvedExplosions.Add(cloud.impact.id);
            ExplosionRules.Collect(world);
            Check(world.explosions.Count==0,"остался подтверждённый контакт");
        }
    }
}
