using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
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
            ("base:factory-generated:creatures-v26",new[]{"random:vortex","vortex"}),
            ("base:factory-generated:creatures-v27",new[]{FactoryFacing}),
            ("base:factory-generated:creatures-v28",RandomKeys("slmine")),
            ("base:factory-generated:creatures-v29",new[]{"hturret","hturret2"}),
            ("base:factory-generated:creatures-v30",new[]{"laser:guard"}),
            ("base:factory-generated:creatures-v31",new[]{"ant3","wturret"}),
            ("base:factory-generated:creatures-v32",new[]{"alicorn","bossalicorn"}),
            ("base:factory-generated:creatures-v33",new[]{"bossnecr"}),
            ("base:factory-generated:creatures-v34",new[]{"ranger1","ranger2","ranger3"}),
            ("base:factory-generated:creatures-v35",new[]{"zebra1","zebra2","zebra3","zebra4","zebra5"}),
            ("base:factory-generated:creatures-v36",new[]{"encl1","encl2","encl3","encl4","random:encl1","random:encl2","random:encl3","random:encl4"}),
            ("base:factory-generated:creatures-v37",new[]{"thunderhead","stolp"}),
            ("base:factory-generated:creatures-v38",new[]{"ultra"}),
            ("base:factory-generated:creatures-v39",new[]{"training:placed"}),
            ("base:factory-generated:creatures-v40",new[]{"megadron","dron"}),
            ("base:factory-generated:creatures-v41",new[]{"bossencl"}),
            ("base:factory-generated:creatures-v42",RandomKeys("dron")),
            ("base:factory-generated:creatures-v43",new[]{"hellhound",RandomPrefix+"hellhound"}),
            ("base:factory-generated:creatures-v44",new[]{"fish",RandomPrefix+"fish"}),
            ("base:factory-generated:creatures-v45",new[]{"zombie7","zombie8","zombie9",
                RandomPrefix+"zombie5",RandomPrefix+"zombie6",RandomPrefix+"zombie7",RandomPrefix+"zombie8",RandomPrefix+"zombie9"}),
            ("base:factory-generated:creatures-v46",new[]{"necros",RandomPrefix+"necros"}),
            ("base:factory-generated:creatures-v47",new[]{"scorp3"}),
            ("base:factory-generated:creatures-v48",new[]{"merc1","merc2","merc3","merc4","merc5",
                RandomPrefix+"merc1",RandomPrefix+"merc2",RandomPrefix+"merc3",RandomPrefix+"merc4",RandomPrefix+"merc5"}),
            ("base:factory-generated:creatures-v49",new[]{AuthoredTurret}),
            ("base:factory-generated:creatures-v50",new[]{AntNest}),
            ("base:factory-generated:creatures-v51",new[]{"gutsy1","campaign:scorp3"}),
            ("base:factory-generated:creatures-v52",new[]{"bossturret"}),
            ("base:factory-generated:creatures-v53",new[]{CampGuard}),
            ("base:factory-generated:creatures-v54",new[]{GarageEncounter}),
            ("base:factory-generated:creatures-v55",new[]{TransmitterPlacement.PatchKey}),
            ("base:factory-generated:creatures-v56",new[]{"cturret"}),
            ("base:factory-generated:creatures-v57",new[]{"pinkslime"}),
            ("base:factory-generated:creatures-v58",new[]{CanterGuard})
        };
        private const string GarageEncounter="campaign:garage-encounter";
        private const string CanterGuard="campaign:canter-guard";
        private const string CampGuard="campaign:base-guard";
        private const string AntNest="region:eant";
        private const string AuthoredTurret="campaign:turret-gun";
        private const string FactoryFacing="plant:turn";
        private const string RegionalFacing="region:turn";
        private const string RandomPrefix="random:";
        private static string[] RandomKeys(params string[] objects)=>objects.Select(o=>RandomPrefix+o).ToArray();
        static string PlacementKey(CreatureEntry entry)=>entry.actorType=="raider3-unarmed"?entry.actorType:entry.sourceId;
        private static bool SurfaceDialogue(FactoryPlacedObject placement)
        {
            if(placement.Id!=SurfaceIntroduction.Raider)return false;
            var scripts=placement.Source.Extra?.Items?.Select(x=>XElement.Parse(x.Text)).ToArray();
            if(scripts?.Length!=2 ||
                !XNode.DeepEquals(scripts[0],XElement.Parse("<scr><s act='dialog' val='surfDialKill'/></scr>")) ||
                !XNode.DeepEquals(scripts[1],XElement.Parse("<scr eve='alarm'><s act='off' targ='this'/><s act='dial' val='surfDialHello' n='0' t='2'/><s act='dialog' val='surfDialHello'/><s act='on' targ='this'/></scr>")))
                throw new FormatException("Изменились реплики первой встречи "+placement.Id);
            return true;
        }
        static bool DefeatUnlock(FactoryPlacedObject placement,out string door)
        {
            door=null;
            if(placement.Source.Type is not ("remains:obj:ebloat" or "remains:obj:necros") || placement.Source.Links.Count!=1)return false;
            var link=placement.Source.Links.First();
            if(link.Count!=2 || !link.TryGetValue("act",out string action) || action!="unlock" ||
                !link.TryGetValue("targ",out string target) || string.IsNullOrEmpty(target))return false;
            door=$"{placement.Room.Cell.X},{placement.Room.Cell.Y}:{target}";
            return true;
        }

        public static bool TrialOnly(string id,bool random=false)=>id is "ebloat" or "eant" || (!random && id=="ant");
        public static string Patch=>versions[^1].patch;
        public static string PreviousPatch=>versions[^2].patch;
        // A placement this adapter writes: a level keeps the last version that added something on it (Install).
        public static bool Generated(NpcLayout layout)=>layout!=null && versions.Any(v=>layout.patch==layout.level+":"+v.patch);
        private const string ObjectPrefix="remains:obj:";

        public static int Install(FactoryLevelRoot root,IReadOnlyList<FactoryRandomEncounters.Encounter> plan,int zombieBiome)
        {
            if(root==null || root.Prepared==null) throw new InvalidOperationException("Существа завода: нужен подготовленный корень.");
            if(root.GetComponent<RoomNpcContent>()!=null) throw new InvalidOperationException("Существа завода: корень уже содержит расстановку NPC.");
            var catalog=CreatureCatalog.Load();
            var gaps=new Dictionary<string,int>(StringComparer.Ordinal);
            int count=0;var added=new Dictionary<string,List<string>>(StringComparer.Ordinal);   // object → local IDs
            bool trial=root.Prepared.Trial!=null;
            bool training=WorldFactories.IsTraining(root.Prepared.Level);
            bool garage=root.Prepared.Level=="garages";
            bool stablePi=WorldFactories.ParentLevel(root.Prepared.Level) is "pi" or "pi_atk";
            bool canterExit=WorldFactories.IsExitRoom(root.Prepared.Level) && WorldFactories.ParentLevel(root.Prepared.Level)=="canter";
            bool authoredLevel=stablePi || training || garage || root.Prepared.Level=="src" || WorldFactories.BaseRegion(WorldFactories.ParentLevel(root.Prepared.Level)) is "nio" or "raiders" or "core" or "mtn" or "minst" or "mbase" or "bunker" or "workshop" or "hql" or "post" or "comm" or "encl" or "art" or "thunder" or "pis";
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
                if(type==TransmitterPlacement.Source || CampaignFurniture.TransmitterSupport(root.Prepared.Level,placement))
                {
                    TransmitterPlacement.Install(root,placement,catalog,added);
                    continue;
                }
                if(type==CampaignCast.ZebraType)continue;
                if(id=="vendor" && CampaignCast.IsVendor(placement,root.Prepared.Level))continue;
                if(id=="wturret" && emitters?.Contains((placement.Room,placement.Source.Id))==true)continue;
                bool canterGuard=canterExit && id=="ranger";
                bool authored=authoredLevel || canterGuard;
                bool mainNest=!trial && TrialNest.IsWorldNest(id,root.Prepared.Level);
                if(!trial && !mainNest && !(authored && id=="ant") && TrialOnly(id))
                {
                    string pending=id+" (пока только в испытаниях)";
                    gaps[pending]=gaps.TryGetValue(pending,out int skipped)?skipped+1:1;
                    continue;
                }
                var parameters=placement.Source.Params;
                // UnitRaider различает отсутствующее оружие (бросок) и явно пустое (без оружия).
                bool unarmedZebra=authored && id=="zebra" && parameters.TryGetValue("weap",out var loadout) && loadout=="";
                bool prisoner=unarmedZebra && WorldFactories.BaseRegion(root.Prepared.Level) is "mbase" or "bunker";
                bool chief=id=="bossraider" && placement.Id==ChiefCombat.Encounter(root.Prepared.Level);
                // UnitSlime subtracts 10 for mines before choosing the appearance and damage type.
                string slimeVariant=id=="slime" && parameters.TryGetValue("tr",out string variant)?variant:null;
                bool specialSlime=slimeVariant is "1" or "2" or "12";
                if(specialSlime)id=slimeVariant=="1"?"cryoslime":"pinkslime";
                bool fireAnt=(trial || root.Prepared.Level=="art") && id=="ant" && parameters.TryGetValue("tr",out var antVariant) && antVariant=="3";
                if(fireAnt)id="ant3";
                bool wallFacing=id=="wturret" && parameters.ContainsKey("vis");
                // UnitTurret maps floor, hidden and hidden2 to the same turret0 family.
                bool guard=trial && TrialSensors.OwnsGuard(placement.Source);
                bool concealed=guard || (trial || stablePi) && (id is "hturret" or "hturret2");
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
                if(!trial && !authored && ((!authoredFacing && !buriedPlacement && parameters.Count>(specialSlime || wallFacing?1:0)) || placement.Source.Items.Count>0 || placement.Source.Links.Count>0 || placement.Source.Extra!=null && !wallFacing))
                {Debug.LogWarning($"Существо завода с параметрами или связями пока не поддержано и пропущено: {placement.Id} ({type}).");continue;}
                string localId=$"{placement.Room.Cell.X},{placement.Room.Cell.Y}:{placement.Source.Id}";
                if(guard)localId+=":guard";
                // The original picks a random variant and turns a new unit to a random side; stable choices per placement here.
                int hash=localId.Aggregate(0,(value,c)=>unchecked(value*31+c));
                string key=mainNest && id=="ebloat"?(WorldFactories.IsRegion(root.Prepared.Level)?"region:ebloat":"plant:ebloat"):id;
                CreatureEntry creature;
                bool cold=placement.Id==CampaignProgress.ColdSight;
                string upgradedWeapon=null;
                if(id=="ranger" && !parameters.ContainsKey("tr") && placement.Room.Cell.Y==0)
                {
                    string choice=CreatureCatalog.SelectVariant(rule,1,22,FactoryRandomEncounters.VariantRandom(root,localId),out string reason,null);
                    if(choice==null)throw new FormatException($"Рейнджер {placement.Id}: {reason}.");
                    creature=catalog.Require(choice);key=PlacementKey(creature);
                }
                else if(chief)
                {
                    bool butcher=ChiefReinforcements.UsesDrones(placement);
                    creature=catalog.Require(rule.variants.Single(v=>v.cid==(butcher?1:2)).weapons.Single().actorType);
                    // Preserve placement versions of existing saves. Neither boss is a new spawn.
                    key=butcher?"slaver3":"raider8";
                }
                else if((trial || authored) && !specialSlime && !fireAnt && parameters.TryGetValue("tr",out string explicitVariant))
                {
                    if(!int.TryParse(explicitVariant,out int cid) || cid<0)
                        throw new FormatException($"Испытание {placement.Id}: неверный вариант tr={explicitVariant}.");
                    string reason=null;
                    string chosen;
                    if(parameters.TryGetValue("weap",out string explicitItem))
                    {
                        if(unarmedZebra)explicitItem="unarmed";
                        // Weapon.create selects the upgraded gun, but the actor's loadout is indexed by the base name.
                        if(explicitItem.EndsWith("^1",StringComparison.Ordinal))
                        {
                            explicitItem=explicitItem.Substring(0,explicitItem.Length-2);
                            upgradedWeapon=explicitItem;
                        }
                        chosen=rule.variants.SingleOrDefault(v=>v.cid==cid)?.weapons.SingleOrDefault(w=>w.weapon==explicitItem)?.actorType;
                        reason="Явное снаряжение "+explicitItem;
                        if(authored && chosen==null && !unarmedZebra)
                        {
                            var matching=rule.variants.SelectMany(v=>v.weapons).Where(w=>w.weapon==explicitItem)
                                .Select(w=>w.actorType).Distinct().ToArray();
                            if(matching.Length==1)chosen=matching[0];
                            else chosen=CreatureCatalog.SelectVariant(rule,cid,root.Prepared.Difficulty(placement.Room.Cell.Floor),
                                FactoryRandomEncounters.VariantRandom(root,localId),out reason,null);
                            Debug.LogWarning($"Кампания {placement.Id}: нет пары {id}/{cid} и {explicitItem}, выбран {chosen}. {reason}");
                        }
                    }
                    else if(!string.IsNullOrEmpty(rule.variantRule))
                        chosen=CreatureCatalog.SelectVariant(rule,cid,root.Prepared.Difficulty(placement.Room.Cell.Floor),
                            FactoryRandomEncounters.VariantRandom(root,localId),out reason,null);
                    else if(id=="scorp3" && cid==1)chosen=rule.actorTypes.Single(t=>t==id);
                    else if(id=="roller" && cid is 1 or 2)chosen=rule.actorTypes.Single(t=>t==(cid==1?id:id+cid));
                    else if(id is "bossencl" or "dron" or "fish")chosen=rule.actorTypes.SingleOrDefault(t=>t==id+cid);
                    else if(id=="scorp" || id=="bloat" || id=="ant" || id=="alicorn")
                        chosen=rule.actorTypes.SingleOrDefault(t=>catalog.Require(t).sourceId==id+cid);
                    else if(concealed || id=="turret" || id=="armturret" || id=="landturret" || id=="wturret" || id=="cturret" || id=="bossturret")
                        chosen=rule.actorTypes.SingleOrDefault(t=>t.EndsWith("-"+cid,StringComparison.Ordinal));
                    else chosen=null;
                    if(chosen==null)
                    {
                        Debug.LogWarning($"Испытание {placement.Id}: отсутствует вариант {id}/{cid}. {reason}");
                        continue;
                    }
                    creature=catalog.Require(chosen);
                    if(!string.IsNullOrEmpty(rule.variantRule))key=PlacementKey(creature);
                    if(id=="scorp3" && cid==1)key="campaign:scorp3";
                    if(cid>3 && id is "armturret" or "turret")key=AuthoredTurret;
                }
                else if(id=="fish" && root.Prepared.Level=="minst")creature=catalog.Require("fish3");
                else if(string.IsNullOrEmpty(rule.variantRule)) creature=catalog.Require(catalog.ChooseStableVariant(rule,root.Prepared.Difficulty(placement.Room.Cell.Floor),hash));
                else
                {
                    string chosen=CreatureCatalog.ChooseVariant(rule,root.Prepared.Difficulty(placement.Room.Cell.Floor),FactoryRandomEncounters.VariantRandom(root,localId),out string reason,root.Prepared.Profile,zombieBiome);
                    if(chosen==null) {string gap=$"{id}: {reason}";gaps[gap]=gaps.TryGetValue(gap,out int seen)?seen+1:1;continue;}
                    creature=catalog.Require(chosen);key=PlacementKey(creature);
                }
                if(!trial && creature.family!=NpcCreatureBehaviours.Structure && root.Prepared.Profile.DropsPlaced(creature.family,FactoryRandomEncounters.VariantRandom(root,localId+":profile")))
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
                if(placement.Id==CampaignFinal.ShipId)
                {
                    // Точка регистрации в комнате. После назначения владельца корабль начинает заход с востока.
                    node.transform.localPosition=root.Offset(placement.Room)+new Vector2(19.2f,6f);
                }
                int facing=creature.family is NpcCreatureBehaviours.Structure or NpcCreatureBehaviours.Nest || (hash&1)==0?1:-1;
                if(parameters.TryGetValue("turn",out var turn))
                    facing=turn=="1"?1:turn=="-1"?-1:throw new FormatException($"Существо {placement.Id}: turn={turn}.");
                if(creature.actorType=="bossalicorn")
                {
                    if(placement.Room.Template.Width!=48 || placement.Room.Template.Height!=25 || placement.Room.Cell.Mirror)
                        throw new FormatException("Неизвестная арена Супер-Аликорна "+placement.Id);
                    root.Prepared.Physics.alicornArena=root.Offset(placement.Room);
                }
                if(creature.family==NpcCreatureBehaviours.Ultra)
                {
                    if(placement.Room.Template.Width!=48 || placement.Room.Template.Height!=25 || placement.Room.Cell.Mirror)
                        throw new FormatException("Неизвестная арена Ультра-стража "+placement.Id);
                    (root.Prepared.Physics.ultraArenas??=new Dictionary<string,Vector2>()).Add(placement.Id,root.Offset(placement.Room));
                }
                NpcOrders orders=id=="bossturret"?NpcOrders.IgnoreFootsteps:NpcOrders.None;
                // Unit.postDie. Это уже погибшие при входе, без события убийства и новой добычи.
                if(authored && parameters.TryGetValue("die",out var die) && die=="1")
                    orders|=NpcOrders.PreplacedBody;
                bool campGuard=root.Prepared.Level=="src" && (id is "ranger" or "wturret");
                bool surfaceGuard=root.Prepared.Level=="pis" && id=="ranger" && parameters.ContainsKey("fraction");
                if(campGuard || canterGuard || surfaceGuard || prisoner || EnclavePostState.Sentry(placement.Id))
                {
                    if(!parameters.TryGetValue("fraction",out var side) || side!="100")
                        throw new FormatException($"У охраны {placement.Id} не задана фракция игрока, fraction={side}.");
                    orders|=NpcOrders.PlayerFaction;
                }
                if(trial || authored)
                {
                    if(parameters.TryGetValue("observ",out string observation))
                    {
                        if(!float.TryParse(observation,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,
                            out float offset) || !float.IsFinite(offset))
                            throw new FormatException($"Неверная наблюдательность {placement.Id}: {observation}.");
                        (root.Prepared.Physics.observationOffsets??=new Dictionary<string,float>(StringComparer.Ordinal)).Add(placement.Id,offset);
                    }
                    bool stationary=parameters.TryGetValue("ai",out var ai) && (ai is "quiet" or "stay") &&
                        (NpcCreatureBehaviours.UsesRaiderBrain(creature.family) || creature.family==NpcCreatureBehaviours.Necros || id=="alicorn");
                    if(creature.family==NpcCreatureBehaviours.Raider)
                    {
                        if(ai=="sniper")orders|=NpcOrders.Sniper;
                        if(parameters.ContainsKey("nodrop"))orders|=NpcOrders.KeepWeapon;
                    }
                    bool workshopGuard=WorkshopSignals.Guard(placement);
                    if((workshopGuard || creature.family==NpcCreatureBehaviours.Raider) &&
                        parameters.TryGetValue("ear",out var ear) && ear=="0")orders|=NpcOrders.IgnoreFootsteps;
                    if(stationary && ai=="quiet")orders|=NpcOrders.Quiet;
                    if(stationary)
                        (root.Prepared.Physics.stationaryWhenCalm??=new HashSet<string>(StringComparer.Ordinal)).Add(placement.Id);
                    // Unit.as checks presence of the attribute, independently of the patrol mode.
                    if(parameters.ContainsKey("unres"))
                        (root.Prepared.Physics.ignoresBroadcast??=new HashSet<string>(StringComparer.Ordinal)).Add(placement.Id);
                    if(concealed)
                        (root.Prepared.Physics.concealedSight??=new Dictionary<string,float>(StringComparer.Ordinal))
                            .Add(guard?placement.Id+":guard":placement.Id,id=="hturret"?.35f:0f);
                    bool rubanok=creature.sourceId=="slaver2" && parameters.TryGetValue("weap",out var gun) && gun=="wquest1";
                    if(rubanok && (!stationary || !parameters.TryGetValue("name",out var title) || title!="rubanok" ||
                        !parameters.TryGetValue("ear",out var hearing) || hearing!="0.3"))
                        throw new FormatException("Не совпадают условия появления Рубанка "+placement.Id);
                    bool colonel=placement.Id==CampaignEnclave.Colonel;
                    if(colonel && (id!="encl" || !stationary || !parameters.TryGetValue("trig",out var flag) || flag!="colonel_show" ||
                        !parameters.TryGetValue("scr",out var script) || script!="commStory3" ||
                        !parameters.TryGetValue("name",out var name) || name!="colonel" ||
                        !parameters.TryGetValue("stay",out var fixedPosition) || fixedPosition!="1" ||
                        !parameters.TryGetValue("noagro",out var passive) || passive!="1"))
                        throw new FormatException("Не совпадают условия появления полковника "+placement.Id);
                    string actorId=guard?placement.Id+":guard":placement.Id;
                    bool special=parameters.TryGetValue("hero",out var hero);
                    if(special)
                    {
                        if(hero is not ("1" or "2" or "3" or "4"))
                            throw new FormatException($"Неизвестный ранг {hero} в точке {actorId}.");
                        root.OpponentRanks.Add(actorId,hero[0]-'0');
                    }
                    if(parameters.TryGetValue("name",out var unique))
                    {
                        if(string.IsNullOrWhiteSpace(unique))throw new FormatException("Пустое имя NPC "+placement.Id);
                        root.OpponentNames.Add(actorId,($"unit:{unique}[0]/n[0]",special));
                    }
                    var extra=parameters.Keys.Where(k=>k!="name" && !((orders & NpcOrders.PreplacedBody)!=0 && k=="die") &&
                        !((orders & NpcOrders.PlayerFaction)!=0 && k=="fraction") &&
                        !(k is "hpmult" or "multhp") && !((orders & NpcOrders.Sniper)!=0 && k=="ai") &&
                        !((orders & NpcOrders.KeepWeapon)!=0 && k=="nodrop") &&
                        !((orders & NpcOrders.IgnoreFootsteps)!=0 && k=="ear") &&
                        !(k=="emit" && root.Prepared.Trial?.id==GriffonSupport.Trial && id=="merc") && !(rubanok && k=="ear") && !(colonel && k is "trig" or "scr" or "noagro" or "stay") && !(id=="alicorn" && (root.Prepared.Level=="mtn" || root.Prepared.Trial?.id=="talisman") && k is "pole" or "allid" or "dis") && !(creature.family==NpcCreatureBehaviours.Structure && k=="scr") && k!="observ" && !(k=="vis" && (wallFacing || id=="cturret" && parameters[k]=="down")) && !(concealed && (k is "multhp" or "allid")) && !(guard && k=="res") && k!="unres" && !(stationary && k=="ai") && k!="qid" && k!="turn" && k!="dig" && k!="tr" && k!="hero" && !(k=="weap" && parameters.ContainsKey("tr")));
                    bool wakeScript=root.Prepared.Physics.wakeAfterDefeat?.Values.Contains(placement.Id)==true;
                    if((root.Prepared.Level=="begin" || trial) && DefeatUnlock(placement,out string unlockTarget))
                        root.DefeatUnlocks.Add(placement.Id,root.Prepared.Level+":"+unlockTarget);
                    bool defeatScript=root.DefeatUnlocks.ContainsKey(placement.Id) ||
                        root.Prepared.Level=="mbase" && placement.Source.Type==DroneEncounter.Source ||
                        BunkerEncounter.Guard(placement);
                    if(extra.Any() || placement.Source.Links.Count>0 && !defeatScript || placement.Source.Extra!=null && !wallFacing && !workshopGuard && !wakeScript && !SurfaceDialogue(placement))
                        Debug.LogWarning($"Испытание {placement.Id}: дополнительные свойства NPC пока не применены ({string.Join(",",extra)}), связей {placement.Source.Links.Count}.");
                }
                var marker=node.AddComponent<RoomActorPlacement>();marker.Configure(localId,creature.actorType,facing,false,null);marker.SetSpawn(creature.spawn);
                marker.orders=orders;
                if(slimeVariant=="12")marker.SetConcealedSlime();
                marker.upgradedWeapon=upgradedWeapon;
                if(prisoner)
                {
                    if(!parameters.TryGetValue("hpmult",out var health) || health!="0.1")
                        throw new FormatException($"Изменились параметры пленной зебры {placement.Id}, hpmult={health}.");
                }
                if(surfaceGuard)
                {
                    if(!parameters.TryGetValue("hpmult",out var health) || health!="20" || (orders & NpcOrders.Sniper)==0)
                        throw new FormatException($"Изменились параметры снайпера у Стойла Пи {placement.Id}, hpmult={health}.");
                }
                // Unit reads hpmult first, then multhp overrides it. The rank stacks on that baseline.
                if(parameters.TryGetValue("multhp",out var multiplier) || parameters.TryGetValue("hpmult",out multiplier))
                {
                    if(!float.TryParse(multiplier,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,
                        out float factor) || !float.IsFinite(factor) || factor<=0)
                        throw new FormatException($"Неверный множитель здоровья {placement.Id}: {multiplier}.");
                    marker.healthMultiplier=factor;
                }
                if((trial || authored) && placement.Source.Items.Count>0)
                {
                    var exported=ExportedContentCatalog.Load();
                    // The named commander's equipped LMG is also listed as guaranteed loot.
                    marker.placedItems=placement.Source.Items.Where(item=>!cold || !item.TryGetValue("id",out var loot) || loot!="lmg^1").Select((item,index)=>
                    {
                        if(item.Keys.Any(k=>k is not ("id" or "imp" or "kol")) ||
                            item.TryGetValue("imp",out var flag) && flag!="1" ||
                            item.TryGetValue("kol",out var count) && count!="1" ||
                            !item.TryGetValue("id",out string itemId) || !exported.TryItem("item:"+itemId,out _))
                            throw new FormatException($"Испытание {placement.Id}: неизвестное вложение NPC №{index}.");
                        return new ContainerLootEntry {id="placed-"+index,definition="item:"+itemId,minimum=1,maximum=1};
                    }).ToArray();
                }
                PowerArmorLoot.Configure(root,marker,creature,localId,placement.Room.Cell.Floor);
                // UnitZombie: a digger buries itself where the level creates it (the template places it on its floor).
                if(creature.family==NpcCreatureBehaviours.Zombie)
                    marker.SetBuried(buriedPlacement || ((trial || zombieBiome!=0) && parameters.TryGetValue("dig",out var dig)?dig!="0":RandomEncounterRules.ZombieDigs(root.Prepared.Difficulty(placement.Room.Cell.Floor),FactoryRandomEncounters.VariantRandom(root,localId+":dig"))));
                if(campGuard)key=CampGuard;
                if(canterGuard)key=CanterGuard;
                // The original scorpion is already in saves with the v2 placement.
                if(garage && id is "ant" or "ranger" or "protect")key=GarageEncounter;
                if(buriedPlacement)key="plant:buried-zombie";
                if(guard)key="laser:guard";
                else root.HideObjectArtwork(placement);
                // The previous installer skipped these explicit training placements entirely.
                if(training && (parameters.ContainsKey("observ") || parameters.ContainsKey("multhp") ||
                    id=="raider" && parameters.ContainsKey("tr")))key="training:placed";
                else if(authoredFacing && id!="cturret" && creature.family!=NpcCreatureBehaviours.Alicorn)key=WorldFactories.IsRegion(root.Prepared.Level)?RegionalFacing:FactoryFacing;
                // Art already placed its ant nests with v14. Enable their behaviour without respawning them.
                if(mainNest && id=="eant" && root.Prepared.Level!="art")key=AntNest;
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
                    string chosen=CreatureCatalog.ChooseVariant(variantRule,encounter.Danger,FactoryRandomEncounters.VariantRandom(root,encounter.LocalId),out variantGap,root.Prepared.Profile,zombieBiome);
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
                if(encounter.Unit is "dron" or "roller" or "fish")
                {
                    if(!rule.actorTypes.Contains(encounter.Variant))throw new FormatException("Неизвестный вариант "+encounter.Unit+" / "+encounter.Variant+" в "+localId);
                    chosenVariant=catalog.Require(encounter.Variant);
                }
                var creature=chosenVariant??catalog.Require(catalog.ChooseStableVariant(rule,encounter.Danger,hash));
                int facing=(hash&1)==0?1:-1;
                if(encounter.Point.Source.Params.TryGetValue("turn",out var direction))
                    facing=(direction=="-1"?-1:1)*(encounter.Point.Room.Cell.Mirror?-1:1);
                var marker=node.AddComponent<RoomActorPlacement>();marker.Configure(localId,creature.actorType,facing,false,null);marker.SetSpawn(creature.spawn);
                PowerArmorLoot.Configure(root,marker,creature,localId,encounter.Point.Room.Cell.Floor);
                if(concealed)marker.SetConcealedSlime();
                if(creature.family==NpcCreatureBehaviours.Zombie)
                    marker.SetBuried(buriedZombie || RandomEncounterRules.ZombieDigs(encounter.Danger,FactoryRandomEncounters.VariantRandom(root,localId+":dig")));
                if(!added.TryGetValue(key,out var ids)) added.Add(key,ids=new List<string>());
                ids.Add(localId);
                count++;random++;
            }
            if(added.TryGetValue(TransmitterPlacement.PatchKey,out var devices))count+=devices.Count;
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
