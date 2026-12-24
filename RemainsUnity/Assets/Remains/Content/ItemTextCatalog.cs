using System;
using System.Collections.Generic;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Content
{
    [Serializable] public sealed class ItemTextDefinition
    {public string id,name,description;}
    [Serializable] public sealed class ItemTextManifest
    {public int schema;public ItemTextDefinition[] items;}

    // Presentation metadata only. This catalog never changes item actions or saved IDs.
    public sealed class ItemTextCatalog
    {
        public const string Resource="Content/item-text";
        public const string OriginalResource="Content/original-item-text";
        private static ItemTextCatalog loaded;
        private bool localized;
        private readonly Dictionary<string,string> missionAliases=new(StringComparer.Ordinal);
        private readonly HashSet<string> explicitOverrides=new(StringComparer.Ordinal);
        private readonly Dictionary<string,ItemTextDefinition> entries=new(StringComparer.Ordinal);
        private readonly HashSet<string> missing=new(StringComparer.Ordinal);
        private readonly Action<string> warning;
        public int Count=>entries.Count;
        public ItemTextCatalog(string json,Action<string> warning=null)
        {
            this.warning=warning??(message=>Debug.LogWarning(message));
            var manifest=StateJson.FromJson<ItemTextManifest>(json);
            if(manifest==null || manifest.schema!=1 || manifest.items==null || manifest.items.Length==0)
                throw new InvalidOperationException("Некорректный каталог русских текстов предметов: schema=1, непустой items обязательны.");
            foreach(var entry in manifest.items) Register(entry);
        }
        // Call explicitly during UI setup, then pass the cached instance to consumers.
        public static ItemTextCatalog Load()
        {
            if(loaded!=null) return loaded;
            var asset=GameAssets.Load<TextAsset>(Resource);
            if(asset==null) throw new InvalidOperationException("Нет каталога русских текстов предметов: "+Resource);
            var result=new ItemTextCatalog(asset.text);
            var original=GameAssets.Load<TextAsset>(OriginalResource);
            if(original==null)throw new InvalidOperationException("Нет исходных русских названий предметов: "+OriginalResource);
            result.ImportMissing(original.text);
            foreach(var entry in ExportedContentCatalog.Load().items)
                if(entry.category=="item" && result.entries.ContainsKey(entry.key) && ItemUseDetails.MissionInfo(entry)!=null)
                    result.missionAliases.Add(entry.sourceId,entry.key);
            result.localized=true;
            return loaded=result;
        }
        // Validate the complete incoming layer before changing this catalog. Explicit Unity/mod labels win.
        public void ImportMissing(string json)
        {
            var source=new ItemTextCatalog(json,warning);
            foreach(var entry in source.entries.Values)if(!Contains(entry.id))Register(entry);
        }
        // Both single-tier spells have their own ungraded localization entries in the original tables.
        private string InventoryTextKey(string id)=>id switch
        {
            "weapon:telebul:grade:0" or "weapon:udar:grade:0" when localized && !entries.ContainsKey(id)
                => "weapon:"+OriginalWeaponIds.SourceId(id),
            _=>id
        };
        public bool Contains(string id)=>id!=null && entries.ContainsKey(InventoryTextKey(Remains.Domain.ModelParts.IsPart(id)?Remains.Domain.ModelParts.Model(id):id));
        // Code mods register after Load; replacement is explicit and validated before mutation.
        public void Register(ItemTextDefinition entry,bool replace=false)
        {
            if(entry==null || string.IsNullOrWhiteSpace(entry.id) || entry.id!=entry.id.Trim() ||
                string.IsNullOrWhiteSpace(entry.name) || string.IsNullOrWhiteSpace(entry.description))
                throw new InvalidOperationException("Неполные русские тексты предмета: id="+entry?.id);
            if(!replace && entries.ContainsKey(entry.id)) throw new InvalidOperationException("Повтор русских текстов предмета: id="+entry.id);
            entries[entry.id]=new ItemTextDefinition {id=entry.id,name=entry.name,description=entry.description};
            if(localized)explicitOverrides.Add(entry.id);
        }
        private string TextId(string id)
        {
            if(!localized || string.IsNullOrEmpty(id) || explicitOverrides.Contains(id))return id;
            // Original orders also accept short IDs. Some of these have an old generic
            // description of their own. Never remap unrelated homonyms such as energy.
            if(missionAliases.TryGetValue(id,out var full))return full;
            if(Contains(id))return InventoryTextKey(id);
            if(id==Remains.Domain.LostPistol.Pistol)return Remains.Domain.LostPistol.TextId;
            if(Remains.Domain.AmmoVariants.Find(id) is {} variant)return variant.id;
            if(PaintPalette.Find(id) is {} paint)return paint.Id;
            if(Remains.Domain.ReturnRune.IsRune(id))return "item:retr";
            if(id is "rep" or "pin" || Remains.Domain.CraftingStation.PortableKind(id)!=null)return "item:"+id;
            if(CraftingCatalog.ModuleKey(id) is {} module)return module;
            if(Remains.Domain.LockTools.Kind(id)!=0 && !id.StartsWith("item:",StringComparison.Ordinal))return "item:"+id;
            return InventoryNotes.Key(id)??Restorative.Find(id)?.key??CarriedItemCatalog.Original.Find(id)?.id??StimulantCatalog.Canonical(id);
        }
        public string Name(string id,string context)
        {
            id=TextId(id);
            if(Remains.Domain.ModelParts.IsPart(id))
                return (localized?GameLocalization.Ui("workbench.parts"):"Детали")+" · "+Name(Remains.Domain.ModelParts.Model(id),context);
            if(id!=null && entries.TryGetValue(id,out var entry)) return !localized?entry.name:explicitOverrides.Contains(id)?GameLocalization.TranslateRussian(entry.name,context):GameLocalization.ItemName(id,entry.name,context);
            Warn(id,context,"название");return "["+(id??"<null>")+"]";
        }
        public string Description(string id,string context,Remains.Domain.CharacterProgression progress=null)
            =>Description(id,context,progress,Remains.Gameplay.KeyboardBindings.Defaults);
        public string Description(string id,string context,Remains.Domain.CharacterProgression progress,Remains.Gameplay.KeyboardBindings keys)
        {
            id=TextId(id);
            if(Remains.Domain.ModelParts.IsPart(id)) return Name(id,context)+" · × "+Remains.Domain.ModelParts.Price;
            if(id!=null && entries.TryGetValue(id,out var entry))
            {
                if(!localized)return entry.description;
                if(explicitOverrides.Contains(id))return GameLocalization.TranslateRussian(entry.description,context);
                return ItemUseDetails.Describe(this,id,entry.description,context,progress,keys);
            }
            Warn(id,context,"описание");return "["+(id??"<null>")+"]";
        }
        private void Warn(string id,string context,string field)
        {
            if(string.IsNullOrWhiteSpace(context)) throw new ArgumentException("Для неизвестного предмета нужен контекст обращения к текстам.",nameof(context));
            string key=field+"\n"+context+"\n"+id;
            if(missing.Add(key)) warning($"Нет русского текста предмета: id={id??"<null>"}, field={field}, context={context}, catalog={Resource}. Зарегистрируйте явные метаданные.");
        }
    }
}
