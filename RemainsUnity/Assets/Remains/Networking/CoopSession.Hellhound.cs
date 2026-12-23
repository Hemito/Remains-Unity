using System;
using Mirror;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Networking
{
    internal struct NpcTerrainContactMessage : NetworkMessage
    {
        public string world,branch,level,actor,token;
        public int generation,life;
        public Vector2 feet,speed;
    }

    public sealed partial class CoopSession
    {
        internal void ReportTerrainContact(ActorState actor,Vector2 feet,Vector2 speed)
        {
            if(World==null || actor.owner!=LocalOwner)return;
            SendToServer(new NpcTerrainContactMessage {world=World.worldId,branch=World.branchId,level=actor.level,
                actor=actor.id,generation=actor.generation,life=actor.lifecycleSequence,feet=feet,speed=speed,
                token=Guid.NewGuid().ToString("N")});
        }

        void ReceiveTerrainContact(NetworkConnectionToClient connection,NpcTerrainContactMessage hit)
        {
            if(ResolveTerrainContact(ServerWorld,ConnectedActor(connection),hit,Pause.IsServerPaused,CurrentServerInteractionRoom))
                CommitWorldAtFrameEnd();
        }

        // The owner supplies a contact, never a block ID or a damage value. Each
        // touched block/door deduplicates the same attack in its durable journal.
        internal static bool ResolveTerrainContact(WorldState world,ActorState player,NpcTerrainContactMessage hit,
            Func<string,bool> paused,Func<string,RoomLayout> geometry)
        {
            if(world==null || hit.world!=world.worldId || hit.branch!=world.branchId ||
                !Guid.TryParseExact(hit.token,"N",out _) || string.IsNullOrEmpty(hit.actor) ||
                player is not {player:true,connected:true} || player.level!=hit.level || string.IsNullOrEmpty(player.owner) ||
                !float.IsFinite(hit.feet.x) || !float.IsFinite(hit.feet.y) ||
                !float.IsFinite(hit.speed.x) || !float.IsFinite(hit.speed.y))return false;
            var actor=world.Find(hit.actor);
            if(actor==null || actor.player || actor.owner!=player.owner || actor.level!=hit.level ||
                actor.generation!=hit.generation || actor.lifecycleSequence!=hit.life || actor.down || actor.health<=0 ||
                ActorHoldRules.Active(actor) || actor.stunRemaining>0 || paused(hit.level))return false;
            var type=ActorTypes.Get(actor.actorType);
            bool hound=type.behavior==NpcCreatureBehaviours.Hellhound;
            if(!hound && actor.actorType!="zombie5")return false;
            float allowance=.1f+(hound?type.motion.runSpeed:type.raider.RunSpeed)*.25f;
            if((hit.feet-actor.Position).sqrMagnitude>allowance*allowance)return false;
            float force=hound?HellhoundImpact.Force(actor,string.IsNullOrEmpty(actor.target)?null:world.Find(actor.target),hit.feet.y):
                ZombieQuake.Force(actor,hit.speed.y);
            if(force<=0)return false;
            var room=geometry(hit.level);
            return room!=null && room.id==hit.level && NpcTerrainImpact.Apply(world,room,Anatomy.Movement(actor),
                hit.feet,hit.speed,force,(hound?"hound:":"soldier:")+hit.token);
        }
    }
}
