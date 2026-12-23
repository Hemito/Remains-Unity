using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;

namespace Remains.Presentation
{
    // Запоминаем только ранее скрытых стражей видимого уровня. При входе
    // в уже активированную комнату перехода из спящего состояния нет.
    internal sealed class GuardArrivals
    {
        readonly HashSet<string> sleeping=new(StringComparer.Ordinal);
        public void Clear()=>sleeping.Clear();
        public bool Observe(string id,ActorState actor,string level)
        {
            if(actor==null || actor.level!=level)
            {
                sleeping.Remove(id);
                return false;
            }
            if(AlicornFields.AwaitingArrival(actor))
            {
                sleeping.Add(id);
                return false;
            }
            return sleeping.Remove(id) && !ActorPresence.Hidden(actor) && !actor.down && actor.health>0;
        }
    }

    public sealed class AlicornArrival : MonoBehaviour
    {
        internal const string Asset="Presentation/Effects/alicorn-arrival";
        internal const int Count=30;
        public ParticleSystem particles;
        public ParticleSystemRenderer artwork;
        readonly ParticleSystem.Particle[] buffer=new ParticleSystem.Particle[Count];
        CoopSession session;
        string world,level;

        internal static void Play(ActorState actor,Transform parent,CoopSession session,WorldVisualOrderTable orders)
        {
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)return;
            var prefab=GameAssets.Load<AlicornArrival>(Asset);
            if(!prefab)throw new InvalidOperationException($"Нет эффекта появления {Asset} для {actor.id}.");
            var effect=Instantiate(prefab,parent);
            effect.session=session;
            effect.level=actor.level;
            effect.world=session.World.worldId;
            effect.gameObject.AddComponent<WorldVisualOrderBinding>().Initialize(orders,WorldVisualKind.Effect,
                "alicorn-arrival:"+actor.id,null,effect.artwork,actor.level);
            effect.Emit(actor.Position,Anatomy.Movement(actor));
            session.Pause.Changed+=effect.SyncPause;
            effect.SyncPause();
        }

        // Unit.command(activate), AllData.tele и Emitter. Случайные числа
        // только для картинки, последовательность боевых бросков не меняется.
        internal void Emit(Vector2 feet,MovementHull body)
        {
            var random=new System.Random(GetInstanceID());
            transform.position=feet+Vector2.up*(body.height*.5f);
            particles.Play(false);
            for(int i=0;i<Count;i++)
            {
                float angle=(float)random.NextDouble()*Mathf.PI*2;
                float speed=(float)random.NextDouble()*5*PropImpactRules.MetresPerOriginalVelocity;
                particles.Emit(new ParticleSystem.EmitParams {
                    position=new Vector3(((float)random.NextDouble()-.5f)*body.width,
                        ((float)random.NextDouble()-.5f)*body.height,0),
                    velocity=new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0)*speed,
                    startLifetime=random.Next(10,30)/30f
                },1);
            }
        }

        void SyncPause()
        {
            if(session.Pause.IsPaused(level))particles.Pause(false);
            else if(particles.isPaused)particles.Play(false);
        }

        internal static byte Alpha(float remaining)
        {
            int ticks=Mathf.CeilToInt(remaining*30-.0001f);
            return ticks>=9?(byte)255:(byte)Mathf.RoundToInt(Mathf.Max(0,ticks)*25.5f);
        }

        // Part.step гасит частицы за последние восемь тактов независимо
        // от случайной продолжительности. Буфер и размер пачки фиксированы.
        void LateUpdate()
        {
            if(session==null || session.World?.worldId!=world || session.LocalActor?.level!=level)
            {
                Destroy(gameObject);
                return;
            }
            if(particles.isPaused)return;
            int count=particles.GetParticles(buffer);
            bool changed=false;
            for(int i=0;i<count;i++)
            {
                var color=buffer[i].startColor;
                byte alpha=Alpha(buffer[i].remainingLifetime);
                if(color.a==alpha)continue;
                color.a=alpha;
                buffer[i].startColor=color;
                changed=true;
            }
            if(changed)particles.SetParticles(buffer,count);
        }

        void OnDestroy()
        {
            if(session!=null)session.Pause.Changed-=SyncPause;
        }
    }
}
