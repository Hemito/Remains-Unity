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
    internal static class CampaignDataChecks
    {
        const string Id=CampaignOrders.DataQuest;
        static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Хранилище данных. "+detail);
        }

        public static void Run()
        {
            CosmeticCatalog.Load();ArmorProtectionCatalog.Load();Anatomy.Load();WeaponCatalog.Load();
            ActorTypes.Load();PropImpactCatalog.Load();
            var rules=RoomTrialCatalog.Load();
            for(int seed=104;seed<116;seed++)
            {
                var world=NewGameWorld.Create(seed,WorldMode.StorySkipIntro);
                MechanismPersistence.Prepare(world,()=>{});
                ContainerAppearancePersistence.Prepare(world,()=>{});
                FactoryPreparation.CreateRegion(world,"stable");
                FactoryPreparation.CreateRegion(world,"stable:stage:1");
                var store=FactoryPreparation.CreateRegion(world,"stable:stage:2");
                var layout=FactoryLayoutReader.Read(store.layout,store.level);
                rules.Prepare(layout);
                foreach(var gate in layout.Cells.Where(c=>c.TrialId=="data"))
                {
                    try
                    {
                        string level=RoomTrialCatalog.Level(store.level,gate);
                        FactoryContentSources.Prepare(world,level);
                        var room=FactoryContentSources.Require(world,level);
                        RoomContentInstaller.Apply(world,RoomContentBatch.Read(room,level));
                        var root=room.GetComponent<FactoryLevelRoot>();
                        NamedOpponentChecks.CheckRoom(world,root);
                        Visit(StateJson.Copy(world),level,root,true);
                        Visit(StateJson.Copy(world),level,root,false);
                        return;
                    }
                    finally{FactoryContentSources.Clear();}
                }
            }
            throw new InvalidOperationException("На 12 картах Стойла нет хранилища данных");
        }

        static void Visit(WorldState world,string level,FactoryLevelRoot root,bool manual)
        {
            var catalog=CampaignCatalog.Load();
            var hub=RoomLayout.Load("hub",world);
            var point=hub.stations.Single(p=>p.kind==CampDialogue.Mechanic);
            var position=new Vector2(point.x,point.y);
            var actor=new ActorState{id="reader",owner="reader",player=true,connected=true,anatomy="pony",
                health=100,level="hub",weaponInventoryVersion=1,progression=new CharacterProgression(),Position=position};
            world.actors.Add(actor);
            HubTrade.Quote Row()=>HubTrade.Offers(actor,TradePage.Orders,world,point).SingleOrDefault(r=>r.quest==Id);
            bool Give(string key,string op)=>HubTrade.TryCommit(world,actor,point,hub,key,op);
            int Count(string key)=>actor.inventory.Where(i=>i.definition==key).Sum(i=>i.count);
            void Reload()
            {
                world=StateJson.Copy(world);
                actor=world.Find("reader");
                world.campaign.Validate();
            }
            actor.progression.skills["science"]=9;
            Check(Row()==null,"Выдано до открытия Стойла");
            world.campaign.objectives.Add("storyStable",new(){1,2});
            if(manual)
            {
                string offer=Row().key;
                actor.progression.skills["science"]=8;
                Check(!Give(offer,"early"),"Недостаточная наука");
                actor.progression.skills["science"]=9;
                Check(Give(offer,"accept") && CampaignProgress.Finish(world.campaign,"hub",CampaignOrders.DataOffer,catalog,out _) &&
                    Count("item:s_mod_hacker")==1 && !Row().allowed,"Диалог механика");
            }
            actor.level=level;
            var area=root.Objects.Single(p=>p.Source.Id=="JzbVhUru3l8lxi6P");
            var rect=FactoryMechanismAdapter.AreaCells(area.Room,area.Source);
            actor.Position=root.Offset(area.Room)+rect.center*(float)root.Prepared.Grid.Level.Cell;
            for(int i=0;i<2;i++)
            {
                FactoryContentSources.CreateTrialControls(world).Step(new[]{actor},_=>i);
                Reload();
                Check(world.campaign.Done(Id,1) && Count("item:s_mod_hacker")==1 &&
                    !world.campaign.pending.ContainsKey("hub"),"Вход в хранилище и повторная выдача схемы");
            }
            var security=FactoryContentSources.Security(world,level);
            var target=world.trials[level].remaining.Keys.Single();
            actor.progression.skills["science"]=20;
            var rolls=new System.Random(104);
            foreach(var terminal in security.Panels.Where(p=>p.kind==PanelKind.Data).OrderBy(p=>p.id==target))
            {
                if(!manual && terminal.id!=target)continue;
                Check(!Row().allowed,"Сдача без диска");
                var state=new PanelState();
                Check(terminal.Attempt(state,actor,rolls)==FactoryPanel.Result.Success,terminal.id);
                world.factoryPanels.Add(terminal.id,state);
                security.ReadData(world,actor,terminal.id);
            }
            Reload();
            Check(Count("item:data_eqd")==1 && Count("item:bdpass")== (manual?1:0) && world.trials[level].completed,"Содержимое терминалов");
            actor.Position=position;
            actor.level="hub";
            if(manual)
            {
                var recipe=CraftingCatalog.Load().Find("item:s_mod_hacker");
                Check(recipe!=null && recipe.implant && recipe.needs["item:bdpass"]==1,"Рецепт модуля");
                foreach(var pair in recipe.needs)
                    if(pair.Key!="item:bdpass")InventoryStacks.Add(actor,SharedInventory.Create(pair.Key,pair.Value));
                var bench=hub.stations.First(s=>s.kind==recipe.station);
                actor.Position=new Vector2(bench.x,bench.y);
                Check(recipe.TryCommit(world,actor,bench,hub,"module"),"Изготовление модуля");
                actor.Position=position;
                Reload();
                Check(world.campaign.Done(Id,2) && world.campaign.Done(Id,3) &&
                    actor.progression.installedModules.Contains("item:mod_hacker"),"Установленный модуль");
            }
            string report=Row().key;
            Check(Give(report,"return") && !Give(report,"repeat"),"Отчёт у Винри");
            Reload();
            Check(CampaignProgress.Finish(world.campaign,"hub",CampaignOrders.DataReport,catalog,out _) &&
                world.campaign.completed.Contains(Id) && world.campaign.reputation==2 && Row()==null &&
                Count("item:data_eqd")==0 && Count("item:bdpass")==0 && Count("item:money")==2000 &&
                Count("armor.amul_phis")==1 && world.campaign.Done(Id,2)==manual && world.campaign.Done(Id,3)==manual,"Награда и необязательные этапы");
            Debug.Log($"CampaignDataChecks PASS {level}, принято до входа {manual}");
        }
    }
}
