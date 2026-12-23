using Remains.Domain;
using UnityEngine;

namespace Remains.Presentation
{
    // Hull and gun sprites use different AIR units. Keep the mount registration in sky metres.
    public sealed class ThunderBatteryView : MonoBehaviour
    {
        [SerializeField] SpriteRenderer housing,field;
        [SerializeField] WeaponView[] barrels;
        struct Part
        {
            public SpriteRenderer body,gun,shield;
            public void Each(System.Action<SpriteRenderer> apply)
            {
                apply(body);apply(gun);
                if(shield)apply(shield);
            }
        }
        Part[] mounts;
        bool shown;
        public void Configure(SpriteRenderer body,SpriteRenderer pole,WeaponView[] guns)
        {
            housing=body;field=pole;barrels=guns;
        }

        public void Prepare()
        {
            if(mounts!=null)return;
            var parts=new Part[ThunderBattery.Count];
            for(int i=0;i<parts.Length;i++)
            {
                var socket=ThunderBattery.At(i);
                var body=Instantiate(housing,transform,false);
                var barrel=Instantiate(barrels[socket.model-1],transform,false);
                barrel.Artwork.sortingOrder=body.sortingOrder+1;
                parts[i]=new Part{body=body,gun=barrel.Artwork,shield=socket.shield?Instantiate(field,transform,false):null};
                parts[i].Each(Hide);
            }
            mounts=parts;
        }
        static void Hide(SpriteRenderer r)=>r.enabled=false;

        public void Fit(Material material,float scale)
        {
            for(int i=0;i<mounts.Length;i++)
            {
                var part=mounts[i];
                var socket=ThunderBattery.At(i);
                Vector2 local=(socket.offset+Vector2.up*(ThunderFlight.Height/2))/scale;
                part.Each(r=>
                {
                    r.sharedMaterial=material;
                    r.transform.localPosition=local;
                    r.transform.localScale=Vector3.one/scale;
                });
                part.body.flipY=socket.lower;
                part.gun.transform.localScale=Vector3.one/(ThunderFlight.ExpandedScale*scale);
            }
        }
        public void Memory(int layer)
        {
            if(mounts==null)return;
            foreach(var part in mounts)part.Each(r=>ExplorationMemory.SetDetail(r,layer));
        }
        public void Draw(ActorState actor,bool visible)
        {
            if(mounts==null)return;
            var battery=ThunderFlight.Of(actor)?.battery;
            if(!visible || actor.down || battery==null)
            {
                if(shown)foreach(var part in mounts)part.Each(Hide);
                shown=false;
                return;
            }
            shown=true;
            for(int i=0;i<mounts.Length;i++)
            {
                var part=mounts[i];
                bool intact=battery.health[i]>0;
                if(part.body.enabled!=intact)
                {
                    part.body.enabled=part.gun.enabled=intact;
                    if(part.shield)part.shield.enabled=intact;
                }
                if(!intact)continue;
                part.gun.transform.localRotation=Quaternion.Euler(0,0,battery.angle[i]);
                part.gun.flipY=Mathf.Cos(battery.angle[i]*Mathf.Deg2Rad)<0;
            }
        }
    }
}
