using System;
using System.Collections.Generic;
using Remains.Domain;
using Remains.Persistence;
using UnityEngine;
using UnityEngine.Rendering;

namespace Remains.Presentation
{
    // Слои камеры памяти не меняют расчёт видимости или столкновений.
    public sealed class ExplorationMemory : MonoBehaviour
    {
        public const int SceneryLayer=30,DetailLayer=29,ActorLayer=28;
        const int SceneryMask=1<<SceneryLayer,GoodMask=SceneryMask|(1<<DetailLayer),PerfectMask=GoodMask|(1<<ActorLayer);

        // Layer zero is drawn by the game camera only. An observer cannot leave
        // a frozen copy of their own face or held equipment in a remembered room.
        public static int LayerForActor(ActorState actor,string observerId=null) =>
            !string.IsNullOrEmpty(observerId) && actor.id==observerId ? 0 :
            actor.player || (actor.turretControl==TurretControl.Normal && Content.ActorTypes.Get(actor.actorType).combatAi)
                ?ActorLayer:DetailLayer;

        // Only change the artwork, leaving glows, selection bars and other children on their own layers.
        public static void SetDetail(Renderer artwork,int layer=DetailLayer)
        {
            var obj=artwork.gameObject;
            if(obj.layer is 0 or DetailLayer or ActorLayer) obj.layer=layer;
        }

        // One pixel per saved sample, shared by the GPU and REM2.
        const int Density=ExplorationSnapshot.Density, Side=ExplorationSnapshot.Side, Capacity=160;
        readonly ExplorationUpload upload=new();
        [SerializeField] private Camera capture;
        [SerializeField] private ComputeShader shader;
        [SerializeField,Range(0,1),InspectorName("Смутные воспоминания — яркость")] float vague=.32f;
        [SerializeField,Range(0,1),InspectorName("Хорошая память — яркость")] float gray=.45f;
        [SerializeField,Range(0,1),InspectorName("Смутные воспоминания — размытие")] float blur=.85f;
        [SerializeField,Range(0,1),InspectorName("Идеальная память — яркость")] float color=.8f;

        public void Configure(Camera source,ComputeShader program)
        {
            capture=source;shader=program;
            capture.enabled=false;capture.orthographic=true;
            capture.cullingMask=SceneryMask;
            capture.clearFlags=CameraClearFlags.SolidColor;capture.backgroundColor=Color.black;
            capture.allowHDR=false;capture.allowMSAA=false;capture.useOcclusionCulling=false;
        }

        readonly Dictionary<(string level,int x,int y),ExplorationPage> pages=new();
        readonly LinkedList<ExplorationPage> dirty=new();
        ExplorationArchive archive;
        string profile,character,levelPath;
        float nextSave;
        readonly LinkedList<(string level,int x,int y)> recent=new();
        readonly Dictionary<(string level,int x,int y),LinkedListNode<(string level,int x,int y)>> nodes=new();
        RenderTexture image,result;
        Texture mask;
        string world,branch,player,level;
        int tier,write,read,detail,restore,refine,gather,outline;
        bool sketch;
        RenderTexture historyFrame,silhouettes;
        Vector2Int origin;
        Rect sourceUV;
        bool record;
        int previousSight;
        float refreshAt;
        readonly int[] dimensions=new int[2],offset=new int[2],region=new int[4];
        public Rect Bounds {get;private set;}
        public bool Loaded
        {
            get
            {
                foreach(var page in pages.Values)if(!page.Ready)return false;
                return true;
            }
        }

        void OnEnable()=>Initialize();
        public void Initialize()
        {
            if(!capture || !shader || capture.cullingMask is not (SceneryMask or GoodMask or PerfectMask))
                throw new InvalidOperationException("Память: проверьте камеру окружения, её слой и шейдер.");
            gather=shader.FindKernel("Gather");outline=shader.FindKernel("Outline");
            write=shader.FindKernel("Remember");read=shader.FindKernel("Recall");
            detail=shader.FindKernel("RestoreDetail");restore=shader.FindKernel("Restore");refine=shader.FindKernel("Refine");
            RenderPipelineManager.endCameraRendering-=Finish;
            RenderPipelineManager.endCameraRendering+=Finish;
            Camera.onPostRender-=AfterBuiltin;
            Camera.onPostRender+=AfterBuiltin;
        }
        void OnDisable()=>Shutdown();
        public void Shutdown()
        {
            RenderPipelineManager.endCameraRendering-=Finish;
            Camera.onPostRender-=AfterBuiltin;
            Clear();
        }
        public void Pause()
        {
            if(capture && capture.enabled)capture.enabled=false;
            mask=null;
        }
        public void Clear()
        {
            Pause();
            if(!image && !result && pages.Count==0 && archive==null)return;
            // Bound full-resolution readbacks and queued writes on profile change or shutdown.
            var batch=new List<ExplorationPage>(ExplorationArchive.BatchSize);
            void Drain()
            {
                foreach(var pending in batch)
                {
                    pending.Release();
                    LightTextureBudget.Release(pending.Texture);
                }
                batch.Clear();
                archive?.Flush();
            }
            foreach(var page in pages.Values)
            {
                page.Save(shader,restore,detail,true);
                batch.Add(page);
                if(batch.Count==ExplorationArchive.BatchSize)Drain();
            }
            Drain();
            upload.Clear();
            dirty.Clear();
            archive=null;profile=character=world=branch=player=level=levelPath=null;
            pages.Clear();recent.Clear();nodes.Clear();
            if(capture)capture.targetTexture=null;
            LightTextureBudget.Release(image);LightTextureBudget.Release(result);
            LightTextureBudget.Release(historyFrame);
            LightTextureBudget.Release(silhouettes);
            image=result=historyFrame=silhouettes=null;
        }
        static RenderTexture Allocate(int w,int h,string label,bool random=true)
        {
            var t=new RenderTexture(w,h,random?0:24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear)
            {name="Память: "+label,enableRandomWrite=random,wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
            try
            {
                LightTextureBudget.Track(t,(long)w*h*(random?4:8));
                if(!t.Create())throw new InvalidOperationException($"Не создана текстура {t.name}, {w}×{h}");
                return t;
            }
            catch{LightTextureBudget.Release(t);throw;}
        }

        public Texture Prepare(WorldState state,ActorState actor,int rank,Camera main,Texture fog,Rect fogBounds,bool ready,bool changed=true,int sight=0,
            string profilePath=null,bool sketchMemory=false)
        {
            if(world!=state.worldId || branch!=state.branchId || player!=actor.id || character!=actor.character || profile!=profilePath)
            {
                Clear();world=state.worldId;branch=state.branchId;player=actor.id;
                profile=profilePath;character=actor.character;
                if(profile!=null)archive=new ExplorationArchive(profile,character,world,branch,state.ancestors);
            }
            if(level!=actor.level)levelPath=archive?.Level(actor.level);
            bool refresh=changed || sketch!=sketchMemory || mask!=fog || record!=ready || tier!=rank || level!=actor.level || previousSight!=sight;
            sketch=sketchMemory;
            tier=rank;level=actor.level;mask=fog;record=ready;previousSight=sight;
            float half=main.orthographicSize;
            var size=new Vector2(half*main.aspect,half)*2;
            origin=Vector2Int.FloorToInt(((Vector2)main.transform.position-size*.5f)*Density)-Vector2Int.one;
            int w=Mathf.CeilToInt(size.x*Density)+3,h=Mathf.CeilToInt(size.y*Density)+3;
            var bounds=new Rect((Vector2)origin/Density,new Vector2(w,h)/Density);
            if(!refresh && result && bounds==Bounds && Time.unscaledTime<refreshAt)
            {
                if(capture.enabled)capture.enabled=false;
                return result;
            }
            Bounds=bounds;
            sourceUV=new Rect((Bounds.x-fogBounds.x)/fogBounds.width,(Bounds.y-fogBounds.y)/fogBounds.height,
                Bounds.width/fogBounds.width,Bounds.height/fogBounds.height);
            if(!image || image.width!=w || image.height!=h)
            {
                capture.targetTexture=null;
                LightTextureBudget.Release(image);
                image=Allocate(w,h,"окружение",false);
                capture.targetTexture=image;
            }
            int scale=sketch?2:1;
            if(!result || result.width!=w*scale || result.height!=h*scale)
            {
                LightTextureBudget.Release(result);
                result=Allocate(w*scale,h*scale,"туман");
            }
            // In sketch mode the output itself is scratch space until Outline runs.
            if(silhouettes && (sketch || rank==1 || silhouettes.width!=2*w || silhouettes.height!=2*h))
            {
                LightTextureBudget.Release(silhouettes);
                silhouettes=null;
            }
            if(!sketch && rank>1 && !silhouettes)silhouettes=Allocate(2*w,2*h,"силуэты");
            if(historyFrame && (!sketch || historyFrame.width!=w || historyFrame.height!=h))
            {
                LightTextureBudget.Release(historyFrame);
                historyFrame=null;
            }
            if(sketch && !historyFrame)historyFrame=Allocate(w,h,"контуры памяти");
            int layers=rank switch
            {
                1=>SceneryMask,2=>GoodMask,3=>PerfectMask,
                _=>throw new ArgumentOutOfRangeException(nameof(rank),rank,"Неизвестная ступень памяти.")
            };
            if(capture.cullingMask!=layers)capture.cullingMask=layers;
            capture.depth=main.depth-1;
            capture.nearClipPlane=main.nearClipPlane;capture.farClipPlane=main.farClipPlane;
            capture.orthographicSize=Bounds.height*.5f;capture.aspect=(float)w/h;
            capture.transform.SetPositionAndRotation(new Vector3(Bounds.center.x,Bounds.center.y,main.transform.position.z),main.transform.rotation);
            capture.enabled=true;
            return result;
        }

        ExplorationPage Page(int x,int y,CommandBuffer cmd)
        {
            var key=(level,x,y);
            if(pages.TryGetValue(key,out var page))
            {
                var node=nodes[key];recent.Remove(node);recent.AddFirst(node);
                return page;
            }
            RenderTexture t;
            if(pages.Count==Capacity)
            {
                var last=recent.Last.Value;
                var previous=pages[last];
                if(previous.QueueNode.List!=null)dirty.Remove(previous.QueueNode);
                previous.Save(shader,restore,detail,true);
                previous.Release();
                t=previous.Texture;pages.Remove(last);nodes.Remove(last);recent.RemoveLast();
            }
            else t=Allocate(Side,Side,"участок");
            page=new ExplorationPage(t,archive,levelPath,x,y,upload);
            pages.Add(key,page);nodes.Add(key,recent.AddFirst(key));
            cmd.SetRenderTarget(t);cmd.ClearRenderTarget(false,true,Color.clear);
            cmd.SetRenderTarget(image);
            return page;
        }

        void AfterBuiltin(Camera rendered)
        {
            if(GraphicsSettings.currentRenderPipeline==null && rendered==capture && mask)
            {
                if(record && tier>1)throw new InvalidOperationException("Память предметов требует активного конвейера URP.");
                Complete(rendered);
            }
        }
        void Finish(ScriptableRenderContext context,Camera rendered)
        {
            if(rendered!=capture || !mask)return;
            if(record && tier>1)MemorySilhouettes.Draw(context,capture,sketch?result:silhouettes);
            Complete(rendered);
        }
        public int Captures {get;private set;}
        void Complete(Camera rendered)
        {
            if(rendered!=capture || !mask)return;
            var cmd=CommandBufferPool.Get("Память окружения");
            try
            {
                Compose(cmd,image);
                Graphics.ExecuteCommandBuffer(cmd);
                if(dirty.Count>0 && Time.unscaledTime>=nextSave)
                {
                    var page=dirty.First.Value;
                    dirty.RemoveFirst();
                    page.Save(shader,restore,detail,false);
                    if(page.Dirty)dirty.AddLast(page.QueueNode);
                    nextSave=Time.unscaledTime+.5f;
                }
                Captures++;
                refreshAt=Time.unscaledTime+.2f;
            }
            finally{CommandBufferPool.Release(cmd);}
        }

        void Compose(CommandBuffer cmd,Texture scenery)
        {
            int w=image.width,h=image.height;
            dimensions[0]=w;dimensions[1]=h;
            cmd.SetComputeIntParams(shader,"_Dimensions",dimensions);
            cmd.SetComputeVectorParam(shader,"_FogUV",new Vector4(sourceUV.x,sourceUV.y,sourceUV.width,sourceUV.height));
            cmd.SetComputeFloatParam(shader,"_Brightness",tier==1?vague:tier==2?gray:color);
            cmd.SetComputeFloatParam(shader,"_Blur",tier==1?blur:0f);
            cmd.SetComputeIntParam(shader,"_Monochrome",tier<3?1:0);
            // Gather adjacent pages before drawing lines so a page boundary cannot create an edge.
            int display=sketch?gather:read;
            if(!sketch)cmd.SetComputeTextureParam(shader,read,"_Fog",mask);
            cmd.SetComputeTextureParam(shader,display,"_Result",sketch?historyFrame:result);
            if(record)
            {
                cmd.SetComputeIntParam(shader,"_HasObjects",tier>1?1:0);
                Texture shapes=tier==1?Texture2D.blackTexture:sketch?result:silhouettes;
                cmd.SetComputeTextureParam(shader,write,"_Shapes",shapes);
                cmd.SetComputeTextureParam(shader,refine,"_Shapes",shapes);
                cmd.SetComputeTextureParam(shader,write,"_Fog",mask);
                cmd.SetComputeTextureParam(shader,write,"_Scenery",scenery);
            }
            for(int y=0;y<h;)
            {
                int py=Mathf.FloorToInt((origin.y+y)/(float)Side),sy=origin.y+y-py*Side;
                int height=Math.Min(h-y,Side-sy);
                for(int x=0;x<w;)
                {
                    int px=Mathf.FloorToInt((origin.x+x)/(float)Side),sx=origin.x+x-px*Side;
                    int width=Math.Min(w-x,Side-sx);
                    var saved=Page(px,py,cmd);
                    var page=saved.Texture;
                    region[0]=x;region[1]=y;region[2]=width;region[3]=height;
                    offset[0]=sx;offset[1]=sy;
                    cmd.SetComputeIntParams(shader,"_Region",region);
                    cmd.SetComputeIntParams(shader,"_Offset",offset);
                    if(record && archive!=null && saved.QueueNode.List==null)dirty.AddLast(saved.QueueNode);
                    saved.Prepare(cmd,shader,restore,detail,refine,scenery,record,width,height);
                    if(record)
                    {
                        cmd.SetComputeTextureParam(shader,write,"_Page",page);
                        cmd.DispatchCompute(shader,write,(width+7)/8,(height+7)/8,1);
                    }
                    cmd.SetComputeTextureParam(shader,display,"_History",page);
                    cmd.DispatchCompute(shader,display,(width+7)/8,(height+7)/8,1);
                    x+=width;
                }
                y+=height;
            }
            if(sketch)
            {
                cmd.SetComputeTextureParam(shader,outline,"_Fog",mask);
                cmd.SetComputeTextureParam(shader,outline,"_History",historyFrame);
                cmd.SetComputeTextureParam(shader,outline,"_Result",result);
                cmd.DispatchCompute(shader,outline,(w+7)/8,(h+7)/8,1);
            }
        }
    }
}
