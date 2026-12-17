using System.Linq;
using Remains.Domain;

namespace Remains.Content
{
    // Check an arrival before the host commits content or consumes a deferred restoration.
    public static class TravelLanding
    {
        public static RoomLayout Preview(WorldState world,string level,RoomLayout source,RoomContentBatch pending=null)
        {
            var preview=new WorldState
            {
                worldId=world.worldId,contentPatches=new(world.contentPatches),
                doors=world.doors.FindAll(d=>d.level==level),
                wallBlocks=world.wallBlocks.FindAll(b=>b.level==level),
                mechanismVersion=world.mechanismVersion,
                mechanismButtons=world.mechanismButtons.FindAll(b=>b.level==level),
                movingPlatforms=world.movingPlatforms.FindAll(p=>p.level==level)
            };
            // The installers append only. Existing states, including destroyed cells, are read-only.
            if(DoorContentInstaller.NeedsInstall(preview,pending?.doors))DoorContentInstaller.Apply(preview,pending.doors);
            pending?.wallBlocks?.Install(preview);
            var time=world.levelTimes.SingleOrDefault(t=>t.level==level);
            if(time==null && preview.movingPlatforms.Exists(p=>!p.removed))
                throw new System.InvalidOperationException("Нет часов для проверки движущихся опор уровня "+level);
            if(MechanismContentInstaller.NeedsInstall(preview,pending?.mechanisms))
                MechanismContentInstaller.Apply(preview,pending.mechanisms);
            var room=new RoomLayout {id=source.id,left=source.left,right=source.right,bottom=source.bottom,top=source.top,
                spawnX=source.spawnX,spawnY=source.spawnY,platforms=source.platforms,ladders=source.ladders,wallBlocks=source.wallBlocks,terrain=source.terrain};
            // The first installation starts the new level's clock at zero (LevelTimeMigration.Prepare).
            StartupRoomPlan.PreparePlacement(preview,level,room,time?.elapsedSeconds??0);
            return room;
        }
    }
}
