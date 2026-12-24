namespace Remains.Domain
{
    public static class PropReplication
    {
        // Same fields for canonical motion between sends and the unreliable pose cadence.
        // Sequence changes only when a pose is actually published.
        internal readonly struct Motion
        {
            public readonly UnityEngine.Vector2 Position;
            readonly float vx,vy;
            readonly bool friendly;
            public Motion(PropState prop)
            {
                Position=prop.Position;
                vx=prop.vx;vy=prop.vy;friendly=prop.impactFriendlyPlayers;
            }
            public bool Changed(PropState prop)=>Position.x!=prop.x || Position.y!=prop.y ||
                vx!=prop.vx || vy!=prop.vy || friendly!=prop.impactFriendlyPlayers;
            public void MarkIfChanged(WorldState world,PropState prop)
            {
                if(Changed(prop) && WorldChanges.IsTracked(world))WorldChanges.Mark(world,prop);
            }
        }

        public static bool IsNewer(uint incoming,uint current)=>unchecked((int)(incoming-current))>0;
        public static bool CanAcceptPose(PropState prop)
        {
            if(prop==null) return false;
            if(prop.movable && prop.hasPhysicalBody) return true;
            UnityEngine.Debug.LogWarning($"Отклонена поза закреплённого объекта: id={prop.id}, type={prop.definition}, level={prop.level}, movable={prop.movable}, hasPhysicalBody={prop.hasPhysicalBody}, generation={prop.generation}.");
            return false;
        }
        public static bool Accept(PropState prop,int generation,uint sequence,float x,float y,float vx,float vy)
        {
            if(!CanAcceptPose(prop) || prop.generation!=generation || !IsNewer(sequence,prop.sequence) ||
                !float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(vx) || !float.IsFinite(vy)) return false;
            prop.sequence=sequence;prop.x=x;prop.y=y;prop.vx=vx;prop.vy=vy;return true;
        }
        public static void PreserveNewerPose(PropState local,PropState incoming,string localOwner,string impactAuthorityEpoch=null)
        {
            // Reliable accepted impact can precede an older periodic snapshot. Preserve only an epoch proven
            // by that contact journal; this never promotes an arbitrary locally incremented generation.
            if(local!=null && incoming!=null && local.id==incoming.id && local.owner==incoming.owner && local.level==incoming.level &&
                !string.IsNullOrEmpty(impactAuthorityEpoch) && local.impactAuthorityEpoch==impactAuthorityEpoch &&
                local.generation>incoming.generation && local.impacts?.contacts.Exists(contact=>contact.generationAfter==local.generation)==true)
            {
                incoming.generation=local.generation;incoming.sequence=local.sequence;
                incoming.x=local.x;incoming.y=local.y;incoming.vx=local.vx;incoming.vy=local.vy;
                incoming.impacts=Remains.Serialization.StateJson.Copy(local.impacts);
                incoming.impactFriendlyPlayers=local.impactFriendlyPlayers;
                incoming.impactAuthorityEpoch=impactAuthorityEpoch;
            }
            if(local==null || incoming==null || !local.hasPhysicalBody || !local.movable || !incoming.hasPhysicalBody || !incoming.movable ||
                local.generation!=incoming.generation || local.owner!=incoming.owner || local.level!=incoming.level) return;
            if(local.owner!=localOwner && !IsNewer(local.sequence,incoming.sequence)) return;
            incoming.x=local.x;incoming.y=local.y;incoming.vx=local.vx;incoming.vy=local.vy;incoming.sequence=local.sequence;
            incoming.impactFriendlyPlayers=local.impactFriendlyPlayers;
            if(!string.IsNullOrEmpty(impactAuthorityEpoch) && local.impactAuthorityEpoch==impactAuthorityEpoch)
                incoming.impactAuthorityEpoch=impactAuthorityEpoch;
        }
    }
}
