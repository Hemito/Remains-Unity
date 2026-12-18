using System;
using System.Linq;
using Remains.Content;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Remains.Editor
{
    public static class ApprovedArtworkChecks
    {
        public static void RunBatch()
        {
            int failures=0;
            foreach(Action check in new Action[]{CheckFrames,EnvironmentTranslationChecks.Run,EnvironmentGraphicsChecks.Run,
                ApprovedObjectChecks.Run,EnvironmentTerrainChecks.Run,SwingDoorChecks.Run,TransitionDoorLightChecks.Run})
            {
                try {check();}
                catch(Exception error)
                {
                    Debug.LogError($"Оформление {check.Method.DeclaringType?.Name}: {error}");
                    failures++;
                }
            }
            if(failures!=0)throw new InvalidOperationException($"Проверки оформления с ошибками: {failures}.");
            Debug.Log("Оформление окружения: PASS");
        }

        public static void CheckFrames()
        {
            bool updated=EnvironmentGraphics.Updated,quick=EnvironmentGraphics.Quick;
            var art=AssetDatabase.LoadAssetAtPath<RoomTileArtAsset>("Assets/Remains/Rooms/Original/Tiles/TileArt.asset");
            var obj=new GameObject("Проверка кадров");
            var material=new Material(GameAssets.Load<Shader>("Presentation/WorldSprite"));
            try
            {
                EnvironmentGraphics.Set(true,true,false);
                var renderer=obj.AddComponent<SpriteRenderer>();
                renderer.sharedMaterial=material;
                var style=obj.AddComponent<EnvironmentSprite>();
                style.Bind(null,renderer);
                int count=0;
                var inventory=new InventoryArtwork();
                foreach(string id in new[]{"item:fan","item:kofe","item:rocket","item:p32","item:p32_2","item:p556_5","item:gren40_9","item:fuel_7"})
                {
                    var key=EnvironmentGraphics.ItemFrame(id);
                    if(key==null || key!=EnvironmentGraphics.ItemFrame(id.Substring(5)) || !EnvironmentGraphics.ArtworkTexture(key))
                        throw new InvalidOperationException($"Потерян кадр предмета {id}.");
                    renderer.sprite=inventory.Require(id);
                    style.SetFrame(key);
                    if(!renderer.sharedMaterial.IsKeywordEnabled("REMAINS_UPDATED") ||
                        renderer.sharedMaterial.GetTexture("_UpdatedTex")!=EnvironmentGraphics.ArtworkTexture(key))
                        throw new InvalidOperationException($"Не переключается рисунок {id}, кадр {key}.");
                }
                if(!GameAssets.Load<Texture2D>("Presentation/StoreKit/checkpoint-3164"))
                    throw new InvalidOperationException("Не импортирован корпус контрольной точки 3164.");
                foreach(string key in EnvironmentGraphics.FrameKeys.Where(k=>!k.StartsWith("item:",StringComparison.Ordinal)))
                {
                    var sprite=art.Tile(key).sprite;
                    if(!sprite)throw new InvalidOperationException("Нет исходного кадра "+key);
                    renderer.sprite=sprite;
                    style.SetFrame(key);
                    var current=renderer.sharedMaterial;
                    var uv=current.GetVector("_UpdatedUV");
                    var bounds=current.GetVector("_UpdatedBounds");
                    if(!current.IsKeywordEnabled("REMAINS_UPDATED") ||
                        current.GetTexture("_UpdatedTex")!=EnvironmentGraphics.ArtworkTexture(key) ||
                        renderer.sprite!=sprite || uv.x==0 || uv.y==0 || bounds.x>=bounds.z || bounds.y>=bounds.w)
                        throw new InvalidOperationException($"Сбой привязки {key}, UV {uv}, границы {bounds}.");
                    count++;
                }
                style.SetFrame(null);
                if(renderer.sharedMaterial!=material)throw new InvalidOperationException("Сохранился предыдущий кадр.");
                foreach(var name in new[]{"WorldSprite","WorldLit","HeldPropGlow","WorldTerrain","SwingDoor"})
                {
                    var shader=GameAssets.Load<Shader>("Presentation/"+name);
                    if(!shader || ShaderUtil.ShaderHasError(shader))
                        throw new InvalidOperationException("Ошибка шейдера "+name);
                }
                Debug.Log($"Привязки окружения: PASS, кадров {count}, уникальных текстур с материалами {EnvironmentGraphics.TextureCount}.");
            }
            finally
            {
                Object.DestroyImmediate(obj);
                EnvironmentGraphics.Set(updated,quick,false);
                Object.DestroyImmediate(material);
            }
        }
    }
}
