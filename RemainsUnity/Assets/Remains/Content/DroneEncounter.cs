using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    internal sealed class DroneEncounter
    {
        public const string Arena="arena:bossdron1";
        public const string Source="remains:obj:megadron";

        // The script belongs to this occurrence of the room, not every door with the same allid.
        public static HashSet<FactoryPlacedObject> Fields(FactoryLevelRoot root,out FactoryPlacedObject boss)
        {
            var fields=new HashSet<FactoryPlacedObject>();
            boss=null;
            if(root.Prepared.Level!="mbase")return fields;
            var point=root.Objects.SingleOrDefault(p=>p.Source.Type==Source);
            if(point==null)return fields;
            boss=point;
            var link=point.Source.Links.SingleOrDefault();
            if(link==null || link.Count!=3 || !link.TryGetValue("act",out string action) || action!="allact" ||
                !link.TryGetValue("val",out string command) || command!="open" || !link.TryGetValue("n",out string group))
                throw new FormatException("Неизвестная команда гибели Мега-Дрона "+point.Id);
            foreach(var p in root.Objects)
                if(p.Room==point.Room && p.Source.Type=="remains:obj:door4" &&
                    p.Source.Params.TryGetValue("allid",out string id) && id==group)
                    fields.Add(p);
            if(fields.Count!=3)throw new FormatException($"У Мега-Дрона {point.Id} найдено полей {group} — {fields.Count} вместо трёх.");
            return fields;
        }

        public static void Bind(FactoryLevelRoot root,WorldState world,TrialControls controls)
        {
            if(root.Prepared.Level==Arena)
            {
                var placement=root.Objects.Single(p=>p.Source.Type==Source);
                if(world.Find(placement.Id) is {health:>0} drone)
                    controls.ArenaDrones=new DroneEncounter(drone.id,root.Prepared.Physics.BoundsAt(placement.Position));
                return;
            }
            var fields=Fields(root,out var boss);
            if(boss==null || world.Find(boss.Id) is not {} actor)return;
            controls.BindDefeatOpen(actor,fields.Select(p=>p.Id).ToArray());
            if(actor.health>0)
                controls.Drones=new DroneEncounter(actor.id,root.Prepared.Physics.BoundsAt(boss.Position));
        }

        readonly string bossId;
        readonly Rect bounds;
        readonly System.Random random=new();
        double? previous;
        DroneEncounter(string id,Rect area){bossId=id;bounds=area;}

        public bool Step(WorldState world,IReadOnlyList<ActorState> players,Func<string,double> clock,Func<AttackEvent,bool> launch)
        {
            var boss=world.Find(bossId);
            if(boss is not {health:>0,down:false})return false;
            var target=DroneCombat.Closest(boss,bounds,players);
            if(target==null){previous=null;return false;}
            double now=clock(boss.level),dt=now-(previous??now);
            previous=now;
            var battle=boss.level==Arena
                ? (world.trials[Arena].droneBattle??=new DroneBattle())
                : (world.campaign.droneBattle??=new DroneBattle());
            return battle.Step(world,boss,target,dt,launch,n=>Spawn(world,boss,n,random),random);
        }

        internal static string Spawn(WorldState world,ActorState boss,int serial,System.Random random)
        {
            string type=random.Next(2)==0?"dron1":"dron2";
            return Spawn(world,boss,serial,CreatureCatalog.Load().Require(type),boss.Position+Vector2.up*(Anatomy.Movement(boss).height*.5f),null);
        }

        internal static string Spawn(WorldState world,ActorState boss,int serial,CreatureEntry entry,Vector2 position,DroneCombat brain)
        {
            var type=entry.actorType;
            string key=boss.id.Substring(boss.level.Length+1)+":drone:"+serial;
            var marker=new TrainingPlacement {id=key,type=type,facing=boss.facing,x=position.x,y=position.y};
            var child=entry.spawn.Create(marker,boss.level);
            if(brain!=null)(child.creature??=new NpcCreatureState()).drone=brain;
            if(boss.factoryEnemy is {} scaling)
            {
                child.factoryEnemy=FactoryEnemyScaling.Roll(world.seed,child.id,scaling.floor,FactoryEnemyScaling.Unit,child.health);
                child.health=child.factoryEnemy.maxHealth;
            }
            else if(boss.id!=CampaignFinal.ShipId || type!=DroneCombat.Escort)
                throw new InvalidOperationException("Не задан этаж для "+boss.id);
            var layout=new NpcLayout {level=boss.level,patch=boss.id+":summon:"+serial,actors=new[]{child},loot=Array.Empty<NpcLootBinding>()};
            if(!NpcContentInstaller.Apply(world,layout))throw new InvalidOperationException("Повторный вызов "+child.id);
            WorldChanges.Mark(world,child);
            return child.id;
        }
    }
}
