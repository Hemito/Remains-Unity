using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Gameplay
{
    // UnitPlayer.alicornPort and sky controls. The original resource uses a 1000-unit bar.
    internal static class CampaignFlight
    {
        private const float ManaUnit=ActorState.MaxMana/1000f;
        private const float Pixel=1f/(float)Remains.RoomFormat.RoomSpriteLayout.SourcePixelsPerMeter;
        private const float Tile=40*Pixel;

        public static bool Blink(ActorState actor,RoomLayout room,Vector2 cursor)
        {
            if(!CampaignSuit.Active(actor) || ActorSessionRules.IsPassive(actor) || RatForm.Active(actor) ||
                !float.IsFinite(cursor.x) || !float.IsFinite(cursor.y) || room.IsSpatialMagicDisabledAt(actor.Position))return false;
            float cost=CampaignSuit.Bonus(actor,"alicornPortMana")*ManaUnit;
            if(actor.mana<cost)return false;
            var bounds=room.BoundsAt(actor.Position);
            bool sky=room.IsOpenSkyAt(actor.Position);
            if(!bounds.Contains(cursor) || !sky && !RoomVisibility.Clear(room,InventorySource.BodyBounds(actor).center,cursor))return false;
            // Original room y increases downwards. Destination is the feet, one pixel above the next grid line.
            float x=bounds.xMin+Mathf.Floor((cursor.x-bounds.xMin)/Tile+.5f)*Tile;
            float y=bounds.yMax-(Mathf.Floor((bounds.yMax-cursor.y)/Tile+.5f)+1)*Tile+Pixel;
            var feet=new Vector2(x,y);
            var hull=Anatomy.Movement(actor.anatomy);
            if(x-hull.width*.5f<bounds.xMin || x+hull.width*.5f>bounds.xMax || y<bounds.yMin ||
                y+hull.height>bounds.yMax || room.IsSpatialMagicDisabledAt(feet) || !ActorTerrainMotion.IsClear(room,hull,feet))return false;
            actor.mana-=cost;
            actor.Position=feet;
            actor.climbing=actor.crouched=false;
            actor.vx=actor.vy=actor.jumpSupportRemaining=0;
            return true;
        }

        public static Vector2 Velocity(ActorState actor,Vector2 input,bool sprint,bool sky,float walk,float run,float acceleration,float dt,Vector2 pull=default)
        {
            bool boost=sprint && actor.mana>20*ManaUnit;
            float limit=boost?run*CampaignSuit.Bonus(actor,"alicornFlyMult")*(sky?2:1):walk*1.3f*(sky?3:1);
            // UnitPlayer drains mana on horizontal or upward thrust, not on descent alone.
            if(sprint && (Mathf.Abs(input.x)>.1f || input.y>.1f) && dt>0)
            {
                float cost=ProgressionCatalog.Original.SuitRunMana(actor.progression)*ManaUnit*30f*dt;
                actor.mana=Mathf.Max(0,actor.mana-cost);
                actor.spendingMovementMana=true;
            }
            // UnitPlayer.forces applies drag each 30 Hz tick. Integrate the same recurrence for a fractional tick.
            float drag=sprint?.96f:.9f;
            float retained=Mathf.Pow(drag,30f*dt);
            float ticks=(1-retained)/(1-drag);
            float impulse=acceleration/30f*ticks;
            float x=actor.vx*retained+input.x*impulse*(boost?1:.5f);
            float y=actor.vy*retained+input.y*impulse*.5f;
            return new Vector2(Mathf.Clamp(x+pull.x*ticks,-limit,limit),y+pull.y*ticks);
        }

        public static Vector2 Confine(Rect bounds,MovementHull body,Vector2 start,Vector2 delta)
        {
            return BodyMotion.Confine(bounds,body,start+delta)-start;
        }
    }
}
