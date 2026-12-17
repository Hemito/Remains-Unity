using UnityEngine;
using UnityEngine.Rendering;

namespace Remains.Presentation
{
    // Actual presentation ownership, never a gameplay category inferred from an ID.
    public readonly struct WorldOutlineSource
    {
        public readonly SortingGroup Group;
        public readonly Renderer Artwork;
        private readonly bool requiresArtwork;
        private readonly bool outlineArtwork;
        private readonly ActorVisual body;
        private WorldOutlineSource(SortingGroup group,Renderer artwork,bool requiresArtwork,bool outlineArtwork,ActorVisual body=null) {this.body=body;Group=group;Artwork=artwork;this.requiresArtwork=requiresArtwork;this.outlineArtwork=outlineArtwork;}
        public static WorldOutlineSource ForRenderer(Renderer artwork,bool outlineArtwork=false)=>artwork==null?default:new(RenderSorting.FindOwner(artwork),artwork,true,outlineArtwork);
        public static WorldOutlineSource ForBody(SortingGroup group,ActorVisual body)=>body==null?default:new(group,null,false,false,body);
        // A visible frame may differ from the deliberately authored access volume.
        public Rect Bounds(Rect interactionBounds)
        {
            if(!ReferenceEquals(body,null))
                return body!=null && body.TryGetDrawnBounds(out var drawn)?ActorArtworkBounds.WorldRect(drawn):default;
            if(!outlineArtwork || Artwork==null) return interactionBounds;
            var bounds=Artwork.bounds;return new Rect(bounds.min.x,bounds.min.y,bounds.size.x,bounds.size.y);
        }
        public bool Visible=>Group!=null && Group.enabled && Group.gameObject.activeInHierarchy &&
            (!requiresArtwork || Artwork!=null && Artwork.enabled && !Artwork.forceRenderingOff && Artwork.gameObject.activeInHierarchy);
        public float Depth=>requiresArtwork?Artwork.bounds.center.z:Group.transform.position.z;
        // The highlight belongs to the live view only, even when its target is recorded.
        public int HighlightLayer=>GameLayer is ExplorationMemory.ActorLayer or ExplorationMemory.DetailLayer or ExplorationMemory.SceneryLayer?0:GameLayer;
        public int GameLayer=>requiresArtwork?Artwork.gameObject.layer:Group.gameObject.layer;
    }
}
