using System;
using System.Collections.Generic;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using UnityEngine;

namespace Remains.Presentation
{
    // Geometry is sampled once per contact. Particle simulation never queries the world.
    internal static class SceneryBurst
    {
        internal const int SparkCount=7;
        internal const float Fall=14;
        internal static Vector2 Spark(Vector2 reverse,int index,int seed)
        {
            float spread=30+seed%11;
            float offset=spread*(index/(SparkCount-1f)-.5f)*Mathf.Deg2Rad;
            float angle=Mathf.Atan2(reverse.y,reverse.x)+offset;
            return new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*(3.6f+((index*5+seed)%7)*.53f);
        }

        // Include the tip of the streak. At a grazing contact an inward ray is discarded.
        internal static float Lifetime(RoomLayout room,Vector2 point,Vector2 velocity,float length,float seconds)
        {
            float speed=velocity.magnitude;
            Vector2 ray=velocity/speed;
            var enter=ShotObstacles.FirstContact(room,point+ray*.012f,point+ray*(length+speed*seconds));
            if(!enter.HasValue) return seconds;
            return Mathf.Max(0,(enter.Value*(length+speed*seconds-.012f)-length)/speed);
        }

        internal static float ShardLifetime(RoomLayout room,Vector2 start,Vector2 velocity,float seconds,float radius)
        {
            const int steps=6;
            float dt=seconds/steps;
            var from=start;
            for(int i=1;i<=steps;i++)
            {
                float t=dt*i;
                var to=start+velocity*t-Vector2.up*(Fall*.5f*t*t);
                var contact=ShotObstacles.FirstContact(room,from,to,out _,radius);
                if(contact.HasValue)return (i-1+contact.Value)*dt;
                from=to;
            }
            return seconds;
        }
    }

    internal sealed class SceneryHitEffects : IDisposable
    {
        private readonly Transform parent;
        private readonly CoopSession session;
        private readonly WorldVisualOrderTable orders;
        private readonly Material glow,solid;
        private readonly Mesh streak,chip;
        private readonly CombatController combat;
        private readonly SimulationGeometry geometry;
        private readonly DoorVisuals doors;
        private readonly InteractionVisuals objects;
        private readonly Queue<(string,string)> recent=new();
        private readonly HashSet<(string,string)> seen=new();
        private long sequence;

        public SceneryHitEffects(Transform parent,CoopSession session,WorldVisualOrderTable orders,Material glow,
            CombatController combat,SimulationGeometry geometry,DoorVisuals doors,InteractionVisuals objects)
        {
            this.parent=parent;this.session=session;this.orders=orders;this.glow=glow;
            this.combat=combat;this.geometry=geometry;this.doors=doors;this.objects=objects;
            solid=WorldArtworkMaterial.Create(Texture2D.whiteTexture);
            streak=Shape("Искра",new(-.5f,0),new(.22f,.054f),new(.5f,0),new(.22f,-.054f));
            chip=Shape("Скол",new(-.49f,.12f),new(.17f,.31f),new(.44f,-.07f),new(-.24f,-.28f));
            combat.SurfaceContactObserved+=Surface;
            combat.PropContactObserved+=Prop;
            combat.Projectiles.ContactObserved+=Projectile;
            doors.Shattered+=Door;
            objects.Shattered+=Container;
            geometry.BlockRemoved+=Block;
        }
        private static Mesh Shape(string name,Vector2 a,Vector2 b,Vector2 c,Vector2 d)
            =>new Mesh {name=name,vertices=new Vector3[]{a,b,c,d},triangles=new[]{0,1,2,0,2,3},
                colors=new[]{Color.white,Color.white,Color.white,Color.white}};

        private RoomLayout Nearby(string level,Vector2 position)
        {
            var actor=session.LocalActor;
            if(actor==null || actor.level!=level || session.Pause.IsPaused(level) ||
                (actor.BodyPosition-position).sqrMagnitude>25*25) return null;
            return geometry.Find(level);
        }
        private void Surface(AttackEvent attack,string texture,Vector2 point)=>Contact(attack,"surface:"+texture,point);
        private void Prop(AttackEvent attack,string id,string definition,Vector2 point)=>Contact(attack,"prop:"+id,point);
        private void Contact(AttackEvent attack,string target,Vector2 point)
        {
            var receipt=(attack.id,target);
            if(!seen.Add(receipt))return;
            recent.Enqueue(receipt);if(recent.Count>512) seen.Remove(recent.Dequeue());
            // A melee tip can already be resting on the surface. Its sampled grip is on the incident side.
            var origin=attack.meleeAnchor?.Start??attack.Origin;
            Sparks(attack.level,point,origin-point);
        }
        private void Projectile(ProjectileContact hit)
        {
            if(hit.target==null) Sparks(hit.level,hit.position,-hit.travel);
        }
        private void Sparks(string level,Vector2 point,Vector2 reverse)
        {
            var room=Nearby(level,point);
            if(room==null || reverse.sqrMagnitude<1e-10f)return;
            ParticleSystem particles=null;
            int seed=(int)(sequence%77);
            for(int i=0;i<SceneryBurst.SparkCount;i++)
            {
                Vector2 v=SceneryBurst.Spark(reverse,i,seed);
                float length=.115f+.018f*((seed+i*3)%6);
                float time=SceneryBurst.Lifetime(room,point,v,length,.14f+.023f*((seed+i*4)%6));
                if(time<.015f)continue;
                particles??=Emitter(level,point,true);
                particles.Emit(new ParticleSystem.EmitParams{
                    position=v.normalized*(length*.5f+.006f),velocity=v,startSize=length,startLifetime=time,
                    rotation=-Mathf.Atan2(v.y,v.x)*Mathf.Rad2Deg,
                    startColor=i%3==0?new Color(1,.96f,.72f):new Color(1,.67f,.23f)},1);
            }
        }
        private void Door(DoorState door)=>Break(door.level,door.Bounds);
        private void Container(ContainerState obj)=>Break(obj.level,new Rect(obj.Center-new Vector2(obj.width,obj.height)*.5f,new Vector2(obj.width,obj.height)));
        private void Block(string level,Rect bounds)=>Break(level,bounds);
        internal int Metal(string level,Vector2 point,int count)=>
            Break(level,new Rect(point-Vector2.one*.1f,Vector2.one*.2f),count,true);

        private int Break(string level,Rect bounds,int count=11,bool metal=false)
        {
            var room=Nearby(level,bounds.center);
            if(room==null)return 0;
            int emitted=0;
            ParticleSystem particles=null;
            int seed=(int)(sequence%101);
            for(int i=0;i<count;i++)
            {
                int k=i+seed;
                var offset=Vector2.Scale(bounds.size,new Vector2((k*7%11-5)*.064f,(k*5%11-5)*.064f));
                var velocity=new Vector2((k*3%11-5)*.54f,1.3f+(k*7%11)*.26f);
                float size=.075f+(k*5%7)*.021f;
                if(metal)
                {
                    float angle=k*2.4f;
                    velocity=Vector2.up*3+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*(1.2f+(k*7%13)*.5f);
                }
                float time=SceneryBurst.ShardLifetime(room,bounds.center+offset,velocity,
                    metal?(20+k*13%40)/30f:.47f+.06f*(k%4),size*.55f);
                if(time<.04f)continue;
                particles??=Emitter(level,bounds.center,false);
                particles.Emit(new ParticleSystem.EmitParams{
                    position=offset,velocity=velocity,startSize=size,startLifetime=time,
                    rotation=k*137%360,angularVelocity=(k%2==0?1:-1)*(320+50*(k%5)),
                    startColor=metal?Color.Lerp(new Color(.24f,.25f,.28f),new Color(.82f,.83f,.85f),(k*7%11)/10f):Color.Lerp(new Color(.35f,.32f,.3f),new Color(.92f,.9f,.84f),(k*7%11)/10f)},1);
                emitted++;
            }
            return emitted;
        }
        private ParticleSystem Emitter(string level,Vector2 point,bool sparks)
        {
            var effect=new GameObject(sparks?"Искры удара":"Осколки разрушения");
            effect.SetActive(false);effect.transform.SetParent(parent,false);effect.transform.position=point;
            var particles=effect.AddComponent<ParticleSystem>();
            var main=particles.main;
            main.playOnAwake=false;main.loop=false;main.duration=.13f;main.maxParticles=22;
            main.stopAction=ParticleSystemStopAction.Destroy;
            var emission=particles.emission;emission.enabled=false;
            var shape=particles.shape;shape.enabled=false;
            if(!sparks)
            {
                var gravity=particles.forceOverLifetime;gravity.enabled=true;
                gravity.space=ParticleSystemSimulationSpace.World;gravity.y=-SceneryBurst.Fall;
            }
            var size=particles.sizeOverLifetime;size.enabled=true;
            size.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.Linear(sparks?.38f:.7f,1,1,0));
            var renderer=effect.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode=ParticleSystemRenderMode.Mesh;
            renderer.mesh=sparks?streak:chip;renderer.sharedMaterial=sparks?glow:solid;
            renderer.alignment=ParticleSystemRenderSpace.World;
            effect.AddComponent<WorldVisualOrderBinding>().Initialize(orders,WorldVisualKind.Effect,
                "scenery-hit:"+(++sequence),null,renderer,level);
            effect.SetActive(true);particles.Play(false);
            return particles;
        }
        public void Dispose()
        {
            combat.SurfaceContactObserved-=Surface;
            combat.PropContactObserved-=Prop;
            combat.Projectiles.ContactObserved-=Projectile;
            doors.Shattered-=Door;
            objects.Shattered-=Container;
            geometry.BlockRemoved-=Block;
            UnityEngine.Object.Destroy(streak);UnityEngine.Object.Destroy(chip);UnityEngine.Object.Destroy(solid);
        }
    }
}
