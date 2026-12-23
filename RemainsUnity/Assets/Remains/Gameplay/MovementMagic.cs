using Remains.Domain;
using Remains.Content;
using UnityEngine;

namespace Remains.Gameplay
{
    // Actor-owner movement, same replication boundary as dash and double jump.
    public sealed class MovementMagic
    {
        private float charge;
        private string caster;
        private long generation;
        private int lifecycle;

        public bool Teleport(ActorState actor,RoomLayout room,Vector2? cursor,bool held,float dt)
        {
            actor.teleportCooldown=Mathf.Max(0,actor.teleportCooldown-dt);
            if(caster!=actor.id || generation!=actor.generation || lifecycle!=actor.lifecycleSequence)
            {
                charge=0; caster=actor.id;generation=actor.generation;lifecycle=actor.lifecycleSequence;
            }
            if(!cursor.HasValue || !actor.player || actor.down || actor.health<=0 || actor.teleportCooldown>0 ||
                actor.progression==null || ProgressionCatalog.MagicBlockedByTrauma(actor.progression) || !actor.progression.perks.TryGetValue("spell_port",out int rank) ||
                rank<1 || room.IsSpatialMagicDisabledAt(actor.Position))
            {charge=0;return false;}
            if(held) {charge+=dt;return false;}
            bool ready=charge+1e-6f>=25f/30f;
            charge=0;
            if(!ready) return false;
            var target=cursor.Value;
            var body=Anatomy.Movement(actor.anatomy);
            var feet=target-Vector2.up*(body.height*.5f);
            float cost=95*ProgressionCatalog.Original.HeadTraumaManaMultiplier(actor.progression);
            if(!float.IsFinite(feet.x) || !float.IsFinite(feet.y) || feet.x<room.left+body.width*.5f ||
                feet.x>room.right-body.width*.5f || feet.y<room.bottom || feet.y+body.height>room.top ||
                actor.mana<cost || room.IsSpatialMagicDisabledAt(feet) ||
                !TeleportSight.Clear(room,actor,target) ||
                !ActorTerrainMotion.IsClear(room,body,feet)) return false;
            actor.mana-=cost;
            ManaHealth.OwnerSpend(actor,25*ProgressionCatalog.Original.HeadTraumaManaMultiplier(actor.progression));
            actor.teleportCooldown=ProgressionCatalog.Original.TeleportDelay(actor.progression);
            actor.Position=feet;
            actor.vx=actor.vy=actor.jumpSupportRemaining=0;
            return true;
        }

        public static int HoverRank(ActorState actor,RoomLayout room)
        {
            if(!actor.player || actor.down || actor.health<=0 || actor.progression==null || ProgressionCatalog.MagicBlockedByTrauma(actor.progression) ||
                !actor.progression.perks.TryGetValue("selflevit",out int rank) || rank<1 ||
                room.IsLevitationDisabledAt(actor.Position)) return 0;
            return rank;
        }
        public static bool CanCounterPull(ActorState actor,RoomLayout room)=>
            actor is {player:true,connected:true,stunRemaining:<=0,mana:>0} &&
            !RatForm.Active(actor) && HoverRank(actor,room)>0 &&
            room.WaterAt(actor.Position,Anatomy.Movement(actor).height)!=WaterDepth.Swimming;

        public static bool Hover(ActorState actor,RoomLayout room,float vertical,float dt)
        {
            int rank=HoverRank(actor,room);
            if(rank==0)return false;
            float cost=(rank==1?5:1)*(vertical>.1f?5:1)*dt*3*
                ProgressionCatalog.Original.HeadTraumaManaMultiplier(actor.progression);
            if(actor.mana<cost) return false;
            actor.mana-=cost;
            ManaHealth.OwnerSpend(actor,cost*.2f);
            actor.vy=Mathf.Clamp(vertical,-1,1)*3;
            actor.spendingMovementMana=true;
            return true;
        }
    }
}
