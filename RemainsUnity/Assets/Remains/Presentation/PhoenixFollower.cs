using System;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Presentation
{
    internal sealed class PhoenixFollower
    {
        float elapsed;
        PhoenixView view;
        string worldId,ownerId,level;

        // Creation happens on a campaign change or arrival, outside the animation step.
        public void Bind(WorldState world,string shown)
        {
            var pet=world?.campaign?.phoenix;
            if(pet is not {recalled:false,friend:{Length:>0}} || string.IsNullOrEmpty(shown) ||
                world.Find(pet.friend) is not {connected:true} owner || owner.level!=shown)
            {
                Clear();
                return;
            }
            if(view && worldId==world.worldId && ownerId==owner.id && level==shown)return;
            Clear();
            var model=GameAssets.Load<PhoenixView>(CampaignCast.Folder+"Phoenix");
            if(!model)throw new InvalidOperationException("Не найден префаб спутника для "+owner.id);
            view=UnityEngine.Object.Instantiate(model);
            view.gameObject.SetActive(false);
            worldId=world.worldId;
            ownerId=owner.id;
            level=shown;
        }

        public void Step(WorldState world,string shown,RoomLayout room,Networking.PhoenixPose pose,float delta)
        {
            if(!view)return;
            if(world?.worldId!=worldId || shown!=level || !pose.Matches(world,level) || pose.friend!=ownerId ||
                world.Find(ownerId) is not {connected:true,down:false,health:>0} owner ||
                owner.level!=level || !PhoenixCompanion.CanFollow(owner,room))
            {
                if(view.gameObject.activeSelf)view.gameObject.SetActive(false);
                return;
            }
            if(!view.gameObject.activeSelf)
            {
                elapsed=0;
                view.transform.position=pose.position;
                view.gameObject.SetActive(true);
            }
            elapsed=pose.perched?0:elapsed+delta;
            Vector2 previous=view.transform.position;
            view.transform.position=(previous-pose.position).sqrMagnitude>4?pose.position:
                Vector2.MoveTowards(previous,pose.position,delta*14);
            view.Picture.flipX=pose.left;
            if(pose.perched)view.Rest();
            else view.Fly(elapsed);
        }

        public void Clear()
        {
            if(view)
            {
                view.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(view.gameObject);
            }
            view=null;
            worldId=ownerId=level=null;
        }
    }
}
