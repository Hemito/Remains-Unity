using System;
using Remains.Domain;
using UnityEngine;
using UnityEngine.Rendering;

namespace Remains.Presentation
{
    public sealed class InteractionOutlineSources
    {
        private readonly ActorVisualLayers actors;
        private readonly Func<string,ActorVisual> findBody;
        private readonly InteractionVisuals items;
        private readonly DoorVisuals doors;
        private readonly TravelPointVisuals travel;
        private readonly MechanismVisuals mechanisms;
        private readonly MineVisuals mines;
        private readonly HazardVisuals hazards;
        private readonly Func<string,SpriteRenderer> findCaptive;
        private InteractionKind lastKind;
        private string lastId,bodyActorId;
        private Renderer lastRenderer;
        private SortingGroup lastGroup;
        private ActorVisual lastBody;
        private WorldOutlineSource lastSource;
        public InteractionOutlineSources(ActorVisualLayers actors,Func<string,ActorVisual> findBody,InteractionVisuals items,DoorVisuals doors,TravelPointVisuals travel,MechanismVisuals mechanisms,MineVisuals mines,HazardVisuals hazards,Func<string,SpriteRenderer> findCaptive)
        {
            this.findCaptive=findCaptive??throw new ArgumentNullException(nameof(findCaptive));
            this.findBody=findBody??throw new ArgumentNullException(nameof(findBody));
            this.actors=actors??throw new ArgumentNullException(nameof(actors));this.items=items??throw new ArgumentNullException(nameof(items));
            this.doors=doors??throw new ArgumentNullException(nameof(doors));this.travel=travel??throw new ArgumentNullException(nameof(travel));
            this.mechanisms=mechanisms??throw new ArgumentNullException(nameof(mechanisms));
            this.mines=mines??throw new ArgumentNullException(nameof(mines));
            this.hazards=hazards??throw new ArgumentNullException(nameof(hazards));
        }
        public WorldOutlineSource Resolve(InteractionTarget target)
        {
            if(target.kind!=lastKind || target.id!=lastId)
            {
                lastKind=target.kind;lastId=target.id;lastRenderer=null;lastGroup=null;lastBody=null;lastSource=default;
                bodyActorId=target.kind==InteractionKind.Container && target.id!=null && target.id.StartsWith(InventorySource.BodyPrefix,StringComparison.Ordinal)?
                    target.id.Substring(InventorySource.BodyPrefix.Length):null;
            }
            if(target.kind==InteractionKind.Revival || bodyActorId!=null)
            {
                var id=bodyActorId??target.id;
                var group=id!=null && actors.TryGetGroup(id,out var actor)?actor.Sorting:null;
                var body=group!=null?findBody(id):null;
                if(group!=lastGroup || body!=lastBody) {lastGroup=group;lastBody=body;lastSource=WorldOutlineSource.ForBody(group,body);}
                return lastSource;
            }
            Renderer renderer=target.id==null?null:target.kind switch
            {
                InteractionKind.Container or InteractionKind.Pickup=>items.FindContainer(target.id)?.Artwork,
                InteractionKind.Door=>doors.Find(target.id)?.Artwork,
                InteractionKind.Map or InteractionKind.Exit=>travel.Find(target.id),
                InteractionKind.Panel when target.panel?.kind==PanelKind.RetreatingSafe=>items.FindContainer(target.id)?.Artwork,
                InteractionKind.Panel when target.panel?.kind==PanelKind.Captive=>findCaptive(target.id),
                InteractionKind.Panel when target.panel?.kind is PanelKind.Lift or PanelKind.Checkpoint=>travel.Find(target.id),
                InteractionKind.Mechanism=>mechanisms.FindButtonRenderer(target.id),
                InteractionKind.Mine=>mines.Find(target.id),
                InteractionKind.Hazard=>hazards.Find(target.id),
                _=>null
            };
            // Ownership is prepared when a view appears/replaces its frame. An
            // unchanged pointer target only does a dictionary lookup each frame.
            if(renderer!=lastRenderer || lastSource.Group==null)
            {lastRenderer=renderer;lastSource=WorldOutlineSource.ForRenderer(renderer,target.kind==InteractionKind.Container);}
            return lastSource;
        }
    }
}
