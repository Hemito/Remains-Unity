using System;
using System.Collections.Generic;
using Mirror;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Networking
{
    public struct VortexContactMessage : NetworkMessage
    {
        public string world,branch,level,actor,token;
        public int generation,life,side;
        public Vector2 point;
    }

    public sealed partial class CoopSession
    {
        public event Action<VortexContactMessage> VortexContact;
        private readonly HashSet<string> vortexHits=new(StringComparer.Ordinal);
        private readonly Queue<string> recentVortexHits=new();

        public void ReportVortexContact(ActorState actor,Vector2 point,int side)
        {
            if(actor.owner!=LocalOwner || World==null)return;
            SendToServer(new VortexContactMessage {world=World.worldId,branch=World.branchId,level=actor.level,
                actor=actor.id,generation=actor.generation,life=actor.lifecycleSequence,point=point,side=side,
                token=Guid.NewGuid().ToString("N")});
        }

        private void ReceiveVortexContact(NetworkConnectionToClient connection,VortexContactMessage hit)
        {
            if(ServerWorld==null || vortexHits.Contains(hit.token) ||
                !ResolveVortexContact(ServerWorld,ConnectedActor(connection),hit,Pause.IsServerPaused,CurrentServerInteractionRoom,out bool changed))return;
            vortexHits.Add(hit.token);recentVortexHits.Enqueue(hit.token);
            if(recentVortexHits.Count>512)vortexHits.Remove(recentVortexHits.Dequeue());
            if(changed)CommitWorldAtFrameEnd();
            foreach(var peer in NetworkServer.connections.Values)
                if(ConnectedActor(peer)?.level==hit.level)peer.Send(hit);
        }

        public static bool ResolveVortexContact(WorldState world,ActorState player,VortexContactMessage hit,
            Func<string,bool> paused,Func<string,RoomLayout> geometry,out bool changed)
        {
            changed=false;
            if(world==null || hit.world!=world.worldId || hit.branch!=world.branchId || !Guid.TryParseExact(hit.token,"N",out _) ||
                player is not {player:true,connected:true} || player.level!=hit.level || string.IsNullOrEmpty(player.owner) ||
                string.IsNullOrEmpty(hit.actor) || hit.side is not (-1 or 1) || !float.IsFinite(hit.point.x) || !float.IsFinite(hit.point.y))return false;
            var actor=world.Find(hit.actor);
            if(actor==null || actor.player || actor.owner!=player.owner || actor.level!=hit.level || actor.generation!=hit.generation ||
                actor.lifecycleSequence!=hit.life || actor.down || actor.health<=0 || ActorHoldRules.Active(actor) ||
                ActorTypes.Get(actor.actorType).behavior!=NpcCreatureBehaviours.Vortex || paused(hit.level))return false;
            var hull=Anatomy.Movement(actor);
            var feet=hit.point-new Vector2(hit.side*hull.width*.5f,hull.height*.5f);
            // Allow one quarter second between a remote pose and the reliable contact report.
            float allowance=.1f+ActorTypes.Get(actor.actorType).motion.runSpeed*.25f;
            if((feet-actor.Position).sqrMagnitude>allowance*allowance)return false;
            var room=geometry(hit.level);
            if(room==null || !ActorTerrainMotion.IsClear(room,hull,feet))return false;
            const float epsilon=.0001f;
            bool touched=Mathf.Abs(hit.point.x-(hit.side>0?room.right:room.left))<=epsilon;
            var area=new Rect(hit.point.x-epsilon,feet.y,2*epsilon,hull.height);
            foreach(var surface in RoomSurfaces.Near(room,area))
            {
                if(surface.oneWay || feet.y>=surface.y+surface.height-epsilon || feet.y+hull.height<=surface.y+epsilon ||
                    Mathf.Abs(hit.point.x-(hit.side>0?surface.x:surface.x+surface.width))>epsilon)continue;
                touched=true;
                changed|=TerrainDurability.Damage(world,room,TerrainDurability.Target(room,surface,hit.point),"vortex:"+hit.token,20);
            }
            return touched;
        }
    }
}
