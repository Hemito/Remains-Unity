using Mirror;

namespace Remains.Networking
{
    public struct PropGrabMessage : NetworkMessage { public string prop; public bool release,powerThrow; public int generation; }
    // The host did not accept a grab or release: the requesting client undoes its prediction (ClientPredictions).
    public struct PropGrabRejected : NetworkMessage { public string prop,reason; }
    public struct PropPoseMessage : NetworkMessage { public string prop; public int generation; public uint sequence; public float x,y,vx,vy;public bool impactFriendlyPlayers;
        public static PropPoseMessage Capture(Remains.Domain.PropState body,bool newPose)
        {
            if(newPose) body.sequence++;
            return new PropPoseMessage {prop=body.id,generation=body.generation,sequence=body.sequence,
                x=body.x,y=body.y,vx=body.vx,vy=body.vy,impactFriendlyPlayers=body.impactFriendlyPlayers};
        }
    }
    public struct ThrowRequest : NetworkMessage
    {
        public bool timedFuse;
        public string transaction,level,item;
        public string thrower;   // a sapient NPC the sender owns (empty: the sender's player)
        public int generation,lifecycle;
        public float originX,originY,aimX,aimY,vx,vy;
        public float angle,angularVelocity;
        public bool mirrored;
    }
    // The hidden item menu (DebugItems): the host adds the item to the sender's character.
    public struct DebugGrantRequest : NetworkMessage {public string definition;public int count;}
    public struct GrenadeHoldRequest : NetworkMessage {public string grenade;public int generation,actorGeneration,actorLifecycle;public bool release,powerThrow;}
    public struct GrenadePoseMessage : NetworkMessage {public string id;public int generation;public uint sequence;public float x,y,vx,vy,remaining,angle,angularVelocity;public double simulationRemainder;public bool mirrored,detonate;public string[] enemyHits;
        public bool shattered;public float impactVx,impactVy,fuel;}
    public struct GrenadeMessage { public string id,attacker,level; public float x,y,vx,vy,fuse; }
}
