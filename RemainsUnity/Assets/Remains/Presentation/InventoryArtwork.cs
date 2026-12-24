using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Remains.Content;

namespace Remains.Presentation
{
    public sealed class InventoryArtwork
    {
        private readonly Dictionary<string,Sprite> sprites;
        private static readonly Dictionary<Sprite,Sprite> iconFrames=new();
        private readonly ExportedContentCatalog exported;
        private readonly HashSet<string> missing=new();
        public IEnumerable<KeyValuePair<string,Sprite>> PreparedSprites=>sprites;
        public InventoryArtwork()
        {
            sprites=WeaponArtwork.Load();
            foreach(var asset in GameAssets.Load<WeaponAssetCatalog>("Content/WeaponCatalog").AllAssets())
            {
                var spell=asset.SpellIconSource;
                if(spell==null)continue;
                var icon=spell.LoadFrameNow(0);
                if(icon==null)throw new InvalidOperationException($"Нет первого кадра заклинания {asset.Id}, клип {spell.name}.");
                SpriteArtworkMaterial.Prepare(icon);
                sprites[asset.Id]=icon;
                // The casting animation shares a canvas with much larger later frames.
                var uv=asset.SpellIconUv;
                if(!(uv.width>0 && uv.height>0 && uv.xMin>=0 && uv.yMin>=0 && uv.xMax<=1 && uv.yMax<=1))
                    throw new InvalidOperationException($"Проверьте границы значка {asset.Id}, кадр {icon.rect}, UV {uv}.");
                if(!iconFrames.TryGetValue(icon,out var cached) || !cached)
                    FitFrame(asset.Id,icon,Rect.NormalizedToPoint(icon.rect,uv.min),Rect.NormalizedToPoint(icon.rect,uv.max));
            }
            var catalog=GameAssets.Load<InventoryIconAsset>("Original/Inventory/icons");
            if(catalog==null) throw new InvalidOperationException("Нет каталога иконок Original/Inventory/icons.");
            foreach(var entry in catalog.CreateLookup())
            {
                // Authored inventory icons explicitly take precedence over held artwork.
                // A stack throwable can have both a WeaponView and its own inventory icon.
                sprites[entry.Key]=entry.Value;
            }
            CosmeticItemArtwork.ApplyTo(sprites);
            exported=ExportedContentCatalog.Load();
        }
        public void Set(Image image,string id)
        {
            bool found=TryGet(id,out var sprite);
            // uGUI aligns a fitted Image to its pivot. Keep the authored slot edges fixed.
            var slot=image.rectTransform;
            var center=Vector2.one*.5f;
            if(slot.pivot!=center)
            {
                slot.anchoredPosition+=Vector2.Scale(center-slot.pivot,slot.sizeDelta);
                slot.pivot=center;
            }
            image.preserveAspect=true;
            StatuetteIcon.Set(image,id,found?IconFrame(id,sprite):null);
            image.enabled=found;
            if(!found && id!=null)
            {
                if(missing.Add(id)) Debug.LogWarning($"Нет иконки инвентаря для предмета {id}. Изображение пропущено, текст сохранён.");
            }
        }
        // A visualItem frame can be mostly transparent. Share its texture with the world
        // sprite, but fit only the baked visible area into the UI slot.
        private static Sprite IconFrame(string id,Sprite source)
        {
            if(iconFrames.TryGetValue(source,out var frame) && frame)return frame;
            if(!DroppedItemShapeCatalog.TryGet(id,out var shape) || shape.sprite!=source)return source;
            var canvas=source.rect;
            var origin=canvas.position+source.pivot;
            var min=origin+shape.opaqueBounds.min*source.pixelsPerUnit;
            var max=origin+shape.opaqueBounds.max*source.pixelsPerUnit;
            return FitFrame(id,source,min,max);
        }

        private static Sprite FitFrame(string id,Sprite source,Vector2 min,Vector2 max)
        {
            var canvas=source.rect;
            var crop=Rect.MinMaxRect(Mathf.Max(canvas.xMin,Mathf.Floor(min.x)-1),
                Mathf.Max(canvas.yMin,Mathf.Floor(min.y)-1),Mathf.Min(canvas.xMax,Mathf.Ceil(max.x)+1),
                Mathf.Min(canvas.yMax,Mathf.Ceil(max.y)+1));
            if(crop.width<=0 || crop.height<=0 || source.packed)
            {
                Debug.LogWarning($"Не удалось выделить рисунок значка {id}, спрайт {source.name}, кадр {canvas}, границы {crop}, атлас {source.packed}. Показан полный кадр.");
                return iconFrames[source]=source;
            }
            if(crop==canvas)return iconFrames[source]=source;
            var frame=Sprite.Create(source.texture,crop,Vector2.one*.5f,source.pixelsPerUnit,0,SpriteMeshType.FullRect);
            frame.name=source.name+" (UI)";
            frame.hideFlags=HideFlags.HideAndDontSave;
            return iconFrames[source]=frame;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ClearIconFrames()
        {
            foreach(var pair in iconFrames)
                if(pair.Value && pair.Value!=pair.Key)UnityEngine.Object.DestroyImmediate(pair.Value);
            iconFrames.Clear();
        }

        public bool TryGet(string id,out Sprite sprite)
        {
            sprite=null;if(id==null)return false;
            id=Remains.Domain.ModelParts.Artwork(id);
            if(sprites.TryGetValue(id,out sprite))return true;
            if(id=="item:tlevit" && sprites.TryGetValue("tlevit",out sprite))return true;
            if(id==Remains.Domain.HubTrade.PulseBomb && exported.TryIcon(Remains.Domain.HubTrade.PulseArtwork,0,out sprite))
            {
                if(missing.Add(id))Debug.LogWarning($"У {id} нет кадра visualItem, используется значок {Remains.Domain.HubTrade.PulseArtwork}.");
            }
            else if(!WeaponArtwork.TryGet(id,out sprite) && !exported.TryIcon(id,0,out sprite))
            {
                string category=id.StartsWith("item:potion_",StringComparison.Ordinal)?"item:potion_stim":
                    id=="item:rollup"?"item:cigars":id=="item:detoxin"?"item:medx":
                    DroppedItemShapeCatalog.TemporaryArtwork(id);
                if(category==null || !exported.TryIcon(category,0,out sprite)) return false;
                if(missing.Add(id)) Debug.LogWarning($"Нет собственного кадра {id}, показан значок категории {category}.");
            }
            SpriteArtworkMaterial.Prepare(sprite);sprites.Add(id,sprite);return true;
        }
        public Sprite Require(string id)=>TryGet(id,out var sprite)?sprite:
            throw new InvalidOperationException("Нет графики брошенного предмета: definition="+id);
        public void PrepareWorldMaterials()
        {foreach(var sprite in sprites.Values) SpriteArtworkMaterial.Prepare(sprite);}
    }
}
