using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class FallsGarrisonChecks
    {
        const string Level=CampaignCaptives.Level;
        const string Gun="raiders:1,1:h0CVa5OW0TbSIgPV";

        static void Check(bool ok,string context)
        {
            if(!ok)throw new InvalidOperationException("Гарнизон Фолс Спрингс. "+context);
        }

        public static void CheckGuns(WorldState world,string level,int expected)
        {
            var root=FactoryContentSources.Require(world,level).GetComponent<FactoryLevelRoot>();
            int count=0;
            foreach(var point in root.Objects)
            {
                if(point.Source.Type is not ("remains:obj:armturret" or "remains:obj:turret") ||
                    !point.Source.Params.TryGetValue("tr",out var gun) || int.Parse(gun)<=3)continue;
                var actor=world.Find(point.Id);
                string body=point.Source.Type=="remains:obj:armturret"?"turret3":"turret0";
                Check(actor?.actorType==body+"-"+gun && actor.weapon=="weapon:turret"+gun+":grade:0" &&
                    actor.inventory.Single(x=>x.id==actor.equippedWeaponItem).weaponState.rounds>0 &&
                    (!point.Source.Params.TryGetValue("turn",out var turn) || actor.facing==int.Parse(turn)),"Турель "+point.Id+" "+actor?.actorType);
                count++;
            }
            Check(count==expected,$"{level}, найдено {count} турелей вместо {expected}");
            Debug.Log($"CampaignGuns PASS {level}, особых установок {count}.");
        }

        public static void Run(WorldState source,ActorState player)
        {
            var authoring=FactoryContentSources.Require(source,Level);
            var room=authoring.GetComponent<FactoryLevelRoot>().Prepared.Physics;
            var actors=source.actors.Where(x=>x.level==Level).ToArray();
            CheckGuns(source,Level,1);
            foreach(string type in new[]{"turret3-7","turret3-6","turret3-5","turret0-5"})TurretRoomChecks.CheckGarrison(type);
            var catalog=CreatureCatalog.Load();
            foreach(string kind in new[]{"armturret","turret"})
            {
                Check(catalog.TryObject(kind,out var rule),kind);
                for(int roll=0;roll<24;roll++)
                    Check(catalog.ChooseStableVariant(rule,4,roll)==(kind=="armturret"?"turret3-":"turret0-")+(1+(roll>>1)%3),"Случайный ствол "+kind);
            }
            foreach(string type in new[]{"raider4-hunt","slaver2-anti","slaver5-hmg","slaver5-smg10","slaver5-minigun"})
            {
                var npc=actors.Single(a=>a.actorType==type);
                Check(npc.weapon=="weapon:"+type.Split('-')[1]+":grade:0" && npc.inventory.Single(i=>i.id==npc.equippedWeaponItem).definition==npc.weapon,type);
            }
            Check(source.Find(CampaignCaptives.Overseer).actorType=="slaver5-smg10","Надсмотрщик");
            Check(actors.Count(x=>NpcPost.Sniper(x))==3 && actors.Count(x=>(x.orders & NpcOrders.KeepWeapon)!=0)==2 &&
                actors.Count(x=>(x.orders & NpcOrders.IgnoreFootsteps)!=0)==2,"Приказы");
            foreach(var soldier in actors.Where(NpcPost.Sniper))CheckSniper(source,player,room,soldier.Copy());
            foreach(var soldier in actors.Where(x=>(x.orders & NpcOrders.IgnoreFootsteps)!=0))
            {
                var listener=soldier.Copy();
                var hero=player.Copy();hero.level=Level;hero.Position=listener.Position+Vector2.right;
                var perception=new NpcPerception(ActorTypes.Get(listener.actorType).perception);
                bool Heard()
                {
                    var memory=new NpcPerceptionMemory();
                    perception.Step(listener,memory,new[]{hero},(a,b)=>false,.2f,footstepRadius:(a,b)=>5);
                    return memory.hasKnownPosition;
                }
                Check(!Heard(),listener.id+" реагирует на шаги");
                listener.orders=NpcOrders.None;
                Check(Heard(),listener.id+" нет контрольной реакции");
            }
            CheckUpgrade(source,RoomNpcContent.Read(authoring,Level));
            Debug.Log("FallsGarrison PASS, пять комплектов, три снайпера, два запрета добычи, два поста без реакции на шаги и обновление v44.");
        }

        static void CheckSniper(WorldState source,ActorState player,RoomLayout room,ActorState npc)
        {
            var settings=ActorTypes.Get(npc.actorType).raider;
            var pony=new PonyMind();var mind=new RaiderMind();var random=new System.Random(104);
            int shots=0;
            for(int i=0;i<600;i++)
            {
                var point=npc.Position+(i<300?new Vector2(6,-3):Vector2.left);
                var senses=new RaiderSenses(i>=90,point,true,point);
                pony.blocked=i>=400;
                var intent=PonyBrain.Tick(pony,mind,settings,npc,room,senses,false,random,settings.attacker);
                Check(intent.move==0 && intent.jump==0 && intent.pushX==0 && !intent.dropThrough &&
                    !(pony.blocked && intent.shoot),"Снайпер покинул пост или стреляет через своих "+npc.id);
                if(intent.shoot)shots++;
            }
            Check(shots>0 && Mathf.Abs(NpcPost.Spread(npc)-.50249f)<.001f,"Огонь с поста "+npc.id);
            var hero=player.Copy();hero.level=Level;hero.Position=npc.Position;
            npc.down=true;npc.health=0;
            var body=InventorySource.FromBody(npc);
            var gun=body.Find(npc.equippedWeaponItem);
            bool allowed=npc.actorType=="raider4-hunt";
            Check(ContainerAccess.VisibleTo(hero,gun,body)==allowed && body.items.Any(i=>i!=gun && ContainerAccess.VisibleTo(hero,i,body)),
                "Содержимое тела "+npc.id);
            var world=new WorldState {seed=source.seed,worldId=source.worldId};
            world.actors.Add(hero);world.actors.Add(npc);
            Check(new SharedInventory(world).PrepareClaim("sniper",body.id,gun.id,hero)==allowed,"Выдача оружия "+npc.id);
        }

        static void CheckUpgrade(WorldState source,NpcLayout layout)
        {
            var world=new WorldState {worldId=source.worldId,seed=source.seed};
            world.contentPatches.Add(Level+":base:factory-generated:creatures-v44");
            var old=source.Find(CampaignCaptives.Overseer).Copy();
            old.actorType="slaver2-smg10";old.orders=NpcOrders.None;
            old.factoryEnemy=FactoryEnemyScaling.Roll(source.seed,old.id,0,FactoryEnemyScaling.Unit,CreatureCatalog.Load().Require(old.actorType).spawn.InitialHealth,1);
            old.health=12;old.inventory.Clear();
            world.actors.Add(old);
            Check(NpcContentInstaller.Apply(world,layout) && world.actors.Count==3 && world.Find(Gun)!=null && world.Find(FallsSupplyChecks.Nest)?.actorType=="eant","Добавление турели и муравейника");
            var batch=new RoomContentBatch {npcs=layout};
            FactoryEnemyScalingContent.Prepare(world,batch).Apply(world);
            var saved=StateJson.Copy(world);
            var guard=saved.Find(old.id);
            Check(!NpcContentInstaller.Apply(saved,layout) && !FactoryEnemyScalingContent.NeedsApply(saved,batch) &&
                guard.actorType==old.actorType && guard.inventory.Count==0 && guard.health==12,"Повторная выдача или замена старого NPC");
        }
    }
}
