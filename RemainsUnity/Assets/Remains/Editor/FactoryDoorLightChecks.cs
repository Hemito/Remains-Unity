using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Presentation;
using Remains.RoomFormat;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Debug=UnityEngine.Debug;

namespace Remains.Editor
{
    public static class FactoryDoorLightChecks
    {
        public static void RunHubPartitionBatch()
        {
            GameObject visual=null;
            bool previousProbe=RoomAuthoring.PartitionProbeEnabled;
            RoomAuthoring.PartitionProbeEnabled=true;
            int exit=0;
            try
            {
                var world=new WorldState();
                var source=RoomAuthoring.Load("hub");
                RoomContentInstaller.Apply(world,new RoomContentBatch {wallBlocks=WallBlockLayout.Read(source,"hub")});
                var room=source.CreateLayout(false);
                visual=AuthoredRoomVisual.Create("hub",room,world);
                var view=visual.GetComponent<FactoryLevelView>();
                var lower=room.wallBlocks.Single(block=>block.id=="range-lower-block");
                string lowerId=lower.WorldId("hub");
                string upperId=room.wallBlocks.Single(block=>block.id=="range-upper-block").WorldId("hub");
                var center=new Vector2(lower.x,lower.y+1);
                view.Synchronize(room,world,1);
                view.Focus(center);
                view.SetViewArea(new Rect(center.x-6,center.y-4,12,8));
                view.RenderMuzzleFlashes(null,null,null);
                var bounds=new Rect(lower.x,lower.y,lower.width,lower.height);
                var before=ReadAlpha(view.Light,bounds);
                if(!view.IsWallBlockVisible(lowerId) || !view.IsWallBlockVisible(upperId) || before<=0)
                    throw new InvalidOperationException("Перегородка тира не видна или не поглощает свет.");
                world.wallBlocks.Single(block=>block.id==lowerId).ApplyContact("art-check",12);
                view.Synchronize(room,world,2);
                view.RenderMuzzleFlashes(null,null,null);
                var after=ReadAlpha(view.Light,bounds);
                if(view.IsWallBlockVisible(lowerId) || !view.IsWallBlockVisible(upperId) || before<=after ||
                    view.PresentedDoorRevision!=2)
                    throw new InvalidOperationException($"Тир: изображение или свет не обновились, поглощение {before}/{after}.");
                Debug.Log($"Перегородка хаба: PASS, поглощение {before:F2} → {after:F2}, сосед виден.");
            }
            catch(Exception error) {Debug.LogException(error);exit=1;}
            finally
            {
                RoomAuthoring.PartitionProbeEnabled=previousProbe;
                if(visual!=null) UnityEngine.Object.DestroyImmediate(visual);
                EditorApplication.Exit(exit);
            }
        }

        public static void RunBatch()
        {
            try {Run();EditorApplication.Exit(0);}
            catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
        }
        public static void Run()
        {
            GameObject visual=null;
            try
            {
                // The factory content (mines, loot) reads the weapon catalog, as in the game.
                Anatomy.Load();WeaponCatalog.Load();
                var catalog=AssetDatabase.LoadAssetAtPath<FactoryCatalogAsset>(FactoryCatalogAuthoring.AssetPath);
                var world=new WorldState{seed=104};
                FactoryPreparation.Create(world,catalog,0);
                FactoryContentSources.Prepare(world,"factory:0");
                var source=RoomAuthoring.Load("factory:0",world);
                Remains.Editor.RegionWallChecks.InstallObstacles(world,source,"factory:0");
                var room=source.CreateLayout(false);
                visual=AuthoredRoomVisual.Create("factory:0",room,world);
                var view=visual.GetComponent<FactoryLevelView>();
                CheckFactoryConsumers(visual,world,room);
                view.Synchronize(room,world,1);
                view.Focus(new Vector2(room.spawnX,room.spawnY));
                view.SetViewArea(new Rect(room.spawnX-7,room.spawnY-4,14,8));
                view.RenderMuzzleFlashes(null,null,null);
                var light=view.Light;int readbacks=LightSpriteShapes.Readbacks;
                var states=world.doors.Where(door=>door.level==room.id).ToArray();
                var hatch=states.Where(door=>door.definition=="hatch1").OrderBy(door=>Vector2.Distance(door.Bounds.center,new Vector2(room.spawnX,room.spawnY))).First();
                bool initial=hatch.open;
                double closedAlpha=0,openAlpha=0;
                for(int i=0;i<4;i++)
                {
                    hatch.open=i%2==0;
                    var timer=Stopwatch.StartNew();
                    view.SyncDoors(states,2+i);
                    double alpha=ReadAlpha(light,hatch.Bounds);
                    timer.Stop();
                    if(!ReferenceEquals(view.Light,light) || LightSpriteShapes.Readbacks!=readbacks || !view.IsReady || view.AppliedDoorRevision!=2+i)
                        throw new InvalidOperationException("Обновление люка пересоздало свет уровня, повторило чтение формы или потеряло готовность/ревизию.");
                    if(view.PresentedDoorRevision!=1+i)throw new InvalidOperationException("Ревизия света сменилась до композиции кадра.");
                    view.RenderMuzzleFlashes(null,null,null);
                    if(view.PresentedDoorRevision!=2+i)throw new InvalidOperationException("Камера не опубликовала свет для новой ревизии двери.");
                    if(hatch.open) openAlpha=alpha;else closedAlpha=alpha;
                    Debug.Log($"Люк: open={hatch.open}, обновление света с GPU-синхронизацией {timer.Elapsed.TotalMilliseconds:F2} мс, чтений форм {readbacks}, поглощение в люке={alpha:F2}.");
                }
                hatch.open=initial;
                if(!(closedAlpha>openAlpha)) throw new InvalidOperationException("Открытый люк не убрал свою альфу препятствия из сцены света.");
                var block = new RoomWallBlock { id="lighting-check", x=room.spawnX, y=room.spawnY+.4f,
                    width=.4f, height=.8f, maxHealth=6, texture="texture:tStConcrete" };
                var state = new WallBlockState { id=block.WorldId(room.id), level=room.id, maxHealth=6, health=6 };
                room.wallBlocks=room.wallBlocks.Concat(new[]{block}).ToArray();
                world.wallBlocks.Add(state);
                var bounds=new Rect(block.x,block.y,block.width,block.height);
                view.Synchronize(room,world,6);
                double intact=ReadAlpha(light,bounds);
                if(view.IsWallBlockVisible(state.id)) throw new InvalidOperationException("Блок виден до публикации света.");
                view.RenderMuzzleFlashes(null,null,null);
                if(!view.IsWallBlockVisible(state.id)) throw new InvalidOperationException("Целый блок не появился после публикации света.");
                var sceneRevision=light.Scene.Revision;
                state.ApplyContact("light-check",6);
                view.Synchronize(room,world,7);
                double destroyed=ReadAlpha(light,bounds);
                if(!view.IsWallBlockVisible(state.id)) throw new InvalidOperationException("Блок исчез до публикации света.");
                view.RenderMuzzleFlashes(null,null,null);
                if(intact<=destroyed || light.Scene.Revision!=sceneRevision+1 ||
                    !ReferenceEquals(view.Light,light) || view.PresentedDoorRevision!=7 || view.IsWallBlockVisible(state.id))
                    throw new InvalidOperationException($"Блок не убрал поглощение локально: id={state.id}, альфа={intact}/{destroyed}.");
                Debug.Log($"Разрушаемый блок: PASS — поглощение {intact:F2} → {destroyed:F2}, один существующий свет завода.");
                Debug.Log("FactoryDoorLightChecks: PASS — один свет уровня, никаких повторных чтений форм, закрытие/открытие люка меняет поглощение в сцене света.");
            }
            finally
            {
                if(visual!=null){visual.GetComponent<FactoryLevelView>()?.Release();UnityEngine.Object.DestroyImmediate(visual);}
                FactoryContentSources.Clear();
            }
        }
        private static void CheckFactoryConsumers(GameObject visual,WorldState world,RoomLayout room)
        {
            var factory=visual.GetComponent<FactoryLevelRoot>();
            var sourceDoors=RoomDoorContent.Read(FactoryContentSources.Require(world,room.id),room.id).doors;
            var states=world.doors.Where(door=>door.level==room.id).ToArray();
            var geometry=DoorGeometry.Compose(room.platforms,states,room.id);
            foreach(var source in sourceDoors)
            {
                var door=states.SingleOrDefault(value=>value.id==source.id);
                if(door==null || door.Bounds!=source.Bounds)
                    throw new InvalidOperationException($"Дверь завода: источник и состояние расходятся: ID={source.id}, source={source.Bounds}, state={door?.Bounds}.");
                var surfaces=geometry.Where(surface=>surface.sourceDoorId==door.id).ToArray();
                if(surfaces.Length!=(door.Blocks?1:0) || door.Blocks &&
                    (surfaces[0].x!=door.x || surfaces[0].y!=door.y || surfaces[0].width!=door.width || surfaces[0].height!=door.height))
                    throw new InvalidOperationException($"Дверь завода: препятствие расходится с состоянием: ID={door.id}, bounds={door.Bounds}, open={door.open}, destroyed={door.Destroyed}, surfaces={surfaces.Length}.");
            }
            foreach(var picture in factory.Rooms.GetComponentsInChildren<RoomSpriteAuthoring>(true))
            {
                var renderer=picture.GetComponent<SpriteRenderer>();
                var owner=RenderSorting.FindOwner(renderer);
                if(owner==null || owner.gameObject!=visual || owner.sortingLayerID!=0 || owner.sortingOrder!=WorldVisualOrderPolicy.SceneryRoomOrder)
                    throw new InvalidOperationException($"Порядок завода: картинка {picture.name}, type={picture.Definition}, index={picture.Index}, order={renderer.sortingOrder}, owner={owner?.name} вне общей группы декораций.");
                if(picture.Kind!=RoomSpriteKind.Object || picture.Definition is not ("remains:obj:door1" or "remains:obj:door2" or "remains:obj:door3" or "remains:obj:hatch1")) continue;
                if(renderer.enabled) throw new InvalidOperationException($"Дверь завода: статическое изображение не скрыто: {picture.Definition}, index={picture.Index}, room={picture.transform.parent.parent.name}.");
            }
            Debug.Log($"Источники завода: PASS — {sourceDoors.Length} дверей, включая левый столбец и зеркала: одинаковые ID/границы состояния и препятствий; все картинки декора в общей группе, статические двери скрыты.");
        }
        // Total absorption of the level light scene inside a door's rectangle (level-local bounds of the root at the origin).
        internal static double ReadAlpha(LevelLight light,Rect door)
        {
            var scene=(RenderTexture)light.Scene.Texture;var texels=light.Scene.Texels(door);
            var previous=RenderTexture.active;
            var copy=new Texture2D(texels.width,texels.height,TextureFormat.RHalf,false,true);
            try
            {
                RenderTexture.active=scene;copy.ReadPixels(new Rect(texels.x,texels.y,texels.width,texels.height),0,0);
                double total=0;foreach(var pixel in copy.GetPixels()) total+=pixel.r;
                return total;
            }
            finally {RenderTexture.active=previous;UnityEngine.Object.DestroyImmediate(copy);}
        }
    }
}
