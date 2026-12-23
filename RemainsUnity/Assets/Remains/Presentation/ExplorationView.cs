using System;
using Remains.Content;
using Remains.Gameplay;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    [DefaultExecutionOrder(1100)] // After the camera, drawn eyes and the door/light publication.
    public sealed class ExplorationView : MonoBehaviour
    {
        public RawImage Fog,Map;
        private readonly ExplorationField field=new();
        private Texture2D mask,terrain,infraredMask;
        private static readonly int InfraredId=Shader.PropertyToID("_RemainsInfrared");
        public void Validate()
        {
            if(!Fog || !Map || Fog==Map || Fog.raycastTarget || Map.raycastTarget ||
                Fog.rectTransform.anchorMin!=Vector2.zero || Fog.rectTransform.anchorMax!=Vector2.one ||
                Fog.rectTransform.offsetMin!=Vector2.zero || Fog.rectTransform.offsetMax!=Vector2.zero ||
                Map.rectTransform.sizeDelta.x<=0 || Map.rectTransform.sizeDelta.y<=0)
                throw new InvalidOperationException("Обзор: неверные границы маски или миникарты.");
        }
        private PrototypeHud hud;
        private CoopSession session;
        private SimulationGeometry geometry;
        private Camera worldCamera;
        private Func<bool> artworkReady;
        private Func<FactoryLevelView> currentFactory;
        private Func<ActorState,RoomLayout,Vector2> viewpoint;
        private PolarDirectLight published;
        private Texture publishedMask;
        private ExplorationMemory memory;

        public static ExplorationView Attach(PrototypeHud hud,CoopSession session,SimulationGeometry geometry,Camera camera,Func<bool> artworkReady,
            Func<FactoryLevelView> currentFactory,Func<ActorState,RoomLayout,Vector2> viewpoint)
        {
            var prefab=GameAssets.Load<ExplorationView>("Presentation/Exploration");
            if(!prefab)throw new InvalidOperationException("Нет префаба Presentation/Exploration.");
            prefab.Validate();
            var view=Instantiate(prefab,hud.transform,false);
            view.transform.SetAsFirstSibling();
            view.hud=hud;view.session=session;view.geometry=geometry;view.worldCamera=camera;
            view.artworkReady=artworkReady;
            view.currentFactory=currentFactory;view.viewpoint=viewpoint;
            if(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                var memoryPrefab=GameAssets.Load<ExplorationMemory>("Presentation/ExplorationMemoryCamera");
                if(!memoryPrefab)throw new InvalidOperationException("Нет префаба Presentation/ExplorationMemoryCamera.");
                view.memory=Instantiate(memoryPrefab);
            }
            view.Cover(session.World!=null);
            return view;
        }
        private static Texture2D Texture(int width,int height,FilterMode filter)=>
            new Texture2D(width,height,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp,filterMode=filter};
        private void LateUpdate()
        {
            if(session==null)return;
            var actor=session.LocalActor;
            var room=geometry.Find(actor?.level);
            bool preparing=room==null || hud.RoomPresentationPending;
            var factory=currentFactory();
            if(factory!=null && (!ReferenceEquals(factory.Room,room) || factory.Light==null))preparing=true;
            Present(session.World,actor,preparing?null:room,preparing?0:geometry.OcclusionRevision(actor.level),
                !preparing && artworkReady(),!hud.BlocksGameplayInput && !hud.ContainerOpen,worldCamera,hud.FogEnabled,
                factory!=null && ReferenceEquals(factory.Room,room)?factory.Light?.Direct as PolarDirectLight:null);
        }

        private void Cover(bool inWorld)
        {
            if(memory)memory.Pause();
            Shader.SetGlobalFloat(InfraredId,0);
            published=null;publishedMask=null;Map.enabled=false;
            hud?.SetPipMap(null);
            Fog.texture=Texture2D.blackTexture;
            Fog.enabled=inWorld;
        }

        public void Present(WorldState state,ActorState actor,RoomLayout room,long revision,bool ready,bool showMap,Camera camera,bool fogEnabled=true,PolarDirectLight polar=null)
        {
            int rank=ProgressionCatalog.MemoryTier(actor?.progression);
            if(memory && (state==null || (actor!=null && rank==0)))memory.Clear();
            if(state==null || actor==null)
            {
                Cover(state!=null);
                if(state==null)field.Clear();
                return;
            }
            bool refreshed=room!=null && field.Refresh(state,actor,room,revision,ready,session?.Saves?.CharacterDirectoryPath);
            if(refreshed || (room!=null && ready && polar==null && published!=null))
            {
                if(!terrain)
                {
                    terrain=Texture(ExplorationField.MapWidth,ExplorationField.MapHeight,FilterMode.Point);
                    Map.texture=terrain;
                }
                // Authored rooms without a polar light scene still use their own exploration mask.
                if(polar==null)
                {
                    if(!mask)mask=Texture(ExplorationField.Size,ExplorationField.Size,FilterMode.Bilinear);
                    mask.SetPixels32(field.Fog);mask.Apply(false);
                }
                terrain.SetPixels32(field.Map);terrain.Apply(false);
            }
            // Keep the last published door frame only within the same room instance.
            // While loading a different room, cover the background but leave the HUD visible.
            bool visible=field.HasViewFor(state,actor,room);
            if(!visible){Cover(true);return;}
            Fog.enabled=fogEnabled;
            Map.enabled=showMap;
            hud?.SetPipMap(terrain,field,refreshed);
            bool infrared=ready && !actor.down && Stimulants.Add(actor.progression,"infravis")>0;
            Shader.SetGlobalFloat(InfraredId,infrared?1:0);
            if(!fogEnabled){if(memory)memory.Pause();return;}
            if(infrared)
            {
                // Show the current level only. No magical sight is stamped into permanent memory.
                if(memory)memory.Pause();
                if(!infraredMask)
                {
                    infraredMask=Texture(3,3,FilterMode.Point);
                    var black=Color.black;
                    infraredMask.SetPixels(new[]{black,black,black,black,Color.clear,black,black,black,black});
                    infraredMask.Apply(false,true);
                }
                Fog.texture=infraredMask;
                var uv=Viewport(Rect.MinMaxRect(room.left,room.bottom,room.right,room.top),
                    camera.transform.position,camera.orthographicSize,camera.aspect);
                Fog.uvRect=new Rect((uv.position+Vector2.one)/3,uv.size/3);
                return;
            }
            Rect bounds=field.Bounds;
            if(polar!=null)
            {
                if(ready)
                {
                    float half=camera.orthographicSize;
                    var size=new Vector2(half*camera.aspect,half)*2;
                    var view=new Rect((Vector2)camera.transform.position-size*.5f,size);
                    publishedMask=polar.Sight(viewpoint(actor,room),view);
                    published=polar;
                }
                else if(published!=polar){Cover(true);return;}
                bounds=polar.SightBounds;
            }
            else {published=null;publishedMask=mask;}
            if(memory && rank>0)
            {
                Fog.texture=memory.Prepare(state,actor,rank,camera,publishedMask,bounds,ready,refreshed,polar?.SightBuilds??0,
                    session?.Saves?.CharacterDirectoryPath,hud?.SketchMemory==true);
                bounds=memory.Bounds;
            }
            else Fog.texture=publishedMask;
            Fog.uvRect=Viewport(bounds,camera.transform.position,camera.orthographicSize,camera.aspect);
        }
        public static Rect Viewport(Rect bounds,Vector2 camera,float height,float aspect)
        {
            float width=height*aspect;
            return new Rect((camera.x-width-bounds.xMin)/bounds.width,(camera.y-height-bounds.yMin)/bounds.height,
                width*2/bounds.width,height*2/bounds.height);
        }
        private void OnDisable(){Shader.SetGlobalFloat(InfraredId,0);if(memory)memory.Pause();}
        private void OnDestroy()
        {
            field.Clear();
            if(memory){memory.Clear();Destroy(memory.gameObject);}
            if(Application.isPlaying)
            {
                if(infraredMask)Destroy(infraredMask);
                if(mask)Destroy(mask);
                if(terrain)Destroy(terrain);
            }
            else
            {
                if(infraredMask)DestroyImmediate(infraredMask);
                if(mask)DestroyImmediate(mask);
                if(terrain)DestroyImmediate(terrain);
            }
        }
    }
}
