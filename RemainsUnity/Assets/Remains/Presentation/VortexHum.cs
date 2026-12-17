using System;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Presentation
{
    // One ambient channel per listener, like Snd.pshum. The nearest actor wins even on the gain plateau.
    public sealed class VortexHum
    {
        private const float Range=800f/50;
        private readonly AudioSource source;
        private readonly AudioMixSettings mix;
        private string world,branch,level;
        private bool active,paused;
        private float nearest;
        private Vector2 position;
        public bool Active=>active;
        public bool Paused=>paused;

        public VortexHum(GameObject owner,AudioMixSettings mix)
        {
            this.mix=mix;
            var bindings=ExportedContentCatalog.Load().Require("unit:vortex").sounds;
            var run=Array.Find(bindings,b=>b.role=="run")??
                throw new InvalidOperationException("Вертушка: в unit:vortex нет привязки звука run.");
            var clip=AudioClipSource.Load(AudioClipSource.ExportedPrefix+run.resourceId);
            source=owner.AddComponent<AudioSource>();
            source.playOnAwake=false;source.loop=true;source.spatialBlend=0;
            source.clip=clip;source.mute=Application.isBatchMode;
            Begin();
        }

        public void SetMuted(bool muted)=>source.mute=muted;
        public void Begin()=>nearest=Range*Range;
        public void Include(ActorState actor,ActorState listener)
        {
            if(actor.player || actor.level!=listener.level || actor.down || actor.health<=0 ||
                ActorPresence.Hidden(actor) || ActorTypes.Get(actor.actorType).behavior!=NpcCreatureBehaviours.Vortex)return;
            var point=actor.BodyPosition;
            float distance=(point-listener.BodyPosition).sqrMagnitude;
            if(distance<nearest){nearest=distance;position=point;}
        }

        public void Apply(WorldState state,ActorState listener,float cameraX,float volume,bool freeze)
        {
            if(state==null || listener==null || nearest>=Range*Range){Stop();return;}
            if(active && (world!=state.worldId || branch!=state.branchId || level!=listener.level))Stop();
            source.volume=Mathf.Clamp01(volume)*Mathf.Clamp01(2*(1-Mathf.Sqrt(nearest)/Range));
            source.panStereo=mix.Pan(position.x,cameraX);
            if(!active)
            {
                if(freeze)return;
                world=state.worldId;branch=state.branchId;level=listener.level;
                source.Play();active=true;
            }
            if(freeze==paused)return;
            if(freeze)source.Pause();else source.UnPause();
            paused=freeze;
        }

        public void Stop()
        {
            if(active)source.Stop();
            active=paused=false;
        }
    }
}
