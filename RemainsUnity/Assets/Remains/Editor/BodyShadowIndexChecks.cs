using System;
using System.Collections.Generic;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using UnityEngine;

namespace Remains.Editor
{
    public static class BodyShadowIndexChecks
    {
        public static void Run()
        {
            Anatomy.Load();ActorTypes.Load();WeaponCatalog.Load();PropCatalog.Load();
            const string level="factory:0";
            var world=new WorldState {seed=104,mechanismVersion=1,worldId="shadow-index"};
            var root=new GameObject("Проверка отбора теней");
            try
            {
                FactoryPreparation.Create(world,FactoryCatalogAsset.Load(),0);
                FactoryContentSources.Prepare(world,level);
                var layout=RoomPhysicalContent.Read(FactoryContentSources.Require(world,level),level);
                var artwork=new PropArtwork();
                var index=new BodyShadowIndex();
                var views=new List<(string id,PropView view)>();
                var result=new List<(WorldVisualKind Kind,string Id,Vector2 Center,LightOccluder Shape,bool WallMounted)>();
                foreach(var body in layout.props.Concat<PropState>(layout.containers))
                {
                    var view=body is ContainerState box?artwork.CreateContainerView(box):artwork.CreateView(body.definition,body.id,body.width);
                    view.transform.SetParent(root.transform,true);
                    view.DrawMotion(body,"local",false,0);
                    index.Track(view,body is ContainerState?WorldVisualKind.Container:WorldVisualKind.Prop,body.id);
                    views.Add((body.id,view));
                }
                int queries=0,visits=0,offscreen=0;
                void Compare(Rect area,float offset,float scale)
                {
                    index.Collect(area,offset,scale,result);
                    var expected=new List<string>();
                    foreach(var (id,view) in views)
                    {
                        var renderer=view.Artwork;
                        if(!renderer.enabled || renderer.forceRenderingOff || !renderer.gameObject.activeInHierarchy ||
                            renderer.sprite==null || renderer.color.a<=0)continue;
                        var bounds=renderer.bounds;
                        float extent=Mathf.Max(bounds.extents.x,bounds.extents.y);
                        float margin=view.ContainerArtwork?.WallMounted==true?.08f+extent*.025f:offset+extent*(scale-1);
                        if(!area.Overlaps(Rect.MinMaxRect(bounds.min.x-margin,bounds.min.y-margin,bounds.max.x+margin,bounds.max.y+margin)))continue;
                        if(!area.Overlaps(Rect.MinMaxRect(bounds.min.x,bounds.min.y,bounds.max.x,bounds.max.y)))offscreen++;
                        expected.Add(id);
                    }
                    if(!expected.SequenceEqual(result.Select(item=>item.Id)))
                        throw new InvalidOperationException($"Тени в {area}: ожидалось {expected.Count}, отобрано {result.Count}, пропуски {string.Join(",",expected.Except(result.Select(item=>item.Id)).Take(3))}.");
                    queries++;visits+=index.CandidateCount;
                }
                for(int i=0;i<views.Count;i+=37)
                {
                    var center=(Vector2)views[i].view.Artwork.bounds.center;
                    var area=new Rect(center-new Vector2(10,6),new Vector2(20,12));
                    Compare(area,1.5f,1.3f);
                    area.x+=.1f;
                    Compare(area,1.5f,1.3f);
                    Compare(area,4,2);
                }
                if(views.Count<1000 || offscreen==0 || visits>queries*views.Count/3)
                    throw new InvalidOperationException($"Недостаточная проверка теней: {views.Count}, {offscreen}, {visits}.");
                var body0=layout.props[0];
                var moving=views[0].view;
                var target=new Rect(-55,-35,12,10);
                Compare(target,2,1.5f);
                body0.x=-50;body0.y=-30;
                moving.DrawMotion(body0,"local",false,0);
                index.Track(moving,WorldVisualKind.Prop,body0.id);
                Compare(target,2,1.5f);
                if(!result.Any(s=>s.Id==body0.id))throw new InvalidOperationException("Предмет не вошёл в область теней");
                moving.SetVisible(false);
                Compare(target,2,1.5f);
                index.Forget(moving);views.RemoveAt(0);
                moving.SetVisible(true);
                Compare(target,2,1.5f);
                Debug.Log($"BodyShadowIndex PASS: {views.Count+1} тел, {queries} запросов, {visits} кандидатов, {offscreen} за краем.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                FactoryContentSources.Clear();
            }
            ActorProjectedShadowChecks.RunTimingChecks();
        }
    }
}
