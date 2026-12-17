using System;
using Remains.Domain;
using UnityEngine;

namespace Remains.Presentation
{
    public sealed class LiftFlowView : MonoBehaviour
    {
        public const string Resource="Presentation/Effects/lift-flow";
        [InspectorName("Восходящий поток")] public ParticleSystem stream;
        private RoomLift field;

        public void Bind(RoomLift lift)
        {
            if(stream==null)throw new InvalidOperationException("Подъёмник без системы частиц "+name);
            field=lift;
            Configure(lift.Bounds,3f*Mathf.Sqrt(-lift.Gravity),2);
        }

        public void Bind(RoomPortal portal)
        {
            if(stream==null)throw new InvalidOperationException("Портал без системы частиц "+portal.Id);
            field=null;
            Configure(portal.Bounds,1.3f,14);
            var main=stream.main;
            main.startColor=new ParticleSystem.MinMaxGradient(new Color(.65f,.2f,1f,.8f),new Color(1f,.7f,1f,1f));
            main.startSizeX=main.startSizeY=new ParticleSystem.MinMaxCurve(.025f,.075f);
        }

        private void Configure(Rect bounds,float speed,float density)
        {
            transform.localPosition=new Vector3(bounds.center.x,bounds.yMin,0);
            stream.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=stream.main;
            main.startLifetime=bounds.height/speed;
            var shape=stream.shape;
            shape.scale=new Vector3(bounds.width*.9f,.01f,.01f);
            var motion=stream.velocityOverLifetime;
            motion.y=speed;
            var emission=stream.emission;
            emission.rateOverTime=bounds.width*speed*density;
        }

        public void Refresh(bool paused)
        {
            if(field!=null && !field.Active)
            {
                if(!stream.isStopped)stream.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
                return;
            }
            if(stream.isStopped)
            {
                // Populate the entire column when entering or activating a shaft.
                stream.Simulate(stream.main.startLifetime.constant,false,true,false);
                stream.Play(false);
            }
            if(paused && stream.isPlaying)stream.Pause(false);
            else if(!paused && stream.isPaused)stream.Play(false);
        }
    }
}
