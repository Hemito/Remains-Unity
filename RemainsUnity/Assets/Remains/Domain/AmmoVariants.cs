using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Remains.Content;

namespace Remains.Domain
{
    // One imported item record per variant. A magazine is homogeneous and stays with the item.
    public sealed class AmmoVariants
    {
        private static readonly Dictionary<string,AmmoVariants> profiles=new(StringComparer.Ordinal);
        private static readonly HashSet<string> families=new(StringComparer.Ordinal);
        public readonly string id,family,type;
        public readonly float damage,armor,knock,fire,pierce,retained;

        static AmmoVariants()
        {
            foreach(var entry in ExportedContentCatalog.Load().items)
            {
                if(entry.category!="item" || entry.ItemType!="a")continue;
                var xml=XElement.Parse(entry.rawXml);
                if(xml.Attribute("base")==null || xml.Attribute("mod")==null)continue;
                var variant=new AmmoVariants(entry.key,xml);
                profiles.Add(entry.key,variant);families.Add(variant.family);
            }
        }
        private AmmoVariants(string key,XElement xml)
        {
            id=key;family="item:"+(string)xml.Attribute("base");
            type=xml.Attribute("tipdam")==null?null:DamageTypes.FromOriginal((int)xml.Attribute("tipdam"));
            damage=(float?)xml.Attribute("damage")??1;armor=(float?)xml.Attribute("armor")??1;
            knock=(float?)xml.Attribute("knock")??1;fire=(float?)xml.Attribute("fire")??0;
            pierce=(float?)xml.Attribute("pier")??0;
            retained=Math.Clamp((float?)xml.Attribute("probiv")??0,0,1);
            if(!(damage>0 && armor>=0 && knock>=0 && fire>=0 && pierce>=0) || !float.IsFinite(damage+armor+knock+fire+pierce+retained))
                throw new InvalidOperationException("Некорректные данные варианта "+key);
        }
        private static string Key(string id)=>id==null || id.StartsWith("item:",StringComparison.Ordinal)?id:"item:"+id;
        public static AmmoVariants Find(string id)=>id==null?null:profiles.GetValueOrDefault(Key(id));
        public static bool Selectable(string id)=>id!=null && (Find(id)!=null || families.Contains(Key(id))) && WeaponCatalog.UsesAmmo(id);
        public static void Include(HashSet<string> ids,bool aliases)
        {
            foreach(var p in profiles.Values)
            {
                if(!ids.Contains(p.family) && !ids.Contains(p.family.Substring(5)))continue;
                ids.Add(p.id);
                if(aliases)ids.Add(p.id.Substring(5));
            }
        }
        public static bool Matches(string variant,string ammo)=>variant==null || Find(variant) is {} p && p.family==Key(ammo);
        public static bool CanSelect(ActorState actor,ItemStack stack)
        {
            if(actor==null || HeldItemSelection.HasSelection(actor) || actor.down || actor.health<=0 || actor.weaponInventoryVersion!=1 ||
                stack==null || !Selectable(stack.definition) || InventoryAvailability.Count(actor,stack)<=0 ||
                WeaponInventory.Selected(actor) is not {weaponState:not null} item || InventoryAvailability.Count(actor,item)!=1)return false;
            var def=WeaponCatalog.Get(item.definition);
            var family=Key(def.ammo);
            return family!=null && (Find(stack.definition)?.family??Key(stack.definition))==family &&
                Key(item.weaponState.SelectedVariant??def.ammo)!=Key(stack.definition);
        }
        public static bool Select(ActorState actor,ItemStack stack)
        {
            if(!CanSelect(actor,stack))return false;
            var item=WeaponInventory.Selected(actor);
            var state=item.weaponState;
            var def=WeaponCatalog.Get(item.definition);
            if(state.revision==long.MaxValue || state.rounds<0 || state.rounds>def.magazineSize || !Matches(state.SelectedVariant,def.ammo))return false;
            if(state.rounds>0)InventoryStacks.Add(actor,SharedInventory.Create(state.SelectedVariant??def.ammo,state.rounds));
            state.variant=Find(stack.definition)?.id;state.rounds=0;state.revision++;
            actor.weaponSelectionRevision++;actor.revision++;actor.lifecycleSequence++;
            return true;
        }

        public static string Selected(ActorState actor,string weapon)
        {
            if(actor is not {player:true,weaponInventoryVersion:1} || WeaponInventory.Selected(actor) is not {} item ||
                item.definition!=weapon)return null;
            return item.weaponState?.SelectedVariant;
        }
    }
}
