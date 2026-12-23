using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Presentation
{
    internal sealed class HiddenSafeView
    {
        readonly (Transform target,Vector3 position)[] parts;
        readonly SpriteRenderer spectre;
        public HiddenSafeView(FactoryLevelRoot factory)
        {
            var prefab=GameAssets.Load<SpriteRenderer>("Presentation/Effects/Spectre");
            if(!prefab || !prefab.sprite || !prefab.sharedMaterial)
                throw new InvalidOperationException("Не задан префаб призрака "+factory.Prepared.Level);
            spectre=UnityEngine.Object.Instantiate(prefab,factory.transform,false);
            spectre.sortingOrder=WorldVisualOrderPolicy.LastOrder(WorldVisualCategory.Npc);
            spectre.enabled=false;
            var painting=factory.Objects.Single(p=>p.Source.Id==HiddenSafe.Painting);
            var art=factory.ObjectArtwork(painting);
            if(art==null || art.Count==0)
                throw new InvalidOperationException("Отсутствует изображение картины "+painting.Id);
            parts=new (Transform,Vector3)[art.Count];
            for(int i=0;i<art.Count;i++)
            {
                var sprite=art[i];
                sprite.sortingOrder=WorldVisualOrderPolicy.LastOrder(WorldVisualCategory.OrdinaryObject);
                parts[i]=(sprite.transform,sprite.transform.localPosition);
            }
        }

        public void DrawSpectre(SpectreState state)
        {
            if(!state.Visible){spectre.enabled=false;return;}
            var pose=spectre.transform;
            pose.localPosition=spectre.enabled?Vector3.MoveTowards(pose.localPosition,state.Position,4*Time.deltaTime):state.Position;
            pose.localRotation=Quaternion.Euler(0,0,-state.tilt*state.facing);
            spectre.flipX=state.facing<0;
            spectre.enabled=true;
        }

        public void Draw(HiddenSafe state,double now)
        {
            Vector3 offset=state.Offset(now);
            foreach(var part in parts)part.target.localPosition=part.position+offset;
        }
    }
}
