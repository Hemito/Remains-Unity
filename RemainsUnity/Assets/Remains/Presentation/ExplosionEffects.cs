using System;
using System.Collections.Generic;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;
using Remains.Content;

namespace Remains.Presentation
{
    public sealed class ExplosionEffects : MonoBehaviour
    {
        private CoopSession session;
        private ExplosionVisual prefab,baleBlast,magicBlast,bloodBlast,necroBlast,necroRise,necroCast,quake;
        private ParticleSystem acid,venom,pink;
        private static ParticleSystem LoadCloud(string key)
        {
            var particles=GameAssets.Load<ParticleSystem>("Presentation/Effects/"+key);
            if(particles==null || particles.GetComponent<ParticleSystemRenderer>()?.sharedMaterial==null)
                throw new InvalidOperationException("Нет частиц облака "+key);
            return particles;
        }
        private WorldVisualOrderTable orders;
        private readonly HashSet<string> seen=new();
        private readonly Queue<string> recent=new();
        private readonly List<ExplosionVisual> flashes=new();
        public int Shown {get;private set;}
        public event Action<ExplosionVisual> Created;
        public void Initialize(CoopSession session,WorldVisualOrderTable orderTable)
        {this.session=session;orders=orderTable??throw new ArgumentNullException(nameof(orderTable));prefab=GameAssets.Load<ExplosionVisual>("Presentation/Explosion");if(prefab==null) throw new InvalidOperationException("Нет префаба взрыва Presentation/Explosion.");prefab.Validate();
            baleBlast=GameAssets.Load<ExplosionVisual>("Presentation/BaleBlast");
            if(baleBlast==null)throw new InvalidOperationException("Нет префаба взрыва Presentation/BaleBlast.");
            baleBlast.Validate();
            magicBlast=GameAssets.Load<ExplosionVisual>("Presentation/MagicBlast");
            if(magicBlast==null)throw new InvalidOperationException("Нет префаба отталкивания Presentation/MagicBlast.");
            magicBlast.Validate();
            bloodBlast=GameAssets.Load<ExplosionVisual>("Presentation/BloodBlast");
            if(bloodBlast==null)throw new InvalidOperationException("Нет префаба финального эффекта МТН Presentation/BloodBlast.");
            bloodBlast.Validate();
            quake=LoadEffect("Quake");
            necroBlast=LoadEffect("NecroBlast");
            necroRise=LoadEffect("NecroRise");
            necroCast=LoadEffect("NecroCast");
            session.GuardBlastReceived+=Wave;
            acid=LoadCloud("acid");venom=LoadCloud("venom");pink=LoadCloud("pinkgas");session.AttackReceived+=Attack;}
        private void Attack(AttackEvent attack)
        {
            if(!Remains.Content.WeaponCatalog.IsExplosive(attack.weapon) || attack.level!=session.LocalActor?.level || !seen.Add(attack.id)) return;
            recent.Enqueue(attack.id);if(recent.Count>512) seen.Remove(recent.Dequeue());
            if(GasPulse.Handles(attack.weapon))
            {
                if(attack.weapon==GasPulse.Acid && GasPulse.Repeated(attack))return;
                var cloud=Instantiate(attack.weapon==GasPulse.Acid?acid:attack.weapon is GasPulse.Pink or GasPulse.DeathPink?pink:venom,attack.End,Quaternion.identity,transform);
                cloud.gameObject.AddComponent<WorldVisualOrderBinding>().Initialize(orders,WorldVisualKind.Effect,
                    "cloud:"+attack.id,null,cloud.GetComponent<ParticleSystemRenderer>(),attack.level);
                cloud.Play();
                return;
            }
            var effect=Instantiate(prefab,transform,false);effect.name="Взрыв "+attack.id;
            var renderer=effect.GetComponentInChildren<SpriteRenderer>(true);
            string id="explosion:"+attack.id;
            effect.gameObject.AddComponent<WorldVisualOrderBinding>().Initialize(orders,WorldVisualKind.Effect,id,null,renderer,attack.level);
            effect.Initialize(session,attack.level,attack.Origin,id);flashes.Add(effect);Shown++;Created?.Invoke(effect);
        }
        public void AppendLights(List<WorldLightEmission> output,Rect? visibleArea)
        {
            for(int i=flashes.Count-1;i>=0;i--)
            {
                var effect=flashes[i];
                if(effect==null || !effect.TryGetFlash(out var emission)){flashes.RemoveAt(i);continue;}
                var size=Vector2.one*emission.Reach;
                if(!visibleArea.HasValue || visibleArea.Value.Overlaps(new Rect(emission.Position-size,2*size)))
                    output.Add(emission);
            }
        }
        internal static ExplosionVisual LoadEffect(string key)
        {
            var visual=GameAssets.Load<ExplosionVisual>("Presentation/"+key);
            if(!visual)throw new InvalidOperationException("Нет эффекта Presentation/"+key);
            visual.Validate();
            return visual;
        }

        internal void PlayQuake(ZombieQuakeMessage pulse)
        {
            string key=$"quake:{session.World.worldId}:{pulse.level}:{pulse.source}:{pulse.serial}";
            Play(quake,key,pulse.level,ZombieQuake.Center(pulse.position,pulse.serial),1,false);
        }

        internal void PlayNecroDeath(DamageResult death,Vector2 center)=>
            Play(necroBlast,$"necrblast:{death.world}:{death.actor}:{death.lifecycleSequence}",death.level,center,1,false);

        internal void PlayNecroCast(string world,ActorState actor,bool rising,int elapsedFrames)
        {
            var id=rising?$"necrblast2:{world}:{actor.id}:{actor.lifecycleSequence}":
                $"necrblast3:{world}:{actor.id}:{actor.lifecycleSequence}:{actor.creature.necromancer.attacks}";
            var center=actor.Position+Vector2.up*(Anatomy.Movement(actor).height*.5f);
            Play(rising?necroRise:necroCast,id,actor.level,center,1,false,elapsedFrames/30f);
        }

        internal void PlayBlood(DamageResult death,Vector2 center)=>
            Play(bloodBlast,"bloodblast:"+death.world+":"+death.actor+":"+death.lifecycleSequence,
                death.level,center,1,false);

        // A blast picture without damage (a destroyed turret's "miniexpl"), scaled down; nothing is recorded in the world.
        public void PlayCosmetic(string id,string level,Vector2 position,float scale,bool bale=false)=>
            Play(bale?baleBlast:prefab,id,level,position,scale,bale);
        private void Wave(GuardBlastMessage cue)=>Play(magicBlast,cue.id,cue.level,cue.position,1,false);
        private void Play(ExplosionVisual source,string id,string level,Vector2 position,float scale,bool bale,float initialAge=0)
        {
            if(level!=session.LocalActor?.level || !float.IsFinite(scale) || scale<=0 || !seen.Add(id)) return;
            recent.Enqueue(id);if(recent.Count>512) seen.Remove(recent.Dequeue());
            var effect=Instantiate(source,transform,false);effect.name="Взрыв (без урона) "+id;effect.transform.localScale=Vector3.one*scale;
            var renderer=effect.GetComponentInChildren<SpriteRenderer>(true);
            effect.gameObject.AddComponent<WorldVisualOrderBinding>().Initialize(orders,WorldVisualKind.Effect,"explosion:"+id,null,renderer,level);
            effect.Initialize(session,level,position,bale?"explosion:"+id:null);
            if(initialAge>0)effect.Draw(initialAge);
            if(bale)flashes.Add(effect);
            Shown++;Created?.Invoke(effect);
        }
        private void OnDestroy() {if(session!=null){session.AttackReceived-=Attack;session.GuardBlastReceived-=Wave;}}
    }
}
