using System;
using System.Collections.Generic;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    public static partial class FactoryContainerLoot
    {
        public static bool DamageAlarm(WorldState world,ContainerState box,FactoryLootCatalog catalog,
            string attack,float damage,double now)
            =>box.AlarmArmed && DamageShell(world,box,catalog,attack,damage,now,out _);

        public static bool CanPry(ContainerState box)
        {
            if(box.trialSealed || box.definition=="term3" || box.lockLevel<=0 ||
                box.mineLevel>0 && !box.AlarmArmed || box.appearance is not {version:1,opened:false} ||
                string.IsNullOrEmpty(box.lootCategory) || box.lootCategory=="empty" ||
                LockSkillRules.Type(box)!=LockSkillRules.Mechanical ||
                box.extensions?.ContainsKey("sourceObjectType")!=true) return false;
            return !box.extensions.TryGetValue("sourcePlacementParameters",out var options) ||
                options is Newtonsoft.Json.Linq.JObject placement && placement["indestruct"]==null && placement["prize"]==null;
        }

        internal static bool Pry(WorldState world,ContainerState box,FactoryLootCatalog catalog,
            string attack,float damage,double now,out int extraWear)
        {
            extraWear=0;
            bool alarm=box.AlarmArmed;
            if(!CanPry(box) || !DamageShell(world,box,catalog,attack,damage,now,out extraWear))return false;
            if(alarm && box.shell.Destroyed)
                FactoryContentSources.Security(world,box.level)?.ReleaseRobots(world,((InventorySource)box).Bounds.center);
            return true;
        }

        private static bool DamageShell(WorldState world,ContainerState box,FactoryLootCatalog catalog,
            string attack,float damage,double now,out int extraWear)
        {
            extraWear=0;
            if(box.trialSealed || box.appearance is not {version:1,opened:false} ||
                box.extensions==null || !box.extensions.TryGetValue("sourceObjectType",out var type)) return false;
            var xml=catalog.DefinitionXml((string)type);
            if(xml.Attribute("prize")!=null) return false;
            float effective=damage-((float?)xml.Attribute("thre")??0);
            if(!float.IsFinite(effective) || effective<=0) return false;
            float hp=(float?)xml.Attribute("hp")??100;
            var shell=box.shell??new WallBlockState {id=box.id,level=box.level,health=hp,maxHealth=hp};
            var outcome=shell.ApplyContact(attack,effective);
            if(outcome is not (WallBlockDamageResult.Damaged or WallBlockDamageResult.Destroyed)) return false;
            box.shell=shell;
            WorldChanges.Mark(world,box);
            if(!shell.Destroyed) return true;
            bool alarm=box.AlarmArmed;
            extraWear=(int?)xml.Attribute("montdam")??5;

            // Interact.dieCont / LootGen.newLoot. The world has rolled these items already.
            var random=new Stream(world.worldId+"|"+world.seed+"|"+box.id+"|broken-v1");
            foreach(var item in box.items)
            {
                string key=item.definition;
                if(item.extensions!=null && item.extensions.TryGetValue("sourceDefinition",out var original)) key=(string)original;
                else if(key!=null && !key.Contains(':')) key="item:"+key;
                if(key is "item:money" or "item:bit") item.count/=2;
                else if(item.weaponState!=null)
                {
                    item.weaponState.conditionFraction=ModelParts.Condition(item)*.4;
                    item.weaponState.revision++;
                }
                else if(key!=null && !key.Contains(":grade:") && catalog.source.TryItem(key,out _) &&
                    (string)catalog.ItemXml(key).Attribute("tip") is "a" or "e" && random.Next()<.5) item.count=0;
            }
            // Hidden bonus stacks must stay behind the shared per-viewer filter.
            var bounds=((InventorySource)box).Bounds;
            var spilled=new HashSet<ItemStack>();
            foreach(var item in box.items)
            {
                if(item.count<=0 || item.requiredLootPerk!=null || item.requiredLootItem!=null) continue;
                if(!DroppedItemTransfer.HasPreparedShape(item.definition))
                {
                    Debug.LogWarning($"Предмет остался в открытом контейнере без формы выпадения: box={box.id}, item={item.id}, definition={item.definition}.");
                    continue;
                }
                var size=DroppedItemTransfer.Size(item.definition);
                int ordinal=spilled.Count;
                float offset=(ordinal%2==0?1:-1)*Math.Min(.5f,ordinal*.08f);
                var drop=new ContainerState {id="spill:"+box.id+":"+ordinal,definition="loose-item",
                    presentationItem=item.definition,level=box.level,x=bounds.center.x,y=bounds.center.y+size.y*.5f,
                    vx=offset,vy=.5f,width=size.x,height=size.y,anchorHeight=size.y*.5f,mass=.1f,generation=1,
                    items=new List<ItemStack> {item}};
                ContainerAppearancePersistence.InitializeNew(drop);
                spilled.Add(item);
                world.containers.Add(drop);
                WorldChanges.Mark(world,drop);
            }
            box.items.RemoveAll(i=>i.count<=0 || spilled.Contains(i));
            box.inspectionExperience=box.lockLevel=box.mineLevel=0;
            box.appearance.opened=true;
            box.appearance.revision++;
            FactoryContentSources.OpenSafeDoor(world,box);
            TrialProgress.Record(world,box.level,box.id,"box");
            if(!alarm)return true;
            if(!world.factoryPanels.TryGetValue(box.id,out var state)) world.factoryPanels[box.id]=state=new PanelState();
            state.resolved=true;
            FactorySecurity.Signal(world,new FactorySignal {id=box.id,level=box.level,x=bounds.center.x,y=bounds.yMin,started=now});
            return true;
        }
    }

    // Only the small set of armed containers is visited on a blast. Keep references
    // rather than initial coordinates, since the free-standing safe may move.
    public sealed class AlarmContainers
    {
        private WorldState indexed;
        private int count;
        private readonly Dictionary<string,List<ContainerState>> levels=new();
        private FactoryLootCatalog catalog;

        public void Blast(WorldState world,AttackEvent blast,float radius,GrenadeCoverVolume[] cover,double now,float? projectileDamage=null)
        {
            var security=FactoryContentSources.Security(world,blast.level);
            if(security==null) return;
            if(indexed!=world || count!=world.containers.Count)
            {
                levels.Clear();
                foreach(var c in world.containers)
                {
                    if(!c.AlarmArmed) continue;
                    if(!levels.TryGetValue(c.level,out var list)) levels[c.level]=list=new();
                    list.Add(c);
                }
                indexed=world;count=world.containers.Count;
            }
            if(!levels.TryGetValue(blast.level,out var boxes)) return;
            catalog??=GameAssets.Load<FactoryLootCatalog>("Content/FactoryLoot") ??
                throw new InvalidOperationException("Не загружен каталог заводских контейнеров.");
            float damage;
            if(projectileDamage.HasValue) damage=projectileDamage.Value;
            else
            {
                string source=blast.weapon.StartsWith("item:",StringComparison.Ordinal)?blast.weapon.Substring(5):blast.weapon;
                string key="weapon:"+source;
                if(!catalog.source.TryItem(key,out _)) return;
                damage=(float?)catalog.ItemXml(key).Element("char")?.Attribute("destroy")??0;
            }
            if(damage<=0) return;
            foreach(var box in boxes)
            {
                if(!box.AlarmArmed) continue;
                var area=((InventorySource)box).Bounds;
                var target=new Vector2(Mathf.Clamp(blast.End.x,area.xMin,area.xMax),Mathf.Clamp(blast.End.y,area.yMin,area.yMax));
                float distance=Vector2.Distance(blast.End,target);
                if(distance>=radius || !GrenadeRules.BlastClear(cover,blast.End,target)) continue;
                if(FactoryContainerLoot.DamageAlarm(world,box,catalog,blast.id,damage*Mathf.Min(1,2*(1-distance/radius)),now)
                    && box.shell.Destroyed) security.ReleaseRobots(world,area.center);
            }
        }
    }
}
