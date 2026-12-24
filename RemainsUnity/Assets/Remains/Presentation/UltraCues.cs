using System;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Presentation
{
    // One Ultra per arena. The replicated countdown is the clock, even after an ownership change.
    internal sealed class UltraCues
    {
        readonly LaserImpactEffects impacts;
        readonly GameplayAudio audio;
        readonly Sprite[] laser=Frames("pfeUI:3063"),plasma=Frames("pfeUI:3049"),spark=Frames("pfeUI:3055");
        string world,level,boss,reload;
        int volley=-1,lastTick;
        internal event Action<string> Played;

        internal UltraCues(LaserImpactEffects impacts,GameplayAudio audio)
        {this.impacts=impacts;this.audio=audio;}

        // Emitter.minliv = 3, 30 Hz, no random lifetime.
        static Sprite[] Frames(string key)
        {
            var catalog=ExportedContentCatalog.Load();
            var frames=catalog.Resource(key).frames;
            var result=new Sprite[3];
            for(int i=0;i<result.Length;i++)
            {
                var frame=Array.Find(frames,f=>f.frame==i+1);
                if(frame==null || (result[i]=catalog.FrameSprite(frame))==null)
                    throw new InvalidOperationException($"Нет кадра предупреждения Ультра-стража {key}, кадр {i+1}.");
            }
            return result;
        }

        internal void Observe(string worldId,ActorState actor)
        {
            var mind=actor.creature.ultra;
            if(world!=worldId || level!=actor.level || boss!=actor.id || actor.down || mind.phase==UltraCombat.Phase.Waiting)
            {
                world=worldId;level=actor.level;boss=actor.id;
                reload=null;volley=-1;
            }
            if(actor.down || actor.health<=0 || actor.stunRemaining>0)return;
            if(actor.attackBusy && actor.npcWeaponAction is {kind:NpcWeaponActions.Reload} action &&
                actor.attackId!=reload && NpcWeaponActions.StillSelected(actor,action))
            {
                reload=actor.attackId;
                if(audio.PlayNpcReload(actor))Played?.Invoke("reload "+reload+" "+action.weapon);
            }
            if(mind.phase!=UltraCombat.Phase.Aim || mind.attack==UltraCombat.Attack.Grenades ||
                !mind.hasSight || string.IsNullOrEmpty(actor.target) || mind.volley<volley)return;
            // At most the most recent pulse. A render frame can skip over the exact simulation tick.
            int tick=(mind.ticks+3)/5*5+1;
            if(tick>mind.ticks+2 || tick>(mind.attack==UltraCombat.Attack.Gas?11:26) ||
                mind.volley==volley && tick>=lastTick)return;
            volley=mind.volley;lastTick=tick;
            var frames=mind.attack switch {
                UltraCombat.Attack.Rockets=>laser,UltraCombat.Attack.Gas=>spark,UltraCombat.Attack.Plasma=>plasma,
                _=>throw new ArgumentOutOfRangeException(nameof(mind.attack))
            };
            var random=new System.Random(unchecked(volley*397+tick));
            bool narrow=mind.attack==UltraCombat.Attack.Plasma;
            var point=new Vector2(mind.sightX+((float)random.NextDouble()-.5f)*(narrow?1:2),
                mind.sightY+(float)random.NextDouble()*(narrow?.4f:1));
            string id=$"ultra:{boss}:{volley}:{mind.attack}:{tick}";
            impacts.Flash(level,id,point,frames);
            Played?.Invoke(FormattableString.Invariant($"flash {id} {point.x:F3} {point.y:F3}"));
        }
    }
}
