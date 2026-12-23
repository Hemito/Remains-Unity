using System;
using System.Collections.Generic;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;
using UnityEngine;

namespace Remains.Presentation
{
    // One local wave per audible source. Pool inactive views without reserving sorting layers.
    internal sealed class TransmitterEffects : MonoBehaviour
    {
        readonly Stack<ExplosionVisual> idle=new();
        CoopSession session;
        RadiationController radiation;
        ActorDeathAudio deaths;
        NaturalHitEffects shards;
        WorldVisualOrderTable orders;
        ExplosionVisual prefab;
        int sequence;
        internal event Action<string,SpriteRenderer> Emitted;
        internal event Action<string,int> Broken;

        internal void Initialize(CoopSession coop,RadiationController sources,ActorDeathAudio receipts,
            NaturalHitEffects particles,WorldVisualOrderTable table)
        {
            session=coop;radiation=sources;deaths=receipts;shards=particles;orders=table;
            prefab=ExplosionEffects.LoadEffect("NecroNoise");
            radiation.TransmitterWave+=Show;
            deaths.DeathObserved+=Break;
        }

        ExplosionVisual Allocate()
        {
            var view=Instantiate(prefab,transform,false);
            var binding=view.gameObject.AddComponent<WorldVisualOrderBinding>();
            view.Recycle=finished=>
            {
                binding.Unbind();
                finished.gameObject.SetActive(false);
                idle.Push(finished);
            };
            return view;
        }

        void Show(ActorState device,float intensity)
        {
            var view=idle.Count>0?idle.Pop():Allocate();
            view.gameObject.SetActive(true);
            var renderer=view.Renderer;
            renderer.color=new Color(1,1,1,intensity);
            view.GetComponent<WorldVisualOrderBinding>().Initialize(orders,WorldVisualKind.Effect,
                "necronoise:"+(++sequence),null,renderer,device.level);
            view.Initialize(session,device.level,Transmitter.Origin(device));
            Emitted?.Invoke(device.id,renderer);
        }

        void Break(DamageResult death)
        {
            if(!Transmitter.IsDevice(death.actorType) || session.LocalActor?.level!=death.level)return;
            var center=new Vector2(death.x,death.y+Anatomy.Movement(death.actorType).height*.5f);
            int count=shards.Metal(death.level,center,4);
            Broken?.Invoke(death.actor,count);
        }

        void OnDestroy()
        {
            if(radiation!=null)radiation.TransmitterWave-=Show;
            if(deaths!=null)deaths.DeathObserved-=Break;
        }
    }
}
