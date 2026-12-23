using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class NecrosChecks
    {
        static void Check(bool success,string detail)
        {
            if(!success)throw new InvalidOperationException("Некросы. "+detail);
        }

        public static void Run(WorldState world)
        {
            const string id=NpcCreatureBehaviours.Necros;
            var root=FactoryContentSources.Require(world,"minst").GetComponent<FactoryLevelRoot>();
            var points=root.Objects.Where(o=>o.Source.Type=="remains:obj:necros").ToArray();
            var idle=points.Where(o=>root.Prepared.Physics.stationaryWhenCalm?.Contains(o.Id)==true).ToArray();
            Check(points.Length==9 && idle.Length==4 && points.All(o=>world.Find(o.Id)?.actorType==id),
                $"Министерство, мест {points.Length}, на посту {idle.Length}");
            var entry=CreatureCatalog.Load().Require(id);
            var type=ActorTypes.Get(id);
            Check(!type.bodyInventory && entry.spawn.InitialHealth==400 && type.naturalAttack.damage==80 &&
                type.naturalAttack.damageType==DamageTypes.Necrotic && type.motion.walkSpeed==2.4f &&
                type.motion.runSpeed==4.8f && type.motion.acceleration==9,"Параметры движения и атаки");
            Check(type.DamageMultiplier(DamageTypes.Necrotic)==0 && type.DamageMultiplier(DamageTypes.Physical)==0 &&
                type.DamageMultiplier(DamageTypes.Laser)==.7f && type.DamageMultiplier(DamageTypes.Electric)==.5f,"Сопротивления");
            var item=entry.deathLoot.Read().entries.Single();
            Check(item.definition=="item:dsoul" && item.probability==.5f,"Добыча");
            var actor=StateJson.Copy(world.Find(idle[0].Id));
            var other=StateJson.Copy(world.Find(points.First(p=>p.Id!=actor.id).Id));
            actor.Position=new Vector2(2,2);other.Position=new Vector2(10,2);
            other.actorType="zombie7";other.anatomy="zombie7";
            var shot=new AttackEvent{id="nec-test",level=actor.level,attacker="test",weapon="pistol",originX=0,
                originY=2.6f,endX=12,endY=2.6f,radius=.05f,sourcePlayer=true};
            string First()=>AttackContacts.Capture(new[]{actor,other},shot,false,true).Single().id;
            Check(First()==other.id,"Пуля застряла в некросе");
            shot.weapon="energy";
            Check(First()==actor.id,"Лазер прошёл насквозь");
            var room=new RoomLayout{left=0,right=14,bottom=0,top=6,stationaryWhenCalm=root.Prepared.Physics.stationaryWhenCalm,
                platforms=new[]{new RoomSurface{x=5,y=0,width=1,height=6}}};
            var controller=new NpcCreatureController();
            bool Step(ActorState unit,Vector2? goal)=>controller.Step(unit,type,other,goal,room,null,1f/30);
            for(int i=0;i<400;i++)Check(!Step(actor,null) && actor.Position==new Vector2(2,2),"Уход с поста");
            for(int i=0;i<15;i++)Check(Step(actor,other.Position),"Преследование");
            var resume=StateJson.Copy(actor);
            for(int i=0;i<50;i++){Step(actor,other.Position);Step(resume,other.Position);}
            Check(actor.x>6 && (actor.Position-resume.Position).sqrMagnitude<.00001f,"Проход через стену и загрузка");
            actor.down=true;actor.health=0;
            Check(ActorPresence.Hidden(actor),"Тело осталось после гибели");
            actor.owner="host";
            int drops=0;
            for(int seed=1;seed<=16;seed++)
            {
                var isolated=new WorldState{worldId=seed.ToString("x32")};
                isolated.actors.Add(StateJson.Copy(actor));
                CreatureDeathLootIds.PrepareWorld(isolated);
                var dead=isolated.actors.Single();
                var plan=CreatureDeathLoot.PrepareSharedHost(isolated,dead,true);
                Check(plan!=null && plan.ApplyAccepted(isolated) && CreatureDeathLoot.PrepareSharedHost(isolated,dead,true)==null,
                    "Повторная выдача с одной жизни");
                if(isolated.containers.Count==0)continue;
                Check(isolated.containers.Single().items.Single().definition=="item:dsoul","Предмет на земле");
                drops++;
            }
            Check(drops>0 && drops<16,"Вариативность добычи");
            Debug.Log($"NecrosChecks PASS 9, stay 4, shot, flight, save, drops {drops}/16");
        }
    }
}
