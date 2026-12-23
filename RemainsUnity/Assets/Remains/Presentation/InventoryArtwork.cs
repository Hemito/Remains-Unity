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
            StatuetteIcon.Set(image,id,sprite);
            image.enabled=found;
            if(!found && id!=null)
            {
                if(missing.Add(id)) Debug.LogWarning($"Нет иконки инвентаря для предмета {id}. Изображение пропущено, текст сохранён.");
            }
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
                    id=="item:rollup"?"item:cigars":id=="item:detoxin"?"item:medx":null;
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
