using System;
using System.IO;
using System.Reflection;
using System.Linq;
using Newtonsoft.Json.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using Remains.Persistence;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Remains.Editor
{
    public static class InventoryItemActionChecks
    {
        private sealed class FixedAction : IItemActionRule
        {
            public string Id;
            public string Action(ItemStack item)=>item==null?null:Id;
        }
        private sealed class BrokenAction : IItemActionRule
        {
            public int Calls;
            public string Action(ItemStack item) {Calls++;throw new InvalidOperationException("Ошибка ItemActions проверки.");}
        }
        private sealed class Fixture : IDisposable
        {
            public readonly GameObject Root;
            public readonly CoopSession Session;
            public readonly ActorState Actor;
            public readonly ItemStack Ordinary,Healing,Weapon;
            public readonly ItemShortcutActions Actions;
            public readonly PersonalInventoryView View;
            public readonly PersonalInventoryPanel Panel;
            public Fixture(Transform parent=null)
            {
                Root=new GameObject("Проверка прямого действия предмета",typeof(RectTransform));
                if(parent!=null) Root.transform.SetParent(parent,false);
                Session=Root.AddComponent<CoopSession>();Session.ConfigureRules(WeaponCatalog.Rules);
                Actor=new ActorState {id="direct-item-owner",owner="direct-owner",player=true,connected=true,
                    loadoutVersion=1,weaponInventoryVersion=1,character="Персонаж проверки",health=65};
                Ordinary=new ItemStack {id="direct-ammunition",definition="p10",count=8,
                    extensions=new System.Collections.Generic.Dictionary<string,JToken> {["mod:label"]="сохранить"}};
                Healing=new ItemStack {id="direct-heal",definition="heal",count=3};
                Weapon=new ItemStack {id="direct-pistol",definition="pistol",count=1,weaponState=new WeaponItemState {rounds=7}};
                Actor.inventory.Add(Ordinary);Actor.inventory.Add(Healing);Actor.inventory.Add(Weapon);
                Actor.inventoryAliases.Add("old-ammunition",Ordinary.id);
                var world=new WorldState();world.actors.Add(Actor);
                typeof(CoopSession).GetProperty(nameof(CoopSession.World)).SetValue(Session,world);
                typeof(CoopSession).GetProperty(nameof(CoopSession.LocalActorId)).SetValue(Session,Actor.id);
                typeof(CoopSession).GetProperty(nameof(CoopSession.LocalOwner)).SetValue(Session,Actor.owner);
                Actions=new ItemShortcutActions(Session,id=>
                {
                    if(!WeaponInventory.Select(Actor,id,out var reason)) throw new InvalidOperationException(reason);
                    Session.PublishActor(Actor);
                });
                var window=InventoryWindowView.Create(Root.transform);
                var rect=window.GetComponent<RectTransform>();rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f);rect.anchoredPosition=Vector2.zero;
                View=window.PersonalContents;
                var text=ItemTextCatalog.Load();
                Panel=new PersonalInventoryPanel(View,Session,id=>text.Name(id,"InventoryItemActionChecks"),()=>0,
                    _=>throw new InvalidOperationException("Прямое действие выбрало старое определение оружия."),new InventoryArtwork(),itemActions:()=>Actions);
                Panel.Refresh(null);
            }
            public void Dispose()=>UnityEngine.Object.DestroyImmediate(Root);
        }
        public static void CheckFlashlightButton()
        {
            WeaponCatalog.Load();
            using var fixture=new Fixture();
            var actor=fixture.Actor;
            var item=InventoryStacks.Add(actor,SharedInventory.Create(LightTestItems.Flashlight,2));
            Require(fixture.Actions.ActivateItem(item.id),"Фонарик не выбран.");
            actor.heldItemPoseValid=true;
            var stale=StateJson.Copy(actor);
            string inventory=StateJson.ToJson(actor.inventory);
            Require(fixture.Actions.UseHeldItem(Vector2.right,true) && actor.flashlightOff,"ЛКМ не выключила фонарик.");
            WeaponInventory.PreserveSelection(actor,stale);
            Require(stale.flashlightOff && StateJson.Copy(actor).flashlightOff,"Потеряно выключенное состояние.");
            Require(fixture.Actions.UseHeldItem(Vector2.left) && !actor.flashlightOff &&
                actor.heldItemId==item.id && actor.heldItemPoseValid && inventory==StateJson.ToJson(actor.inventory),
                "Повторный клик изменил стопку или выбор фонарика.");
        }

        public static void CheckGuestToss()
        {
            GameLocalization.Initialize();WeaponCatalog.Load();Anatomy.Load();
            using var fixture=new Fixture();
            var session=fixture.Session;
            var actor=fixture.Actor;
            actor.level="hub";actor.actorType="pony";actor.anatomy="pony";
            var lamp=InventoryStacks.Add(actor,SharedInventory.Create(LightTestItems.Flashlight,3));
            Require(fixture.Actions.ActivateItem(lamp.id),"Не выбран фонарик");
            var aim=new Vector2(3,1);
            Require(HeldItemPose.Aim(actor,aim),"Нет позы фонарика");
            var server=StateJson.Copy(session.World);
            var host=server.Find(actor.id);
            var type=typeof(CoopSession);
            type.GetProperty(nameof(CoopSession.ServerWorld)).SetValue(session,server);
            var deposits=session.Deposits;
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var requests=(System.Collections.Generic.Dictionary<string,DepositRequest>)typeof(SessionDeposits).GetField("requests",flags).GetValue(deposits);
            var prepare=typeof(SessionDeposits).GetMethod("PrepareReply",flags);
            var receive=typeof(SessionDeposits).GetMethod("ReceiveReply",flags);
            var changed=type.GetMethod("RaiseChanged",flags);
            void Notify()=>changed.Invoke(session,new object[]{WorldChangeKind.Actors,null});
            void Snapshot()
            {
                type.GetProperty(nameof(CoopSession.World)).SetValue(session,StateJson.Copy(server));
                Notify();
            }
            var sources=new FlashlightLightSources();
            var lights=new System.Collections.Generic.List<WorldLightEmission>();
            void Beam(int remaining)
            {
                var viewer=session.LocalActor;
                var selected=HeldItemSelection.Selected(viewer);
                lights.Clear();sources.Begin();sources.Append(viewer,lights);sources.End();
                Require((selected==null?0:InventoryAvailability.Count(viewer,selected))==remaining &&
                    lights.Count==(remaining==0?0:1),"Остаток или луч гостя после броска, ожидалось "+remaining);
            }
            void Attempt(string id,int count,int before,bool stale)
            {
                var viewer=session.LocalActor;
                var flight=HeldItemPose.Capture(viewer,aim);
                var request=Wire(new DepositRequest {transaction=id,item=lamp.id,quantity=count,toss=true,
                    generation=viewer.generation,lifecycle=viewer.lifecycleSequence,level=viewer.level,
                    selectionRevision=viewer.weaponSelectionRevision-(stale?1:0),x=flight.origin.x,y=flight.origin.y,
                    vx=flight.velocity.x,vy=flight.velocity.y,angle=flight.angle,mirrored=flight.mirrored});
                requests.Add(id,request);Notify();Beam(before-count);
                DepositReply Send()=>Wire((DepositReply)prepare.Invoke(deposits,new object[]{host,request}));
                var reply=Send();
                receive.Invoke(deposits,new object[]{reply});
                Require(reply.accepted!=stale,"Ответ передачи "+id+" "+reply.reason);
                if(stale)
                {
                    Require(!deposits.Pending && server.containers.Count==0,"Отказ оставил резерв или предмет");
                    Beam(before);return;
                }
                Require(Send().accepted && server.pendingDeposits.Count==1,"Повтор до подтверждения "+id);
                Snapshot();Beam(before-count);
                Require(new SharedDeposits(server).Commit(id) && !Send().accepted,"Повтор после подтверждения "+id);
                Snapshot();Beam(before-count);
                var drop=session.World.containers.Single(c=>c.id=="drop:"+id);
                Require(!deposits.Pending && drop.items.Single().definition==LightTestItems.Flashlight &&
                    drop.items.Single().count==count,"Не совпало количество выброшенных фонариков "+id);
            }
            Beam(3);Attempt("stale",3,3,true);Attempt("single",1,3,false);Attempt("rest",2,2,false);
            Require(server.containers.Count==2,"Лишняя копия фонарика");
            Require(!HeldItemSelection.HasSelection(session.LocalActor) && !session.LocalActor.heldItemPoseValid &&
                !HeldItemSelection.HasSelection(host) && host.weaponSelectionRevision>actor.weaponSelectionRevision,
                "После последнего броска остался выбор пустой стопки");
            HeldItemChecks.Run();
            DepositChecks.Run();
            Debug.Log("Guest toss PASS: отказ, резерв, 1+2 фонарика, повтор, луч и остаток.");
        }

        private static T Wire<T>(T value)
        {
            var writer=new Mirror.NetworkWriter();
            writer.Write(value);
            return new Mirror.NetworkReader(writer.ToArraySegment()).Read<T>();
        }

        public static void CheckGuestFlashlight()
        {
            GameLocalization.Initialize();
            CheckFlashlightButton();
            Anatomy.Load();
            using var fixture=new Fixture();
            var actor=fixture.Actor;
            actor.level="hub";actor.actorType="pony";actor.anatomy="pony";
            var item=InventoryStacks.Add(actor,SharedInventory.Create(LightTestItems.Flashlight,2));
            Require(ItemShortcuts.Assign(actor,"5",item.id,out _) && ItemShortcuts.Assign(actor,"6",fixture.Ordinary.id,out _) &&
                ItemShortcuts.Assign(actor,"7",fixture.Weapon.id,out _) && fixture.Actions.Activate("5",null),"Не выбран фонарик гостя.");
            actor.heldItemPoseValid=true;actor.heldItemPoseX=.45f;
            var session=fixture.Session;
            var server=StateJson.Copy(session.World);
            var host=server.Find(actor.id);
            var type=typeof(CoopSession);
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            type.GetProperty(nameof(CoopSession.ServerWorld)).SetValue(session,server);
            var connection=new Mirror.NetworkConnectionToClient(17);
            ((System.Collections.Generic.Dictionary<int,string>)type.GetField("owners",flags).GetValue(session)).Add(17,actor.owner);
            var update=type.GetMethod("UpdateActor",flags);
            var sender=new ActorPiecesSender();
            var broadcast=(ActorPiecesSender)type.GetField("serverActors",flags).GetValue(session);
            var receiver=new ActorPiecesReceiver();
            var sources=new FlashlightLightSources();
            var lights=new System.Collections.Generic.List<WorldLightEmission>();
            void Send(ActorState state)=>update.Invoke(session,new object[]{connection,sender.Next(state)});
            void Beam(ActorState state,bool visible)
            {
                lights.Clear();sources.Begin();sources.Append(state,lights);sources.End();
                Require(lights.Count==(visible?1:0),"Неверное число лучей у наблюдателя: "+lights.Count);
            }
            Beam(host,true);
            var initial=actor.Copy();
            for(int i=0;i<2;i++)
            {
                host.inventory[0].count--;host.revision++;
                string inventory=StateJson.ToJson(host.inventory);
                Require(fixture.Actions.UseHeldItem(Vector2.right,i==0),"Щелчок гостя не принят.");
                Require(actor.revision<=host.revision,"Нет конфликта ревизий.");
                Send(actor);
                Require(host.flashlightOff==actor.flashlightOff && host.weaponSelectionRevision==actor.weaponSelectionRevision,
                    "Потерян щелчок гостя при одновременном изменении инвентаря.");
                Require(StateJson.ToJson(host.inventory)==inventory,"Перезаписан инвентарь хоста.");
                Require(broadcast.TryFull(actor.id,out var payload),"Нет обновления второго игрока.");
                Require(receiver.TryRead(payload,out var observer),"Не прочитан ответ хоста.");
                Beam(observer,i==1);
                long revision=host.revision;
                Send(actor);Send(initial);
                Require(host.revision==revision && host.flashlightOff==actor.flashlightOff,"Повтор или старый выбор сбросил свет.");
            }
            void Shortcut(string slot,string held,string equipped)
            {
                host.health--;host.revision++;
                float health=host.health;
                var inventory=StateJson.ToJson(host.inventory);
                Require(fixture.Actions.Activate(slot,null) && actor.revision<=host.revision,"Нет конфликта слота "+slot);
                Send(actor);
                Require(host.heldItemId==held && host.equippedWeaponItem==equipped &&
                    host.weaponSelectionRevision==actor.weaponSelectionRevision,"Потерян выбор гостя, слот "+slot);
                Require(host.health==health && StateJson.ToJson(host.inventory)==inventory,"Выбор изменил здоровье или вещи хоста.");
                Require(broadcast.TryFull(actor.id,out var payload) && receiver.TryRead(payload,out var observer) &&
                    observer.heldItemId==held && observer.equippedWeaponItem==equipped,"Наблюдатель не получил выбор "+slot);
                var revision=host.revision;
                Send(actor);Send(initial);
                Require(host.revision==revision,"Повтор изменил выбор "+slot);
            }
            Shortcut("5",null,null);
            Beam(host,false);
            Shortcut("6",fixture.Ordinary.id,null);
            Shortcut("6",null,null);
            Shortcut("7",null,fixture.Weapon.id);
            Shortcut("7",null,null);
            void Bind(string id,string expected,bool activate=false)
            {
                var old=actor.Copy();
                Require(ItemShortcuts.Assign(actor,"=",id,out _),"Не назначен слот =");
                if(activate)Require(fixture.Actions.Activate("=",null),"Не выбран переназначенный слот.");
                host.revision=Math.Max(host.revision+1,actor.revision);
                long revision=host.revision;
                string inventory=StateJson.ToJson(host.inventory);
                Send(actor);
                Require(host.revision==revision+1 && host.weaponSelectionRevision==actor.weaponSelectionRevision &&
                    ItemShortcuts.Get(host,"=")?.id==expected && StateJson.ToJson(host.inventory)==inventory &&
                    host.heldItemId==actor.heldItemId,"Потеря назначения или выбора слота =");
                Require(broadcast.TryFull(actor.id,out var payload) && receiver.TryRead(payload,out var observer) &&
                    ItemShortcuts.Get(observer,"=")?.id==expected,"Наблюдатель потерял назначение слота =");
                Send(actor);Send(old);
                Require(host.revision==revision+1 && ItemShortcuts.Get(host,"=")?.id==expected,"Старый пакет изменил привязку.");
            }
            var priorStack=InventoryStacks.Find(host,fixture.Healing.id);
            host.inventory.Remove(priorStack);
            var merged=InventoryStacks.Add(host,new ItemStack {id="host-heal",definition="heal",count=2});
            Require(InventoryStacks.Add(host,priorStack)==merged && merged.count==5,"Не объединены стопки на хосте.");
            Bind(fixture.Healing.id,merged.id);
            var binding=host.weaponShortcuts.Find(value=>value.slot=="=");
            Require(binding.item==merged.id,"На хосте сохранена устаревшая ссылка.");
            binding.extensions=new System.Collections.Generic.Dictionary<string,JToken> {["mod:label"]="хост"};
            Bind(fixture.Ordinary.id,fixture.Ordinary.id,true);
            Require((string)host.weaponShortcuts.Find(value=>value.slot=="=").extensions["mod:label"]=="хост",
                "Переназначение потеряло расширение слота.");
            Shortcut("6",null,null);
            Bind(null,null);
            var before=StateJson.ToJson(host);
            var invalid=actor.Copy();
            Require(ItemShortcuts.Assign(invalid,"=",fixture.Ordinary.id,out _),"Не задан тестовый слот.");
            invalid.weaponShortcuts.Add(new WeaponShortcut {slot="=",item=item.id});
            invalid.revision=host.revision;
            Send(invalid);
            Require(StateJson.ToJson(host)==before,"Принята двойная привязка.");
            host.inventoryReservations[item.id]=2;
            var blocked=actor.Copy();
            Require(HeldItemSelection.Select(blocked,item.id,out _) && blocked.revision<=host.revision,"Нет конфликта резерва.");
            Send(blocked);
            host.inventoryReservations.Remove(item.id);
            Require(StateJson.ToJson(host)==before,"Гость выбрал зарезервированный на хосте фонарик.");
            blocked.level="factory:0";
            Send(blocked);
            Require(StateJson.ToJson(host)==before,"Принят выбор из другой локации.");
            Shortcut("5",item.id,null);
            var previous=actor.Copy();previous.lifecycleSequence--;previous.weaponSelectionRevision++;previous.flashlightOff=true;
            Send(previous);
            Require(!host.flashlightOff,"Смена цикла жизни не отсекла старый щелчок.");
            host.inventory.Remove(HeldItemSelection.Selected(host));
            previous.lifecycleSequence=actor.lifecycleSequence;
            Send(previous);
            Require(!host.flashlightOff && HeldItemSelection.Selected(host)==null,"Щелчок вернул переданный предмет.");
            Beam(host,false);
            Debug.Log("Фонарик гостя PASS: два щелчка, смена инвентаря, луч наблюдателя, слоты 5–7 и =, слияние стопок, данные мода, резерв, другой уровень, повтор и смена жизни.");
        }

        public static void CheckGuestHealing()
        {
            WeaponCatalog.Load();GameLocalization.Initialize();
            using var fixture=new Fixture();
            var session=fixture.Session;
            var actor=fixture.Actor;
            actor.level="hub";actor.health=10;
            Require(HealingRules.Apply(actor,actor,true) && HealingRules.Apply(actor,actor,true),"Не применились аптечки гостя.");
            var hud=new CombatHud(fixture.Root.transform,_=>{},null,_=>{});
            var view=fixture.Root.GetComponentInChildren<CombatHudView>(true);
            var server=StateJson.Copy(session.World);
            WorldChanges.Track(server);
            var sender=new WorldTickComposer();
            sender.Next(server,part=>WorldChanges.IsMarked(server,part));
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var receiver=(WorldTickReceiver)typeof(CoopSession).GetField("tickReceiver",flags).GetValue(session);
            receiver.Reset(StateJson.Copy(server),sender.Seq);
            var host=server.Find(actor.id);
            void Forecast(float expected,string stage)
            {
                var current=session.LocalActor;
                hud.Refresh(current,true);
                Require(Mathf.Abs(current.health+current.pendingSelfHealing-expected)<.001f &&
                    Mathf.Abs(view.PendingHealing.fillAmount*100-expected)<.001f,
                    $"Прогноз {stage}: {current.health}+{current.pendingSelfHealing}, HUD={view.PendingHealing.fillAmount}, ожидалось {expected}");
            }
            Forecast(80,"две аптечки");
            HealingRules.AdvanceSelfHealing(actor,.5f);actor.revision++;
            actor.health-=7;actor.damageSequence++;actor.revision++;
            Forecast(73,"урон");
            host.revision++;server.revision++;WorldChanges.Mark(server,host);
            var tick=sender.Next(server,part=>WorldChanges.IsMarked(server,part));
            var receive=typeof(CoopSession).GetMethod("ReceiveTick",flags);
            WorldTickSender.Send(WorldTickSender.Encode(tick),tick,1024,part=>receive.Invoke(session,new object[]{part}));
            Require(receiver.Seq==tick.seq && session.LocalActor!=actor,"Не применён поздний тик лечения.");
            Forecast(73,"запоздалый тик");
            var newer=host.Copy();newer.revision=session.LocalActor.revision+1;
            var merge=typeof(CoopSession).GetMethod("MergeActor",flags);
            merge.Invoke(session,new object[]{newer});
            Require(session.LocalActor.revision==newer.revision && session.LocalActor.damageSequence==actor.damageSequence,
                "Сообщение актёра потеряло локальный урон.");
            Forecast(73,"сообщение актёра");
            HealingRules.AdvanceSelfHealing(session.LocalActor,1000);
            hud.Refresh(session.LocalActor,true);
            Require(!view.PendingHealing.enabled && Mathf.Abs(session.LocalActor.health-73)<.001f,"Повторное начисление лечения.");
            var next=session.LocalActor.Copy();
            Require(HealingRules.Apply(next,next,true),"Не применилась новая доза.");
            merge.Invoke(session,new object[]{next});
            Require(Mathf.Approximately(session.LocalActor.health,87) && Mathf.Approximately(session.LocalActor.pendingSelfHealing,21),"Потеряна аптечка нового цикла.");
            Debug.Log("Лечение гостя PASS: две аптечки, урон, запоздалый тик, сообщение актёра, итог 73 и новая доза.");
        }

        public static void CheckGuestDoorTicks()
        {
            CheckGuestHealing();
            CheckGuestPurchases();
            SelfHealingReconciliationChecks.Run();
            using var fixture=new Fixture();
            var session=fixture.Session;
            fixture.Actor.level="hub";
            var world=session.World;
            for(int i=0;i<2000;i++)world.actors.Add(new ActorState {id="sleep"+i,level="factory:0"});
            world.doors.Add(new DoorState {id="door",level="hub"});
            var server=StateJson.Copy(world);
            WorldChanges.Track(server);
            var ticks=new WorldTickComposer();
            ticks.Next(server,part=>WorldChanges.IsMarked(server,part));
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var type=typeof(CoopSession);
            var receiver=(WorldTickReceiver)type.GetField("tickReceiver",flags).GetValue(session);
            receiver.Reset(StateJson.Copy(server),ticks.Seq);
            var receive=type.GetMethod("ReceiveTick",flags);
            var healing=(SelfHealingReconciliation)type.GetField("selfHealing",flags).GetValue(session);
            var door=server.doors[0];
            for(int step=0;step<6;step++)
            {
                if(step==3)healing.Capture(world.worldId,"heal",session.LocalActor);
                if(step==4)healing.Reject("heal");
                door.open=!door.open;door.revision++;server.revision++;
                WorldChanges.Mark(server,door);
                var tick=ticks.Next(server,part=>WorldChanges.IsMarked(server,part),false);
                WorldChanges.Clear(server);
                Require(tick.lists.Count==1 && tick.lists[0].name=="doors","В тик двери попали посторонние изменения.");
                WorldTickSender.Send(WorldTickSender.Encode(tick),tick,1024,part=>receive.Invoke(session,new object[]{part}));
                Require(receiver.Seq==tick.seq && session.World.doors[0].open==door.open,"Дверь гостя не обновлена.");
                Require(session.LastTickActorScanCount==(step==3?2001:0),"Неверная выборка персонажей на шаге "+step);
                Require(session.World.actors.Skip(1).SequenceEqual(world.actors.Skip(1)),"Заменены спящие NPC.");
            }
            Debug.Log("Тики дверей PASS: 2000 NPC, пять тиков без обхода при согласовании, один с ожидающим лечением.");
            void SendActors(int expected,params int[] positions)
            {
                var untouched=session.World.actors[12];
                foreach(int position in positions)
                {
                    var npc=server.actors[position];
                    npc.health=80-++npc.revision;
                    WorldChanges.Mark(server,npc);
                }
                server.revision++;
                var tick=ticks.Next(server,part=>WorldChanges.IsMarked(server,part));
                WorldChanges.Clear(server);
                WorldTickSender.Send(WorldTickSender.Encode(tick),tick,1024,part=>receive.Invoke(session,new object[]{part}));
                Require(receiver.Seq==tick.seq && session.LastTickActorScanCount==expected &&
                    untouched==session.World.actors[12],"Выборка NPC: ожидалось "+expected+", получено "+session.LastTickActorScanCount);
                foreach(int position in positions)
                {
                    var npc=server.actors[position];
                    Require(session.World.Find(npc.id).health==npc.health && receiver.Canonical.Find(npc.id)!=session.World.Find(npc.id),
                        "Не обновлён NPC "+npc.id);
                }
            }
            SendActors(1,2000);
            SendActors(2,1,1999);
            session.World.actors.Reverse(1999,2);
            SendActors(2001,2000);
            Require(session.World.actors[1999].id==server.actors[2000].id,"Затёрт порядок рабочей копии.");
            session.World.actors.Reverse(1999,2);
            SendActors(1,1999);
            Debug.Log("Тики NPC PASS: 1/2 позиции, расхождение порядка, возврат к одной позиции.");
        }

        public static void CheckGuestPurchases()
        {
            ValidatedStateCopyChecks.Run();
            WeaponCatalog.Load();GameLocalization.Initialize();
            using var fixture=new Fixture();
            var session=fixture.Session;
            var guest=fixture.Actor;
            guest.level="hub";
            guest.progression=new CharacterProgression {skillPoints=1,perkPoints=1,experience=100000};
            var teammate=new ActorState {id="teammate",owner="other",player=true,connected=true,level="hub",health=90};
            session.World.actors.Add(teammate);
            var server=StateJson.Copy(session.World);
            WorldChanges.Track(server);
            var ticks=new WorldTickComposer();
            ticks.Next(server,part=>WorldChanges.IsMarked(server,part));
            var host=server.Find(guest.id);
            var type=typeof(CoopSession);
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            type.GetProperty(nameof(CoopSession.ServerWorld)).SetValue(session,server);
            var worldReceiver=(WorldTickReceiver)type.GetField("tickReceiver",flags).GetValue(session);
            worldReceiver.Reset(StateJson.Copy(server),ticks.Seq);
            var receiveTick=type.GetMethod("ReceiveTick",flags);
            var connection=new Mirror.NetworkConnectionToClient(17);
            ((System.Collections.Generic.Dictionary<int,string>)type.GetField("owners",flags).GetValue(session)).Add(17,guest.owner);
            ((System.Collections.Generic.Dictionary<string,string>)type.GetField("playerIds",flags).GetValue(session)).Add(guest.owner,guest.id);
            var sender=(ActorPiecesSender)type.GetField("serverActors",flags).GetValue(session);
            var receiver=new ActorPiecesReceiver();
            var status=fixture.View.Status;
            fixture.View.OpenStatus.onClick.Invoke();
            session.Changed+=()=>fixture.Panel.Refresh(null);
            var catalog=ProgressionCatalog.Original;
            var sample=new CharacterProgression {skillPoints=7};
            var changes=new[]{new SkillAllocation{id="tele",amount=2},new SkillAllocation{id="knowl",amount=5}};
            Require(!catalog.TryAllocate(sample,changes) && sample.skillPoints==7 && sample.skills.Count==0,
                "Продвинутый навык доступен раньше времени.");
            sample.experience=(int)CharacterProgression.ExperienceForNextLevel(CharacterProgression.AdvancedLevel-1);
            Require(catalog.TryAllocate(sample,changes) && sample.skillPoints==0 && sample.perkPoints==1 &&
                catalog.SkillRank(sample,"tele")==1 && catalog.SkillRank(sample,"knowl")==1,
                "Потерян ранг или бонус продвинутого навыка.");
            sample.skillPoints=7;
            Require(!catalog.TryAllocate(sample,changes) && sample.skillPoints==7,"Повторная заявка списала очки.");
            void Buy(bool perk)
            {
                status.Tabs[perk?2:1].onClick.Invoke();
                string[] ids=(perk?catalog.VisiblePerkIds(host.progression):catalog.VisibleSkillIds(host.progression)).ToArray();
                int index=perk?Array.FindIndex(ids,id=>catalog.CanBuyPerk(host.progression,id)):0;
                Require(index>=0,"Нет доступного улучшения.");
                int start=Math.Min(index,Math.Max(0,ids.Length-status.Rows.Length));
                if(start>0)status.ListScroll.value=(float)start/(ids.Length-status.Rows.Length);
                status.Rows[index-start].onClick.Invoke();
                Require(status.Purchase.interactable,"Недоступна покупка "+ids[index]);
                var message=new ProgressionPurchaseMessage {world=server.worldId,actor=guest.id,generation=guest.generation,
                    lifecycle=guest.lifecycleSequence,id=ids[index],perk=perk,expectedValue=0};
                object request=message;
                var receive=type.GetMethod(perk?"ReceiveProgressionPurchase":"ReceiveSkillAllocation",flags);
                long before=server.revision;
                if(!perk)
                {
                    Require(guest.progression.skillPoints==1,"Предпросмотр уже потратил очко.");
                    status.Input[index-start].Undo();
                    Require(!status.Purchase.interactable,"ПКМ не сняла очко.");
                    status.Rows[index-start].onClick.Invoke();
                    var change=new SkillAllocation{id=message.id,amount=1};
                    var batch=new SkillAllocationMessage {world=server.worldId,actor=guest.id,generation=guest.generation,
                        lifecycle=guest.lifecycleSequence,changes=new[]{change,new SkillAllocation{id=ids[1],amount=1}}};
                    receive.Invoke(session,new object[]{connection,batch});
                    Require(server.revision==before && host.progression.skillPoints==1 && host.progression.skills.Count==0,
                        "Применена часть недопустимой заявки.");
                    batch.changes=new[]{change};
                    request=batch;
                }
                receive.Invoke(session,new object[]{connection,request});
                receive.Invoke(session,new object[]{connection,request});
                Require(server.revision==before+1 && (perk?host.progression.perks:host.progression.skills)[message.id]==1,"Повтор покупки "+message.id);
                Require(sender.TryFull(guest.id,out var payload),"Нет ответа хоста.");
                Require(receiver.TryRead(payload,out var incoming),"Не прочитан ответ хоста.");
                if(perk)
                {
                    session.LocalActor.revision=incoming.revision+1;session.LocalActor.health=43;
                    session.LocalActor.progression.reanimationRemaining=12;
                    var wrong=incoming.Copy();wrong.lifecycleSequence--;
                    type.GetMethod("MergeActor",flags).Invoke(session,new object[]{wrong});
                    Require(session.LocalActor.progression.perkPoints==1,"Принята покупка из прошлой жизни.");
                }
                type.GetMethod("MergeActor",flags).Invoke(session,new object[]{incoming});
                var progress=session.LocalActor.progression;
                Require((perk?progress.perks:progress.skills).TryGetValue(message.id,out int rank) && rank==1 &&
                    (perk?progress.perkPoints:progress.skillPoints)==0 && !status.Purchase.interactable &&
                    status.Summary.text.EndsWith(" 0",StringComparison.Ordinal),"Гость не видит подтверждение покупки "+message.id);
                if(perk)
                {
                    Require(session.LocalActor.health==43 && progress.reanimationRemaining==12,"Откат здоровья или таймера гостя.");
                    var stale=incoming.Copy();stale.progression.skills.Clear();stale.progression.perks[message.id]++;
                    type.GetMethod("MergeActor",flags).Invoke(session,new object[]{stale});
                    Require(progress.skills.Count==1 && progress.perks[message.id]==1,"Частичный откат развития гостя.");
                    Require(!progress.AcceptRankAdvance(incoming.progression),"Повтор подтверждения.");
                    var zero=incoming.Copy();zero.progression.skills["unused"]=0;zero.progression.perkPoints=1;
                    Require(!progress.AcceptRankAdvance(zero.progression) && progress.perkPoints==0,"Нулевой ранг вернул очко.");
                }
                Require(session.World.actors[0]==session.LocalActor && session.World.actors[1]==teammate,"Ответ изменил порядок персонажей.");
                var tick=ticks.Next(server,part=>WorldChanges.IsMarked(server,part));
                var beforeTick=session.World;
                WorldTickSender.Send(WorldTickSender.Encode(tick),tick,256,part=>
                    receiveTick.Invoke(session,new object[]{part}));
                Require(worldReceiver.Seq==tick.seq && session.World!=beforeTick && session.World.actors[1]==teammate &&
                    session.LocalActor==session.World.actors[0],"Не применён тик или заменён сосед.");
                var synced=session.LocalActor.progression;
                Require((perk?synced.perks:synced.skills)[message.id]==1 && (perk?synced.perkPoints:synced.skillPoints)==0 &&
                    status.Summary.text.EndsWith(" 0",StringComparison.Ordinal) && !status.Purchase.interactable,
                    "Тик отменил покупку "+message.id);
                if(perk)Require(session.LocalActor.health==43,"Тик вернул прежнее здоровье гостя.");
            }
            Buy(false);Buy(true);
            Debug.Log("Статус гостя PASS: навык, способность, повтор запроса, опережающая локальная ревизия, два тика мира и порядок персонажей.");
        }

        public static void CheckPipEffects()
        {
            RenderDevice();
            CheckStatusLanguages();
            Debug.Log("PipEffects PASS");
        }

        private static Stimulants SampleEffects()=>new()
        {
            effects={
                new Stimulants.Active{id="dash",rank=2,seconds=71.25},
                new Stimulants.Active{id="post_medx",rank=1,seconds=26},
                new Stimulants.Active{id="post_stampede",rank=3,persistent=true}
            },
            dependence={["post_stampede"]=510,["post_dash"]=250,["post_mint"]=99}
        };

        public static void CheckStatusLanguages()
        {
            CheckPlaytestLabels();
            var apply=typeof(GameLocalization).GetMethod("Apply",BindingFlags.NonPublic|BindingFlags.Static);
            string original=GameLocalization.CurrentLanguage;
            using var fixture=new Fixture();
            fixture.Actor.progression??=new CharacterProgression();
            fixture.Actor.progression.stimulants=SampleEffects();
            fixture.Actor.progression.stimulants.Validate();
            var view=fixture.View;
            var status=view.Status;
            using var generator=new TextGenerator();
            var failures=new System.Collections.Generic.List<string>();
            void Fits(Text label)
            {
                var size=label.rectTransform.rect.size;
                generator.Populate(label.text,label.GetGenerationSettings(size));
                if(string.IsNullOrWhiteSpace(label.text) || generator.characterCountVisible<label.text.TrimEnd().Length)
                    failures.Add($"{GameLocalization.CurrentLanguage} {label.transform.parent.name} [{size}] {label.text}");
            }
            Text Caption(Button button)=>button.GetComponentInChildren<Text>(true);
            try
            {
                foreach(var language in GameLocalization.Languages)
                {
                    apply.Invoke(null,new object[]{language.code});
                    LocalizedUiText.BindTree(view.transform);
                    fixture.Panel.Refresh(null);
                    Fits(Caption(view.OpenStatus));
                    var device=view.Device;
                    Require(Caption(device.Information).text==GameLocalization.Text("pip:main3[0]/n[0]","",nameof(InventoryItemActionChecks)),
                        "Не переведена кнопка информации: "+language.code);
                    foreach(var header in device.Headers.Concat(device.Meters))Fits(header);
                    view.OpenStatus.onClick.Invoke();
                    Fits(Caption(status.Inventory));
                    for(int i=0;i<status.Tabs.Length;i++)
                    {
                        var button=status.Tabs[i];
                        var caption=Caption(button);
                        Fits(caption);
                        Require(caption.text==GameLocalization.Text($"pip:stat{i+1}[0]/n[0]","",nameof(InventoryItemActionChecks)),
                            $"Устаревшая вкладка {language.code} {i}: {caption.text}");
                        button.onClick.Invoke();
                        Fits(status.Header);
                        if(i==3)
                        {
                            Fits(status.RankHeader);
                            Require(status.Rows.Count(r=>r.gameObject.activeSelf)==4 && !status.Purchase.gameObject.activeSelf,
                                "Статус: повтор зависимости или потерян эффект.");
                            for(int row=0;row<4;row++)
                            {
                                status.Input[row].Preview();
                                Fits(Caption(status.Rows[row]));Fits(status.Ranks[row]);Fits(status.Title);
                                string text=status.Description.Content.text;
                                Require(!string.IsNullOrEmpty(text) && !System.Text.RegularExpressions.Regex.IsMatch(text,@"#\d"),
                                    $"Описание эффекта {language.code} {row}: {text}");
                                Require(status.Summary.text.Length==0,"Статус: лишняя подпись под списком эффектов.");
                            }
                            continue;
                        }
                        Fits(status.Summary);
                        if(i==1 || i==2)
                        {
                            Fits(Caption(status.Purchase));Fits(status.RankHeader);Fits(status.Title);
                            int count=i==1?ProgressionCatalog.Original.VisibleSkillIds(fixture.Actor.progression??new CharacterProgression()).Count():
                                ProgressionCatalog.Original.VisiblePerkIds(fixture.Actor.progression??new CharacterProgression()).Count();
                            int last=Math.Max(0,count-status.Rows.Length);
                            for(int start=0;;start=Math.Min(last,start+status.Rows.Length))
                            {
                                if(last>0) status.ListScroll.onValueChanged.Invoke(start/(float)last);
                                foreach(var row in status.Rows) if(row.gameObject.activeSelf) Fits(Caption(row));
                                if(start==last) break;
                            }
                        }
                    }
                    foreach(var sample in new[]{(30.5f,69.5f,"31/31"),(.25f,99.75f,"1/1")})
                    {
                        fixture.Actor.health=sample.Item1;fixture.Actor.radiation=sample.Item2;
                        fixture.Panel.Refresh(null);
                        Require(status.Description.Content.text.Contains(sample.Item3),
                            $"Дробное здоровье {language.code}: {status.Description.Content.text}");
                    }
                    status.Inventory.onClick.Invoke();
                }
            }
            finally {apply.Invoke(null,new object[]{original});}
            Require(failures.Count==0,"Текст статуса: "+string.Join(" | ",failures));
            CombatHudPrefabChecks.Run();
            Debug.Log($"Статус PASS: языков {GameLocalization.Languages.Count}, 5 вкладок, кнопки, видимые строки и дробное здоровье.");
        }

        public static void CheckWorkbenchActions()
        {
            WeaponCatalog.Load();GameLocalization.Initialize();Anatomy.Load();
            using var fixture=new Fixture();
            var actor=fixture.Actor;
            var view=fixture.View;
            var panel=fixture.Panel;
            actor.progression=new CharacterProgression();
            actor.progression.perks["uparmor"]=1;
            fixture.Weapon.weaponState.conditionFraction=.4;
            var second=SharedInventory.Create("pistol",1);
            second.weaponState=new WeaponItemState{conditionFraction=.8,rounds=1};
            var armor=SharedInventory.Create("armor.chitin",1);
            armor.armorDurability=1;
            actor.inventory.Add(second);
            actor.inventory.Add(armor);
            panel.OpenCrafting(new CraftingStation{id="test",kind="work",level=actor.level});
            string Label(Button button)=>button.GetComponentInChildren<Text>(true).text;
            string Name(string definition)=>ItemTextCatalog.Load().Name(definition,nameof(InventoryItemActionChecks));
            string repair=GameLocalization.Text("pip:work3[0]/n[0]","Ремонт",nameof(InventoryItemActionChecks));
            string improve=GameLocalization.Text("pip:work2[0]/n[0]","Улучшить",nameof(InventoryItemActionChecks));
            string salvage=GameLocalization.UiText("workbench.salvage","Разобрать",nameof(InventoryItemActionChecks));
            string confirm=GameLocalization.UiText("workbench.confirm","Подтвердить разборку",nameof(InventoryItemActionChecks));
            string pistol=Name("pistol"),chitin=Name(armor.definition);
            Require(Label(view.Rows[0])==pistol+$" {.4:P1}" && Label(view.Rows[1])==pistol+$" {.8:P1}" &&
                Label(view.Rows[2]).StartsWith(chitin,StringComparison.Ordinal) &&
                !view.Rows.Skip(3).Any(row=>row.gameObject.activeSelf && Label(row).EndsWith("%",StringComparison.Ordinal) &&
                    (Label(row).Contains(pistol) || Label(row).Contains(chitin))),
                "Верстак должен показывать два разных экземпляра одной модели и одну строку брони.");
            view.Rows[0].onClick.Invoke();
            Require(Label(view.Use)==repair && !view.Use.interactable && view.Deposit.gameObject.activeSelf &&
                Label(view.Deposit)==salvage && view.Deposit.interactable && view.Detail.text.Contains("× 4"),
                "При нехватке деталей недоступен только ремонт.");
            view.Deposit.onClick.Invoke();
            Require(Label(view.Deposit)==confirm,"У разборки нет подтверждения.");
            view.Rows[1].onClick.Invoke();
            Require(Label(view.Deposit)==salvage && view.Detail.text.Contains("× 8"),"Подтверждение перенеслось на другой экземпляр.");
            view.Deposit.onClick.Invoke();
            second.weaponState.conditionFraction=.7;
            panel.Refresh(null);
            Require(Label(view.Deposit)==salvage && view.Detail.text.Contains("× 7"),"Изменение выхода деталей не отменило подтверждение.");
            view.Deposit.onClick.Invoke();
            actor.equippedWeaponItem=second.id;
            actor.inventory.Add(SharedInventory.Create(ModelParts.Part("pistol"),1));
            panel.Refresh(null);
            Require(view.Use.interactable && !view.Deposit.interactable && Label(view.Deposit)==salvage,
                "Экипированный предмет можно ремонтировать, но нельзя разбирать.");
            actor.equippedWeaponItem=null;
            second.weaponState.conditionFraction=1;
            panel.Refresh(null);
            Require(!view.Use.interactable && view.Deposit.interactable && view.Detail.text.Contains("× 10"),
                "У целого предмета должна остаться разборка.");
            view.Deposit.onClick.Invoke();
            view.Deposit.onClick.Invoke();
            Require(Label(view.Deposit)==salvage && actor.inventory.Contains(second),"Клиент изменил инвентарь без хоста.");
            view.Rows[2].onClick.Invoke();
            Require(Label(view.Use)==repair && view.Deposit.gameObject.activeSelf && Label(view.Deposit)==improve,
                "Карточка брони не объединила улучшение и ремонт.");
            actor.inventory.Add(SharedInventory.Create("item:mworkbench",1));
            panel.OpenCrafting(CraftingStation.ForKit("item:mworkbench",actor.level));
            Require(Label(view.Use)==repair && !view.Deposit.gameObject.activeSelf,"Переносной верстак получил второе действие.");
            panel.EndCrafting();
            panel.Refresh(null);
            Require(view.Deposit.gameObject.activeSelf && Label(view.Deposit)!=salvage && Label(view.Deposit)!=improve,
                "Кнопка второго действия осталась в инвентаре.");
            Debug.Log("Workbench item actions PASS");
        }

        public static void CheckPlaytestLabels()
        {
            CheckWorkbenchActions();
            WeaponCatalog.Load();GameLocalization.Initialize();
            using var fixture=new Fixture();
            var view=fixture.View;
            var action=view.Use.GetComponentInChildren<Text>(true);
            foreach(var pair in new[]{(0,fixture.Ordinary),(1,fixture.Healing),(2,fixture.Weapon)})
            {
                view.Rows[pair.Item1].onClick.Invoke();
                string expected=fixture.Actions.GetAvailability(pair.Item2.id,true).Caption;
                LocalizedUiText.BindTree(view.transform);
                action.SetVerticesDirty();
                Require(!string.IsNullOrEmpty(expected) && action.text==expected,
                    $"Подпись {pair.Item2.id}: «{action.text}» вместо «{expected}».");
            }
            Require(view.Status.Tabs[1].GetComponentInChildren<Text>(true).text==GameLocalization.Text("pip:stat2[0]/n[0]","Навыки",nameof(InventoryItemActionChecks)) &&
                view.Status.Tabs[2].GetComponentInChildren<Text>(true).text==GameLocalization.Text("pip:stat3[0]/n[0]","Способности",nameof(InventoryItemActionChecks)),
                "Вкладки развития потеряли свои подписи после обновления локализации.");
            view.OpenStatus.onClick.Invoke();
            Require(!view.Items.activeSelf && view.Status.gameObject.activeSelf && !view.Status.Purchase.gameObject.activeSelf,"Статус смешан с предметами.");
            for(int i=1;i<5;i++)
            {
                view.Status.Tabs[i].onClick.Invoke();
                Require(view.Status.Purchase.gameObject.activeSelf==(i==2 || i==1 && fixture.Actor.progression?.skillPoints>0),"Кнопка развития на неверной странице.");
                if(i==1)
                {
                    Require(view.Status.Rows[0].gameObject.activeSelf && !view.Portrait.activeSelf,"Нет списка навыков.");
                    view.Status.Rows[1].onClick.Invoke();
                    Require(!string.IsNullOrEmpty(view.Status.Description.Content.text),"Пустое описание навыка.");
                }
            }
            view.Status.Inventory.onClick.Invoke();
            Require(view.Items.activeSelf && !view.Status.gameObject.activeSelf,"Не вернулись к вещам.");
            fixture.Panel.OpenCrafting(new CraftingStation {id="test",kind="work",level=fixture.Actor.level});
            Require(!view.OpenStatus.gameObject.activeSelf && !view.Status.gameObject.activeSelf &&
                Array.TrueForAll(view.Categories,button=>!button.gameObject.activeSelf),"Верстак показывает вкладки персонажа или вещей.");
            fixture.Panel.EndCrafting();
            fixture.Panel.Refresh(null);
            Require(view.OpenStatus.gameObject.activeSelf && Array.TrueForAll(view.Categories,button=>button.gameObject.activeSelf),
                "После верстака пропала навигация.");
            Debug.Log("Inventory playtest labels PASS");
            CombatHudPrefabChecks.Run();
            Debug.Log("Healing HUD PASS");
        }

        public static void Run()
        {
            WeaponCatalog.Load();
            using(var fixture=new Fixture())
            {
                var actor=fixture.Actor;var view=fixture.View;var actions=fixture.Actions;
                string beforeActor=StateJson.ToJson(actor),beforeInventory=StateJson.ToJson(actor.inventory);
                view.Rows[0].onClick.Invoke();
                Require(StateJson.ToJson(actor)==beforeActor,"выбор строки изменил персонажа");
                Require(view.Use.interactable && view.Use.GetComponentInChildren<Text>().text=="Взять в копыта",
                    "обычная вещь не доступна напрямую без быстрого назначения");
                view.Use.onClick.Invoke();
                Require(HeldItemSelection.Selected(actor)==fixture.Ordinary && actor.weaponShortcuts.Count==0 &&
                    actor.inventoryUses.Count==0 && StateJson.ToJson(actor.inventory)==beforeInventory,
                    "взятие в копыта назначило слот, потратило вещь или потеряло mod-поля");
                view.Use.onClick.Invoke();
                Require(StateJson.ToJson(actor.inventory)==beforeInventory && actor.inventoryUses.Count==0,"повторное взятие расходует стопку");
                Require(actions.ActivateItem("old-ammunition",Vector2.one,true) && HeldItemSelection.Selected(actor)==fixture.Ordinary &&
                    StateJson.ToJson(actor.inventory)==beforeInventory,"alias/режим всей стопки изменил количество до отдельного броска");

                // The same key again puts it away: a weapon on a slot and a held thing alike.
                var gun=fixture.Weapon;
                Require(WeaponInventory.Assign(actor,"9",gun.id,out string assignment),"пистолет не назначен: "+assignment);
                if(actor.equippedWeaponItem!=gun.id || HeldItemSelection.HasSelection(actor)) Require(actions.Activate("9",null),"клавиша не сработала");
                Require(actor.equippedWeaponItem==gun.id,"клавиша не взяла оружие в копыта");
                Require(actions.Activate("9",null) && actor.equippedWeaponItem==null && actor.weapon==null,"повторное нажатие не убрало оружие");
                Require(actions.Activate("9",null) && actor.equippedWeaponItem==gun.id,"третье нажатие не вернуло оружие");
                Require(actions.ActivateItem(fixture.Ordinary.id,toggleEquipped:true) && HeldItemSelection.Selected(actor)==fixture.Ordinary,"вещь не взята в копыта");
                Require(actions.GetAvailability(fixture.Ordinary.id,true).Caption=="Убрать из копыт","подпись не предлагает убрать вещь");
                Require(actions.ActivateItem(fixture.Ordinary.id,toggleEquipped:true) && !HeldItemSelection.HasSelection(actor) && actor.equippedWeaponItem==null,"второе нажатие не убрало вещь");
                actor.weaponShortcuts.Clear();fixture.Panel.Refresh(null);
                Require(actions.ActivateItem(fixture.Ordinary.id) && HeldItemSelection.Selected(actor)==fixture.Ordinary,"вещь не вернулась для следующих проверок");

                actor.inventoryReservations[fixture.Ordinary.id]=8;fixture.Panel.Refresh(null);
                string reserved=StateJson.ToJson(actor);view.Use.onClick.Invoke();
                Require(!view.Use.interactable && view.ActionStatus.text.Contains("зарезервирован") && StateJson.ToJson(actor)==reserved,
                    "резерв можно обойти кнопкой либо он не объяснён");
                actor.inventoryReservations[fixture.Ordinary.id]=2;fixture.Panel.Refresh(null);
                Require(view.Use.interactable && actions.GetAvailability(fixture.Ordinary.id).Enabled,"частичный резерв заблокировал остаток");
                actor.inventoryReservations.Clear();
                actor.down=true;Require(!actions.GetAvailability(fixture.Ordinary.id).Enabled && !actions.ActivateItem(fixture.Ordinary.id),"нокаут не блокирует действие");
                actor.down=false;actor.connected=false;Require(!actions.GetAvailability(fixture.Ordinary.id).Enabled,"отключённый персонаж может использовать вещь");actor.connected=true;
                var receive=typeof(SessionPause).GetMethod("Receive",BindingFlags.NonPublic|BindingFlags.Instance);
                receive.Invoke(fixture.Session.Pause,new object[] {new PauseStateMessage {revision=1,levels=new[]{actor.level}}});
                Require(!actions.GetAvailability(fixture.Ordinary.id).Enabled && !actions.ActivateItem(fixture.Ordinary.id),"пауза не блокирует прямое действие");
                receive.Invoke(fixture.Session.Pause,new object[] {new PauseStateMessage {revision=2,levels=Array.Empty<string>()}});

                view.Rows[2].onClick.Invoke();view.Use.onClick.Invoke();
                Require(actor.equippedWeaponItem==fixture.Weapon.id && !HeldItemSelection.HasSelection(actor),"оружие не экипировано после обычной вещи");
                Require(view.Use.GetComponentInChildren<Text>().text=="Убрать оружие","кнопка не предлагает снять текущий экземпляр");
                view.Use.onClick.Invoke();Require(actor.equippedWeaponItem==null && actor.weapon==null,"повторное UI действие не сняло оружие");
                ItemShortcuts.Assign(actor,"1",fixture.Weapon.id,out _);
                Require(actions.Activate("1",null) && actions.Activate("1",null) && actor.equippedWeaponItem==null && actor.weapon==null,
                    "повторное нажатие клавиши не убрало оружие");
                Require(actions.Activate("1",null) && actor.equippedWeaponItem==fixture.Weapon.id,"клавиша не вернула оружие");
                actor.health=100;view.Rows[1].onClick.Invoke();
                Require(!view.Use.interactable && view.ActionStatus.text==HealingRules.Rejection(actor,actor,true),"встроенное лечение обходится при полном здоровье");
                actor.health=65;fixture.Panel.Refresh(null);Require(view.Use.interactable,"встроенное лечение недоступно при повреждении");
                actor.health=100;
                int modHeal=0;
                actions.Register(StandardItemActions.Heal,(item,context)=>modHeal++,replace:true);
                fixture.Panel.Refresh(null);view.Use.onClick.Invoke();
                Require(view.Use.interactable && modHeal==1 && StateJson.ToJson(actor.inventory)==beforeInventory,
                    "замена heal сохранила старое HealingRules условие или вызвала старый расход");
                actions.Register(StandardItemActions.Heal,(item,context)=>modHeal++,replace:true,rejection:(_,_)=>"Ограничение мода.");
                fixture.Panel.Refresh(null);view.Use.onClick.Invoke();
                Require(!view.Use.interactable && view.ActionStatus.text=="Ограничение мода." && modHeal==1,
                    "модовое условие доступности не используется UI и activation");
                view.Categories[(int)InventoryCategory.Armor].onClick.Invoke();
                Require(!view.Use.interactable && !view.Rows[0].gameObject.activeInHierarchy,"пустая категория брони разрешила действие отсутствующего предмета");

                var rule=new FixedAction {Id="mod:direct-use"};fixture.Session.ConfigureRules(WithAction(fixture.Session.Rules,rule));
                int custom=0;bool toggled=false,whole=false;Vector2? aim=null;
                actions.Register(rule.Id,(item,context)=>{custom++;toggled=context.ToggleEquipped;whole=context.WholeStack;aim=context.Aim;},caption:(_,_)=>"Действие мода");
                view.Categories[(int)InventoryCategory.All].onClick.Invoke();view.Rows[0].onClick.Invoke();
                Require(view.Use.interactable && view.Use.GetComponentInChildren<Text>().text=="Действие мода","UI игнорирует модовый ItemActions/текст");
                view.Use.onClick.Invoke();Require(custom==1 && toggled && !whole && aim==null,"UI не передал контекст прямого действия ровно один раз");
                ItemShortcuts.Assign(actor,"2",fixture.Ordinary.id,out _);
                Require(actions.Activate("2",Vector2.one,true) && custom==2 && toggled && whole && aim==Vector2.one,"shortcut изменил свой контекст");
                // The old public registration remains source compatible and replaces the predicate too.
                actions.Register(rule.Id,(item,all,point)=>custom++,replace:true);
                Require(actions.ActivateItem(fixture.Ordinary.id) && custom==3,"прежний Register не работает с прямым действием");
                actions.Register(rule.Id,(item,context)=>custom++,replace:true,rejection:(_,_)=>"Запрет мода");
                Require(!actions.ActivateItem(fixture.Ordinary.id) && custom==3,"явный модовый запрет не проверяется при исполнении");
                actions.Register(rule.Id,(item,all,point)=>custom++,replace:true);
                Require(actions.GetAvailability(fixture.Ordinary.id).Enabled && actions.ActivateItem(fixture.Ordinary.id) && custom==4,
                    "legacy replace оставил predicate предыдущего handler");
                Require(StateJson.ToJson(actor.inventory)==beforeInventory && actor.inventoryUses.Count==0,"модовые действия молча изменили стопки");
                rule.Id="mod:missing-use";fixture.Panel.Refresh(null);
                string unsupported=StateJson.ToJson(actor);view.Use.onClick.Invoke();
                Require(!view.Use.interactable && view.ActionStatus.text.Contains("не подключено") && StateJson.ToJson(actor)==unsupported && custom==4,
                    "неизвестный action был молча заменён удерживанием либо изменил персонажа");
                actor.inventory.Remove(fixture.Ordinary);
                Require(!actions.GetAvailability("old-ammunition").Enabled && !actions.ActivateItem("old-ammunition"),"устаревший ID принимает отсутствующий предмет");
            }
            Debug.Log("Прямые действия инвентаря: PASS — ID/alias, без расхода и назначения, резервы/пауза, оружейный toggle, лечение, модовые handlers/predicates и пустая броня.");
        }
        private static GameplayRuleSet WithAction(GameplayRuleSet rules,IItemActionRule action)=>new(
            rules.Damage,rules.Knockdown,rules.PartyDefeat,rules.Loot,rules.Pause,rules.Deposit,rules.Telekinesis,
            rules.ProximityOwnership,rules.DoorAccess,action,rules.NpcWeaponTiming,rules.NaturalAttackDamage,
            rules.ButtonRepair,rules.DoorDamage,rules.ShotDirection,rules.WeaponRecoil);

        // Opt-in negative checks intentionally emit the same six error logs as production.
        // Keep them separate from the normal native build's error-free ContractChecks.
        public static void RunFailures()
        {
            WeaponCatalog.Load();
            for(int stage=0;stage<6;stage++)
            {
                using(var fixture=new Fixture())
                {
                    int calls=0,reports=0;Exception reported=null;
                    fixture.Session.GameplayPreparationFailed+=error=>{reports++;reported=error;};
                    string before=StateJson.ToJson(fixture.Actor);
                    BrokenAction rule=null;
                    if(stage==0)
                    {
                        rule=new BrokenAction();fixture.Session.ConfigureRules(WithAction(fixture.Session.Rules,rule));
                    }
                    else
                        fixture.Actions.Register(StandardItemActions.Hold,(item,context)=>
                        {calls++;if(stage==3) throw new InvalidOperationException("Ошибка action проверки.");},replace:true,
                            caption:stage is 1 or 4?(_,_)=>{calls++;if(stage==1) throw new InvalidOperationException("Ошибка caption проверки.");return "";}:null,
                            rejection:stage is 2 or 5?(_,_)=>{calls++;if(stage==2) throw new InvalidOperationException("Ошибка rejection проверки.");return " ";}:null);
                    if(stage==3) Require(!fixture.Actions.ActivateItem(fixture.Ordinary.id),"сбой handler возвращает успешное действие");
                    else Require(!fixture.Actions.GetAvailability(fixture.Ordinary.id).Enabled,"ошибочная availability доступна");
                    Require(fixture.Session.GameplayFailurePending && reports==1 && reported is InvalidOperationException &&
                        reported.InnerException is InvalidOperationException && reported.Message.Contains(fixture.Actor.id) &&
                        reported.Message.Contains(fixture.Ordinary.id),"ошибка мода не передана в единый session failure с контекстом");
                    int reached=rule?.Calls??calls;
                    for(int i=0;i<3;i++)
                        Require(!fixture.Actions.GetAvailability(fixture.Ordinary.id).Enabled && !fixture.Actions.ActivateItem(fixture.Ordinary.id),
                            "после ошибки продолжается исполнение модового действия");
                    Require(!fixture.Actions.TryThrow(Vector2.one),"после ошибки допускается отдельный бросок");
                    Require(reached==1 && (rule?.Calls??calls)==1 && reports==1 && StateJson.ToJson(fixture.Actor)==before,
                        "ошибка повторяется при refresh или выполнен hold fallback/изменение предмета");
                }
            }
            Debug.Log("Ошибки прямого действия: PASS — шесть ожидаемых ошибок Rules.Action/Caption/Rejection/Action/пустых значений, один отказ с контекстом, без повторных delegates и подмены.");
        }

        public static void RenderDevice()
        {
            WeaponCatalog.Load();GameLocalization.Initialize();
            var root=new GameObject("Проверка ПипБака",typeof(RectTransform));
            var camera=new GameObject("Камера ПипБака").AddComponent<Camera>();
            var target=new RenderTexture(1600,900,24);
            var prior=RenderTexture.active;
            var image=new Texture2D(1600,900,TextureFormat.RGB24,false);
            try
            {
                var canvas=root.AddComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;
                camera.transform.position=new Vector3(0,0,-10);
                camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.14f,.15f,.14f);
                canvas.worldCamera=camera;canvas.planeDistance=1;
                target.Create();camera.targetTexture=target;
                canvas.scaleFactor=1.25f;
                root.AddComponent<GraphicRaycaster>();
                var events=root.AddComponent<EventSystem>();
                using var f=new Fixture(root.transform);
                var view=f.View;
                var d=view.Device;
                string dir=Path.GetFullPath(Path.Combine(Application.dataPath,"../../.reference/pip15/unity"));
                Directory.CreateDirectory(dir);
                void Save(string id)
                {
                    Canvas.ForceUpdateCanvases();camera.Render();Canvas.ForceUpdateCanvases();camera.Render();
                    RenderTexture.active=target;image.ReadPixels(new Rect(0,0,1600,900),0,0);image.Apply();
                    File.WriteAllBytes(Path.Combine(dir,id+".png"),image.EncodeToPNG());
                }
                for(int i=0;i<14;i++)f.Actor.inventory.Add(new ItemStack {id="spare-"+i,definition="pistol",count=1,
                    weaponState=new WeaponItemState{rounds=i%8,conditionFraction=(i+1)/15d}});
                f.Actor.progression=new CharacterProgression();
                f.Actor.progression.skills[ProgressionCatalog.Original.SkillIds.First()]=7;
                f.Actor.equippedWeaponItem=f.Weapon.id;
                f.Session.World.factories.Add(new WorldFactory{level="factory:0"});
                f.Panel.Refresh(null);
                view.Rows[1].onClick.Invoke();
                Save("initial");
                var roller=(RectTransform)d.Roller.transform;
                var start=RectTransformUtility.WorldToScreenPoint(camera,roller.TransformPoint(roller.rect.center));
                var pointer=new PointerEventData(events){position=start,pressPosition=start,button=PointerEventData.InputButton.Left};
                var hits=new System.Collections.Generic.List<RaycastResult>();
                root.GetComponent<GraphicRaycaster>().Raycast(pointer,hits);
                Require(hits.Count>0 && hits[0].gameObject==roller.gameObject,"Корпус перекрывает барабан.");
                pointer.pointerPressRaycast=hits[0];
                d.Roller.OnBeginDrag(pointer);
                pointer.position=start+Vector2.down*21;
                d.Roller.OnDrag(pointer);
                Require(f.Panel.SelectedItemId==f.Weapon.id,"Перетаскивание не выбрало следующую строку.");
                pointer.position=start+Vector2.down*251;d.Roller.OnDrag(pointer);
                Require(f.Panel.FirstVisibleRow>0,"Барабан не прокрутил список.");
                pointer.position=start+Vector2.down*21;d.Roller.OnDrag(pointer);d.Roller.OnEndDrag(pointer);
                Require(f.Panel.SelectedItemId==f.Weapon.id,"Обратное вращение не вернуло выбор.");
                Save("inventory");
                void ClickLamp(Button button,int index)
                {
                    Canvas.ForceUpdateCanvases();
                    var rect=(RectTransform)button.transform;
                    pointer.position=RectTransformUtility.WorldToScreenPoint(camera,rect.TransformPoint(rect.rect.center));
                    hits.Clear();root.GetComponent<GraphicRaycaster>().Raycast(pointer,hits);
                    Require(hits.Count>0 && hits[0].gameObject==button.gameObject && button.IsInteractable(),
                        $"Корпус перекрывает лампу {index}.");
                    ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerClickHandler);
                    Require(d.Lamps[index].enabled && d.Lamps.Count(l=>l.enabled)==1,$"Не переключилась лампа {index}.");
                }
                ClickLamp(view.OpenStatus,0);view.Status.Tabs[1].onClick.Invoke();Save("skills");
                f.Actor.progression.skillPoints=3;
                view.Status.Rows[0].onClick.Invoke();
                view.Status.Rows[0].onClick.Invoke();
                view.Status.Rows[1].onClick.Invoke();
                view.Status.Input[0].Preview();
                Require(view.Status.Ranks[0].text=="3" && view.Status.Purchase.interactable &&
                    f.Actor.progression.skillPoints==3 && f.Actor.progression.SkillPointsIn("tele")==7,
                    "Черновик навыков изменил профиль или неверно показал ранг.");
                Save("allocation");
                pointer.button=PointerEventData.InputButton.Right;
                ExecuteEvents.Execute(view.Status.Rows[0].gameObject,pointer,ExecuteEvents.pointerClickHandler);
                Require(view.Status.Ranks[0].text=="2" && view.Status.Summary.text.EndsWith(" 1",StringComparison.Ordinal),
                    "ПКМ не вернула очко.");
                pointer.button=PointerEventData.InputButton.Left;
                var status=view.Status;
                var catalog=ProgressionCatalog.Original;
                f.Actor.progression.experience=(int)CharacterProgression.ExperienceForNextLevel(CharacterProgression.AdvancedLevel-1);
                f.Panel.Refresh(null);
                Texture2D goodMemory=null,perfectMemory=null;
                void CheckPictures(string[] ids)
                {
                    int last=Math.Max(0,ids.Length-status.Rows.Length);
                    for(int i=0;i<ids.Length;i++)
                    {
                        int offset=Math.Min(i/status.Rows.Length*status.Rows.Length,last);
                        if(last>0)status.ListScroll.value=(float)offset/last;
                        status.Input[i-offset].Preview();
                        var expected=status.Artwork.SingleOrDefault(e=>e.id==ids[i]);
                        Require(status.Illustration.gameObject.activeSelf==(expected.texture!=null),
                            "Неверная видимость рисунка "+ids[i]);
                        bool vague=ids[i]==ProgressionCatalog.VagueMemory;
                        bool good=ids[i]==ProgressionCatalog.GoodMemory;
                        bool perfect=ids[i]==ProgressionCatalog.PerfectMemory;
                        Require(status.ThoughtTop.gameObject.activeSelf==(vague || good || perfect) &&
                            status.ThoughtBottom.gameObject.activeSelf==(vague || good || perfect),"Неверная видимость облачка "+ids[i]);
                        if(vague || good || perfect)
                        {
                            string name=perfect?"PipPerfectMemory":"PipGoodMemory";
                            Require(status.ThoughtTop.color.a==(vague ? .35f : 1f) && status.ThoughtBottom.color==status.ThoughtTop.color,
                                "Неверная яркость облачка "+ids[i]);
                            Require(expected.texture && expected.texture.name==name+"Pose" && expected.uv==new Rect(0,0,1,1) &&
                                expected.thought && expected.thought.name==name &&
                                status.ThoughtTop.texture==expected.thought && status.ThoughtBottom.texture==expected.thought,
                                "Неверная поза или облачко "+ids[i]);
                        }
                        if(expected.texture==null)continue;
                        var size=status.Illustration.rectTransform.rect.size;
                        Require(status.Illustration.texture==expected.texture && status.Illustration.uvRect==expected.uv &&
                            Mathf.Abs(size.x/size.y-expected.uv.width*expected.texture.width/(expected.uv.height*expected.texture.height))<.001f,
                            "Повреждён рисунок "+ids[i]);
                        if(ids[i]=="smallguns")Save("wide");
                        if(ids[i]=="knowl")Save("advanced");
                        if(good){goodMemory=expected.thought;Save("good-memory");}
                        if(perfect){perfectMemory=expected.thought;Save("perfect-memory");}
                    }
                }
                CheckPictures(catalog.VisibleSkillIds(f.Actor.progression).ToArray());
                status.Tabs[2].onClick.Invoke();
                Save("perks");
                CheckPictures(catalog.VisiblePerkIds(f.Actor.progression).ToArray());
                Require(goodMemory && perfectMemory && goodMemory!=perfectMemory,
                    "Для двух перков памяти нужны разные иллюстрации в списке способностей.");
                var effects=f.Actor.progression.stimulants=SampleEffects();
                status.Tabs[3].onClick.Invoke();
                Require(status.Ranks[0].text=="72" && status.Ranks[2].text=="∞" &&
                    status.Description.Content.text.Contains("40%") &&
                    !status.Illustration.gameObject.activeSelf && !status.Gauges[0].gameObject.activeSelf,
                    "Статус: таймер, постоянная зависимость или остатки интерфейса навыков.");
                Save("effects");
                status.Rows[3].onClick.Invoke();
                string addiction=status.Title.text;
                string stage=GameLocalization.Text("pip:ad2[0]/n[0]","",nameof(InventoryItemActionChecks));
                Require(status.Rows[3].GetComponentInChildren<Text>(true).text.Contains(stage) &&
                    status.Description.Content.text.Contains("18%"),
                    "Статус: потеряна вторая стадия зависимости от дэша.");
                Save("dependence");
                effects.Advance(1);
                f.Panel.RefreshEffects();
                Require(status.Ranks[0].text=="71" && status.Title.text==addiction,"Статус: таймер сменил выбор.");
                effects.Advance(71);
                f.Panel.RefreshEffects();
                Require(status.Rows.Count(b=>b.gameObject.activeSelf)==2 && status.Title.text==addiction &&
                    status.Ranks[1].text=="∞","Статус: зависимость продублирована после окончания стимулятора.");
                effects=f.Actor.progression.stimulants=new Stimulants{
                    effects={new Stimulants.Active{id="mint",rank=1,seconds=.5}}
                };
                f.Panel.RefreshEffects();
                Require(status.Ranks[0].text=="1","Статус: потеряна последняя неполная секунда.");
                effects.Advance(1);
                f.Panel.RefreshEffects();
                Require(status.Ranks[0].text=="120" &&
                    status.Title.text==GameLocalization.Text("eff:post_mint[0]/n[0]","",nameof(InventoryItemActionChecks)),
                    "Статус: временный эффект после окончания дозы не появился.");
                effects.Advance(120);
                f.Panel.RefreshEffects();
                Require(status.Rows.All(r=>!r.gameObject.activeSelf) && !status.RankHeader.gameObject.activeSelf &&
                    status.Description.Content.text==GameLocalization.Text("pip:emptyeff[0]/n[0]","",nameof(InventoryItemActionChecks)),
                    "Статус: не очищен список эффектов.");
                ClickLamp(d.Information,2);
                foreach(var tab in d.Tabs)tab.onClick.Invoke();
                d.Tabs[2].onClick.Invoke();Save("world");
                ClickLamp(view.Status.Inventory,1);
                Require(view.Items.activeSelf && !d.Info.activeSelf && f.Panel.SelectedItemId==f.Weapon.id,"Потерян выбранный предмет.");
                Debug.Log("PipRoller PASS");
            }
            finally
            {
                RenderTexture.active=prior;camera.targetTexture=null;target.Release();
                foreach(var obj in new UnityEngine.Object[]{root,camera.gameObject,image,target})UnityEngine.Object.DestroyImmediate(obj);
            }
        }

        public static void Render()
        {
            WeaponCatalog.Load();
            foreach(var size in new[]{new Vector2Int(1024,768),new Vector2Int(1280,720),new Vector2Int(1920,1080)})
            {
                var root=new GameObject("Макет прямого действия",typeof(RectTransform));Camera camera=null;RenderTexture target=null;Texture2D image=null;
                var previous=RenderTexture.active;
                try
                {
                    var canvas=root.AddComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;
                    camera=new GameObject("Камера личных вещей").AddComponent<Camera>();camera.transform.position=new Vector3(0,0,-10);
                    canvas.worldCamera=camera;canvas.planeDistance=1;
                    target=new RenderTexture(size.x,size.y,24);target.Create();camera.targetTexture=target;
                    var scaler=root.AddComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
                    scaler.referenceResolution=new Vector2(1280,720);scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
                    root.AddComponent<GraphicRaycaster>();var events=root.AddComponent<EventSystem>();
                    using(var fixture=new Fixture(root.transform))
                    {
                        fixture.View.Rows[0].onClick.Invoke();
                        Canvas.ForceUpdateCanvases();camera.Render();Canvas.ForceUpdateCanvases();
                        var center=camera.WorldToViewportPoint(root.GetComponent<RectTransform>().TransformPoint(root.GetComponent<RectTransform>().rect.center));
                        Require(Mathf.Abs(center.x-.5f)<.001f && Mathf.Abs(center.y-.5f)<.001f && Mathf.Abs(center.z-canvas.planeDistance)<.001f,"камера Canvas не подготовлена native renderer");
                        foreach(var rect in new[]{fixture.Panel.RowRect(0),fixture.Panel.UseRect,fixture.Panel.DepositRect,
                            fixture.View.Description.Rect,fixture.View.ActionStatus.rectTransform,fixture.Panel.WeaponRect(11),fixture.Panel.CategoryRect(InventoryCategory.Armor)})
                            CheckCorners(rect,camera,size);
                        foreach(var label in fixture.View.GetComponentsInChildren<Text>())
                            Require(label.preferredHeight<=label.rectTransform.rect.height+.1f,$"текст обрезается: {size}, {label.name}, текст={label.text}");
                        var screen=RectTransformUtility.WorldToScreenPoint(camera,fixture.Panel.UseRect.TransformPoint(fixture.Panel.UseRect.rect.center));
                        var pointer=new PointerEventData(events) {position=screen,button=PointerEventData.InputButton.Left};
                        var hits=new System.Collections.Generic.List<RaycastResult>();canvas.GetComponent<GraphicRaycaster>().Raycast(pointer,hits);
                        Require(hits.Count>0 && hits[0].gameObject.transform.IsChildOf(fixture.View.Use.transform),"прямое действие закрыто другой графикой для указателя");
                        string inventory=StateJson.ToJson(fixture.Actor.inventory);ExecuteEvents.Execute(fixture.View.Use.gameObject,pointer,ExecuteEvents.pointerClickHandler);
                        Require(HeldItemSelection.Selected(fixture.Actor)==fixture.Ordinary && fixture.Actor.weaponShortcuts.Count==0 &&
                            StateJson.ToJson(fixture.Actor.inventory)==inventory && fixture.View.gameObject.activeInHierarchy,
                            "реальный UI-click расходует предмет/назначает слот/закрывает личное окно");
                        image=new Texture2D(size.x,size.y,TextureFormat.RGBA32,false);
                        camera.Render();RenderTexture.active=target;image.ReadPixels(new Rect(0,0,size.x,size.y),0,0);image.Apply();
                        string directory=Path.GetFullPath(Path.Combine(Application.dataPath,"../../.reference/tests/inventory-direct-use"));Directory.CreateDirectory(directory);
                        File.WriteAllBytes(Path.Combine(directory,$"ordinary-held-{size.x}x{size.y}.png"),image.EncodeToPNG());
                    }
                }
                finally
                {
                    RenderTexture.active=previous;if(image!=null) UnityEngine.Object.DestroyImmediate(image);
                    if(target!=null) {camera.targetTexture=null;target.Release();UnityEngine.Object.DestroyImmediate(target);}
                    UnityEngine.Object.DestroyImmediate(root);if(camera!=null) UnityEngine.Object.DestroyImmediate(camera.gameObject);
                }
            }
            Debug.Log("Прямое действие инвентаря: сохранённый макет/подписи/raycast/без расхода, Expand 1024/1280/1920 — PASS; обычный сетевой бросок проверяется отдельным runtime-сценарием.");
        }
        private static void CheckCorners(RectTransform rect,Camera camera,Vector2Int size)
        {
            var corners=new Vector3[4];rect.GetWorldCorners(corners);
            foreach(var corner in corners)
            {var point=camera.WorldToViewportPoint(corner);Require(point.x>=0 && point.y>=0 && point.x<=1 && point.y<=1,$"поле вне кадра {size}: {rect.name}, point={point}");}
        }
        private static void Require(bool condition,string reason) {if(!condition) throw new InvalidOperationException("Прямое действие предмета: "+reason);}
    }
}
