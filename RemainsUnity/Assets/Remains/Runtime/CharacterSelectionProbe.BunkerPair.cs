using System.Collections;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        bool BunkerPairProbe=>AutoHandoff && File.Exists(runtime.Options.Report+".bunker-pair");
        string bunkerGuard,bunkerVault;
        string[] bunkerFront;

        IEnumerator BunkerTravel(string level)
        {
            var session=runtime.Session;
            string source=session.LocalActor.level;
            var point=session.Travel.Points(source).Single(p=>source=="hub"?p.kind==TravelPointKind.Map:
                p.kind==TravelPointKind.Exit && p.destination==level);
            evidence.stage="bunker-travel-"+level;
            PlacePairPlayer(source=="hub"?point.Arrival:point.Bounds.center);
            Require(point.Rejection(session.LocalActor)==null,"Недоступен переход "+point.id);
            if(source=="hub")
            {
                Require(BunkerVisits.Destination(session.World)==level && TravelRules.RegionOnMap(session.World,point,level),
                    "Карта предлагает другой поход вместо "+level);
                session.Travel.RequestRegion(point.id,level);
            }
            else session.Travel.RequestVia(point.id,point.holdSeconds);
            yield return Until(()=>!session.Travel.Pending && !runtime.Hud.RoomPresentationPending);
            Require(session.LocalActor.level==level,$"Отказ при переходе из {source} в {level}.");
        }

        IEnumerator BunkerTogether(bool host)
        {
            deadline=Time.unscaledTime+210;
            var session=runtime.Session;
            var rifle=OriginalWeaponIds.Runtime("autor",0);
            if(host)
            {
                var world=session.ServerWorld;
                Require(world.seed==104 && world.campaign.bunkerEntries==0,"Нужна новая кампания для входа в бункер.");
                world.campaign.conversations.Add("dialRanger6");
                PrepareFlyingPair(world);
                var guest=world.actors.Single(p=>p.player && p.connected && p.id!=session.LocalActor.id);
                InventoryStacks.Add(guest,SharedInventory.Create(HubTrade.PulseBomb,2));
                InventoryStacks.Add(guest,SharedInventory.Create("item:reboot",2));
                WorldChanges.Mark(world,guest);
                session.CommitWorld();
            }
            yield return Until(()=>session.World.campaign.conversations.Contains("dialRanger6") &&
                session.LocalActor.inventory.Any(i=>i.definition==rifle));
            yield return EquipPairRifle(rifle);
            bool Together(string level)=>session.World.actors.Count(p=>p.player && p.connected && p.level==level)==2;
            for(int visit=1;visit<=2;visit++)
            {
                string level=WorldFactories.StageLevel("bunker",visit-1);
                yield return BunkerTravel(level);
                yield return Until(()=>Together(level));
                var room=FactoryContentSources.Require(session.World,level).GetComponent<FactoryLevelRoot>();
                Require(session.World.campaign.bunkerEntries==visit,"Счётчик походов при входе группы "+level);
                CheckBunkerRoom(room);
                yield return BunkerPulse(room,host,visit);
                if(visit==1)
                {
                    yield return WithFortHealing(BunkerOffice(host,level));
                    yield return WithFortHealing(BunkerPlates(host,level,true));
                    // Retreat before crossing the sensor. Only the last departure resets the route.
                    if(host)
                    {
                        yield return Until(()=>session.World.actors.Any(p=>p.connected && p.player && p.level=="hub"));
                        Require(BunkerVisits.Destination(session.World)==level,"Потерян поход оставшегося игрока.");
                    }
                    yield return BunkerTravel("hub");
                    yield return Until(()=>Together("hub"));
                    Require(session.World.campaign.bunkerPassed==0,"Зачёт за отступление из шлюза.");
                    continue;
                }
                yield return WithFortHealing(CrossBunker(room,host,rifle));
            }
        }

        IEnumerator BunkerObserve(bool host,string step)
        {
            string report=runtime.Options.Report;
            string other=Path.Combine(Path.GetDirectoryName(report),host?"guest.json":"host.json");
            string tag=".bunker-"+step;
            File.WriteAllText(report+tag,step);
            yield return Until(()=>File.Exists(other+tag) || File.Exists(other));
            Require(File.Exists(other+tag),"Второй участник завершил проверку раньше срока "+step);
        }

        IEnumerator BunkerPlates(bool host,string level,bool dock)
        {
            evidence.stage=dock?"bunker-dock":"bunker-shaft";
            var session=runtime.Session;
            string id=level+(dock?":4,0:DoaAr3uHEXKLjlIl":":5,0:G7XQ0kR9g5bHV0YY");
            MechanismButtonState Button()=>session.World.mechanismButtons.Single(b=>b.id==id);
            var button=Button();
            var panel=FactoryContentSources.Security(session.World,level).Panel(id);
            bool Plates(bool open)=>button.doors.All(key=>session.World.FindDoor(key) is
                {definition:"platform1",interactive:false,Destroyed:false} door && door.open==open && door.Blocks!=open);
            Require(button.trial is {coded:true,manual:true} && button.trial.action==(dock?"swap":"open") &&
                button.trial.Locked(session.World,button) && button.doors.Count==(dock?7:2) && Plates(dock) &&
                panel is {kind:PanelKind.Data,RequiresHold:true} && panel.Difficulty>=7,
                "Неверная исходная группа или замок "+id);
            PlacePairPlayer(new Vector2(button.x,button.y-.5f));
            yield return Until(()=>session.World==null || session.World.actors.Count(p=>p.player && p.connected &&
                p.level==level && Mathf.Abs(p.x-button.x)<.2f)==2);
            Require(session.World!=null,"Потеряно подключение перед проверкой "+id);
            if(!host)
            {
                var tool=session.LocalActor.inventory.Single(i=>i.definition=="item:reboot");
                session.RequestLockTool(tool.id,new InteractionTarget(InteractionKind.Panel,id,panel.area,panel:panel));
            }
            yield return Until(()=>!Button().trial.Locked(session.World,Button()));
            Require(!Button().pressed && Plates(dock) && InventoryJournal.Count(session.World.Find("player:pony-guest"),"item:reboot")==(dock?1:0),
                "Взлом сработал как нажатие или неверно списан предмет "+id);
            // Wait for both observations. A local press can overtake the remote client's previous reply.
            string marker=dock?"dock-":"shaft-";
            yield return BunkerObserve(host,marker+0);
            // Alternate owners. The second open command must not bring back the shaft cover.
            for(int step=1;step<=(dock?3:2);step++)
            {
                if(host==(step%2==0))
                {
                    Require(session.Mechanisms.RequestActivation(id),"Не отправлено нажатие "+id);
                    yield return Until(()=>!session.Mechanisms.Pending);
                }
                yield return Until(()=>Button().revision>=step);
                Require(Button().revision==step && Button().pressed==(step%2==1) && Plates(!dock || step%2==0) &&
                    session.World.FindDoor(bunkerVault).Blocks,$"Плиты {id}, нажатие {step}, получена ревизия {Button().revision}.");
                yield return BunkerObserve(host,marker+step);
            }
            Debug.Log($"BunkerPlates PASS {id} difficulty={panel.Difficulty} plates={button.doors.Count} presses={Button().revision}");
        }

        IEnumerator BunkerOffice(bool host,string level)
        {
            evidence.stage="bunker-office";
            var session=runtime.Session;
            string prefix=level+":1,2:";
            string door=prefix+"RLb6aULo8P50CqJn";
            var button=session.World.mechanismButtons.Single(b=>b.id==prefix+"MmHUb0cERM5BI03C");
            Require(button.doors.Single()==door && session.World.FindDoor(door) is
                {Blocks:true,interactive:true,Locked:true,skillLock:{kind:LockSkillRules.Panel}},
                "Нет местного замка или кнопка кабинетов связана с другим полем.");
            PlacePairPlayer(new Vector2(button.x,button.y-.5f));
            yield return Until(()=>session.World.actors.Count(p=>p.player && p.connected && p.level==level && Mathf.Abs(p.x-button.x)<.2f)==2);
            if(!host)
            {
                Require(session.Mechanisms.RequestActivation(button.id),"Не нажата кнопка кабинетов.");
                yield return Until(()=>!session.Mechanisms.Pending);
            }
            yield return Until(()=>session.World.FindDoor(door) is {open:true,Locked:false});
            Require(session.World.FindDoor(bunkerVault).Blocks && bunkerFront.All(id=>session.World.FindDoor(id).open),
                "Кнопка кабинетов затронула другую комнату.");
            Debug.Log($"BunkerOffice PASS {button.id} {door}");
        }

        void CheckBunkerRoom(FactoryLevelRoot room)
        {
            var world=runtime.Session.World;
            var guard=room.Objects.Single(BunkerEncounter.Guard);
            bunkerGuard=guard.Id;
            var vault=room.Objects.Where(p=>p.Room==guard.Room).ToArray();
            bunkerVault=vault.Single(BunkerEncounter.Field).Id;
            bunkerFront=room.Objects.Where(p=>p.Room.Cell.Start && BunkerEncounter.Field(p)).Select(p=>p.Id).ToArray();
            Require(bunkerFront.Length==3 && bunkerFront.All(id=>world.FindDoor(id) is {Blocks:true,interactive:false}) &&
                world.FindDoor(bunkerVault) is {Blocks:true,interactive:false} &&
                world.Find(bunkerGuard) is {down:false,health:>0,factoryEnemy:{trialHero:true}},
                "Начальная защита бункера "+room.Prepared.Level);
            var drones=vault.Where(p=>p.Source.Type=="remains:obj:dron").ToArray();
            Require(drones.Length==3 && drones.All(p=>world.Find(p.Id)?.actorType is "dron1" or "dron2"),
                "Нет охраны хранилища "+bunkerGuard);
            var prisoners=room.Objects.Where(p=>p.Source.Type=="remains:obj:zebra" &&
                p.Source.Params.TryGetValue("weap",out var gun) && gun=="").ToArray();
            foreach(var p in prisoners)
            {
                var actor=world.Find(p.Id);
                string type="zebra"+p.Source.Params["tr"]+"-unarmed";
                Require(actor?.actorType==type && NpcPost.Guard(actor) && string.IsNullOrEmpty(actor.weapon) &&
                    Mathf.Approximately(actor.factoryEnemy.baseHealth,CreatureCatalog.Load().Require(type).spawn.InitialHealth*.1f),
                    "Неверная сторона, здоровье или оружие пленника "+p.Id);
            }
            Debug.Log($"BunkerRoom PASS {room.Prepared.Level} prisoners={prisoners.Length} guard={bunkerGuard}");
        }

        IEnumerator BunkerPulse(FactoryLevelRoot room,bool host,int visit)
        {
            var session=runtime.Session;
            var panels=FactoryContentSources.Security(session.World,room.Prepared.Level).Panels;
            var pulse=panels.Single(p=>p.kind==PanelKind.Pulse);
            var note=panels.Single(p=>p.Dialogue==BunkerEncounter.Notice);
            if(visit==1)
            {
                evidence.stage="bunker-notice";
                if(host)
                {
                    PlacePairPlayer(Approach(room,room.Objects.Single(p=>p.Id==note.id),session.LocalActor));
                    session.RequestPanel(note.id,0);
                    yield return ReadPairLines(note.Dialogue,"BunkerRead");
                }
                yield return Until(()=>session.World.campaign.conversations.Contains(note.Dialogue) && !runtime.Hud.Dialogue.IsOpen);
            }
            evidence.stage="bunker-bomb-"+visit;
            PlacePairPlayer(Approach(room,room.Objects.Single(p=>p.Id==pulse.id),session.LocalActor));
            if(!host)
            {
                double hold=pulse.HoldSeconds(session.LocalActor);
                Require(hold==1.5 && InventoryJournal.Count(session.LocalActor,HubTrade.PulseBomb)==3-visit,
                    $"До применения {pulse.id}, время {hold}, бомб {InventoryJournal.Count(session.LocalActor,HubTrade.PulseBomb)}.");
                yield return new WaitForSecondsRealtime((float)hold);
                session.RequestPanel(pulse.id,hold);
                session.RequestPanel(pulse.id,hold);
            }
            yield return Until(()=>session.World.factoryPanels.TryGetValue(pulse.id,out var state) && state.resolved &&
                bunkerFront.All(id=>session.World.FindDoor(id).open));
            var guest=session.World.Find("player:pony-guest");
            Require(InventoryJournal.Count(guest,HubTrade.PulseBomb)==2-visit && session.World.FindDoor(bunkerVault).Blocks,
                "Повторный расход бомбы или раскрытие хранилища "+pulse.id);
            Debug.Log($"BunkerPulse PASS {pulse.id} remaining={2-visit}");
        }

        IEnumerator WalkBunker(float end)
        {
            var session=runtime.Session;
            var saved=runtime.CommandSource;
            float limit=Time.unscaledTime+12;
            try
            {
                runtime.CommandSource=()=>new PlayerCommand{movement=Vector2.right};
                while(session.LocalActor.x<end)
                {
                    Require(Time.unscaledTime<limit,$"Проход до X={end} остановился у {session.LocalActor.Position}.");
                    yield return null;
                }
            }
            finally {runtime.CommandSource=saved;}
        }

        IEnumerator CrossBunker(FactoryLevelRoot room,bool host,string rifle)
        {
            var session=runtime.Session;
            evidence.stage="bunker-airlock";
            float clear=bunkerFront.Max(id=>session.World.FindDoor(id).Bounds.xMax)+1.2f;
            yield return WalkBunker(clear);
            yield return Until(()=>session.World.actors.Count(p=>p.player && p.connected && p.level==room.Prepared.Level && p.x>=clear-.1f)==2);
            Require(bunkerFront.All(id=>session.World.FindDoor(id).open),"Шлюз закрылся до датчика.");
            yield return BunkerObserve(host,"clear");
            if(!host)
            {
                var sensor=session.World.mechanismButtons.Single(b=>b.level==room.Prepared.Level && b.IsArea && b.groupId=="air1");
                PlacePairPlayer(new Vector2(sensor.x,sensor.y+1));
            }
            yield return Until(()=>bunkerFront.All(id=>session.World.FindDoor(id).Blocks));
            yield return BunkerPlates(host,room.Prepared.Level,false);
            Require(session.World.FindDoor(bunkerVault).Blocks && session.World.campaign.bunkerPassed==0,
                "Шлюз затронул защиту хранилища или зачёт.");
            Debug.Log($"BunkerClosed PASS {room.Prepared.Level} x={clear}");
            yield return FightRiflePair(room,rifle,host,bunkerGuard);
            evidence.stage="bunker-vault";
            yield return Until(()=>session.World.FindDoor(bunkerVault).open);
            var vault=session.World.FindDoor(bunkerVault);
            Require(session.World.Find(bunkerGuard) is {down:true,health:<=0} && bunkerFront.All(id=>session.World.FindDoor(id).Blocks),
                "Поле хранилища не связано со Стражем.");
            if(!host)
            {
                var goal=room.Objects.Single(p=>p.Source.Id=="Y4Jp444Xzoxzps5V");
                PlacePairPlayer(new Vector2(vault.Bounds.xMin-1.6f,goal.Position.y));
                yield return WalkBunker(goal.Position.x);
            }
            yield return Until(()=>session.World.campaign.bunkerPassed==2);
            VerifyBunker(session.World);
            Debug.Log($"BunkerVault PASS {bunkerGuard} {bunkerVault}");
        }

        void VerifyBunker(WorldState world)
        {
            Require(world.campaign.bunkerEntries==2 && world.campaign.bunkerPassed==2 &&
                world.campaign.conversations.Count(s=>s==BunkerEncounter.Notice)==1 &&
                InventoryJournal.Count(world.Find("player:pony-guest"),HubTrade.PulseBomb)==0 &&
                bunkerFront.All(id=>world.FindDoor(id).Blocks) && world.FindDoor(bunkerVault).open &&
                world.Find(bunkerGuard) is {down:true,health:<=0},"Потерян исход похода в бункер.");
        }

        void VerifyRestoredBunker()
        {
            var session=runtime.Session;
            VerifyBunker(session.Lobby.Startup.Selected.CreateLiveWorld());
            VerifyBunker(session.ServerWorld);
            Debug.Log("BunkerRestore PASS "+session.ServerWorld.worldId);
        }
    }
}
