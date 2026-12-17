using System;
using System.Reflection;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class RevivalOcclusionChecks
    {
        public static void Run()
        {
            ActorTypes.Load();Anatomy.Load();WeaponCatalog.Load();
            CheckActorPair(true);CheckActorPair(false);CheckCanonicalGeometry();
            Debug.Log("RevivalOcclusionChecks: PASS — игрок/NPC, стена, таймер, дверь, динамическая опора, самолечение, повтор, кэш хоста и модуль за разрушаемой стеной.");
        }
        private static RoomLayout Empty()=>new() {left=-5,right=5,top=5,platforms=Array.Empty<RoomSurface>(),ladders=Array.Empty<RoomLadder>()};
        private static void Require(bool valid,string reason)
        {if(!valid) throw new InvalidOperationException("Препятствия поднятию: "+reason);}
        private static void CheckActorPair(bool players)
        {
            var healer=new ActorState {id="healer",player=players,connected=true,level="hub",actorType=players?"pony":"raider",anatomy=players?"pony":"raider"};
            var target=healer.Copy();target.id="target";target.x=1.5f;target.health=0;target.down=true;
            healer.inventory.Add(SharedInventory.Create("heal",3));
            var world=new WorldState();world.actors.Add(healer);world.actors.Add(target);
            var room=Empty();var timer=new RevivalProgress();
            Require(!timer.Step(healer,target,true,.7f,room) && timer.Progress>0,"Открытый путь не начал поднятие.");
            var wall=new RoomSurface {x=.7f,y=-1,width=.1f,height=4};room.platforms=new[]{wall};RoomSurfaces.Prepare(room);
            Require(!timer.Step(healer,target,true,1,room) && timer.Progress==0,"Стена не сбросила начатое поднятие.");
            string before=StateJson.ToJson(world);
            Require(!HealingRules.ApplyOnce(world,healer,target,false,null,"blocked",room) && StateJson.ToJson(world)==before,"Хост принял поднятие через стену или потратил аптечку.");
            if(players)
            {
                var rules=GameplayRuleSet.CreateDefault();var cursor=InventorySource.BodyBounds(target).center;
                Require(InteractionSelection.Select(world,healer,rules,cursor,room:room).kind!=InteractionKind.Revival,"Подсказка допускает поднятие через стену.");
                var focus=new InteractionFocus();focus.Step(world,healer,rules,cursor,false,null,room:room);
                Require(focus.Target.kind!=InteractionKind.Revival,"Игровой фокус обходит проверку стены.");
            }
            wall.oneWay=true;
            Require(HealingRules.CanRevive(healer,target,room),"Односторонняя площадка блокирует помощь.");
            room.platforms=Array.Empty<RoomSurface>();RoomSurfaces.Prepare(room);
            room.dynamicSurfaces=new DynamicSurfaceFrame();
            room.dynamicSurfaces.ReconcileIds(new[]{new DynamicSurfaceSpec("moving-wall",false,false,"metal","metal")});
            var bounds=new Rect(.7f,-1,.1f,4);room.dynamicSurfaces.SetPose(0,bounds,bounds,0,0,1,false);
            Require(!HealingRules.CanRevive(healer,target,room),"Сплошная движущаяся платформа не блокирует помощь.");
            room.dynamicSurfaces=null;
            Require(!timer.Step(healer,target,true,.8f,room) && timer.Step(healer,target,true,.7f,room),"После открытия пути таймер не начался заново.");
            Require(HealingRules.ApplyOnce(world,healer,target,false,null,"accepted",room) && !target.down && InventoryJournal.Count(healer,"heal")==2,"Открытый путь не завершил поднятие с одним расходом.");
            room.platforms=new[]{wall};wall.oneWay=false;RoomSurfaces.Prepare(room);before=StateJson.ToJson(world);
            Require(HealingRules.ApplyOnce(world,healer,target,false,null,"accepted",room) && StateJson.ToJson(world)==before,"Поздняя стена отменила подтверждённую транзакцию или повторила расход.");
            if(players)
            {
                healer.health=1;
                Require(HealingRules.ApplyOnce(world,healer,healer,true,null,"self",null),"Самолечение требует геометрию пути к союзнику.");
            }
        }
        private static void CheckCanonicalGeometry()
        {
            var root=new GameObject("Проверка канонического пути поднятия");
            try
            {
                var session=root.AddComponent<CoopSession>();
                var host=new WorldState {worldId="host-revival"};
                var healer=new ActorState {id="h",level="hub",player=true,connected=true};
                var target=new ActorState {id="t",level="hub",player=true,connected=true,x=1.5f,health=0,down=true};
                healer.inventory.Add(SharedInventory.Create("heal",2));host.actors.Add(healer);host.actors.Add(target);
                var door=new DoorState {id="separating",definition="check",level="hub",x=.7f,y=-1,width=.1f,height=4,surfaceTexture="metal",open=true};host.doors.Add(door);
                typeof(CoopSession).GetProperty("ServerWorld").SetValue(session,host);
                typeof(CoopSession).GetProperty("World").SetValue(session,host.Copy());
                LevelTimeMigration.Prepare(host,new[]{"hub"});session.LevelTime.BeginServer();
                var divider=new RoomWallBlock {id="divider",x=.7f,y=0,width=.1f,height=3,maxHealth=40,texture="texture:tStConcrete"};
                int loads=0;
                using var geometry=new SimulationGeometry(level=>
                {
                    loads++;
                    var room=Empty();
                    room.id=level;
                    if(host.wallBlocks.Count>0)room.wallBlocks=new[]{divider};
                    return room;
                });
                typeof(CoopSession).GetField("serverInteractionGeometry",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(session,geometry);
                RoomLayout Current()=>(RoomLayout)typeof(CoopSession).GetMethod("CurrentServerInteractionRoom",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(session,new object[]{"hub"});
                var first=Current();
                Require(HealingRules.CanRevive(healer,target,first),"Открытая серверная дверь блокирует помощь.");
                door.open=false;
                var closed=Current();
                Require(ReferenceEquals(first,closed) && loads==1,"Запрос повторно загрузил неизменившуюся комнату.");
                Require(session.World.doors[0].open && !HealingRules.CanRevive(healer,target,closed),"Старая открытая дверь клиентского графа разрешила поднятие на хосте.");
                string before=StateJson.ToJson(host);
                Require(!HealingRules.ApplyOnce(host,healer,target,false,null,"stale-client",closed) && StateJson.ToJson(host)==before,"Канонический отказ изменил мир.");
                door.open=true;Require(HealingRules.CanRevive(healer,target,Current()),"Повторное открытие двери не обновило путь.");
                var block=new WallBlockState {id=divider.WorldId("hub"),level="hub",health=40,maxHealth=40};
                host.wallBlocks.Add(block);
                healer.progression=new CharacterProgression();
                healer.progression.installedModules.Add("item:mod_reanim");
                var timer=new RevivalProgress();
                var cursor=InventorySource.BodyBounds(target).center;
                var rules=GameplayRuleSet.CreateDefault();
                host.seed++;
                var blocked=Current();
                Require(loads==2,"Смена источника геометрии не сбросила кэш.");
                Require(HealingRules.CanRevive(healer,target,first),"Старый вид комнаты не показывает проход.");
                foreach(float hp in new[]{40f,10f})
                {
                    block.health=hp;block.revision++;
                    blocked=Current();
                    string snapshot=StateJson.ToJson(host);
                    Require(InteractionSelection.Select(host,healer,rules,cursor,room:blocked).kind!=InteractionKind.Revival &&
                        !timer.Step(healer,target,true,.01f,blocked) && timer.Progress==0 &&
                        !HealingRules.ApplyOnce(host,healer,target,false,null,"module-at-wall",blocked) &&
                        StateJson.ToJson(host)==snapshot,"Модуль прошёл через блок или потратил заряд при прочности "+hp);
                }
                block.health=0;block.revision++;
                var clear=Current();
                Require(loads==2 && ReferenceEquals(clear,blocked) &&
                    InteractionSelection.Select(host,healer,rules,cursor,room:clear).kind==InteractionKind.Revival &&
                    timer.Step(healer,target,true,.01f,clear),"Разрушение блока не открыло путь к союзнику.");
                Require(HealingRules.ApplyOnce(host,healer,target,false,null,"module-at-wall",clear) && !target.down &&
                    healer.progression.reanimationRemaining==Reanimation.Cooldown && InventoryJournal.Count(healer,"heal")==2,
                    "После разрушения не сработал мгновенный подъём с одним зарядом.");
                before=StateJson.ToJson(host);
                Require(HealingRules.ApplyOnce(host,healer,target,false,null,"module-at-wall",clear) &&
                    StateJson.ToJson(host)==before,"Повтор подъёма модулем изменил мир.");
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
        }
    }
}
