using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using UnityEngine;
using UnityEngine.Rendering;

namespace Remains.Editor
{
    public static class ShadowPileChecks
    {
        public static void Run()
        {
            BodyShadowIndexChecks.Run();
            CheckPile();
            CheckGroups();
            CheckSources();
        }

        private static void CheckGroups()
        {
            var groups=new ProjectedShadowGroups();
            var masks=new ProjectedLightShadow[4096];
            for(int i=0;i<masks.Length;i++)
                masks[i]=new ProjectedLightShadow("lamp-"+(i%64),Texture2D.whiteTexture,
                    new Rect(i%64,i/64,1,1),1,i);
            groups.Prepare(masks,new[]{"lamp-7"});
            if(groups.Count!=64 || !groups.IsFlash("lamp-7") || groups.IsFlash("lamp-8"))
                throw new InvalidOperationException("Неверное разделение источников");
            for(int i=0;i<groups.Count;i++)
            {
                var group=groups[i];
                if(group.SourceId!="lamp-"+i || group.Masks.Count!=64 || group.Bounds!=new Rect(i,0,1,64))
                    throw new InvalidOperationException("Неверные границы группы "+group.SourceId);
                for(int j=0;j<64;j++)
                    if(group.Masks[j].Revision!=i+j*64)throw new InvalidOperationException("Изменён порядок масок");
            }
            groups.Prepare(new[]{masks[10]},null);
            if(groups.Count!=1 || groups.Find("lamp-7")!=null || groups.IsFlash("lamp-7") ||
                groups[0].Masks.Count!=1 || groups[0].Bounds!=masks[10].WorldBounds)
                throw new InvalidOperationException("Сохранились маски предыдущего кадра");
            Debug.Log("Группы теней: PASS — 4096 масок, 64 источника, порядок, границы и сброс.");
        }

        private static void CheckPile()
        {
            var parent=new GameObject("Проверка совпадающих теней предметов");
            try
            {
                var art=new PropArtwork();
                var index=new BodyShadowIndex();
                var player=new ActorState {level="factory:0"};
                var output=new List<(WorldVisualKind Kind,string Id,Vector2 Center,LightOccluder Shape,bool WallMounted)>();
                var area=new Rect(-3,-3,6,6);
                void Count(int expected)
                {
                    index.Collect(area,2,1.5f,output);
                    if(output.Count!=expected)throw new InvalidOperationException($"Стопка предметов: {output.Count} силуэтов вместо {expected}");
                }
                PropView Add(int i,float angle=0)
                {
                    var state=DroppedItemTransfer.Preview(player,"pile-"+i,"item:disc",Vector2.zero,Vector2.zero,angle);
                    var view=art.CreateContainerView(state);
                    view.transform.SetParent(parent.transform,true);
                    view.DrawMotion(state,"local",false,0);
                    index.Track(view,WorldVisualKind.Container,state.id);
                    return view;
                }
                var first=Add(0);
                var other=Add(1);
                for(int i=2;i<256;i++)Add(i);
                Count(1);
                index.Forget(first);
                Count(1);
                if(output[0].Id!="drop:pile-1")throw new InvalidOperationException("После подбора осталась старая тень");
                other.Artwork.color=new Color(1,1,1,.6f);
                Count(2);
                other.Artwork.color=Color.white;
                other.Artwork.flipX=true;
                Count(2);
                other.Artwork.flipX=false;
                var shifted=DroppedItemTransfer.Preview(player,"pile-1","item:disc",new Vector2(.001f,0),Vector2.zero);
                other.DrawMotion(shifted,"local",false,0);
                index.Track(other,WorldVisualKind.Container,shifted.id);
                Count(2);
                Add(256,30);
                Count(3);
                Debug.Log("Совпадающие тени: PASS — 256 предметов, подбор, прозрачность, отражение, сдвиг на 1 мм и поворот.");
            }
            finally {UnityEngine.Object.DestroyImmediate(parent);}
        }

        private static void CheckSources()
        {
            const int size=120;
            var scene=new LevelLightScene(new float[size,size],Vector2.zero,20,Array.Empty<LevelLightScene.ObjectSprite>());
            using var light=new LevelLight(scene,new LevelLightSources(Array.Empty<LevelLightSource>(),size,size),.2f);
            light.BuildAll();
            var context=new LightShaderContext();
            using var view=new LevelLightView(light,context);
            context.Activate();
            try
            {
                WorldLightEmission Source(string id,Color color)=>new WorldLightEmission(id,new[]{new Vector4(3,3,1,0)},
                    new Rect(2.99f,2.99f,.02f,.02f),color,.6f,4);
                var lights=new WorldLightEmission[2];
                Color Read(ProjectedLightShadow[] masks)
                {
                    view.Present(scene.WorldRect,null,masks,null,lights);
                    var t=Shader.GetGlobalTexture("_RemainsBackgroundRadiance");
                    var read=AsyncGPUReadback.Request(t,0,t.width/2,1,t.height/2,1,0,1,TextureFormat.RGBAFloat);
                    read.WaitForCompletion();
                    if(read.hasError)throw new InvalidOperationException("Нет данных освещения с GPU");
                    return read.GetData<Color>()[0];
                }
                ProjectedLightShadow Mask(string id,float opacity)=>new ProjectedLightShadow(id,Texture2D.whiteTexture,scene.WorldRect,opacity);
                // LevelLightComposite.SoftKnee is applied after masking. Compare in linear light.
                float Linear(float value)=>value<=1?value:1-Mathf.Log(2-value);
                foreach(float power in new[]{.2f,1f})
                {
                    lights[0]=Source("red",Color.red*power);
                    lights[1]=Source("green",Color.green*power);
                    var baseline=Read(null);
                    var red=Mask("red",.5f);
                    var pair=Read(new[]{red,Mask("green",.25f),red});
                    var one=Read(new[]{red});
                    var clean=Read(null);
                    float r=Linear(pair.r)/Linear(baseline.r),g=Linear(pair.g)/Linear(baseline.g);
                    if(!(baseline.r>.1f && baseline.g>.1f && baseline.r<2 && baseline.g<2 &&
                        (baseline.r>1)==(power==1) && Mathf.Abs(r-.5f)<.02f && Mathf.Abs(g-.75f)<.02f &&
                        Mathf.Abs(one.r-pair.r)<.01f && Mathf.Abs(one.g-baseline.g)<.01f &&
                        Mathf.Abs(clean.r-baseline.r)<.01f && Mathf.Abs(clean.g-baseline.g)<.01f))
                        throw new InvalidOperationException($"Маски источников: исходный {baseline}, обе {pair}, одна {one}, сброс {clean}");
                    Debug.Log($"Раздельные маски GPU: PASS — мощность {power}, красный {r:F3}, зелёный {g:F3}, сброс.");
                }
            }
            finally {context.Release();}
        }
    }
}
