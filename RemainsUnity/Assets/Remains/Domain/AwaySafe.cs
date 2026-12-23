using System;
using UnityEngine;

namespace Remains.Domain
{
    // Interact.act consumes scrTouch before testing locks or opening the inventory.
    // The safe is a wall fixture, without a collision body. While in transit it is
    // sealed for all players and can be drawn directly from the saved level clock.
    [Serializable]
    public sealed class AwaySafe
    {
        internal const string Trial="away",Source="awayF1",Plate="awayF2",Dialogue="probAwayDial1";
        internal static string Key(string level)=>level+":0,0:"+Source;
        internal static string Hatch(string level)=>level+":0,0:"+Plate;
        public float drop;
        public int ticks;
        public double? started,releaseAt;

        internal static bool Ready(WorldState world,string level,string id)=>
            id==Key(level) && world.trials!=null && world.trials.TryGetValue(level,out var trial) &&
            trial.id==Trial && !trial.completed && world.campaign?.pending.ContainsKey(level)!=true &&
            WorldProps.Find(world,id) is ContainerState {trialSealed:true,retreat:{started:null}};

        internal static bool Touch(WorldState world,FactoryPanel panel,ActorState actor,RoomLayout room,double now)
        {
            if(panel.kind!=PanelKind.RetreatingSafe || !actor.player || !double.IsFinite(now) ||
                !panel.Available(world,actor,room))return false;
            var box=(ContainerState)WorldProps.Find(world,panel.id);
            box.retreat.started=now;
            world.campaign?.pending.Add(panel.level,Dialogue);
            WorldChanges.Mark(world,box);
            return true;
        }

        internal float Offset(double now)=>started.HasValue?
            drop*Mathf.Clamp01((float)((now-started.Value)*30/ticks)):0;

        internal static bool Step(WorldState world,ContainerState box,double now)
        {
            var motion=box.retreat;
            if(motion?.started is not double start)return false;
            if(!double.IsFinite(start) || motion.ticks<=0 || !float.IsFinite(motion.drop) || motion.drop<=0 ||
                box.movable || box.hasPhysicalBody || !box.trialSealed)
                throw new InvalidOperationException("Некорректное движение сейфа "+box.id);
            var hatch=world.FindDoor(Hatch(box.level))??
                throw new InvalidOperationException("Нет платформы для сейфа "+box.id);
            bool changed=false;
            if(world.campaign?.pending.TryGetValue(box.level,out var dialogue)==true && dialogue==Dialogue)return false;
            // control on (t=3) follows the dialogue, then the script opens the platform.
            if(!motion.releaseAt.HasValue)
            {
                motion.releaseAt=now+3d/30;
                WorldChanges.Mark(world,box);
                return true;
            }
            if(now<motion.releaseAt.Value)return false;
            if(!hatch.open && !hatch.Destroyed)
            {
                TrialSwitch.SetOpen(world,hatch,true,now);
                changed=true;
            }
            if(now<start+motion.ticks/30d)return changed;
            box.y-=motion.drop;
            box.retreat=null;
            box.trialSealed=false;
            WorldChanges.Mark(world,box);
            return true;
        }
    }
}
