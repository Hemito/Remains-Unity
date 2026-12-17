using System;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Networking
{
    // One container per accepted swing, even across segments, saved games and host changes.
    public sealed class ContainerStrikeResolver
    {
        private readonly Dictionary<string,ContainerPointerIndex> grids=new();
        private readonly HashSet<ContainerState> local=new();
        private readonly HashSet<string> hits=new(StringComparer.Ordinal);
        private readonly Dictionary<string,bool> tools=new(StringComparer.Ordinal);
        private WorldState indexed;
        private FactoryLootCatalog catalog;

        public void Reset()
        {
            indexed=null;
            hits.Clear();grids.Clear();local.Clear();
        }
        // Build once at room admission, before the first swing. Restore receipts from that level only.
        public void Prepare(WorldState world,string level)
        {
            if(indexed!=world){Reset();indexed=world;}
            if(grids.ContainsKey(level))return;
            var grid=new ContainerPointerIndex();
            grid.Reconcile(world,level,WorldChangeKind.Identity,null);
            foreach(var box in grid.IndexedItems())
                if(box.shell!=null)hits.UnionWith(box.shell.appliedAttacks);
            grids.Add(level,grid);
        }

        internal void Moved(PropState prop)
        {
            if(prop is ContainerState && grids.TryGetValue(prop.level,out var grid))grid.Moved(prop,default);
        }

        private bool Supports(string weapon)
        {
            if(tools.TryGetValue(weapon,out bool allowed))return allowed;
            catalog??=GameAssets.Load<FactoryLootCatalog>("Content/FactoryLoot") ??
                throw new InvalidOperationException("Не загружен каталог заводских контейнеров.");
            string key="weapon:"+(weapon=="crowbar"?"mont":OriginalWeaponIds.SourceId(weapon));
            return tools[weapon]=catalog.source.TryItem(key,out _) && (int?)catalog.ItemXml(key).Attribute("crack")==1;
        }

        public bool Apply(WorldState world,RoomLayout room,ActorState actor,AttackEvent attack,WeaponDefinition weapon,double now,out int cost)
        {
            cost=0;
            if(actor is not {player:true,connected:true,down:false} || actor.health<=0 || actor.weapon!=weapon.id ||
                string.IsNullOrWhiteSpace(attack.id) || attack.radius!=Remains.Gameplay.MeleeSweep.ContactRadius ||
                !Supports(weapon.id) || !CoopSession.ValidStructuralSwing(room,actor,attack,weapon))return false;
            if(actor.weaponInventoryVersion==1 && (actor.equippedWeaponItem!=attack.weaponItem ||
                !WeaponInventory.Available(actor,weapon.id) || ModelParts.Condition(WeaponInventory.Selected(actor))<=0))return false;
            Prepare(world,actor.level);
            if(hits.Contains(attack.id))return false;
            var grid=grids[actor.level];
            grid.Query(world,actor.level,SurfaceContact.QueryBounds(attack.Origin,attack.End,attack.radius),local);
            if(local.Count==0)return false;
            ContainerState nearest=null;
            float first=MeleeTerrainOcclusion.ContactLimit(room,attack,true);
            foreach(var box in local)
            {
                if(!FactoryContainerLoot.CanPry(box) ||
                    SurfaceContact.Entry(((InventorySource)box).Bounds,attack.Origin,attack.End,attack.radius) is not float t ||
                    t>first || t==first && nearest!=null && StringComparer.Ordinal.Compare(box.id,nearest.id)>=0 ||
                    !MeleeTerrainOcclusion.IsReachable(room,attack,t,true) || WorldProps.Find(world,box.id)!=box)continue;
                nearest=box;
                first=t;
            }
            if(nearest==null || !FactoryContainerLoot.Pry(world,nearest,catalog,attack.id,weapon.MeleeStructureDamage,now,out int extraWear))return false;
            hits.Add(attack.id);
            cost=1+extraWear;
            return true;
        }
    }
}
