using Remains.Domain;
using System.Collections.Generic;
using UnityEngine;
namespace Remains.Presentation
{
    public abstract class ActorVisual : MonoBehaviour
    {
        internal bool SmallForm {get;set;}
        private System.Func<ActorState,ActorState> projection;
        public void ConfigurePresentationProjection(System.Func<ActorState,ActorState> value)=>projection=value;
        protected ActorState ProjectState(ActorState actor)=>projection?.Invoke(actor)??actor;
        public abstract string ActorId {get;}
        public abstract void Bind(ActorState actor);
        public virtual void SetMemoryLayer(int layer) { }
        public abstract void ApplyHeldAppearance(HeldPropColorSource colors);
        public abstract void AppendLightOccluders(List<LightOccluder> output);
        protected static void AppendSpriteOccluder(SpriteRenderer renderer,List<LightOccluder> output)
        {
            if(renderer==null || !renderer.enabled || renderer.forceRenderingOff || !renderer.gameObject.activeInHierarchy || renderer.sprite==null || renderer.color.a<=0) return;
            var matrix=renderer.transform.localToWorldMatrix*Matrix4x4.Scale(new Vector3(renderer.flipX?-1:1,renderer.flipY?-1:1,1));
            output.Add(new LightOccluder(renderer.sprite,matrix,renderer.color.a));
        }
        // Actual completed drawing, not a collision hull or a resampled actor pose.
        public virtual bool TryGetDrawnBounds(out Bounds bounds) {bounds=default;return false;}
        public virtual void SetVisible(bool visible)=>gameObject.SetActive(visible);
    }
}
