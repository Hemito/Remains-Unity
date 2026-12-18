using System;
using UnityEngine;

namespace Remains.Presentation
{
    // Each button state has a separate prefab and a full-UV mesh. Subscribe only the visible state.
    [ExecuteAlways]
    public sealed class MechanismArtwork : MonoBehaviour
    {
        private Renderer target;
        private Material standard;
        private string key;
        private bool subscribed;

        public static void Bind(string definition,Renderer closed,Renderer opened)
        {
            if(!definition.StartsWith("base:",StringComparison.Ordinal)) return;
            string prefix="object:"+definition.Substring(5)+":";
            Attach(closed,prefix+"1");
            Attach(opened,prefix+"2");
        }

        private static void Attach(Renderer renderer,string id)
        {
            if(!EnvironmentGraphics.Supports(id)) return;
            if(renderer is SpriteRenderer sprite)
            {
                sprite.gameObject.AddComponent<EnvironmentSprite>().Bind(id,sprite);
                return;
            }
            if(renderer is not MeshRenderer || renderer.sharedMaterial==null || !renderer.sharedMaterial.HasProperty("_UpdatedTex"))
                throw new InvalidOperationException($"Кнопка {renderer.name}, кадр {id}: материал не поддерживает обновлённое оформление.");
            var style=renderer.gameObject.AddComponent<MechanismArtwork>();
            style.target=renderer;style.standard=renderer.sharedMaterial;style.key=id;
            if(style.isActiveAndEnabled)style.OnEnable();
        }

        private void OnEnable()
        {
            if(target==null || subscribed) return;
            EnvironmentGraphics.Changed+=Refresh;subscribed=true;Refresh();
        }
        private void OnDisable()
        {
            if(!subscribed) return;
            EnvironmentGraphics.Changed-=Refresh;subscribed=false;
            if(target!=null)target.sharedMaterial=standard;
        }
        private void Refresh()
        {
            var updated=EnvironmentGraphics.Updated || EnvironmentGraphics.Quick?
                EnvironmentGraphics.Variant(standard,null,key):null;
            target.sharedMaterial=EnvironmentGraphics.Updated?updated:standard;
        }
    }
}
