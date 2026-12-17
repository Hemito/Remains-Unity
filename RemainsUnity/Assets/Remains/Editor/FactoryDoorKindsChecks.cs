using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Persistence;
using Remains.Serialization;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    // The further door kinds on the megafactory (user 2026-11-06): they stand as barriers, keep the source strength,
    // and a world saved before them gains exactly these doors without touching the ones it has.
    public static class FactoryDoorKindsChecks
    {
        private static bool Further(string id)=>id is "door1a" or "door1b" or "septum" or "window1" or "hatch2" or "grate" or "platform1";
        public static void RunBatch()
        {
            try {Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();Run();EditorApplication.Exit(0);}
            catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
        }
        public static void Run()
        {
            var world=NewGameWorld.Create(104);
            // Locks and alarms depend on world identity as well as the factory seed.
            world.worldId="0000000000000000000000000000023b";
            world.mechanismVersion=1;const string level="factory:0";
            try
            {
                FactoryContentSources.Prepare(world,level);
                var batch=RoomContentBatch.Read(RoomAuthoring.Load(level,world),level);
                RoomContentInstaller.Apply(world,batch);
                var doors=world.doors.Where(d=>d.level==level).ToArray();
                string counts=string.Join(", ",doors.GroupBy(d=>d.definition).OrderBy(g=>g.Key,StringComparer.Ordinal).Select(g=>$"{g.Key} {g.Count()}"));
                Debug.Log("Виды дверей завода: "+counts);
                foreach(var (id,health,interactive) in new[]{("door1a",300f,true),("door1b",400f,true),("septum",30f,false),("window1",10f,false),("hatch2",1000f,true),("grate",1000f,false),("platform1",5000f,false)})
                {
                    foreach(var door in doors.Where(d=>d.definition==id))
                    {
                        Require(door.integrity?.maxHealth==health && door.interactive==interactive,$"{door.id}: прочность или взаимодействие не по оригиналу");
                        Require(door.open || door.Blocks,$"{door.id}: закрытая преграда не преграждает");
                    }
                    var prefab=GameAssets.Load<Remains.Presentation.DoorView>("Presentation/Doors/"+id);
                    Require(prefab!=null && prefab.Definition.Id==id,"вид двери не находит префаб "+id);
                }
                Require(doors.Any(d=>d.definition=="door1a") && doors.Any(d=>d.definition=="septum") && doors.Any(d=>d.definition=="hatch2"),"на заводе нет частых видов: "+counts);
                // A world saved at doors-v3 gets the new doors only.
                var kept=doors.First(d=>d.definition=="door1");kept.open=true;
                string patch=batch.doors.patch;
                Require(patch.EndsWith(":doors-v5",StringComparison.Ordinal),"нет обновления плит сейфов");
                int before=doors.Length,further=doors.Count(d=>Further(d.definition));
                world.doors.RemoveAll(d=>d.level==level && Further(d.definition));
                world.contentPatches.Remove(patch);world.contentPatches.Add(patch.Replace(":doors-v5",":doors-v3"));
                RoomContentInstaller.Apply(world,batch);
                Require(world.doors.Count(d=>d.level==level)==before,"сохранённый мир получил не те двери");
                Require(world.doors.Single(d=>d.id==kept.id).open,"обновление сбросило состояние старой двери");
                var plate=world.doors.First(d=>d.level==level && d.id.EndsWith(":Do8qfICkuNIBvhMf",StringComparison.Ordinal));
                var safe=world.containers.Single(c=>c.id==plate.id.Replace("Do8qfICkuNIBvhMf","o2tz6OboymLoJfcK"));
                Require(plate.Blocks && !safe.appearance.opened,"плита или сейф уже открыты");
                var viewer=new ActorState {id="viewer",owner="viewer",player=true,connected=true,level=level,health=100,x=safe.x,y=safe.y};
                world.actors.Add(viewer);
                Debug.Log($"Библиотека {safe.id}: сигнализация={safe.AlarmArmed}, замок={safe.lockLevel}.");
                var alarmWorld=StateJson.Copy(world);
                var protectedSafe=alarmWorld.containers.Single(c=>c.id==safe.id);
                Require(protectedSafe.AlarmArmed,"на заводе 104 ожидалась сигнализация сейфа библиотеки");
                var verifyDamage=ObserveSafe(alarmWorld,protectedSafe,plate.id);
                var catalog=GameAssets.Load<FactoryLootCatalog>("Content/FactoryLoot");
                Require(FactoryContainerLoot.DamageAlarm(alarmWorld,protectedSafe,catalog,"library-check",100000,1)
                    && protectedSafe.shell.Destroyed && !FactoryContainerLoot.DamageAlarm(alarmWorld,protectedSafe,catalog,"repeat",100000,2),
                    "разрушение сейфа с сигнализацией");
                alarmWorld.revision++;
                verifyDamage();
                safe.lockLevel=safe.mineLevel=0;
                Require(!FactoryContainerLoot.DamageAlarm(world,safe,catalog,"disarmed",100000,1) && plate.Blocks,
                    "снятая сигнализация активировала разрушение и плиту");
                var verifyOpen=ObserveSafe(world,safe,plate.id);
                ContainerInspectChange Inspect(bool paused)=>ContainerInspectionRules.Apply(world,viewer,
                    new ContainerInspectionContext(world,viewer,safe),paused,new NearbyLootRule(),new NearbyDepositRule(),out _);
                Require(Inspect(true)==ContainerInspectChange.Rejected && plate.Blocks,"отказ открыл плиту");
                long revision=plate.revision;
                Require(Inspect(false)==ContainerInspectChange.Changed && plate.open && !plate.Blocks,"просмотр сейфа не открыл плиту");
                verifyOpen();
                Require(Inspect(false)!=ContainerInspectChange.Rejected && plate.revision==revision+1,"повторное открытие плиты");
                world.doors.RemoveAll(d=>d.level==level && d.id.EndsWith(":Do8qfICkuNIBvhMf",StringComparison.Ordinal));
                world.contentPatches.Remove(patch);world.contentPatches.Add(patch.Replace(":doors-v5",":doors-v4"));
                FactoryContentSources.Clear();FactoryContentSources.Prepare(world,level);
                RoomContentInstaller.Apply(world,RoomContentBatch.Read(RoomAuthoring.Load(level,world),level));
                Require(world.doors.Single(d=>d.id==plate.id).open && world.doors.Single(d=>d.id==kept.id).open,
                    "миграция v4 потеряла открытый сейф или прежнюю дверь");
                Debug.Log("Сейф библиотеки: PASS — отказ, первое открытие, повтор и переход с v4.");
                Debug.Log($"Виды дверей завода: PASS — {counts}; новых {further}, обновление старого мира добавляет только их.");
            }
            finally {FactoryContentSources.Clear();}
        }
        private static Action ObserveSafe(WorldState host,ContainerState safe,string plateId)
        {
            var guest=StateJson.Copy(host);
            var recovery=new WorldTickTexts(guest);
            var composer=new WorldTickComposer();
            Require(composer.Next(host,_=>true)==null,"начальный снимок библиотеки");
            WorldChanges.ClearState(host);
            return ()=>
            {
                var plate=host.doors.Single(d=>d.id==plateId);
                Require(WorldChanges.IsMarked(host,safe) && WorldChanges.IsMarked(host,plate),"не отмечены изменения сейфа и плиты");
                var tick=composer.Next(host,part=>WorldChanges.IsMarked(host,part));
                Require(tick!=null,"пустое обновление библиотеки");
                var wire=StateJson.FromJson<WorldTick>(StateJson.ToJson(tick));
                WorldTickApplier.Apply(guest,wire);
                recovery.Apply(wire);
                Require(guest.containers.Single(c=>c.id==safe.id).appearance.opened &&
                    !guest.doors.Single(d=>d.id==plateId).Blocks,"сейф и плита разошлись у гостя");
                var expected=StateJson.ToJson(host);
                Require(StateJson.ToJson(guest)==expected && recovery.Composition(WorldTickLists.Template(host)).Json==expected,
                    "библиотека разошлась у гостя или в восстановлении");
                Debug.Log($"Библиотека: PASS — гость и восстановление, сейф {safe.id}, разрушен={safe.shell?.Destroyed==true}.");
            };
        }

        private static void Require(bool value,string message) {if(!value) throw new InvalidOperationException("Виды дверей завода: "+message);}
    }
}
