using System;
using UnityEngine;
using Remains.Domain;

namespace Remains.Presentation
{
    // visualPlayer.fetter (3839). Flash authored the chain along +X, 100 px from waist to anchor.
    internal static class FetterView
    {
        internal static SpriteRenderer Create(Transform parent)
        {
            const string asset="Presentation/Effects/Fetter";
            var prefab=Content.GameAssets.Load<SpriteRenderer>(asset);
            if(!prefab || !prefab.sprite || !prefab.sharedMaterial)
                throw new InvalidOperationException("Оковы игрока. Нет изображения или материала "+asset);
            var image=UnityEngine.Object.Instantiate(prefab,parent,false);
            image.sortingOrder=WorldVisualOrderPolicy.ActorPartOrder-1;
            return image;
        }

        internal static void Draw(SpriteRenderer image,ActorState actor)
        {
            var anchor=actor.player?CurseEffects.Chain(actor):null;
            image.enabled=anchor!=null && actor.level==anchor.level && actor.health>0;
            if(!image.enabled)return;
            var t=image.transform;
            var origin=new Vector3(actor.x,actor.y+.6f);
            var delta=t.parent.InverseTransformVector(new Vector3(anchor.x,anchor.y)-origin);
            t.position=origin;
            t.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg);
            t.localScale=new Vector3(delta.magnitude*.5f,1,1);
        }
    }
}
