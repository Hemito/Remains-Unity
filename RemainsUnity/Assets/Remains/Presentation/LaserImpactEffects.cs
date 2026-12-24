using System;
using System.Collections.Generic;
using Remains.Gameplay;
using Remains.Networking;
using UnityEngine;
using Remains.Content;

namespace Remains.Presentation
{
    public sealed class LaserImpactEffects : MonoBehaviour
    {
        private sealed class Effect {public LaserImpactView view;public WorldVisualOrderBinding binding;public float age;public string level;}
        private readonly List<Effect> effects=new();
        private LaserImpactView prefab;
        private ProjectileController controller;
        private CoopSession session;
        private WorldVisualOrderTable orders;
        public void Initialize(CoopSession session,ProjectileController controller,WorldVisualOrderTable orderTable)
        {
            this.session=session;this.controller=controller;orders=orderTable??throw new ArgumentNullException(nameof(orderTable));
            prefab=GameAssets.Load<LaserImpactView>("Presentation/Effects/laser-impact");
            if(prefab==null) throw new InvalidOperationException("Не назначен префаб Presentation/Effects/laser-impact.");
            prefab.Validate();
            controller.ContactObserved+=Contact;
        }
        private void Contact(ProjectileContact contact)
        {
            if(contact.weapon!="energy" || session.LocalActor?.level!=contact.level) return;
            Flash(contact.level,"laser:"+contact.projectile+":"+(contact.target ?? contact.sourceDoorId ?? contact.surfaceTexture)+":"+contact.position.x.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+":"+contact.position.y.ToString("R",System.Globalization.CultureInfo.InvariantCulture),
                contact.position,null);
        }
        internal void Flash(string level,string id,Vector2 point,Sprite[] frames)
        {
            var view=Instantiate(prefab,transform);view.name=id;
            if(frames!=null)view.Frames=frames;
            var binding=view.gameObject.AddComponent<WorldVisualOrderBinding>();
            binding.Initialize(orders,WorldVisualKind.Effect,id,null,view.Artwork,level);
            view.transform.position=point;view.Draw(0);
            effects.Add(new Effect {view=view,binding=binding,level=level});
        }
        private void Update()=>Step(Time.deltaTime);
        public void Step(float dt)
        {
            for(int i=effects.Count-1;i>=0;i--)
            {
                var effect=effects[i];
                if(session.LocalActor?.level==effect.level && !session.Pause.IsPaused(effect.level)) effect.age+=Mathf.Max(0,dt);
                if(session.LocalActor?.level!=effect.level || !effect.view.Draw(effect.age))
                {effect.binding.Unbind();Release(effect.view.gameObject);effects.RemoveAt(i);}
            }
        }
        private void OnDestroy()
        {
            if(controller!=null) controller.ContactObserved-=Contact;
        }
        private static void Release(UnityEngine.Object value) {if(Application.isPlaying) Destroy(value);else DestroyImmediate(value);}
    }
}
