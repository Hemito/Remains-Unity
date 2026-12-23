using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class RobotSalvageChecks
    {
        static void Check(bool success,string detail)
        {
            if(!success)throw new InvalidOperationException("Детали роботов. "+detail);
        }

        public static void Run(WorldState source)
        {
            foreach(var entry in CreatureCatalog.Load().Creatures.Where(x=>x.family==NpcCreatureBehaviours.Robobrain))
            {
                string key=entry.sourceId switch
                {
                    "protect" or "protect1"=>"uscan","gutsy" or "gutsy1"=>"tlaser","eqd"=>"pcrystal","robobrain"=>"impgen",_=>null
                };
                if(key==null)continue;
                ExportedContentCatalog.Load().Require("item:"+key);
                foreach(int hero in new[]{0,1,3})
                {
                    var robot=new ActorState{actorType=entry.actorType,factoryEnemy=new FactoryEnemyScaleState{rolledChampion=hero}};
                    FactoryEnemyScalingContent.GrantChampionLoot(robot);
                    Check(InventoryJournal.Count(robot,"item:"+key)==(hero>0?1:0),entry.actorType+" "+hero);
                }
            }
            var world=StateJson.Copy(source);
            var player=new ActorState{id="salvage-probe",owner="salvage-probe",actorType="pony",player=true,connected=true,
                health=100,progression=new CharacterProgression()};
            world.actors.Add(player);
            var loot=new SharedInventory(world);
            foreach(var (marker,key) in new[]{("9fRITRM1gQ3WuHJx","item:uscan"),("BG6rnEhBe1E4Yzld","item:tlaser")})
            {
                var robot=world.actors.Single(a=>a.level=="nio" && a.id.EndsWith(":"+marker,StringComparison.Ordinal));
                Check(robot.factoryEnemy?.trialHero==true,robot.id);
                var part=robot.inventory.Single(i=>i.definition==key);
                robot.down=true;robot.health=0;
                player.level=robot.level;player.Position=robot.Position;
                Check(loot.PrepareClaim("robot-"+marker,InventorySource.BodyId(robot.id),part.id,player,out var reason),key+" "+reason);
                loot.CommitGrant(world.pendingGrants.Single());
                Check(!loot.PrepareClaim("again-"+marker,InventorySource.BodyId(robot.id),part.id,player,out _),"Повторная выдача "+key);
            }
            var saved=StateJson.Copy(world);
            var room=FactoryContentSources.Require(world,"nio");
            RoomContentInstaller.Apply(saved,RoomContentBatch.Read(room,"nio"));
            foreach(string key in new[]{"item:uscan","item:tlaser"})
                Check(InventoryJournal.Count(saved.Find(player.id),key)==1 &&
                    !saved.actors.Any(a=>a.level=="nio" && a.down && a.inventory.Any(i=>i.definition==key)),"Загрузка "+key);
            Debug.Log("RobotSalvageChecks PASS, сканер и целеуказатель получены с двух роботов отдела исследований");
        }
    }
}
