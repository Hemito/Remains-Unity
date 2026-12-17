using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;
using Debug=UnityEngine.Debug;
using Object=UnityEngine.Object;

namespace Remains.Editor
{
    // Random room enemies on the seed104 factory: the plan is deterministic, never exceeds the free points, keeps off
    // the passage strips, gives unique IDs, and the installed NPCs are exactly the plan's connected creatures; the
    // trap points' mines and traps are exactly the plan's, and a world of their v1 layouts gets only those.
    //   batch -executeMethod Remains.Editor.FactoryRandomEncounterChecks.RunBatch
    public static class FactoryRandomEncounterChecks
    {
        public static void RunBatch()
        {
            try {Run();EditorApplication.Exit(0);}
            catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
        }
        public static void Run()=>RunFactory(0);
        public static void CheckVortexFactory()
        {
            ExportedContentChecks.CheckDefinitions();
            RunFactory(0);
            RunFactory(-12);
        }
        public static void CheckChimeFactory()
        {
            HazardChecks.Run();
            RunFactory(-2);
        }
        private static void CheckBloatVariants(CreatureCatalog catalog)
        {
            Require(catalog.TryObject("bloat",out var rule),"Нет блотов в каталоге.");
            foreach(var (danger,count) in new[]{(0d,1),(1.999,1),(2d,3),(3.999,3),(4d,4),(9.999,4),(10d,5),(20d,5)})
            {
                var totals=new int[count];
                for(int hash=0;hash<120;hash+=2)
                {
                    var chosen=catalog.ChooseStableVariant(rule,danger,hash);
                    Require(chosen==catalog.ChooseStableVariant(rule,danger,hash+1),"Направление изменило вариант блота.");
                    string id=catalog.Require(chosen).sourceId;
                    int index=-1;
                    for(int i=0;i<count;i++) if(id=="bloat"+i) index=i;
                    Require(index>=0,$"Вариант {id} недоступен при опасности {danger}.");
                    totals[index]++;
                }
                Require(totals.All(n=>n==60/count),"Неравномерный выбор блотов при опасности "+danger);
            }
            Debug.Log("Варианты блотов PASS: пороги 2, 4 и 10, оба направления.");
        }
        public static void RunProfilesBatch()
        {
            try
            {
                CheckDangerBoundaries();
                RunFactory(0);
                var profiles=FactoryProfileCatalog.Load();
                foreach(var profile in profiles.profiles)
                {
                    int number=Enumerable.Range(1,200).Select(i=>-i).First(i=>profiles.For(104,i)==profile);
                    RunFactory(number);
                }
                Debug.Log("FactoryRandomEncounterChecks profiles: PASS — danger boundaries and every shipped factory profile.");
                EditorApplication.Exit(0);
            }
            catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
        }
        private static void CheckDangerBoundaries()
        {
            foreach(var row in new (double danger,int raiders,int zombies)[]{(0d,2,1),(1.999,2,1),(2d,5,4),(4.999,5,4),(5d,9,5),(20d,9,5)})
            {
                var raiders=new HashSet<int>();var zombies=new HashSet<int>();
                for(int i=0;i<1000;i++)
                {
                    double roll=(i+.5)/1000;
                    raiders.Add(RandomEncounterRules.RaiderVariant(row.danger,()=>roll));
                    zombies.Add(RandomEncounterRules.ZombieVariant(row.danger,()=>roll));
                }
                Require(raiders.SetEquals(Enumerable.Range(1,row.raiders)),"Диапазон рейдеров при опасности "+row.danger);
                Require(zombies.SetEquals(Enumerable.Range(0,row.zombies)),"Диапазон зомби при опасности "+row.danger);
            }
            // The list order/chance must not make a high-danger weapon available before its threshold.
            var rule=new CreatureObjectRule {objectId="raider",variantRule=CreatureObjectRule.RaiderVariants,
                variants=new[]{new CreatureVariant {cid=1,unit="raider1",weapons=new[]{
                    new CreatureWeaponChoice {weapon="late",difficulty=5,actorType="late-weapon"},
                    new CreatureWeaponChoice {weapon="early",actorType="early-weapon"}}}}};
            Require(CreatureCatalog.ChooseVariant(rule,4.999,()=>0,out _)=="early-weapon","Оружие опасности5 выдано раньше порога");
            Require(CreatureCatalog.ChooseVariant(rule,5,()=>0,out _)=="late-weapon","Оружие опасности5 не выдано на пороге");
            var profile=new FactoryProfile {raiderVariants=new[]{1},raiderEquipment=2};
            Require(CreatureCatalog.ChooseVariant(rule,3,()=>0,out _,profile)=="late-weapon","Не учтён запас оружия профиля");
        }
        private static ContentExpansionStep StepTo(NpcLayout layout,int version)
        {
            string target=layout.level+":base:factory-generated:creatures-v"+version;
            string current=layout.patch;
            foreach(var step in new ContentExpansionStep[]{layout.expansion}.Concat(layout.expansion.earlierVersions))
            {
                if(current==target)return step;
                current=step.previousPatch;
            }
            throw new InvalidOperationException("Не найден переход к "+target);
        }

        private static void CheckNest(WorldState source,RoomContentBatch batch,string level,string[] ids,HashSet<string> buried,HashSet<string> vortex,HashSet<string> facing)
        {
            var world=Remains.Serialization.StateJson.Copy(source);
            var layout=batch.npcs;
            var step=StepTo(layout,23);
            Require(ids.Concat(buried).Concat(vortex).Concat(facing).ToHashSet().SetEquals(step.additions),
                "В дополнении гнёзд есть лишние существа.");
            world.contentPatches.Remove(layout.patch);world.contentPatches.Add(step.previousPatch);
            world.actors.RemoveAll(a=>step.additions.Contains(a.id));
            Require(RoomContentInstaller.Apply(world,batch) && !RoomContentInstaller.Apply(world,batch),"Установка гнёзд.");
            var plan=new TrialNestPlan(world);
            var players=new[]{new ActorState {connected=true,player=true,level=level},new ActorState {connected=true,player=true,level=level}};
            bool Step(double now)=>plan.StepFactories(players,_=>now,a=>a.id==ids[0]);
            Require(!plan.StepFactories(Array.Empty<ActorState>(),_=>0,_=>true) && !plan.StepFactories(players,_=>0,_=>false),
                "Гнездо активно без игроков или без цели.");
            for(int i=0;i<5;i++)Require(Step(4*i),"Не появился блот "+i);
            var parent=world.Find(ids[0]);
            var nest=world.factoryNests[level][parent.id];
            Require(nest.serial==5 && !Step(24),"Лимит блотов.");
            var child=world.Find(nest.children.First());
            child.health=0;child.down=true;
            TrialNest.RecordFactoryDefeat(world,child);
            Require(Step(25) && nest.serial==6,"Не освободилось место в гнезде.");
            parent.health=0;parent.down=true;
            TrialNest.RecordFactoryDefeat(world,parent);
            int before=world.actors.Count;
            world=Remains.Serialization.StateJson.Copy(world);
            plan=new TrialNestPlan(world);
            Require(Step(26) && !Step(27) && world.actors.Count==before+5,"Последний выход после загрузки.");
            world=Remains.Serialization.StateJson.Copy(world);
            plan=new TrialNestPlan(world);
            Require(!Step(28) && world.actors.Count==before+5,"Повторный выход после загрузки.");
            Debug.Log("Гнездо завода PASS: переход версии, два игрока, лимит, гибель и две загрузки.");
        }

        private static void RunFactory(int factoryIndex)
        {
            string level=WorldFactories.Level(factoryIndex);
            try
            {
                Anatomy.Load();WeaponCatalog.Load();
                var world=new WorldState{seed=104,mechanismVersion=1};
                FactoryPreparation.Create(world,AssetDatabase.LoadAssetAtPath<FactoryCatalogAsset>(FactoryCatalogAuthoring.AssetPath),factoryIndex);
                FactoryContentSources.Prepare(world,level);
                var authoring=RoomAuthoring.Load(level,world);
                var root=authoring.GetComponent<FactoryLevelRoot>()??throw new InvalidOperationException("Нет корня завода.");
                var rooms=new List<FactoryRandomEncounters.RoomPlan>();
                var plan=FactoryRandomEncounters.Plan(root,rooms);
                var again=FactoryRandomEncounters.Plan(root);
                CheckLowDangerVariants(root,authoring,plan);
                Require(plan.Count==again.Count && plan.Zip(again,(a,b)=>a.LocalId==b.LocalId && a.Unit==b.Unit && a.Hidden==b.Hidden).All(x=>x),"План случайных врагов не повторяется.");
                Require(plan.Select(e=>e.LocalId).Distinct(StringComparer.Ordinal).Count()==plan.Count,"Повтор точки в плане случайных врагов.");
                var explicitIds=new HashSet<string>(root.Objects.Select(o=>$"{o.Room.Cell.X},{o.Room.Cell.Y}:{o.Source.Id}"),StringComparer.Ordinal);
                Require(plan.All(e=>explicitIds.Contains(e.LocalId)),"Случайный враг не на точке шаблона.");
                foreach(var room in rooms)
                {
                    int planned=plan.Count(e=>e.Point.Room==room.Room && !e.Hidden);
                    int possible=Enumerable.Range(1,RandomEncounterRules.Kinds-1).Sum(k=>Math.Min(room.Counts[k],room.Points[k]));
                    Require(planned<=possible,$"Комната {room.Room.Cell.X},{room.Room.Cell.Y}: врагов {planned} больше возможного {possible}.");
                }
                int types=rooms.Count;
                string Share(int t)=>$"{rooms.Count(r=>r.EnemyType==t)}";
                Debug.Log($"Случайные враги seed104 {level} ({root.Prepared.Profile.id}): комнат {types}, тип врагов монстры/рейдеры/роботы = {Share(0)}/{Share(1)}/{Share(2)}; "+
                    $"план {plan.Count} (скрытых {plan.Count(e=>e.Hidden)}); точек свободных {rooms.Sum(r=>r.Points.Sum())} из {root.Objects.Count(o=>RandomEncounterRules.Kind(o.Source.Type.Substring("remains:obj:".Length))>0)}.");
                foreach(var group in plan.GroupBy(e=>(e.Unit,e.Hidden)).OrderByDescending(g=>g.Count()))
                    Debug.Log($"  {group.Key.Unit}{(group.Key.Hidden?" (скрытый)":"")}: {group.Count()}");

                // The installed creatures: every placed random NPC is a connected plan entry.
                var catalog=CreatureCatalog.Load();
                CheckBloatVariants(catalog);
                var placed=root.GetComponentsInChildren<RoomActorPlacement>(true).Where(p=>p.name.StartsWith("Случайное существо: ",StringComparison.Ordinal)).ToArray();
                // Hidden zombies are connected NPCs too. Numbered factory profiles also affect cid and weapon danger.
                var expected=new Dictionary<string,string>(StringComparer.Ordinal);
                var hiddenZombies=new HashSet<string>(StringComparer.Ordinal);
                foreach(var encounter in plan)
                {
                    if(encounter.Unit=="slmine"){expected.Add(encounter.LocalId,"slime");continue;}
                    if(encounter.Hidden && encounter.Unit!="zombie" || !catalog.TryObject(encounter.Unit,out var rule))continue;
                    string actorType;
                    if(string.IsNullOrEmpty(rule.variantRule))
                    {
                        int hash=encounter.LocalId.Aggregate(0,(value,c)=>unchecked(value*31+c));
                        actorType=catalog.ChooseStableVariant(rule,encounter.Danger,hash);
                    }
                    else actorType=CreatureCatalog.ChooseVariant(rule,encounter.Danger,
                        FactoryRandomEncounters.VariantRandom(root,encounter.LocalId),out _,root.Prepared.Profile);
                    if(actorType==null)continue;
                    expected.Add(encounter.LocalId,actorType);
                    if(encounter.Hidden)hiddenZombies.Add(encounter.LocalId);
                }
                Require(placed.Length==expected.Count,$"Поставлено случайных существ {placed.Length}, по плану подключённых {expected.Count}.");
                foreach(var marker in placed)
                {
                    var placement=marker.Read(authoring);
                    Require(expected.TryGetValue(placement.id,out string actorType) && placement.type==actorType,
                        $"Существо {placement.id}: поставлено {placement.type}, ожидалось {actorType}.");
                    if(hiddenZombies.Contains(placement.id))Require(ActorPresence.Hidden(marker.ReadNpc(authoring,level)),
                        "Скрытый зомби появился незакопанным: "+placement.id);
                }
                // Node names carry the template object's world ID: one NPC per object.
                var allIds=root.GetComponentsInChildren<RoomActorPlacement>(true).Select(p=>p.name.Substring(p.name.IndexOf(": ",StringComparison.Ordinal)+2)).ToArray();
                Require(allIds.Distinct(StringComparer.Ordinal).Count()==allIds.Length,"Повтор объекта среди NPC завода.");

                // Trap points: mines (mine/hmine by randomCid) and traps, placed by their own adapters.
                var planMines=plan.Where(e=>e.Kind==RandomEncounterRules.Trap && e.Unit=="mine").ToArray();
                var planTraps=plan.Where(e=>e.Kind==RandomEncounterRules.Trap && HazardCatalog.ForObject(e.Unit)!=null).ToArray();
                Require(planMines.All(e=>e.Variant=="mine" || e.Variant=="hmine") && plan.Where(e=>e.Unit!="mine").All(e=>e.Variant==null),"Вариант случайной мины не выбран или выбран не мине.");
                Require(plan.Zip(again,(a,b)=>a.Variant==b.Variant).All(x=>x),"Вариант случайной мины не повторяется.");
                var randomMines=root.GetComponentsInChildren<RoomMinePlacement>(true).Where(p=>p.name.StartsWith("Случайная мина: ",StringComparison.Ordinal)).ToArray();
                var randomTraps=root.GetComponentsInChildren<RoomHazardPlacement>(true).Where(p=>p.name.StartsWith("Случайная ловушка: ",StringComparison.Ordinal)).ToArray();
                Require(randomMines.Length==planMines.Length && randomTraps.Length==planTraps.Length,
                    $"Случайных мин {randomMines.Length} из {planMines.Length}, ловушек {randomTraps.Length} из {planTraps.Length}.");
                var batch=RoomContentBatch.Read(authoring,level);
                Require(batch.mines.patch==level+":"+(planMines.Length>0?FactoryMineAdapter.Patch:FactoryMineAdapter.PatchV1) &&
                    batch.hazards.patch==level+":"+(planTraps.Any(e=>e.Unit=="trcans")?FactoryHazardAdapter.PatchChimes:planTraps.Length>0?FactoryHazardAdapter.Patch:FactoryHazardAdapter.PatchV1),"Версии расстановки мин и ловушек.");
                var mineIds=new HashSet<string>(planMines.Select(e=>level+":"+e.LocalId),StringComparer.Ordinal);
                var trapIds=new HashSet<string>(planTraps.Select(e=>level+":"+e.LocalId),StringComparer.Ordinal);
                Require(batch.mines.mines.Count(m=>mineIds.Contains(m.id))==mineIds.Count && batch.mines.mines.Where(m=>mineIds.Contains(m.id)).All(m=>planMines.Any(e=>level+":"+e.LocalId==m.id && e.Variant==m.definition)) &&
                    batch.hazards.hazards.Count(h=>trapIds.Contains(h.id))==trapIds.Count,"Случайные мины и ловушки в расстановке уровня.");
                Require(RoomContentInstaller.Apply(world,batch),"Первая установка завода.");
                Require(mineIds.All(id=>world.mines.Exists(m=>m.id==id)) && trapIds.All(id=>world.hazards.Exists(h=>h.id==id)),"Случайные мины и ловушки установлены.");
                var chimes=planTraps.Where(e=>e.Unit=="trcans").Select(e=>level+":"+e.LocalId).ToHashSet();
                if(factoryIndex==-2) Require(chimes.Count>0,"На заводе −2 нет банок для проверки.");
                if(chimes.Count>0)
                {
                    var prior=Remains.Serialization.StateJson.Copy(world);
                    prior.contentPatches.Remove(batch.hazards.patch);
                    prior.contentPatches.Add(level+":"+FactoryHazardAdapter.Patch);
                    prior.hazards.RemoveAll(h=>chimes.Contains(h.id));
                    var lost=prior.hazards.FirstOrDefault()?.id;
                    if(lost!=null)prior.hazards.RemoveAll(h=>h.id==lost);
                    Require(RoomContentInstaller.Apply(prior,batch) && !RoomContentInstaller.Apply(prior,batch) &&
                        prior.hazards.Where(h=>h.definition=="trigcans").Select(h=>h.id).ToHashSet().SetEquals(chimes) &&
                        !prior.hazards.Any(h=>h.id==lost),"Переход v2 → v3 изменил прежние объекты.");
                    Debug.Log($"Банки {level}: {chimes.Count}, переход v2 → v3 PASS.");
                }
                var ants=new HashSet<string>(plan.Where(e=>e.Unit=="ant" && !e.Hidden).Select(e=>level+":"+e.LocalId));
                var nests=batch.npcs.actors.Where(a=>a.actorType=="ebloat").Select(a=>a.id).ToArray();
                if(factoryIndex==0)Require(nests.Length==1,"На заводе 0 отсутствует гнездо.");
                var buried=root.Objects.Where(o=>o.Source.Type=="remains:obj:zombie" && o.Source.Params.Count==1 &&
                    o.Source.Params.TryGetValue("dig",out var dig) && dig=="1" && !root.Prepared.Profile.DropsPlaced(
                        NpcCreatureBehaviours.Zombie,FactoryRandomEncounters.VariantRandom(root,o.Id.Substring(level.Length+1)+":profile")))
                    .Select(o=>o.Id).ToHashSet();
                var concealed=plan.Where(e=>e.Unit=="slmine").Select(e=>level+":"+e.LocalId).ToHashSet();
                if(factoryIndex==0)Require(concealed.Count>0,"В плане нет скрытой слизи.");
                if(concealed.Count>0)
                {
                    var upgrade=StepTo(batch.npcs,28);
                    Require(concealed.SetEquals(upgrade.additions),"Состав обновления скрытой слизи.");
                    var legacy=Remains.Serialization.StateJson.Copy(world);
                    legacy.contentPatches.Remove(batch.npcs.patch);legacy.contentPatches.Add(upgrade.previousPatch);
                    legacy.actors.RemoveAll(a=>concealed.Contains(a.id));
                    var removedId=legacy.actors.First().id;
                    legacy.actors.RemoveAt(0);
                    Require(RoomContentInstaller.Apply(legacy,batch) && !legacy.actors.Any(a=>a.id==removedId),"Переход к v28.");
                    foreach(var id in concealed)
                    {
                        var restored=legacy.actors.Single(a=>a.id==id);
                        Require(restored.actorType=="slime" && restored.creature?.mode==ConcealedSlime.Hidden &&
                            restored.health>0 && restored.health==world.Find(id).health,"Состояние скрытой слизи "+id);
                    }
                    legacy.actors.RemoveAll(a=>concealed.Contains(a.id));
                    Require(!RoomContentInstaller.Apply(legacy,batch) && !legacy.actors.Any(a=>concealed.Contains(a.id)),"Повторная установка v28.");
                    Debug.Log($"Slime placement PASS {level}, count={concealed.Count}, from={upgrade.previousPatch}");
                }
                var facing=new HashSet<string>();
                foreach(var obj in root.Objects.Where(o=>o.Source.Params.Count==1 && o.Source.Params.ContainsKey("turn") &&
                    o.Source.Type.StartsWith("remains:obj:",StringComparison.Ordinal)))
                {
                    if(!catalog.TryObject(obj.Source.Type.Substring("remains:obj:".Length),out var rule))continue;
                    var family=catalog.Require(rule.actorTypes.First()).family;
                    if(root.Prepared.Profile.DropsPlaced(family,FactoryRandomEncounters.VariantRandom(root,obj.Id.Substring(level.Length+1)+":profile")))continue;
                    var actor=world.actors.Single(a=>a.id==obj.Id);
                    Require(actor.facing.ToString()==obj.Source.Params["turn"],"Потеряно направление "+obj.Id);
                    facing.Add(obj.Id);
                }
                if(factoryIndex==0)Require(facing.Count>0,"Нет NPC с заданным направлением.");
                if(facing.Count>0)
                {
                    var step=StepTo(batch.npcs,27);
                    Require(facing.Concat(concealed).ToHashSet().SetEquals(step.additions),"Состав обновления направления.");
                    var prior=Remains.Serialization.StateJson.Copy(world);
                    prior.contentPatches.Remove(batch.npcs.patch);prior.contentPatches.Add(step.previousPatch);
                    prior.actors.RemoveAll(a=>step.additions.Contains(a.id));
                    string gone=prior.actors.First().id;
                    prior.actors.RemoveAt(0);
                    Require(RoomContentInstaller.Apply(prior,batch) && !prior.actors.Any(a=>a.id==gone) &&
                        facing.All(id=>prior.actors.Single(a=>a.id==id).facing==world.Find(id).facing),"Переход к v27.");
                    prior.actors.RemoveAll(a=>facing.Contains(a.id));
                    Require(!RoomContentInstaller.Apply(prior,batch) && !prior.actors.Any(a=>facing.Contains(a.id)),"Повторная установка v27.");
                    Debug.Log($"Facing PASS {level}, count={facing.Count}, from={step.previousPatch}");
                }
                foreach(string variant in new[]{"raider3-unarmed","raider6-","raider8-","raider9-"})
                {
                    int projected=expected.Values.Count(t=>t.StartsWith(variant,StringComparison.Ordinal));
                    int actual=world.actors.Count(a=>a.actorType.StartsWith(variant,StringComparison.Ordinal) && expected.ContainsKey(a.id.Substring(level.Length+1)));
                    Require(projected==actual,"Размещение варианта "+variant);
                    Debug.Log($"Raider placement {level} {variant} {actual}/{projected}");
                }
                var since26=facing.Concat(concealed).ToHashSet();
                var vortex=plan.Where(e=>e.Unit=="vortex" && !e.Hidden).Select(e=>level+":"+e.LocalId).ToHashSet();
                Require(world.actors.Where(a=>a.actorType=="vortex").Select(a=>a.id).ToHashSet().SetEquals(vortex),"Вертушки расходятся с планом");
                if(factoryIndex==-12)Require(vortex.Count>0,"Нет Вертушек на заводе −12");
                if(vortex.Count>0)
                {
                    var step=StepTo(batch.npcs,26);
                    Require(vortex.Concat(since26).ToHashSet().SetEquals(step.additions),"Состав обновления Вертушек");
                    var prior=Remains.Serialization.StateJson.Copy(world);
                    prior.contentPatches.Remove(batch.npcs.patch);
                    prior.contentPatches.Add(step.previousPatch);
                    prior.actors.RemoveAll(a=>step.additions.Contains(a.id));
                    var gone=prior.actors.First().id;
                    prior.actors.RemoveAt(0);
                    Require(RoomContentInstaller.Apply(prior,batch) && !prior.actors.Any(a=>a.id==gone) &&
                        prior.actors.Count(a=>vortex.Contains(a.id))==vortex.Count,"Миграция Вертушек");
                    prior.actors.RemoveAll(a=>a.id==vortex.First());
                    Require(!RoomContentInstaller.Apply(prior,batch) && !prior.actors.Any(a=>a.id==vortex.First()),"Вертушка вернулась после удаления");
                    Debug.Log($"Vortex PASS {level} count={vortex.Count} from={step.previousPatch}");
                }
                if(factoryIndex==0)Require(buried.Count>0,"Нет проверяемых точек dig=1.");
                if(buried.Count>0)
                {
                    var digStep=StepTo(batch.npcs,25);
                    var additions=buried.Concat(vortex).Concat(since26).ToHashSet();
                    Require(additions.SetEquals(digStep.additions),"Состав обновления dig=1.");
                    var old=Remains.Serialization.StateJson.Copy(world);
                    old.contentPatches.Remove(batch.npcs.patch);
                    old.contentPatches.Add(digStep.previousPatch);
                    old.actors.RemoveAll(a=>additions.Contains(a.id));
                    var removed=old.actors.First().id;
                    old.actors.RemoveAt(0);
                    int before=old.actors.Count;
                    Require(RoomContentInstaller.Apply(old,batch) && old.actors.Count==before+additions.Count &&
                        !old.actors.Any(a=>a.id==removed) && !RoomContentInstaller.Apply(old,batch),"Повторная установка dig=1.");
                    foreach(var id in buried)
                    {
                        var actor=old.actors.Single(a=>a.id==id);
                        Require(ActorPresence.Hidden(actor) && actor.creature.mode==ZombieBrain.BuriedMode &&
                            actor.actorType==world.actors.Single(a=>a.id==id).actorType,"Не закопан "+id);
                    }
                    Debug.Log($"Зомби dig=1 PASS: {buried.Count}, обновление с {digStep.previousPatch}.");
                }
                if(nests.Length>0)CheckNest(world,batch,level,nests,buried,vortex,since26);
                if(ants.Count>0)
                {
                    var step=StepTo(batch.npcs,22);
                    var added=new HashSet<string>(ants);
                    added.UnionWith(since26);
                    added.UnionWith(vortex);
                    added.UnionWith(buried);
                    added.UnionWith(nests);
                    Require(added.SetEquals(step.additions),"Неверное дополнение случайных муравьёв.");
                    var older=Remains.Serialization.StateJson.Copy(world);
                    older.contentPatches.Remove(batch.npcs.patch);older.contentPatches.Add(step.previousPatch);
                    Require(older.actors.RemoveAll(a=>added.Contains(a.id))==added.Count,"Отсутствуют муравьи в новом мире.");
                    var lost=older.actors.First().id;
                    older.actors.RemoveAll(a=>a.id==lost);
                    int kept=older.actors.Count;
                    Require(RoomContentInstaller.Apply(older,batch) && older.actors.Count==kept+added.Count &&
                        !older.actors.Exists(a=>a.id==lost) && ants.All(id=>older.actors.Exists(a=>a.id==id)) &&
                        !RoomContentInstaller.Apply(older,batch),"Неверное обновление старого мира при добавлении муравьёв.");
                    Debug.Log($"Муравьи PASS: добавлено {ants.Count}, прочие существа не восстановлены.");
                }
                // A world of v1: only the random ones are added; a template mine/trap it lost (exploded, sprung) stays lost.
                if(mineIds.Count>0)
                {
                    var older=Remains.Serialization.StateJson.Copy(world);
                    older.mines.RemoveAll(m=>mineIds.Contains(m.id));
                    var lost=older.mines.First(m=>!mineIds.Contains(m.id)).id;older.mines.RemoveAll(m=>m.id==lost);
                    older.contentPatches.Remove(level+":"+FactoryMineAdapter.Patch);older.contentPatches.Add(level+":"+FactoryMineAdapter.PatchV1);
                    Require(RoomContentInstaller.Apply(older,batch) && mineIds.All(id=>older.mines.Exists(m=>m.id==id)) && !older.mines.Exists(m=>m.id==lost),"Переход мин v1 → v2 добавляет только случайные.");
                }
                if(trapIds.Count>0)
                {
                    var older=Remains.Serialization.StateJson.Copy(world);
                    older.hazards.RemoveAll(h=>trapIds.Contains(h.id));
                    var lost=older.hazards.FirstOrDefault(h=>!trapIds.Contains(h.id))?.id;if(lost!=null) older.hazards.RemoveAll(h=>h.id==lost);
                    older.contentPatches.Remove(batch.hazards.patch);older.contentPatches.Add(level+":"+FactoryHazardAdapter.PatchV1);
                    Require(RoomContentInstaller.Apply(older,batch) && trapIds.All(id=>older.hazards.Exists(h=>h.id==id)) && (lost==null || !older.hazards.Exists(h=>h.id==lost)),"Переход ловушек v1 → v2 добавляет только случайные.");
                }
                Debug.Log($"FactoryRandomEncounterChecks: PASS {level} ({root.Prepared.Profile.id}) — план детерминирован, {plan.Count} врагов в {types} комнатах, поставлено {placed.Length} подключённых существ, "+
                    $"мин {randomMines.Length} (обычных {planMines.Count(e=>e.Variant=="mine")}), капканов {randomTraps.Length}; старые миры получают только случайные; ID уникальны.");
            }
            finally
            {
                FactoryContentSources.Clear();
            }
        }
        private static void CheckLowDangerVariants(FactoryLevelRoot root,RoomAuthoring room,IReadOnlyList<FactoryRandomEncounters.Encounter> plan)
        {
            var catalog=CreatureCatalog.Load();
            var points=root.Objects.ToDictionary(p=>$"{p.Room.Cell.X},{p.Room.Cell.Y}:{p.Source.Id}",StringComparer.Ordinal);
            var random=plan.ToDictionary(p=>p.LocalId,StringComparer.Ordinal);
            var failures=new List<string>();int placedFailures=0,randomFailures=0,checkedCount=0;
            foreach(var marker in root.GetComponentsInChildren<RoomActorPlacement>(true))
            {
                var placement=marker.Read(room);
                bool generated=marker.name.StartsWith("Случайное существо: ",StringComparison.Ordinal);
                double danger=generated?random[placement.id].Danger:points[placement.id].Room.Cell.Y/2.0;
                string source=catalog.Require(placement.type).sourceId;
                if(!((source.StartsWith("bloat",StringComparison.Ordinal)&&danger<2) ||
                    (source.StartsWith("scorp",StringComparison.Ordinal)&&danger<5)))continue;
                checkedCount++;
                if(source=="bloat0" || source=="scorp1")continue;
                failures.Add(placement.id+"="+source+" danger="+danger);
                if(generated)randomFailures++;else placedFailures++;
            }
            Require(failures.Count==0,$"Нарушены подтверждённые пороги bloat/scorp: явных {placedFailures}, случайных {randomFailures}; "+string.Join("; ",failures.Take(8)));
            Debug.Log($"LowDangerVariants: PASS {root.Prepared.Level}, constrained actors={checkedCount}.");
        }
        private static void Require(bool condition,string message) {if(!condition) throw new InvalidOperationException(message);}
    }
}
