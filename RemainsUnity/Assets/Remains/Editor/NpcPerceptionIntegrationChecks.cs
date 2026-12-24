using System;
using System.Collections.Generic;
using System.Reflection;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using UnityEngine;

namespace Remains.Editor
{
    public static class NpcPerceptionIntegrationChecks
    {
        public static void CheckObjectReveal()
        {
            var root=new GameObject("Проверка заметности удержания");
            try
            {
                var session=root.AddComponent<CoopSession>();
                var world=new WorldState {worldId="reveal-test"};
                var player=new ActorState {id="player",owner="owner-a",level="factory",player=true,connected=true};
                var prop=new PropState {id="crate",owner=player.owner,level=player.level};
                var mine=new MineState {id="mine",definition="hmine",level=player.level};
                var grenade=new GrenadeState {id="grenade",level=player.level};
                world.actors.Add(player);world.props.Add(prop);world.mines.Add(mine);world.grenades.Add(grenade);
                typeof(CoopSession).GetProperty("World").SetValue(session,world);
                var senses=new NpcSenses(session,new SimulationGeometry(_=>null));
                const BindingFlags privateInstance=BindingFlags.Instance|BindingFlags.NonPublic;
                var deliver=typeof(CoopSession).GetMethod("DeliverChanged",privateInstance);
                var hasHold=typeof(NpcSenses).GetMethod("HasObjectHold",privateInstance);
                bool Check(WorldChangeKind kind,string part=null)
                {
                    deliver.Invoke(session,new object[]{kind,part==null?null:new[]{part}});
                    senses.UpdatePlayerReveal(new[]{player});
                    return (bool)hasHold.Invoke(senses,new object[]{player});
                }

                prop.held=true;
                Require(Check(WorldChangeKind.Props,"props:crate"),"Захват ящика потерян при дельте.");
                prop.held=false;
                Require(!Check(WorldChangeKind.Props,"props:crate"),"Отпускание ящика оставило активное удержание.");
                mine.holder=player.id;
                Require(Check(WorldChangeKind.Mines,"mines:mine"),"Захват мины потерян при дельте.");
                mine.holder=null;
                Require(!Check(WorldChangeKind.Mines,"mines:mine"),"Отпускание мины оставило активное удержание.");
                grenade.holder=player.id;
                Require(Check(WorldChangeKind.Skeleton),"Захват гранаты потерян при обновлении мира.");
                player.level="hub";
                Require(!Check(WorldChangeKind.Actors,"actors:player"),"Захват перенёсся за игроком на другой уровень.");
                player.level=grenade.level;grenade.holder=null;
                Require(!Check(WorldChangeKind.Skeleton),"Отпускание гранаты оставило активное удержание.");
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
            Debug.Log("Проверка сетевых уведомлений удержания пройдена.");
        }

        public static void Run()
        {
            CheckTransferOnSight();
            var root=new GameObject("Восприятие NPC с геометрией и передачей памяти");
            try
            {
                var session=root.AddComponent<CoopSession>();var world=new WorldState();
                var player=new ActorState {id="player",owner="owner-a",player=true,connected=true,x=5};
                var npc=new ActorState {id="npc",owner="owner-a",actorType="raider",anatomy="raider",attackCooldown=100};
                world.actors.Add(player);world.actors.Add(npc);
                typeof(CoopSession).GetProperty("World").SetValue(session,world);
                typeof(CoopSession).GetProperty("LocalOwner").SetValue(session,"owner-a");
                var ownership=new OwnershipService();ownership.Reassign(world,new[]{"owner-a"});
                Require(npc.target==null,"Координатор сети назначил боевую цель.");
                var floor=new RoomSurface {x=-10,y=-.4f,width=30,height=.4f};
                var room=new RoomLayout {left=-10,right=20,bottom=-.4f,top=5,platforms=new[]{floor},ladders=Array.Empty<RoomLadder>()};
                var geometry=new SimulationGeometry(_=>room);
                geometry.Reconcile(world);
                // Construct during a sparse event that mentions only a player. The NPC's initial policy
                // must still be prepared; exercise the ordinary Step rather than only inspecting the cache.
                typeof(CoopSession).GetProperty("LastChange").SetValue(session,WorldChangeKind.Actors);
                typeof(CoopSession).GetProperty("LastChangedParts").SetValue(session,new HashSet<string> {"actors:player"});
                var initialSenses=new NpcSenses(session,geometry);
                initialSenses.Step(npc,.1f);
                Require(npc.perception.exposureSeconds>0,"Инициализация на sparse-событии пропустила политику NPC.");
                npc.perception=new NpcPerceptionMemory();
                typeof(CoopSession).GetProperty("LastChange").SetValue(session,WorldChangeKind.All);
                typeof(CoopSession).GetProperty("LastChangedParts").SetValue(session,null);
                var controller=new NpcController(session,geometry);
                ((Dictionary<(string level,string type),MovementController>)typeof(NpcController).GetField("movement",BindingFlags.Instance|BindingFlags.NonPublic)
                    .GetValue(controller)).Add((npc.level,npc.actorType),new MovementController(room));
                for(int i=0;i<40;i++) controller.Step(1f/60);
                Require(npc.target==player.id && npc.perception.hasKnownPosition,"Игровой контроллер не подтвердил видимого игрока.");
                var known=npc.perception.KnownPosition;
                room.platforms=new[]{floor,new RoomSurface {x=2,y=0,width=.5f,height=4},new RoomSurface {x=-2,y=0,width=.5f,height=4}};
                // A cached target ID may survive until the next perception sample.
                // Even between samples, movement must use the remembered point, not a hidden player's new position.
                player.x=-6;controller.Step(0);
                Require(npc.target==player.id && npc.facing==1 && npc.perception.KnownPosition==known,
                    "Между опросами зрения NPC повернулся к новым скрытым координатам вместо известного места.");
                player.x=6;
                for(int i=0;i<12;i++) controller.Step(1f/60);
                Require(npc.target==null && npc.perception.KnownPosition==known,"Игровой NPC продолжает следить через стену.");
                var paused=(HashSet<string>)typeof(SessionPause).GetField("pausedLevels",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(session.Pause);
                paused.Add(npc.level);float remaining=npc.perception.remainingSeconds;var position=npc.Position;
                controller.Step(5);
                Require(npc.perception.remainingSeconds==remaining && npc.Position==position,"Пауза уровня не остановила восприятие или поиск.");
                paused.Clear();
                var restored=npc.Copy();Require(restored.perception.KnownPosition==known,"ActorState не сохраняет память поиска.");
                var stale=npc.Copy();stale.motionSequence=4;stale.perception.knownX=100;stale.target=player.id;
                npc.motionSequence=5;ActorMotionReplication.PreserveNewerMotion(npc,stale);
                Require(stale.target==null && stale.perception.KnownPosition==known,"Поздний снимок откатил потерю контакта.");
                stale.perception.knownX=200;Require(npc.perception.KnownPosition==known,"Копии актёров делят изменяемую память.");
                var b=new ActorState {id="b",owner="owner-b",player=true,connected=true,x=12};world.actors.Add(b);
                npc.target=b.id;ownership.Reassign(world,new[]{"owner-a","owner-b"});
                Require(npc.owner==b.owner && npc.target==b.id && npc.perception.KnownPosition==known,
                    "Владелец выбран по близости вместо подтверждённой цели или потерял память.");
                room.platforms[1].oneWay=true;
                Require(RoomVisibility.Clear(room,new Vector2(0,1),new Vector2(6,1)),"Односторонняя платформа стала сплошной стеной зрения.");
                room.platforms[1].oneWay=false;
                if(npc.weaponInventoryVersion==0) NpcWeaponTestItems.Equip(npc);
                npc.attackCooldown=0;NpcAttackRules.Begin(npc,player);
                Require(NpcWeaponTestItems.Finish(npc,player,room)==null,"NPC выпустил прицельный выстрел через закрывшую цель стену.");
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
            Debug.Log("NpcPerceptionIntegrationChecks PASS: контроллер, геометрия, сохранение, защита от отката и владелец по цели.");
        }
        // A shared host can assign the NPC to the newly detected player inside PublishActor.
        // The old owner must not advance even the weapon timer after that point.
        private static void CheckTransferOnSight()
        {
            var root=new GameObject("Смена владельца NPC при обнаружении цели");
            try
            {
                var session=root.AddComponent<CoopSession>();
                var world=new WorldState();
                var guest=new ActorState {id="guest",owner="owner-b",player=true,connected=true,x=5};
                var npc=new ActorState {id="scout",owner="owner-a",actorType="raider",anatomy="raider",attackCooldown=100};
                world.actors.Add(guest);world.actors.Add(npc);
                typeof(CoopSession).GetProperty("World").SetValue(session,world);
                typeof(CoopSession).GetProperty("LocalOwner").SetValue(session,npc.owner);
                var room=new RoomLayout {left=-10,right=20,bottom=-.4f,top=5,ladders=Array.Empty<RoomLadder>(),
                    platforms=new[]{new RoomSurface {x=-10,y=-.4f,width=30,height=.4f}}};
                var geometry=new SimulationGeometry(_=>room);
                geometry.Reconcile(world);
                var controller=new NpcController(session,geometry) {LevelBrightness=(_,_)=>1};
                var ownership=new OwnershipService();
                float atTransfer=-1;
                session.Changed+=()=>
                {
                    if(npc.target!=guest.id || npc.owner!=session.LocalOwner)return;
                    ownership.Reassign(world,new[]{"owner-a","owner-b"});
                    atTransfer=npc.attackCooldown;
                };
                for(int i=0;i<60 && atTransfer<0;i++)controller.Step(1f/60);
                Require(npc.owner==guest.owner && atTransfer>0 && npc.attackCooldown==atTransfer,
                    $"Смена владельца при обнаружении цели. Владелец {npc.owner}, задержка при передаче {atTransfer}, после шага {npc.attackCooldown}.");
                Debug.Log("SightHandoff PASS, прежний владелец остановился при передаче цели.");
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
        }

        private static void Require(bool value,string message) {if(!value) throw new InvalidOperationException(message);}
    }
}
