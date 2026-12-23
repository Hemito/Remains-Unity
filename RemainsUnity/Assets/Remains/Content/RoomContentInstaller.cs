using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Domain;
using Remains.Diagnostics;

namespace Remains.Content
{
    // Content installation is an explicit loading operation, never a per-frame rebuild.
    public sealed class RoomContentBatch
    {
        public DoorLayout doors;
        public PhysicalLayout physical;
        public NpcLayout npcs;
        public MechanismLayout mechanisms;
        public MineLayout mines;
        public HazardLayout hazards;
        public WallBlockLayout wallBlocks;
        public TravelPoint[] travelPoints;
        internal IReadOnlyList<TravelPoint> lifts;
        internal Dictionary<string,int> spawnBands;
        public RoomTrial trial;
        public HashSet<string> trialHeroes;
        public static RoomContentBatch Read(RoomAuthoring room,string level)
        {
            var root=room.GetComponent<FactoryLevelRoot>();
            var trial=root?.Prepared?.Trial;
            var batch=new RoomContentBatch
            {
                doors=RoomDoorContent.Read(room,level),physical=RoomPhysicalContent.Read(room,level),npcs=RoomNpcContent.Read(room,level),
                travelPoints=room.TravelPoints(level),mechanisms=RoomMechanismContent.Read(room,level),
                mines=RoomMineContent.Read(room,level),hazards=RoomHazardContent.Read(room,level),
                wallBlocks=WallBlockLayout.Read(room,level),
                trial=trial,
                trialHeroes=trial==null && WorldFactories.BaseRegion(WorldFactories.ParentLevel(level)) is not ("nio" or "raiders" or "core" or "bunker")?null:new HashSet<string>(root.Objects
                    .Where(p=>p.Source.Params.TryGetValue("hero",out var hero) && hero=="1").Select(p=>p.Id),StringComparer.Ordinal)
            };
            if(root!=null && root.Lifts.Count>0)
            {
                batch.lifts=root.Lifts;
                var npcIds=new HashSet<string>(batch.npcs.actors.Select(actor=>actor.id),StringComparer.Ordinal);
                batch.spawnBands=root.Objects.Where(o=>npcIds.Contains(o.Id)).ToDictionary(o=>o.Id,o=>o.Room.Cell.Band,StringComparer.Ordinal);
            }
            if(level=="mtn" || trial?.id=="talisman")AlicornFields.Configure(root,batch);
            if(level=="comm" && batch.npcs!=null)
            {
                var colonel=batch.npcs.actors.Single(n=>n.id==CampaignEnclave.Colonel);
                (colonel.creature??=new NpcCreatureState()).dormantUntil=CampaignEnclave.Show;
            }
            if(level=="begin")
            {
                var door=batch.doors.doors.Single(d=>d.id==CampaignProgress.TutorialDoor);
                door.campaignKey="begDoor";
                door.switchLocked=true;
            }
            if(level=="core" && batch.doors!=null)
            {
                var field=batch.doors.doors.Single(d=>d.id==CampaignProgress.CogitatorField);
                field.integrity=null;
                field.interactive=false;
                field.switchLocked=true;
            }
            if(batch.doors!=null && (level==EnclaveBattle.Arena || WorldFactories.BaseRegion(WorldFactories.ParentLevel(level)) is "nio" or "bunker" or "hql" or "core" or "mtn" or "minst" or "encl" or "comm" or "art" or "pi_atk" or "thunder"))
            {
                var byId=batch.doors.doors.ToDictionary(door=>door.id,StringComparer.Ordinal);
                foreach(var point in root.Objects)
                {
                    if(!byId.TryGetValue(point.Id,out var door))continue;
                    if(point.Source.Params.ContainsKey("indestruct"))door.integrity=null;
                    if(FactoryMechanismAdapter.ButtonField(point) || EnclaveBattle.Hangar(level) && EnclaveEncounter.Cover(point))door.interactive=false;
                    if(level==CampaignFinal.Reactor && point.Source.Id is "th1" or "th2" ||
                        level=="pi_atk" && point.Source.Id=="piF2")
                    {
                        door.interactive=false;
                        door.integrity=null;
                        door.campaignKey=point.Source.Id;
                    }
                    if(FactoryMechanismAdapter.ArtilleryField(point))
                    {
                        door.interactive=false;
                        door.campaignKey="fortRocks2";
                    }
                    if(point.Source.Type=="remains:obj:door3" && point.Source.Params.TryGetValue("locktip",out var lockType) &&
                        lockType=="0" && point.Source.Params.ContainsKey("allid"))door.switchLocked=true;
                    if(point.Source.Params.TryGetValue("key",out var key) && CampaignKeys.Door(level,key))
                    {
                        door.campaignKey=key;
                        door.switchLocked=CampaignKeys.Locked(point,root.Prepared.Grid.Layout.Seed);
                    }
                }
            }
            if(trial!=null || root!=null && (WorldFactories.ParentLevel(level)=="workshop" ||
                WorldFactories.IsExitRoom(level) && WorldFactories.BaseRegion(WorldFactories.ParentLevel(level))==WorldFactories.Stable))
                TrialSwitchLayout.Doors(root,batch.doors,batch.mechanisms);
            return batch;
        }
    }
    public static class RoomContentInstaller
    {
        private static bool NeedsAppend(WorldState world,RoomContentBatch batch)=>batch!=null &&
            (DoorContentInstaller.NeedsInstall(world,batch.doors) || PhysicalContentInstaller.NeedsInstall(world,batch.physical) ||
             NpcContentInstaller.NeedsInstall(world,batch.npcs) || MechanismContentInstaller.NeedsInstall(world,batch.mechanisms) ||
             MineContentInstaller.NeedsInstall(world,batch.mines) || HazardContentInstaller.NeedsInstall(world,batch.hazards) ||
             FactoryContainerLoot.NeedsTabletops(world,batch.physical) || batch.wallBlocks?.NeedsInstall(world)==true);
        private static string Level(RoomContentBatch batch)=>batch.physical?.level??batch.npcs?.level??batch.doors?.level??batch.mechanisms?.level??batch.mines?.level??batch.hazards?.level??batch.wallBlocks?.Level;
        public static bool NeedsInstall(WorldState world,RoomContentBatch batch)=>batch!=null &&
            (NeedsAppend(world,batch) || FactoryLifts.Needed(world,batch) || TrialInstallation.NeedsInstall(world,Level(batch),batch.trial) || FactoryEnemyScalingContent.NeedsApply(world,batch) || CreatureLootUpgrade.NeedsApply(world,batch.npcs) ||
                DroppedItemShapeUpgrade.NeedsApply(world,Level(batch)) || FactoryContainerLoot.NeedsMetal(world,batch.physical));
        public static bool Apply(WorldState world,RoomContentBatch batch)
        {
            if(world==null || batch==null) throw new InvalidOperationException("Нет мира или набора содержимого комнаты.");
            var patches=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);string level=null;
            void Check(string patch,string nextLevel)
            {
                if(string.IsNullOrWhiteSpace(patch) || string.IsNullOrWhiteSpace(nextLevel) || !patches.Add(patch) || level!=null && level!=nextLevel)
                    throw new InvalidOperationException("Набор комнаты содержит повтор версии или разные уровни: "+patch);
                level=nextLevel;
            }
            if(batch.doors!=null) Check(batch.doors.patch,batch.doors.level);
            if(batch.physical!=null) Check(batch.physical.patch,batch.physical.level);
            if(batch.npcs!=null) Check(batch.npcs.patch,batch.npcs.level);
            if(batch.mechanisms!=null) Check(batch.mechanisms.patch,batch.mechanisms.level);
            if(batch.mines!=null) Check(batch.mines.patch,batch.mines.level);
            if(batch.hazards!=null) Check(batch.hazards.patch,batch.hazards.level);
            if(batch.wallBlocks!=null) Check(batch.wallBlocks.Patch,batch.wallBlocks.Level);
            if(!NeedsInstall(world,batch)) return false;
            if(!NeedsAppend(world,batch))
            {
                var existingTrial=TrialInstallation.Prepare(world,level,batch.trial);
                var scaling=FactoryEnemyScalingContent.Prepare(world,batch);
                var loot=CreatureLootUpgrade.Prepare(world,batch.npcs);
                var shapes=DroppedItemShapeUpgrade.Prepare(world,level);
                bool changed=scaling.Apply(world);
                changed|=loot?.Apply(world)??false;changed|=shapes?.Apply(world)??false;
                changed|=FactoryContainerLoot.InstallMetal(world,batch.physical);
                changed|=FactoryLifts.Install(world,batch);
                changed|=TrialInstallation.Install(world,level,batch.trial,existingTrial);return changed;
            }
            // Validate the whole batch on a detached world before touching any live objects.
            // Individual installers are the sole rule source, have no callbacks and perform no I/O.
            var publication=RoomContentPublication.Capture(world,level);
            using(TransitionTiming.Measure("content.stage-validation",level)) Install(publication.Staged,batch);
            var newTrial=TrialInstallation.Prepare(publication.Staged,level,batch.trial);
            var scaleUpgrade=FactoryEnemyScalingContent.Prepare(publication.Staged,batch);
            var lootUpgrade=CreatureLootUpgrade.Prepare(publication.Staged,batch.npcs);
            var shapeUpgrade=DroppedItemShapeUpgrade.Prepare(publication.Staged,level);
            using(TransitionTiming.Measure("content.stage-append-validation",level)) publication.Prepare();
            bool restoreGallery=batch.trial?.id=="buttons1" && DoorContentInstaller.NeedsInstall(world,batch.doors)
                && world.trials?.ContainsKey(level)==true && !world.doors.Exists(d=>d.level==level && d.definition=="window2");
            // Preserve references held by movement, travel and ownership consumers.
            using(TransitionTiming.Measure("content.publish",level)) publication.Publish(world);
            scaleUpgrade.Apply(world);lootUpgrade?.Apply(world);shapeUpgrade?.Apply(world);
            FactoryContainerLoot.InstallMetal(world,batch.physical);
            FactoryLifts.Install(world,batch);
            TrialInstallation.Install(world,level,batch.trial,newTrial);
            // Earlier saves installed the six timed doors as ordinary doors. Keep damage and positions.
            if(level==EnclaveEncounter.Level && batch.doors!=null)
                foreach(var authored in batch.doors.doors)
                    if(!authored.interactive && world.FindDoor(authored.id) is {interactive:true} door)
                    {
                        door.interactive=false;
                        door.revision++;
                        WorldChanges.Mark(world,door);
                    }
            if(level==CampaignCaptives.Level && world.campaign?.raiderKey==true)CampaignKeys.UnlockRaidersCase(world);
            if(level=="comm" && CampaignKeys.EnclaveAccess(world))CampaignKeys.UnlockDepot(world);
            if(restoreGallery)TrialInstallation.RestoreGalleryPlayers(world,level);
            return true;
        }
        private static void Install(WorldState world,RoomContentBatch batch)
        {
            if(batch.doors!=null) using(TransitionTiming.Measure("content.doors",batch.doors.level)) DoorContentInstaller.Apply(world,batch.doors);
            if(batch.physical!=null) using(TransitionTiming.Measure("content.physical",batch.physical.level))
            {
                PhysicalContentInstaller.Apply(world,batch.physical);
                FactoryContainerLoot.InstallTabletops(world,batch.physical);
            }
            if(batch.npcs!=null) using(TransitionTiming.Measure("content.npcs",batch.npcs.level)) NpcContentInstaller.Apply(world,batch.npcs);
            if(batch.mechanisms!=null) using(TransitionTiming.Measure("content.mechanisms",batch.mechanisms.level)) MechanismContentInstaller.Apply(world,batch.mechanisms);
            if(batch.mines!=null) using(TransitionTiming.Measure("content.mines",batch.mines.level)) MineContentInstaller.Apply(world,batch.mines);
            if(batch.hazards!=null) using(TransitionTiming.Measure("content.hazards",batch.hazards.level)) HazardContentInstaller.Apply(world,batch.hazards);
            batch.wallBlocks?.Install(world);
        }
    }
}
