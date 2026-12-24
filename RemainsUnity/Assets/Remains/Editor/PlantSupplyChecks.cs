using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Persistence;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class PlantSupplyChecks
    {
        static void Check(bool success,string context)
        {
            if(!success)throw new InvalidOperationException("Снабжение завода. "+context);
        }

        public static void Run()
        {
            const string plant="factory:0";
            var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            MechanismPersistence.Prepare(world,()=>{});
            ContainerAppearancePersistence.Prepare(world,()=>{});
            var factory=WorldFactories.Find(world,plant);
            var grid=Remains.RoomFormat.FactoryLayoutReader.Read(factory.layout,"Проверка снабжения");
            var exits=grid.Cells.Select(cell=>WorldFactories.ExitRoom(plant,grid,cell)).Where(id=>id!=null).ToArray();
            Check(exits.Length==2,"Число выходов "+exits.Length);
            var levels=new[]{plant,exits[0],WorldFactories.ResearchExit(exits[0]),exits[1],WorldFactories.ResearchExit(exits[1])};
            try
            {
                LevelTimeMigration.Prepare(world,levels);
                foreach(var level in levels)
                {
                    FactoryContentSources.Prepare(world,level);
                    var source=FactoryContentSources.Require(world,level);
                    RoomContentInstaller.Apply(world,RoomContentBatch.Read(source,level));
                }
                var controls=FactoryContentSources.CreateTrialControls(world);
                var hub=RoomLayout.Load("hub",world);
                var point=hub.stations.Single(p=>p.kind==CampDialogue.Mechanic);
                ActorState Player(string id)
                {
                    var actor=new ActorState{id=id,owner=id,level="hub",connected=true,player=true,health=100,
                        weapon="crowbar",progression=new CharacterProgression(),Position=new Vector2(point.x,point.y)};
                    world.actors.Add(actor);
                    return actor;
                }
                var buyer=Player("buyer");
                var guest=Player("guest");
                HubTrade.Quote Acid()=>HubTrade.Offers(buyer,TradePage.Buy,world,point).Single(q=>q.id=="item:acid");
                bool Buy(string key,string token)=>HubTrade.TryCommit(world,buyer,point,hub,key,token);
                InventoryStacks.Add(buyer,SharedInventory.Create("item:money",1000));
                for(int i=0;i<12;i++)Check(Buy(Acid().key,"stock-"+i),"Покупка "+i);
                var stale=Acid();
                Check(stale.stock==18,"Запас после покупки "+stale.stock);
                void Visit(ActorState player,string level)
                {
                    player.level=level;
                    string code=WorldFactories.IsResearchExit(level)?"hjklMIi40h2tzNde":"bifwMI5678tzNde";
                    var room=FactoryContentSources.Require(world,level).GetComponent<FactoryLevelRoot>();
                    var zone=room.Objects.Single(p=>p.Source.Code==code);
                    player.Position=Runtime.CharacterSelectionProbe.Approach(room,zone,player);
                    FactoryContentSources.EnterCampaignArea(world,player,controls,0);
                }
                var notices=new Presentation.HudNotices();
                Check(!notices.NewDelivery(world),"Ложное сообщение при входе");
                Visit(guest,levels[1]);
                Check(world.campaign.plantSupplyAttempts?.SequenceEqual(new[]{levels[1]})==true &&
                    world.campaign.vendorRefills==0,"Первая попытка без боя");
                int defeated=0;
                foreach(var enemy in world.actors.Where(p=>p.level==plant && !p.player && p.health>0 &&
                    ProgressionCatalog.Original.DefeatExperience(p)>0))
                {
                    enemy.health=0;
                    controls.OnActorChanged(enemy);
                    defeated++;
                    if(controls.Supply.Eligible(plant))break;
                }
                Check(controls.Supply.Eligible(plant) && defeated>0,"Не набран порог опыта");
                Visit(buyer,levels[1]);
                Check(world.campaign.vendorRefills==0,"Повторная попытка у того же выхода другим игроком");
                Visit(guest,levels[2]);
                Check(world.campaign.vendorRefills==1 && world.campaign.resupplied.SequenceEqual(new[]{plant}),
                    "Нет общей поставки после боя");
                Check(notices.NewDelivery(world) && !notices.NewDelivery(world),"Уведомление о поставке");
                world=StateJson.Copy(world);
                Check(!notices.NewDelivery(world) && !notices.NewDelivery(null) && !notices.NewDelivery(world),
                    "Повтор сообщения после загрузки или переподключения");
                world.campaign.Validate();
                buyer=world.Find("buyer");
                guest=world.Find("guest");
                controls=FactoryContentSources.CreateTrialControls(world);
                Visit(buyer,levels[3]);
                Visit(guest,levels[4]);
                buyer.level="hub";
                buyer.Position=new Vector2(point.x,point.y);
                Check(world.campaign.vendorRefills==1 && Acid().stock==26 && !Buy(stale.key,"expired") &&
                    Buy(Acid().key,"fresh") && Acid().stock==25,"Дублирование поставки, округление или устаревшая цена");
                var other=new WorldState{worldId="second",campaign=new CampaignState{vendorRefills=12}};
                var ledger=StateJson.Copy(buyer.progression.trade);
                const string acid=CampDialogue.Mechanic+"/item:acid";
                ledger.EnterWorld(other);
                Check(ledger.Used(acid,1,30,true,other)==5,"Запасы чужого мира при входе");
                CampaignSupply.Refill(other.campaign);
                ledger.EnterWorld(other);
                Check(ledger.Used(acid,1,30,true,other)==0 &&
                    ledger.Used(acid,2,30,true,new WorldState())==0,"Поставка при переподключении или свободная игра");
                Debug.Log($"PlantSupplyChecks PASS, два выхода, четыре зоны, побеждено в проверке {defeated}, кислота 18 → 26 → 25.");
            }
            finally
            {
                foreach(string level in levels)FactoryContentSources.Discard(world,level);
            }
        }
    }
}
