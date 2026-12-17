using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    // Creatures of the generated factory from its room templates (original Location.createUnit): every template
    // object whose type is a creature of CreatureCatalog becomes an NPC placement of that actor type; the creatures
    // the catalog lists as gaps are reported with their reason and count, never replaced by another creature.
    public static class FactoryCreatureAdapter
    {
        // Placement versions: each adds objects to the ones before; a world gets only what its version lacks.
        private static readonly (string patch,string[] objects)[] versions=
        {
            ("base:factory-generated:creatures-v1",new[]{"tarakan","rat","molerat"}),
            ("base:factory-generated:creatures-v2",new[]{"scorp"}),
            ("base:factory-generated:creatures-v3",new[]{"bloodwing","bloat","slime"}),
            ("base:factory-generated:creatures-v4",new[]{"turret","landturret","armturret"}),
            // Random enemies of the rooms (FactoryRandomEncounters) of the creatures already connected.
            ("base:factory-generated:creatures-v5",RandomKeys("tarakan","rat","molerat","scorp","bloodwing","bloat","slime","turret","landturret")),
            // Raiders by the danger of their room (randomCid) — keyed by the variant, so a variant connected later is an
            // addition of its own: the shooters raider5 and raider7, placed and random.
            ("base:factory-generated:creatures-v6",new[]{"raider5","raider7","random:raider5","random:raider7"}),
            // The melee raiders: weapon in the teeth (raider1, raider3) and levitated (raider2, raider4).
            ("base:factory-generated:creatures-v7",new[]{"raider1","raider2","raider3","raider4","random:raider1","random:raider2","random:raider3","random:raider4"}),
            // The first robot: the flying spritebot with its laser, placed and random.
            ("base:factory-generated:creatures-v8",new[]{"spritebot","random:spritebot"}),
            // The spider mine: asleep on its floor, ceiling or wall until it runs at a target and blows up.
            ("base:factory-generated:creatures-v9",new[]{"msp","random:msp"}),
            // The roller: rests, rolls at a target and touches it.
            ("base:factory-generated:creatures-v10",new[]{"roller","random:roller"}),
            // The robobrain (object robot): a walking robot with a laser or a spark gun.
            ("base:factory-generated:creatures-v11",new[]{"robot","random:robot"}),
            // Zombies of the factory (biome 0: zombie0–4) by the danger of their room, some buried; the hidden random
            // enemies of the rooms (createHidden: dig 2) are buried zombies.
            ("base:factory-generated:creatures-v12",new[]{"zombie0","zombie1","zombie2","zombie3","zombie4",
                "random:zombie0","random:zombie1","random:zombie2","random:zombie3","random:zombie4"}),
            ("base:factory-generated:creatures-v13",new[]{"zombie5","zombie6"}),
            ("base:factory-generated:creatures-v14",new[]{"eant","ebloat","ant"}),
            ("base:factory-generated:creatures-v15",new[]{"protect","protect1","eqd","random:protect","random:eqd"}),
            ("base:factory-generated:creatures-v16",new[]{"gutsy","random:gutsy"}),
            ("base:factory-generated:creatures-v17",new[]{"sentinel","random:sentinel"}),
            ("base:factory-generated:creatures-v18",new[]{"slaver1","slaver2","slaver3","slaver4","slaver5","slaver6",
                "random:slaver1","random:slaver2","random:slaver3","random:slaver4","random:slaver5","random:slaver6"}),
            ("base:factory-generated:creatures-v19",new[]{"raider6","random:raider6","raider8","random:raider8","raider9","random:raider9","raider3-unarmed","random:raider3-unarmed"}),
            ("base:factory-generated:creatures-v20",new[]{RegionalFacing}),
            ("base:factory-generated:creatures-v21",new[]{"cryoslime"}),
            ("base:factory-generated:creatures-v22",RandomKeys("ant")),
            ("base:factory-generated:creatures-v23",new[]{"plant:ebloat"}),
            ("base:factory-generated:creatures-v24",new[]{"region:ebloat"}),
            ("base:factory-generated:creatures-v25",new[]{"plant:buried-zombie"}),
            ("base:factory-generated:creatures-v26",new[]{"random:vortex"}),
            ("base:factory-generated:creatures-v27",new[]{FactoryFacing}),
            ("base:factory-generated:creatures-v28",RandomKeys("slmine")),
            ("base:factory-generated:creatures-v29",new[]{"hturret","hturret2"}),
            ("base:factory-generated:creatures-v30",new[]{"laser:guard"}),
            ("base:factory-generated:creatures-v31",new[]{"ant3","wturret"})
        };
        private const string FactoryFacing="plant:turn";
        private const string RegionalFacing="region:turn";
        private const string RandomPrefix="random:";
        private static string[] RandomKeys(params string[] objects)=>objects.Select(o=>RandomPrefix+o).ToArray();
        static string PlacementKey(CreatureEntry entry)=>entry.actorType=="raider3-unarmed"?entry.actorType:entry.sourceId;
        public static bool TrialOnly(string id,bool random=false)=>id is "ebloat" or "eant" || (!random && id=="ant");
        public static string Patch=>versions[^1].patch;
        public static string PreviousPatch=>versions[^2].patch;
        // A placement this adapter writes: a level keeps the last version that added something on it (Install).
        public static bool Generated(NpcLayout layout)=>layout!=null && versions.Any(v=>layout.patch==layout.level+":"+v.patch);
        private const string ObjectPrefix="remains:obj:";

        public static int Install(FactoryLevelRoot root,IReadOnlyList<FactoryRandomEncounters.Encounter> plan)
        {
            if(root==null || root.Prepared==null) throw new InvalidOperationException("Существа завода: нужен подготовленный корень.");
            if(root.GetComponent<RoomNpcContent>()!=null) throw new InvalidOperationException("Существа завода: корень уже содержит расстановку NPC.");
            var catalog=CreatureCatalog.Load();
            var gaps=new Dictionary<string,int>(StringComparer.Ordinal);
            int count=0;var added=new Dictionary<string,List<string>>(StringComparer.Ordinal);   // object → local IDs
            bool trial=root.Prepared.Trial!=null;
            // A turret driven by a shoot link is already owned by TrialSwitchLayout.
            var emitters=trial?root.Objects.SelectMany(p=>p.Source.Links
                .Where(link=>link.TryGetValue("act",out var action) && action=="shoot")
                .Select(link=>(p.Room,link["targ"]))).ToHashSet():null;
            if(trial)root.Prepared.Physics.wakeAfterDefeat=TrialAwakening.Read(root);
            foreach(var placement in root.Objects.OrderBy(value=>value.Id,StringComparer.Ordinal))
            {
                string type=placement.Source.Type;
                if(!type.StartsWith(ObjectPrefix,StringComparison.Ordinal)) continue;
                string id=type.Substring(ObjectPrefix.Length);
                if(id=="wturret" && emitters?.Contains((placement.Room,placement.Source.Id))==true)continue;
                bool mainNest=!trial && id=="ebloat" && WorldFactories.IsMainLevel(root.Prepared.Level);
                if(!trial && !mainNest && TrialOnly(id))
                {
                    string pending=id+" (пока только в испытаниях)";
                    gaps[pending]=gaps.TryGetValue(pending,out int skipped)?skipped+1:1;
                    continue;
                }
                var parameters=placement.Source.Params;
                bool cryo=id=="slime" && parameters.TryGetValue("tr",out string variant) && variant=="1" &&
                    WorldFactories.ParentLevel(root.Prepared.Level)==WorldFactories.Stable;
                if(cryo)id="cryoslime";
                bool fireAnt=trial && id=="ant" && parameters.TryGetValue("tr",out var antVariant) && antVariant=="3";
                if(fireAnt)id="ant3";
                bool wallFacing=id=="wturret" && parameters.ContainsKey("vis");
                // UnitTurret maps floor, hidden and hidden2 to the same turret0 family.
                bool guard=trial && TrialSensors.OwnsGuard(placement.Source);
                bool concealed=guard || trial && (id is "hturret" or "hturret2");
                if(!catalog.TryObject(concealed?"turret":id,out var rule))
                {
                    if(concealed) throw new FormatException($"Для {placement.Id} не определён тип turret.");
                    if(catalog.GapReason(id)!=null) gaps[id]=gaps.TryGetValue(id,out int seen)?seen+1:1;
                    continue;
                }
                bool authoredFacing=!trial && WorldFactories.IsMainLevel(root.Prepared.Level) &&
                    parameters.Count==1 && parameters.ContainsKey("turn");
                bool buriedPlacement=id=="zombie" && WorldFactories.IsFactoryLevel(root.Prepared.Level) &&
                    parameters.Count==1 && parameters.TryGetValue("dig",out var depth) && depth=="1";
                if(!trial && ((!authoredFacing && !buriedPlacement && parameters.Count>(cryo || wallFacing?1:0)) || placement.Source.Items.Count>0 || placement.Source.Links.Count>0 || placement.Source.Extra!=null && !wallFacing))
                {Debug.LogWarning($"Существо завода с параметрами или связями пока не поддержано и пропущено: {placement.Id} ({type}).");continue;}
                string localId=$"{placement.Room.Cell.X},{placement.Room.Cell.Y}:{placement.Source.Id}";
                if(guard)localId+=":guard";
                // The original picks a random variant and turns a new unit to a random side; stable choices per placement here.
                int hash=localId.Aggregate(0,(value,c)=>unchecked(value*31+c));
                string key=mainNest?(WorldFactories.IsRegion(root.Prepared.Level)?"region:ebloat":"plant:ebloat"):id;
                CreatureEntry creature;
                if(trial && !cryo && !fireAnt && parameters.TryGetValue("tr",out string explicitVariant))
                {
                    if(!int.TryParse(explicitVariant,out int cid) || cid<0)
                        throw new FormatException($"Испытание {placement.Id}: неверный вариант tr={explicitVariant}.");
                    string reason=null;
                    string chosen;
                    if(parameters.TryGetValue("weap",out string explicitItem))
                    {
                        chosen=rule.variants.SingleOrDefault(v=>v.cid==cid)?.weapons.SingleOrDefault(w=>w.weapon==explicitItem)?.actorType;
                        reason="Явное снаряжение "+explicitItem;
                    }
                    else if(!string.IsNullOrEmpty(rule.variantRule))
                        chosen=CreatureCatalog.SelectVariant(rule,cid,FactoryEnemyScaling.Difficulty(root.Prepared.Level,placement.Room.Cell.Floor),
                            FactoryRandomEncounters.VariantRandom(root,localId),out reason,null);
                    else if(id=="scorp" || id=="bloat" || id=="ant")
                        chosen=rule.actorTypes.SingleOrDefault(t=>catalog.Require(t).sourceId==id+cid);
                    else if(concealed || id=="turret" || id=="armturret" || id=="landturret" || id=="wturret")
                        chosen=rule.actorTypes.SingleOrDefault(t=>t.EndsWith("-"+cid,StringComparison.Ordinal));
                    else chosen=null;
                    if(chosen==null)
                    {
                        Debug.LogWarning($"Испытание {placement.Id}: отсутствует вариант {id}/{cid}. {reason}");
                        continue;
                    }
                    creature=catalog.Require(chosen);
                    if(!string.IsNullOrEmpty(rule.variantRule))key=PlacementKey(creature);
                }
                else if(string.IsNullOrEmpty(rule.variantRule)) creature=catalog.Require(catalog.ChooseStableVariant(rule,FactoryEnemyScaling.Difficulty(root.Prepared.Level,placement.Room.Cell.Floor),hash));
                else
                {
                    string chosen=CreatureCatalog.ChooseVariant(rule,FactoryEnemyScaling.Difficulty(root.Prepared.Level,placement.Room.Cell.Floor),FactoryRandomEncounters.VariantRandom(root,localId),out string reason,root.Prepared.Profile);
                    if(chosen==null) {string gap=$"{id}: {reason}";gaps[gap]=gaps.TryGetValue(gap,out int seen)?seen+1:1;continue;}
                    creature=catalog.Require(chosen);key=PlacementKey(creature);
                }
                if(!trial && root.Prepared.Profile.DropsPlaced(creature.family,FactoryRandomEncounters.VariantRandom(root,localId+":profile")))
                {root.HideObjectArtwork(placement);continue;}
                if(wallFacing)
                {
                    Vector2 delta=default;
                    int move=0,stay=0;
                    if(placement.Source.Extra!=null && !FactoryMechanismAdapter.TryMove(placement,(float)root.Prepared.Grid.Level.Cell,out delta,out move,out stay))
                        throw new FormatException($"Неизвестный маршрут настенной турели {placement.Id}.");
                    var angles=TurretSettings.WallPatrol(parameters["vis"],placement.Room.Cell.Mirror);
                    (root.Prepared.Physics.wallPatrol??=new Dictionary<string,TurretTrack>(StringComparer.Ordinal))
                        .Add(placement.Id,new TurretTrack(placement.Position,delta,move/30.0,stay/30.0,angles));
                }
                var node=new GameObject("Существо: "+placement.Id);
                node.transform.SetParent(root.transform,false);node.transform.localPosition=guard?TrialSensors.CeilingMount(placement):placement.Position;
                int facing=creature.family==NpcCreatureBehaviours.Nest || (hash&1)==0?1:-1;
                if(parameters.TryGetValue("turn",out var turn))
                    facing=turn=="1"?1:turn=="-1"?-1:throw new FormatException($"Существо {placement.Id}: turn={turn}.");
                if(trial)
                {
                    bool stationary=parameters.TryGetValue("ai",out var ai) && (ai is "quiet" or "stay") &&
                        NpcCreatureBehaviours.UsesRaiderBrain(creature.family);
                    if(stationary)
                        (root.Prepared.Physics.stationaryWhenCalm??=new HashSet<string>(StringComparer.Ordinal)).Add(placement.Id);
                    // Unit.as checks presence of the attribute, independently of the patrol mode.
                    if(parameters.ContainsKey("unres"))
                        (root.Prepared.Physics.ignoresBroadcast??=new HashSet<string>(StringComparer.Ordinal)).Add(placement.Id);
                    if(concealed)
                        (root.Prepared.Physics.concealedSight??=new Dictionary<string,float>(StringComparer.Ordinal))
                            .Add(guard?placement.Id+":guard":placement.Id,id=="hturret"?.35f:0f);
                    var extra=parameters.Keys.Where(k=>!(wallFacing && k=="vis") && !(concealed && (k is "multhp" or "allid")) && !(guard && k=="res") && k!="unres" && !(stationary && k=="ai") && k!="qid" && k!="turn" && k!="dig" && k!="tr" && k!="hero" && !(k=="weap" && parameters.ContainsKey("tr")));
                    bool wakeScript=root.Prepared.Physics.wakeAfterDefeat?.Values.Contains(placement.Id)==true;
                    if(extra.Any() || placement.Source.Links.Count>0 || placement.Source.Extra!=null && !wakeScript)
                        Debug.LogWarning($"Испытание {placement.Id}: дополнительные свойства NPC пока не применены ({string.Join(",",extra)}), связей {placement.Source.Links.Count}.");
                }
                var marker=node.AddComponent<RoomActorPlacement>();marker.Configure(localId,creature.actorType,facing,false,null);marker.SetSpawn(creature.spawn);
                if(concealed && parameters.TryGetValue("multhp",out var multiplier))
                {
                    if(!float.TryParse(multiplier,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,
                        out float factor) || !float.IsFinite(factor) || factor<=0)
                        throw new FormatException($"Неверный множитель здоровья {placement.Id}: {multiplier}.");
                    marker.healthMultiplier=factor;
                }
                if(trial && placement.Source.Items.Count>0)
                {
                    var exported=ExportedContentCatalog.Load();
                    marker.placedItems=placement.Source.Items.Select((item,index)=>
                    {
                        if(item.Count!=1 || !item.TryGetValue("id",out string itemId) || !exported.TryItem("item:"+itemId,out _))
                            throw new FormatException($"Испытание {placement.Id}: неизвестное вложение NPC №{index}.");
                        return new ContainerLootEntry {id="placed-"+index,definition="item:"+itemId,minimum=1,maximum=1};
                    }).ToArray();
                }
                // UnitZombie: a digger buries itself where the level creates it (the template places it on its floor).
                if(creature.family==NpcCreatureBehaviours.Zombie)
                    marker.SetBuried(buriedPlacement || (trial && parameters.TryGetValue("dig",out var dig)?dig!="0":RandomEncounterRules.ZombieDigs(FactoryEnemyScaling.Difficulty(root.Prepared.Level,placement.Room.Cell.Floor),FactoryRandomEncounters.VariantRandom(root,localId+":dig"))));
                if(buriedPlacement)key="plant:buried-zombie";
                if(guard)key="laser:guard";
                else root.HideObjectArtwork(placement);
                if(authoredFacing)key=WorldFactories.IsRegion(root.Prepared.Level)?RegionalFacing:FactoryFacing;
                if(!added.TryGetValue(key,out var ids)) added.Add(key,ids=new List<string>());
                ids.Add(localId);
                count++;
            }
            var randomGaps=new Dictionary<string,int>(StringComparer.Ordinal);int random=0;
            foreach(var encounter in plan)
            {
                // Mines and traps of the trap points are placed by FactoryMineAdapter and FactoryHazardAdapter.
                if(FactorySecurity.IsDevice(encounter)) continue;
                if(encounter.Kind==RandomEncounterRules.Trap && (encounter.Unit=="mine" || HazardCatalog.ForObject(encounter.Unit)!=null)) continue;
                string key=RandomPrefix+encounter.Unit;
                bool concealed=encounter.Unit=="slmine";
                string objectId=concealed?"slime":encounter.Unit;
                CreatureEntry chosenVariant=null;string variantGap=null;
                // A hidden zombie (createHidden) is placed as a buried one; other hidden enemies stay gaps.
                bool buriedZombie=encounter.Hidden && encounter.Unit=="zombie";
                if((!encounter.Hidden || buriedZombie) && catalog.TryObject(objectId,out var variantRule) && !string.IsNullOrEmpty(variantRule.variantRule))
                {
                    string chosen=CreatureCatalog.ChooseVariant(variantRule,encounter.Danger,FactoryRandomEncounters.VariantRandom(root,encounter.LocalId),out variantGap,root.Prepared.Profile);
                    if(chosen!=null) {chosenVariant=catalog.Require(chosen);key=RandomPrefix+PlacementKey(chosenVariant);}
                }
                if(variantGap!=null) {string gap=$"{encounter.Unit} ({variantGap})";randomGaps[gap]=randomGaps.TryGetValue(gap,out int seen)?seen+1:1;continue;}
                if(encounter.Hidden && !buriedZombie || !catalog.TryObject(objectId,out var rule) || !versions.Any(v=>v.objects.Contains(key)))
                {
                    string reason=TrialOnly(encounter.Unit,true)?"пока только в испытаниях":encounter.Hidden?"скрытый враг, поведение закопанного/клетки ещё не реализовано":
                        encounter.Kind==RandomEncounterRules.Trap?"ловушка-триггер с самострелом или гранатой (UnitTrigger → UnitDamager) ещё не реализована":
                        catalog.GapReason(encounter.Unit)??"нет в каталоге существ";
                    string gap=$"{encounter.Unit} ({reason})";randomGaps[gap]=randomGaps.TryGetValue(gap,out int seen)?seen+1:1;
                    continue;
                }
                string localId=encounter.LocalId;
                var node=new GameObject("Случайное существо: "+encounter.Point.Id);
                node.transform.SetParent(root.transform,false);node.transform.localPosition=encounter.Point.Position;
                int hash=localId.Aggregate(0,(value,c)=>unchecked(value*31+c));
                var creature=chosenVariant??catalog.Require(catalog.ChooseStableVariant(rule,encounter.Danger,hash));
                var marker=node.AddComponent<RoomActorPlacement>();marker.Configure(localId,creature.actorType,(hash&1)==0?1:-1,false,null);marker.SetSpawn(creature.spawn);
                if(concealed)marker.SetConcealedSlime();
                if(creature.family==NpcCreatureBehaviours.Zombie)
                    marker.SetBuried(buriedZombie || RandomEncounterRules.ZombieDigs(encounter.Danger,FactoryRandomEncounters.VariantRandom(root,localId+":dig")));
                if(!added.TryGetValue(key,out var ids)) added.Add(key,ids=new List<string>());
                ids.Add(localId);
                count++;random++;
            }
            var unknown=added.Keys.Where(o=>!versions.Any(v=>v.objects.Contains(o))).ToArray();
            if(unknown.Length>0) throw new InvalidOperationException("Существа завода: объекты без версии расстановки: "+string.Join(", ",unknown));
            var (patch,expansion)=Versions(added);
            var content=GeneratedRoomComponent.Add<RoomNpcContent>(root.gameObject);content.Configure(patch);
            if(expansion!=null) content.ConfigureExpansion(expansion);
            Debug.Log($"Завод {root.Prepared.Physics.id}: случайных существ поставлено {random}.");
            if(randomGaps.Count>0)
                Debug.LogWarning($"Завод {root.Prepared.Physics.id}: случайные враги комнат по плану оригинала ещё не ставятся — "+
                    string.Join("; ",randomGaps.OrderBy(g=>g.Key,StringComparer.Ordinal).Select(g=>$"{g.Key} ×{g.Value}"))+".");
            if(gaps.Count>0)
                Debug.LogWarning($"Завод {root.Prepared.Physics.id}: существа ещё не подключены и не поставлены — "+
                    string.Join("; ",gaps.OrderBy(g=>g.Key,StringComparer.Ordinal).Select(g=>catalog.GapReason(g.Key) is {} reason?$"{g.Key} ×{g.Value} ({reason})":$"{g.Key} ×{g.Value}"))+".");
            return count;
        }

        // The level's versions from its placed objects (object key → local IDs): the first and every later one that adds
        // something here. A version adding nothing on this level (a seed without spritebots) keeps it at the version
        // before, as FactoryHazardAdapter keeps v1, so no step of the update is empty and no world can have recorded a
        // skipped version on this level. Returns the level's version and the update to it (null for the first).
        public static (string patch,ContentExpansion expansion) Versions(IReadOnlyDictionary<string,List<string>> added)
        {
            string[] Since(int version)=>versions.Skip(version+1).SelectMany(v=>v.objects).Where(added.ContainsKey).SelectMany(o=>added[o]).ToArray();
            var own=Enumerable.Range(0,versions.Length).Where(v=>v==0 || versions[v].objects.Any(added.ContainsKey)).ToArray();
            if(own.Length==1) return (versions[0].patch,null);
            return (versions[own[^1]].patch,new ContentExpansion {previousPatch=versions[own[^2]].patch,additions=Since(own[^2]),
                earlierVersions=own.Take(own.Length-2).Reverse().Select(v=>new ContentExpansionStep {previousPatch=versions[v].patch,additions=Since(v)}).ToArray()});
        }
    }
}
