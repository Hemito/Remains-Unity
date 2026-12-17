using UnityEngine;

namespace Remains.Presentation
{
    // Only active instances listen. Inactive factory rooms pick up the current style on entry.
    public sealed class EnvironmentSprite : MonoBehaviour
    {
        private string id;
        private SpriteRenderer target;
        private Sprite original;
        private Material standard,halo;
        private bool subscribed;

        internal void Bind(string key,SpriteRenderer renderer,SpriteRenderer glow=null)
        {
            id=key;target=renderer;original=renderer.sprite;
            standard=renderer.sharedMaterial;halo=glow!=null?glow.sharedMaterial:null;
            if(isActiveAndEnabled)OnEnable();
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
            if(target!=null && target.sprite==original)target.sharedMaterial=standard;
            if(halo!=null)EnvironmentGraphics.Apply(halo,original,id,false);
        }
        internal void Refresh()
        {
            // Open frames are separate artwork. Never draw a closed box over one.
            if(!subscribed || target.sprite!=original)
            {
                if(halo!=null)EnvironmentGraphics.Apply(halo,original,id,false);
                return;
            }
            var updated=EnvironmentGraphics.Updated || EnvironmentGraphics.Quick?
                EnvironmentGraphics.Variant(standard,original,id):null;
            target.sharedMaterial=EnvironmentGraphics.Updated?updated:standard;
            if(halo!=null)EnvironmentGraphics.Apply(halo,original,id,EnvironmentGraphics.Updated);
        }
    }
}
