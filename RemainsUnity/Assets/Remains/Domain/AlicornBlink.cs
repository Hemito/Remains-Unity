using System;
using UnityEngine;

namespace Remains.Domain
{
    // UnitAlicorn.actPort. Candidate positions are in the caster's room, with the original 40 px tile.
    internal static class AlicornBlink
    {
        public static bool TryMove(ActorState actor,ActorState player,RoomLayout room,System.Random random,bool defensive=false)
        {
            if(player==null || !player.connected || player.down || player.level!=actor.level)return false;
            Rect bounds=room.BoundsAt(actor.Position);
            if(!defensive && !bounds.Contains(player.Position))return false;
            if(!defensive && (actor.Position-player.Position).sqrMagnitude>=16 && random.NextDouble()>=.5)return false;
            var hull=Anatomy.Movement(actor);
            const float tile=.8f;
            float Roll(float length)=>(float)random.NextDouble()*length;
            for(int i=1;i<=20;i++)
            {
                Vector2 pos;
                if(i<10 && !defensive)
                {
                    bool near=i<5;
                    int dir=random.NextDouble()<(near?.7:.5)?-player.facing:player.facing;
                    pos=player.Position+new Vector2(dir*(4+Roll(near?6:16)),near?0:Roll(3.2f)-1.6f);
                }
                else pos=bounds.min+new Vector2(Roll(bounds.width),Roll(bounds.height));
                pos.x=bounds.xMin+Mathf.Floor((pos.x-bounds.xMin)/tile+.5f)*tile;
                pos.y=bounds.yMax-Mathf.Ceil((bounds.yMax-pos.y)/tile)*tile+.02f;
                pos.x=Mathf.Clamp(pos.x,bounds.xMin+hull.width,bounds.xMax-hull.width);
                pos.y=Mathf.Clamp(pos.y,bounds.yMin+tile,bounds.yMax-hull.height-tile);
                if(!ActorTerrainMotion.IsClear(room,hull,pos))continue;
                actor.Position=pos;
                actor.Velocity=Vector2.zero;
                actor.facing=player.x>actor.x?1:-1;
                return true;
            }
            return false;
        }
    }
}
