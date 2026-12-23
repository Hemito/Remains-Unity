using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampaignBunkerChecks
    {
        static void Check(bool success,string context)
        {
            if(!success)throw new InvalidOperationException("Бункер. "+context);
        }

        public static void Run(WorldState source)
        {
            const string level="bunker";
            var root=FactoryContentSources.Require(source,level).GetComponent<FactoryLevelRoot>();
            var room=root.Prepared.Physics;
            var world=StateJson.Copy(source);
            var player=new ActorState{id="bunker-run",level=level,actorType="pony",player=true,connected=true,
                health=100,progression=new CharacterProgression()};
            world.actors.Add(player);
            BunkerVisits.Arrive(world,level);
            var map=new TravelPoint {kind=TravelPointKind.Map,level="hub",destination=WorldFactories.Level(0)};
            Check(TravelRules.RegionOnMap(world,map,level) && world.campaign.bunkerEntries==1,"Вход группы");
            var panels=FactoryContentSources.Security(source,level).Panels;
            var note=panels.Single(p=>p.Dialogue==BunkerEncounter.Notice);
            player.Position=new Vector2(note.area.center.x,note.area.yMin);
            Check(note.BeginConversation(world,player,room) && CampaignProgress.Finish(world.campaign,level,note.Dialogue,
                CampaignCatalog.Load(),out _),"Инструкция на терминале");
            var terminal=panels.Single(p=>p.kind==PanelKind.Pulse);
            var front=root.Objects.Where(p=>BunkerEncounter.Field(p) && p.Room.Cell.Start).Select(p=>p.Id).ToArray();
            bool Closed()=>front.All(id=>world.FindDoor(id) is {open:false,interactive:false,integrity:null});
            Check(front.Length==3 && Closed(),"Начальное состояние шлюза");
            player.Position=new Vector2(terminal.area.center.x,terminal.area.yMin);
            bool Held(double duration)=>new InteractionAttempt(world,player,0,duration).MatchesPanel(world,player,terminal,room);
            Check(!Held(1.49) && Held(1.5) && !terminal.Discharge(world,player,room) && Closed(),"Время или пропуск без бомбы");
            InventoryStacks.Add(player,SharedInventory.Create(HubTrade.PulseBomb,2));
            player.inventoryReservations.Add(player.inventory.Single().id,2);
            Check(!terminal.Discharge(world,player,room) && Closed(),"Зарезервированные бомбы");
            player.inventoryReservations.Clear();
            Check(terminal.Discharge(world,player,room) && !terminal.Discharge(world,player,room) &&
                InventoryJournal.Count(player,HubTrade.PulseBomb)==1 && front.All(id=>world.FindDoor(id).open),"Расход и открытие");
            world=StateJson.Copy(world);
            player=world.Find(player.id);
            var area=world.mechanismButtons.Single(b=>b.level==level && b.IsArea && b.groupId=="air1");
            var operations=new MechanismOperations(world);
            player.Position=new Vector2(area.x,area.y+1);
            Check(operations.StepAreas(new[]{player},(_,_,_)=>{}) && Closed() && !Held(1.5),"Закрытие за игроком");
            var guardian=root.Objects.Single(BunkerEncounter.Guard);
            var vault=root.Objects.Where(p=>p.Room==guardian.Room).ToArray();
            var boss=world.Find(guardian.Id);
            var gate=world.FindDoor(vault.Single(BunkerEncounter.Field).Id);
            Check(guardian.Room.Cell.X==5 && guardian.Room.Cell.Y==2 && !guardian.Room.Cell.Mirror &&
                boss?.factoryEnemy?.trialHero==true && !gate.open && !gate.interactive,"Страж и защитное поле");
            var drones=vault.Where(p=>p.Source.Type=="remains:obj:dron").ToArray();
            Check(drones.Length==3 && drones.All(p=>world.Find(p.Id)?.actorType is "dron1" or "dron2"),"Сопровождение");
            var controls=FactoryContentSources.CreateTrialControls(world);
            Check(!controls.OnActorChanged(boss) && !gate.open,"Раннее отключение защиты");
            boss.health=0;boss.down=true;
            Check(controls.OnActorChanged(boss) && !controls.OnActorChanged(boss) && gate.open && Closed(),"Связь защиты со стражем");
            Check(ProgressionCatalog.Original.DefeatExperience(boss)==20000,"Опыт стража");
            var exit=vault.Single(p=>p.Source.Id=="Y4Jp444Xzoxzps5V");
            player.Position=exit.Position;
            Check(FactoryContentSources.EnterCampaignArea(world,player,controls) &&
                !FactoryContentSources.EnterCampaignArea(world,player,controls) && world.campaign.bunkerPassed==1,
                "Одноразовый зачёт похода");
            var boxes=vault.Where(p=>p.Source.Type is "remains:obj:basechest" or "remains:obj:enclcase" or "remains:obj:weapcase")
                .Select(p=>world.containers.Single(c=>c.id==p.Id)).ToArray();
            Check(boxes.Length==5 && boxes.Count(c=>c.lootCategory=="wbig")==2 &&
                boxes.Single(c=>c.lootCategory=="specweap").items.Any(i=>i.definition.EndsWith(":grade:1")),"Содержимое хранилища");
            var partner=new ActorState{id="bunker-friend",player=true,connected=true,level=level,health=100,actorType="pony"};
            world.actors.Add(partner);
            BunkerVisits.Arrive(world,level);
            player.level="hub";
            Check(world.campaign.bunkerEntries==1 && TravelRules.RegionOnMap(world,map,level),"Разделение группы");
            partner.level="hub";
            world=StateJson.Copy(world);
            string next=BunkerVisits.Destination(world);
            Check(next=="bunker:stage:1" && !TravelRules.RegionOnMap(world,map,level) && TravelRules.RegionOnMap(world,map,next),
                "Повторный вход после возвращения группы");
            try
            {
                FactoryPreparation.CreateRegion(world,next);
                LevelTimeMigration.Prepare(world,new[]{next});
                FactoryContentSources.Prepare(world,next);
                var room2=FactoryContentSources.Require(world,next);
                RoomContentInstaller.Apply(world,RoomContentBatch.Read(room2,next));
                var layout=room2.GetComponent<FactoryLevelRoot>();
                var gates=layout.Objects.Where(p=>BunkerEncounter.Field(p) && p.Room.Cell.Start).ToArray();
                var pulse=FactoryContentSources.Security(world,next).Panels.Single(p=>p.kind==PanelKind.Pulse);
                Check(gates.Length==3 && gates.All(p=>world.FindDoor(p.Id) is {open:false,interactive:false}) &&
                    world.Find(layout.Objects.Single(BunkerEncounter.Guard).Id) is {health:>0} &&
                    world.factoryPanels[terminal.id].resolved && BunkerVisits.Destination(world)==next,"Сброс шлюза и стража");
                player=world.Find(player.id);
                player.level=next;
                BunkerVisits.Arrive(world,next);
                player.Position=new Vector2(pulse.area.center.x,pulse.area.yMin);
                Check(pulse.Discharge(world,player,layout.Prepared.Physics) && world.campaign.bunkerEntries==2 &&
                    InventoryJournal.Count(player,HubTrade.PulseBomb)==0 && Closed(),"Новая бомба для следующего похода");
            }
            finally {FactoryContentSources.Discard(world,next);}
            Debug.Log("CampaignBunkerChecks PASS, 45 тактов, 3 поля, 3 дрона, страж, 5 ящиков, группа и повторный вход.");
        }
    }
}
