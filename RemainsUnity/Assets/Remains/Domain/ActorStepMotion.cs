using UnityEngine;

namespace Remains.Domain
{
    // A supported, controlled actor may lift over a small ledge. Ordinary
    // terrain motion remains unchanged for falling bodies, props and grenades.
    public static class ActorStepMotion
    {
        // A running stride can span a short interruption of an otherwise level floor.
        // Require both lips and bound the unsupported distance by speed, even at a dash.
        public static bool CanSpanGap(RoomLayout room,MovementHull hull,Vector2 feet,float speed)
        {
            const float strideSeconds=.1f,maximumGap=1.6f,epsilon=.0001f;
            float reach=Mathf.Min(maximumGap,hull.width+speed*strideSeconds);
            float left=float.NegativeInfinity,right=float.PositiveInfinity;
            foreach(var surface in RoomSurfaces.NearStatic(room,new Rect(feet.x-reach,feet.y-epsilon,2*reach,2*epsilon)))
            {
                if(surface.slopeDirection!=0 || Mathf.Abs(surface.y+surface.height-feet.y)>epsilon) continue;
                if(surface.x+surface.width<=feet.x) left=Mathf.Max(left,surface.x+surface.width);
                if(surface.x>=feet.x) right=Mathf.Min(right,surface.x);
            }
            return right-left<=reach+epsilon;
        }

        public static bool TryMove(RoomLayout room,MovementHull hull,Vector2 start,Vector2 delta,
            Vector2 blocked,float maximumHeight,out Vector2 result)
        {
            result=blocked;
            if(maximumHeight<=0 || Mathf.Abs(delta.x)<.0001f || delta.y>0 ||
                Mathf.Abs(blocked.x-start.x-delta.x)<.0001f || !ActorTerrainMotion.Supported(room,hull,start)) return false;
            return TryLift(room,hull,start,delta,blocked,maximumHeight,out result);
        }

        // Recovery across a shallow lip, not coyote time or an extra jump.
        public static bool TryAssist(RoomLayout room,MovementHull hull,Vector2 start,Vector2 delta,
            Vector2 blocked,float maximumHeight,out Vector2 result)
        {
            result=blocked;
            if(maximumHeight<=0 || Mathf.Abs(delta.x)<.0001f || delta.y>0 ||
                Mathf.Abs(blocked.x-start.x-delta.x)<.0001f) return false;
            return TryLift(room,hull,start,delta,blocked,Mathf.Min(.2f,maximumHeight),out result);
        }

        private static bool TryLift(RoomLayout room,MovementHull hull,Vector2 start,Vector2 delta,
            Vector2 blocked,float maximumHeight,out Vector2 result)
        {
            result=blocked;
            float nextX=start.x+delta.x,half=hull.width*.5f,height=0;
            foreach(var surface in RoomSurfaces.Near(room,new Rect(nextX-half,start.y-.0001f,hull.width,maximumHeight+.0002f)))
            {
                if(nextX+half<=surface.x || nextX-half>=surface.x+surface.width) continue;
                float rise=RoomSupport.Top(surface,nextX,hull.width)-start.y;
                if(rise>.0001f && rise<=maximumHeight+.0001f) height=Mathf.Max(height,rise);
            }
            if(height==0) return false;
            if(!TryTraverseLip(room,hull,start,delta,height,out var landed)) return false;
            result=landed;return true;
        }

        // One collision-checked route shared by ordinary steps, shallow edge recovery
        // and deliberate ledge climbing. Candidate selection and eligibility stay separate.
        internal static bool TryTraverseLip(RoomLayout room,MovementHull hull,Vector2 start,Vector2 delta,
            float height,out Vector2 result)
        {
            result=start;
            float nextX=start.x+delta.x;
            var lifted=ActorTerrainMotion.Move(room,hull,start,Vector2.up*height,false);
            if(lifted.y<start.y+height-.0001f) return false;
            var across=ActorTerrainMotion.Move(room,hull,lifted,Vector2.right*delta.x,false);
            if(Mathf.Abs(across.x-nextX)>.0001f) return false;
            var landed=ActorTerrainMotion.Move(room,hull,across,Vector2.down*(height-delta.y),false);
            if(landed.y<=start.y+.0001f || !ActorTerrainMotion.IsClear(room,hull,landed) ||
                !ActorTerrainMotion.Supported(room,hull,landed)) return false;
            result=landed;return true;
        }
    }
}
