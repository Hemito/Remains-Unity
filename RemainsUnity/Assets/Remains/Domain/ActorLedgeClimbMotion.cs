using UnityEngine;

namespace Remains.Domain
{
    // Deliberate climb from support or the waterline using a reduced hull. The head-height band is
    // authored movement data; this does not reconstruct the old tile-grid phase.
    public static class ActorLedgeClimbMotion
    {
        private const float Epsilon=.0001f;
        public static bool TryMove(RoomLayout room,MovementHull standing,MovementHull crouching,
            Vector2 start,Vector2 delta,Vector2 blocked,float headBand,out Vector2 result,bool fromWater=false)
        {
            result=blocked;
            if(fromWater)
            {
                if(room.water?.AtSurface(start,standing.height)!=true)return false;
                delta.y=0;
            }
            if(!float.IsFinite(headBand) || headBand<=0 || Mathf.Abs(delta.x)<Epsilon || delta.y>0 ||
                Mathf.Abs(blocked.x-start.x-delta.x)<Epsilon ||
                !fromWater && !ActorTerrainMotion.Supported(room,standing,start) ||
                !ActorTerrainMotion.IsClear(room,crouching,start)) return false;
            float half=standing.width*.5f,nextX=start.x+delta.x;
            bool right=delta.x>0;
            float leading=start.x+(right?half:-half),nextLeading=nextX+(right?half:-half);
            float minimum=Mathf.Max(0,standing.height-headBand),height=0;
            var query=Rect.MinMaxRect(Mathf.Min(leading,nextLeading)-Epsilon,start.y,
                Mathf.Max(leading,nextLeading)+Epsilon,start.y+standing.height+Epsilon);
            foreach(var surface in RoomSurfaces.Near(room,query))
            {
                if(surface.oneWay || surface.slopeDirection!=0) continue;
                float edge=right?surface.x:surface.x+surface.width;
                bool crosses=right?leading<=edge+Epsilon && nextLeading>edge+Epsilon:
                    leading>=edge-Epsilon && nextLeading<edge-Epsilon;
                // The selected ledge must be the actual side obstruction, not a
                // farther surface behind a body or another wall.
                if(!crosses || Mathf.Abs(blocked.x-(edge+(right?-half:half)))>Epsilon) continue;
                float rise=surface.y+surface.height-start.y;
                if(rise<=minimum+Epsilon || rise>standing.height+Epsilon) continue;
                height=Mathf.Max(height,rise);
            }
            if(height<=0 || !ActorStepMotion.TryTraverseLip(room,crouching,start,delta,height,out var landed) ||
                Mathf.Abs(landed.y-start.y-height)>Epsilon) return false;
            result=landed;return true;
        }
    }
}
