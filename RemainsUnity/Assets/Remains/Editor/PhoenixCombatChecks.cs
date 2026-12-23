using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class PhoenixCombatChecks
    {
        static void Check(bool success,string detail)
        {
            if(!success)throw new InvalidOperationException("Бой жар-феникса. "+detail);
        }

        public static void Run()
        {
            Anatomy.Load();ActorTypes.Load();WeaponCatalog.Load();WeaponRigs.Load();
            var gun=WeaponCatalog.Get(PhoenixFlame.Weapon);
            Check(gun.damage==2 && gun.damageType==DamageTypes.Fire && gun.magazineSize==30 &&
                gun.wallBlockDamage==10 && gun.projectileSpeed==24 && gun.reloadSeconds==2 &&
                gun.shotSpreadHalfAngleDegrees==4 && gun.preparationSeconds==10f/30 && gun.cooldown==2f/30,"параметры");
            var room=new RoomLayout {id="factory:0",left=0,right=40,top=10,ladders=Array.Empty<RoomLadder>(),
                platforms=new[]{new RoomSurface {x=0,y=-1,width=40,height=1}}};
            RoomSurfaces.Prepare(room);
            var hero=new ActorState {id="player:visitor",owner="guest",player=true,connected=true,level=room.id,
                Position=new Vector2(10,0),progression=new CharacterProgression()};
            var pet=new PhoenixFriendship {friend=hero.id};
            var world=new WorldState {campaign=new CampaignState {phoenix=pet}};
            var foe=CreatureCatalog.Load().Require("zombie3").spawn.Create(
                new TrainingPlacement {id="foe",type="zombie3",facing=-1,x=0,y=0},room.id);
            foe.Position=new Vector2(17,0);foe.creature=new NpcCreatureState();
            world.actors.Add(hero);world.actors.Add(foe);
            Check(PhoenixCombat.Damage(hero)==2,"урон на первом уровне");
            hero.progression.experience=(int)CharacterProgression.ExperienceForNextLevel(1);
            hero.progression.perks["empathy"]=2;
            Check(hero.progression.Level==2 && Mathf.Abs(PhoenixCombat.Damage(hero)-3.3f)<.001f,"прогресс владельца");
            var combat=pet.combat=new PhoenixCombat();
            var shots=new List<AttackEvent>();
            int tick=0;
            void Step()
            {
                combat.Step(world,hero,room,world.actors,++tick/30d,1f/30,shots.Add);
            }
            foe.turretControl=TurretControl.Allied;
            for(int i=0;i<35;i++)Step();
            Check(shots.Count==0 && combat.target==null,"огонь по союзнику");
            foe.turretControl=TurretControl.Normal;
            var floor=room.platforms[0];
            room.platforms=new[]{floor,new RoomSurface {x=13,y=0,width=1,height=10}};
            RoomSurfaces.Prepare(room);
            for(int i=0;i<60;i++)Step();
            Check(shots.Count==0 && combat.target==null,"поиск за стеной");
            room.platforms=new[]{floor};
            RoomSurfaces.Prepare(room);
            for(int i=0;i<150 && shots.Count==0;i++)Step();
            Check(shots.Count==1 && combat.target==foe.id,"не атаковал цель "+combat.target);
            int first=tick;
            for(int i=0;i<58;i++)Step();
            Check(shots.Count==30 && combat.fired==0 && combat.reloadUntil>tick/30d,"очередь "+shots.Count);
            combat=pet.combat=StateJson.Copy(combat);
            combat.Validate(hero.id);
            for(int i=0;i<60;i++)Step();
            Check(shots.Count==30,"сброс перезарядки при загрузке");
            for(int i=0;i<90 && shots.Count==30;i++)Step();
            Check(shots.Count==31,"повторная атака после загрузки");
            int hits=0;
            var receiver=new DamageReceiver(new PrototypeDamageRule());
            var target=foe.Copy();
            target.health=1000;
            var bodies=new[]{hero,target};
            foreach(var attack in shots)
            {
                var shot=AttackMessage.From(attack).Read();
                RangedShotPreparation.ValidateReceived(shot,world.worldId);
                Check(shot.sourceOwner==hero.owner && shot.attacker==hero.id && shot.progressionArmorPiercing==5 &&
                    Mathf.Abs(shot.progressionDamageMultiplier.GetValueOrDefault()*2-3.3f)<.001f,"свойства выстрела");
                var flight=ProjectileLaunch.Create(shot,gun);
                CheckPath(flight);
                var path=flight.Path();
                path.Advance(1,(a,b)=>
                {
                    var segment=StateJson.Copy(shot);
                    segment.originX=a.x;segment.originY=a.y;segment.endX=b.x;segment.endY=b.y;
                    segment.curveFrom=path.Traveled;segment.curveTo=path.StepEnd;
                    Check(DoorDamageRequestRules.OnFlight(flight,segment),"траектория контакта");
                    var contacts=AttackContacts.Capture(bodies,segment,false,true);
                    if(contacts.Count==0)return null;
                    float before=target.health;
                    Check(contacts[0].id==target.id && receiver.Apply(target,segment,true) && target.health<before &&
                        !receiver.Apply(target,segment,true),"урон или повтор");
                    hits++;
                    return 1f;
                });
            }
            Check(hits>=16,"мало попаданий "+hits);
            foe.down=true;
            for(int i=0;i<60;i++)Step();
            Check(shots.Count==31 && combat.target==null,"атака после гибели цели");
            Debug.Log($"PhoenixCombat PASS: первый выстрел {first}, перезарядка после 30, попаданий {hits}/31, урон {1000-target.health}.");
        }

        static void CheckPath(ProjectileState flight)
        {
            var shot=flight.launch;
            var path=flight.Path();
            float limit=100+40*(float)EquippedArmorProtection.Roll("phoenix-brake",shot.id,shot.weapon);
            float lift=.2f+.2f*(float)EquippedArmorProtection.Roll("phoenix-lift",shot.id,shot.weapon);
            Vector2 point=shot.Origin,velocity=(shot.End-shot.Origin).normalized*(flight.flightSpeed*50/30);
            float distance=0,speed=velocity.magnitude;
            int frames=Mathf.CeilToInt(limit/7);
            for(int n=0;n<frames;n++)
            {
                velocity.y+=lift;
                if(distance>limit){speed*=.9f;velocity*=.9f;}
                point+=velocity/50;
                distance+=speed;
                path.Advance(1f/30,(_,_)=>null);
                if(n==5)
                {
                    flight=flight.Copy();
                    flight.traveled=path.Traveled;
                    path=flight.Path();
                }
                Check(Vector2.Distance(path.Position,point)<.001f,"кадр полёта "+n);
            }
            var single=ProjectileLaunch.Create(shot,WeaponCatalog.Get(shot.weapon)).Path();
            single.Advance(1,(_,_)=>null);
            Check(single.Finished && (point-single.Position).sqrMagnitude<.000001f,"длинный кадр");
        }
    }
}
