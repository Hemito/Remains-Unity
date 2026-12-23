using System;
using UnityEngine;

namespace Remains.Domain
{
    // UnitThunderHead.control, setUgolPos, run. В воздушной комнате zoom=3.
    [Serializable]
    public sealed class ThunderFlight
    {
        public const float Width=40,Height=20;
        internal const float Pixels=150;
        public bool expanded;
        public const float ExpandedScale=3;
        public float Scale=>expanded?ExpandedScale:1;
        public float BarrelScale=>Scale/ExpandedScale;
        public float HullHeight=>Height*Scale;
        public float HullWidth=>Width*Scale;
        float Units=>Scale/Pixels;
        public float left,bottom;
        public int phase,remaining=150,distance=6000;
        public float angle=90;
        public double remainder;
        public int pullTimer=800;
        private bool Pulling=>pullTimer<120;

        // UnitThunderHead.vsos applies an impulse once per 30 Hz tick, in sky pixels.
        internal static Vector2 Pull(ActorState ship,ActorState player,float baseHealth,ThunderBoarding boarding=null)
        {
            if(ship is not {id:CampaignFinal.ShipId} || player.level!=ship.level ||
                !player.player || player.down || Of(ship) is not {} flight || !flight.Sky.Contains(player.Position))
                return Vector2.zero;
            if(ship.down || ship.health<=0)
                return boarding is {phase:ThunderBoarding.Phase.Pulling} && boarding.Includes(player)
                    ?(Center(ship)-player.Position).normalized*(5*30*flight.Units):Vector2.zero;
            float maximum=ship.factoryEnemy?.maxHealth??baseHealth;
            float force=flight.Pulling?3:ship.health<maximum/5?1:ship.health<maximum/2?.5f:0;
            return (Center(ship)-player.Position).normalized*(force*30*flight.Units);
        }

        public bool entered;
        [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
        public ThunderBattery battery;
        public Rect Sky=>new Rect(left,bottom,5760*Units,3000*Units);
        public static ThunderFlight Of(ActorState actor)=>actor.creature?.thunder is {entered:true} flight?flight:null;
        public static Vector2 Center(ActorState actor)=>actor.Position+Vector2.up*(actor.creature.thunder.HullHeight/2);
        public Rect VisibleHull(ActorState actor)
        {
            Vector2 c=Center(actor);
            var sky=Sky;
            return Rect.MinMaxRect(Mathf.Max(sky.xMin,c.x-2100*Units),Mathf.Max(sky.yMin,c.y-750*Units),
                Mathf.Min(sky.xMax,c.x+2010*Units),Mathf.Min(sky.yMax,c.y+990*Units));
        }
        public bool Step(ActorState actor,RoomLayout room,float dt,ActorState target=null,Action<ActorState,int> fire=null)
        {
            bool publish=!entered;
            if(!entered)
            {
                var spawn=new Vector2(room.spawnX,room.spawnY);
                var rect=room.BoundsAt(spawn);
                left=rect.xMin;bottom=rect.yMin;expanded=Mathf.Approximately(rect.width,115.2f);
                if(!room.IsOpenSkyAt(spawn) || (Sky.size-rect.size).sqrMagnitude>.0001f)
                    throw new InvalidOperationException($"Арена {actor.id} в {room.id}, вход {spawn}, границы {rect}, ожидалось открытое небо {Sky}.");
                entered=true;phase=0;remaining=150;distance=6000;angle=90;remainder=0;
            }
            remainder+=dt*30.0;
            if(remainder<1 && !publish)return false;
            if(publish)Place(actor);
            while(remainder>=1)
            {
                remainder--;
                bool active=Pulling;
                // The original last pulse happens on tick -1 before resetting to 450.
                pullTimer=pullTimer<0?449:pullTimer-1;
                publish|=active!=Pulling;
                if(remaining>0)remaining--;
                else
                {
                    phase=phase==3?1:phase+1;
                    remaining=phase==1?180:phase==2?30:100;
                    publish=true;
                }
                if(phase==0)distance-=Math.Min(remaining,20);
                else if(phase==1)angle=(angle+.5f)%360;
                Place(actor);
                if(phase>0 && fire!=null)battery.Tick(actor,Sky,target,fire);
            }
            return publish;
        }

        [NonSerialized] private bool wreckPlaced;

        // UnitThunderHead.run keeps the hull on its last orbit even after control stops.
        // Old saves may have integrated gravity on the wreck. Orbit data is still authoritative.
        internal static void HoldWreck(ActorState actor)
        {
            if(Of(actor) is {} orbit && (!orbit.wreckPlaced || actor.vx!=0 || actor.vy!=0))
            {
                orbit.Place(actor);
                orbit.wreckPlaced=true;
            }
            actor.vx=actor.vy=0;
        }

        // The hull can be visible while its pivot is outside the room. Open sky has no floor.
        internal bool RestorePlacement(ActorState actor,RoomLayout room,string context)
        {
            var spawn=new Vector2(room.spawnX,room.spawnY);
            var bounds=room.BoundsAt(spawn);
            if(!room.IsOpenSkyAt(spawn) || !float.IsFinite(left) || !float.IsFinite(bottom) ||
                (bounds.min-Sky.min).sqrMagnitude>.0001f || (bounds.size-Sky.size).sqrMagnitude>.0001f ||
                !float.IsFinite(angle) || angle<0 || angle>=360 || distance is <3210 or >6000 || phase is <0 or >3)
                throw new InvalidOperationException($"Некорректная орбита {actor.id}, небо {Sky}, границы {bounds}, угол {angle}, радиус {distance}, фаза {phase}, {context}.");
            Vector2 expected=OrbitPosition();
            if((expected-actor.Position).sqrMagnitude<.000001f && actor.vx==0 && actor.vy==0)return false;
            Debug.LogWarning($"Восстановлена орбита {actor.id}, позиция {actor.Position}, скорость {actor.Velocity}, ожидается {expected}, {context}.");
            actor.Position=expected;
            actor.vx=actor.vy=0;
            actor.revision++;
            return true;
        }

        void Place(ActorState actor)=>actor.Position=OrbitPosition();

        Vector2 OrbitPosition()
        {
            float a=angle*Mathf.Deg2Rad;
            float u=a-12*Mathf.Deg2Rad*Mathf.Sin(4*a);
            float s=Mathf.Sin(2*a);
            float radius=(distance+s*s*s*s*1000)*Units;
            return Sky.center+new Vector2(Mathf.Sin(u)*radius,-Mathf.Cos(u)*radius/1.6f-HullHeight/2);
        }

        public float Blast(ActorState actor,Vector2 point,Predicate<Vector2> reachable)
        {
            Rect r=VisibleHull(actor);
            if(r.width<=0 || r.height<=0 || !Sky.Contains(point))return float.PositiveInfinity;
            var closest=new Vector2(Mathf.Clamp(point.x,r.xMin,r.xMax),Mathf.Clamp(point.y,r.yMin,r.yMax));
            return reachable==null || reachable(closest)?Vector2.Distance(closest,point):float.PositiveInfinity;
        }
        public float HullEntry(ActorState actor,Vector2 start,Vector2 end,float radius,float sample=0)
        {
            var r=VisibleHull(actor);
            if(sample!=0)
            {
                if(!(sample>0 && sample<=1) || r.width<=0 || r.height<=0)return float.PositiveInfinity;
                var point=Vector2.Lerp(start,end,sample);
                const float tolerance=.00005f;
                return point.x>=r.xMin-tolerance && point.x<=r.xMax+tolerance &&
                    point.y>=r.yMin-tolerance && point.y<=r.yMax+tolerance?sample:float.PositiveInfinity;
            }
            return r.width>0 && r.height>0?SurfaceContact.Entry(r,start,end,radius)??float.PositiveInfinity:float.PositiveInfinity;
        }
        public string Contact(ActorState actor,Vector2 start,Vector2 end,float radius,float? blast,out float fraction,float sample=0)
        {
            fraction=float.PositiveInfinity;
            if(blast.HasValue)
            {
                if(Blast(actor,end,null)>=blast.Value)return null;
                fraction=0;
            }
            else
            {
                fraction=HullEntry(actor,start,end,radius,sample);
                battery?.First(actor,Sky,start,end,radius,ref fraction);
                if(float.IsPositiveInfinity(fraction))return null;
            }
            return "torso";
        }
    }
}
