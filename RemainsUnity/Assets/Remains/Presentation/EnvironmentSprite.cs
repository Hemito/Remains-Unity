using UnityEngine;

namespace Remains.Presentation
{
    // Only active instances listen. Inactive factory rooms pick up the current style on entry.
    [ExecuteAlways]
    public sealed class EnvironmentSprite : MonoBehaviour
    {
        private string id;
        private SpriteRenderer target,glow;
        private Sprite original;
        private Material standard,variant,halo;
        private bool subscribed;

        internal void Bind(string key,SpriteRenderer renderer,SpriteRenderer glow=null)
        {
            target=renderer;this.glow=glow;
            SetFrame(key);
            if(isActiveAndEnabled)OnEnable();
        }

        internal void SetFrame(string key)
        {
            if(halo!=null)EnvironmentGraphics.Apply(halo,original,id,false);
            var current=target.sharedMaterial;
            if(current!=variant || standard==null)standard=current;
            id=key;original=target.sprite;
            halo=glow!=null?glow.sharedMaterial:null;
            Refresh();
        }

        private void OnEnable()
        {
            if(target==null || subscribed)return;
            EnvironmentGraphics.Changed+=Refresh;subscribed=true;Refresh();
        }
        private void OnDisable()
        {
            if(!subscribed)return;
            EnvironmentGraphics.Changed-=Refresh;subscribed=false;
            if(target!=null && variant!=null && target.sharedMaterial==variant)target.sharedMaterial=standard;
            if(halo!=null)EnvironmentGraphics.Apply(halo,original,id,false);
            variant=null;
        }
        internal void Refresh()
        {
            if(target==null){OnDisable();return;}
            bool available=subscribed && original!=null && target.sprite==original && EnvironmentGraphics.Supports(id);
            if(available && (EnvironmentGraphics.Updated || EnvironmentGraphics.Quick))
            {
                variant=EnvironmentGraphics.Variant(standard,original,id);
                target.sharedMaterial=EnvironmentGraphics.Updated?variant:standard;
            }
            else
            {
                if(variant!=null && target.sharedMaterial==variant)target.sharedMaterial=standard;
                variant=null;
            }
            if(halo!=null)EnvironmentGraphics.Apply(halo,original,id,available && EnvironmentGraphics.Updated);
        }
    }
}
