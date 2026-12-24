using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.RoomFormat;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CryoChecks
    {
        static void Check(bool success,string detail)
        {
            if(!success)throw new InvalidOperationException("Криооружие. "+detail);
        }

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();PropImpactCatalog.Load();ArmorProtectionCatalog.Load();
            const string id=CryoTrial.Id;
            var catalog=CampaignCatalog.Load();
            var world=new WorldState{campaign=new CampaignState()};
            var hub=RoomLayout.Load("hub",world);
            var point=hub.stations.Single(p=>p.kind==CampDialogue.Demolitions);
            var actor=new ActorState{id="cryo",owner="cryo",player=true,connected=true,health=100,
                level="hub",weaponInventoryVersion=1,progression=new CharacterProgression(),Position=new Vector2(point.x,point.y)};
            world.actors.Add(actor);
            HubTrade.Quote Task()=>HubTrade.Offers(actor,TradePage.Orders,world,point).SingleOrDefault(q=>q.quest==id);
            bool Give(string key,string op)=>HubTrade.TryCommit(world,actor,point,hub,key,op);
            void Reload()
            {
                world=StateJson.Copy(world);
                world.campaign.Validate();
                actor=world.Find("cryo");
            }
            HubTrade.Quote[] Stock()=>HubTrade.Offers(actor,TradePage.Buy,world,point).Where(q=>CryoTrial.Supply(q.id)).ToArray();
            actor.progression.skills["explosives"]=9;
            Check(Task()==null,"Выдано до открытия Стойла");
            world.campaign.objectives.Add("storyStable",new(){1,2});
            actor.progression.skills["explosives"]=8;
            Check(Task()==null,"Выдано с восемью очками взрывчатки");
            actor.progression.skills["explosives"]=9;
            string start=Task().key;
            Check(Give(start,"start") && !Give(start,"duplicate") &&
                CampaignProgress.Finish(world.campaign,"hub",CryoTrial.Offer,catalog,out _),"Получение схем");
            var bench=hub.stations.First(s=>s.kind=="work");
            actor.Position=new Vector2(bench.x,bench.y);
            foreach(string scheme in new[]{"item:s_cryogr","item:s_cryomine"})
            {
                var recipe=CraftingCatalog.Load().Find(scheme);
                Check(recipe!=null && recipe.Known(actor,bench.kind),"Схема "+scheme);
                foreach(var need in recipe.needs)
                    InventoryStacks.Add(actor,SharedInventory.Create(need.Key,need.Value));
                Check(recipe.TryCommit(world,actor,bench,hub,"make"+scheme),"Изготовление "+scheme);
            }
            actor.Position=new Vector2(point.x,point.y);
            Check(!world.campaign.Done(id,1) && world.campaign.Done(id,2) && world.campaign.Done(id,3) &&
                !Task().allowed,"Необязательный запас хладагента и оба изделия");
            var receiver=new DamageReceiver(new PrototypeDamageRule());
            void Hit(string target,string weapon,bool counts,float hp=8)
            {
                var enemy=new ActorState{id=target,actorType="bloat1",anatomy="bloat1",level="factory:0",health=hp};
                var attack=new AttackEvent{id="blast:"+target,level=enemy.level,attacker=actor.id,sourcePlayer=true,weapon=weapon};
                if(weapon==CryoTrial.Mine)
                {
                    var mine=new MineState{id=attack.id,level=enemy.level,author=actor.id,side=MineRules.PlayerSide,
                        definition=MineRules.PlacedWeapon(CryoTrial.CarriedMine)};
                    attack=MineRules.Attack(mine,MineRules.Profile(mine));
                }
                Check(receiver.Apply(enemy,attack,true,0) && !receiver.Apply(enemy,attack,true,0),"Попадание "+target);
                var replica=StateJson.Copy(enemy);
                Check(CryoTrial.RecordKill(world.campaign,replica)==counts && !CryoTrial.RecordKill(world.campaign,replica),
                    $"Учёт убийства {target} оружием {weapon}, ОЗ {replica.health}, опыт {ProgressionCatalog.Original.DefeatExperience(replica)}, отметка {replica.fatalCryoWeapon}");
            }
            Hit("wounded",CryoTrial.Grenade,false,1000);
            Hit("zero:drone:child",CryoTrial.Mine,false);
            Hit("other","grenade",false);
            for(int i=0;i<5;i++)Hit("g"+i,CryoTrial.Grenade,true);
            Hit("extra",CryoTrial.Grenade,false);
            for(int i=0;i<4;i++)Hit("m"+i,CryoTrial.Mine,true);
            Reload();
            Check(!Task().allowed && Task().delivered==11 && !Give(Task().key,"early"),"Преждевременный отчёт");
            Hit("last",CryoTrial.Mine,true);
            long caps=HubTrade.Caps(actor);
            string final=Task().key;
            Check(Give(final,"finish") && !Give(final,"replay") && HubTrade.Caps(actor)==caps+2000 &&
                InventoryJournal.Count(actor,"item:x37")==4 && CampaignProgress.Finish(world.campaign,"hub",CryoTrial.Report,catalog,out _) &&
                world.campaign.reputation==3 && Task()==null && Stock().Length==0,"Награда и ожидание поставки");
            CampaignSupply.Refill(world.campaign);
            Reload();
            Check(Stock().Single().id==CryoTrial.Cells,"Ранний ассортимент");
            actor.progression.experience=(int)CharacterProgression.ExperienceForNextLevel(11);
            var stock=Stock();
            Check(stock.Length==3 && Give(stock.Single(q=>q.id==CryoTrial.CarriedMine).key,"purchase") &&
                InventoryJournal.Count(actor,CryoTrial.CarriedMine)>=2,"Покупка мины после 12 уровня");
            Check(!HubTrade.Offers(actor,TradePage.Buy,null,point).Any(q=>CryoTrial.Supply(q.id)),"Продажа в свободной игре");
            CheckSupply();
            Debug.Log("CryoChecks PASS, схемы, верстак, две серии по пять убийств, загрузка, награда и продажа.");
        }
        static void CheckSupply()
        {
            const string land="stable";
            var templates=FactoryCatalogAsset.ForLand(WorldFactories.Land(land)).Templates;
            string lab=templates.Single(t=>t.Value.Source.Room=="криолаб").Key;
            for(int seed=104;seed<136;seed++)
            {
                var world=NewGameWorld.Create(seed,WorldMode.StorySkipIntro);
                MechanismPersistence.Prepare(world,()=>{});
                ContainerAppearancePersistence.Prepare(world,()=>{});
                FactoryPreparation.CreateRegion(world,land);
                FactoryPreparation.CreateRegion(world,"stable:stage:1");
                var region=FactoryPreparation.CreateRegion(world,"stable:stage:2");
                var layout=FactoryLayoutReader.Read(region.layout,region.level);
                var rear=new FactoryInteriors(region.level,layout,templates).Rooms.FirstOrDefault(b=>b.Entrance.Back==lab);
                if(rear==null)continue;
                Check(rear.Doors.Count>0,"Нет двери в криолабораторию");
                try{CheckLab(world,rear.Level);}
                finally{FactoryContentSources.Clear();}
                return;
            }
            throw new InvalidOperationException("Не найдена криолаборатория Стойла.");
        }

        static void CheckLab(WorldState world,string level)
        {
            LevelTimeMigration.Prepare(world,new[]{level});
            FactoryContentSources.Prepare(world,level);
            RoomContentInstaller.Apply(world,RoomContentBatch.Read(FactoryContentSources.Require(world,level),level));
            var player=new ActorState{id="lab",owner="lab",player=true,connected=true,health=100,
                actorType="pony",level=level,progression=new CharacterProgression()};
            world.actors.Add(player);
            world.campaign.objectives.Add(CryoTrial.Id,new());
            world.campaign.cryo=new CryoTrial();
            var shared=new SharedInventory(world);
            var capsules=world.containers.Where(c=>c.level==level && c.lootCategory=="cryo").ToArray();
            int n=0;
            foreach(var box in capsules)
            {
                player.Position=box.Position;
                foreach(var cells in box.items.Where(i=>i.definition==CryoTrial.Cells).ToArray())
                {
                    Check(shared.PrepareClaim("cells-"+(++n),box.id,cells.id,player,out var reason),"Капсула "+box.id+" "+reason);
                    shared.CommitGrant(world.pendingGrants.Single());
                }
            }
            int count=InventoryJournal.Count(player,CryoTrial.Cells);
            Debug.Log($"CryoChecks Stable, {world.seed} {level}, капсул {capsules.Length}, крио-ячеек {count}.");
            Check(capsules.Length==10 && count>=10 && world.campaign.Done(CryoTrial.Id,1)==(count>=100),
                "Запас из лаборатории и учёт необязательного этапа");
        }
    }
}