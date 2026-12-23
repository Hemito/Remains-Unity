using UnityEngine;

namespace Remains.Domain
{
    // UnitPlayer.ratOn/ratOff. Keep the character's identity and inventory while its shape changes.
    internal static class RatForm
    {
        public const string Item="item:potion_rat", Effect="potion_rat";
        public static readonly MovementHull Hull=new() {width=30f/50,height=17f/50};
        private static readonly float[] shifts={0,15f/50,-15f/50};
        public static Stimulants.Active Dose(ActorState actor)=>actor is {player:true}
            ? actor.progression?.stimulants?.effects.Find(e=>e.id==Effect):null;
        public static bool Active(ActorState actor)=>Dose(actor)!=null;

        public static string Pose(ActorState actor)=>actor.down?"down":Mathf.Abs(actor.vy)>.1f?"jump":
            Mathf.Abs(actor.vx)>.1f?actor.pose=="run"?"run":"walk":"idle";

        public static void Begin(ActorState actor)
        {
            actor.climbing=actor.crouched=actor.spendingMovementMana=actor.heldItemPoseValid=false;
            actor.jumpSupportRemaining=0;
            actor.lifecycleSequence++;
            PlayerRadiation.Cure(actor,-5);
        }

        public static bool TryReturn(ActorState actor,RoomLayout room)
        {
            var dose=Dose(actor);
            if(dose==null || room==null || actor.level!=room.id)return false;
            var body=Anatomy.Movement(actor.anatomy);
            foreach(float shift in shifts)
            {
                var feet=actor.Position+new Vector2(shift,0);
                if(feet.x-body.width*.5f<room.left || feet.x+body.width*.5f>room.right ||
                    feet.y<room.bottom || feet.y+body.height>room.top || !ActorTerrainMotion.IsClear(room,body,feet))continue;
                actor.Position=feet;
                actor.progression.stimulants.effects.Remove(dose);
                actor.lifecycleSequence++;
                return true;
            }
            return false;
        }
    }
}
