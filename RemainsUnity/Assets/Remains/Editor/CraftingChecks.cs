using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using UnityEngine;

namespace Remains.Editor
{
    public static class CraftingChecks
    {
        public static void ImportAndCheck()
        {
            FirearmAuthoring.ImportCrafted();
            CheckRecipes();
        }

        public static void Check()
        {
            CheckRepairs();
            CheckRecipes();
            CheckMovementAndAlarm();
            HostWorldChecks.RunPendingPerksBatch();
        }

        private static void CheckMovementAndAlarm()
        {
            var actor=new ActorState {id="caster",player=true,connected=true,progression=new CharacterProgression()};
            var room=new RoomLayout {id="magic",left=-10,right=10,bottom=-2,top=6,platforms=Array.Empty<RoomSurface>(),ladders=Array.Empty<RoomLadder>()};
            var magic=new Remains.Gameplay.MovementMagic();
            actor.progression.perks["selflevit"]=1;
            actor.progression.perks["spell_port"]=1;
            if(!Remains.Gameplay.MovementMagic.Hover(actor,room,0,1) || actor.mana!=85)
                throw new InvalidOperationException("Расход левитации.");
            room.levitationDisabled=true;
            if(Remains.Gameplay.MovementMagic.Hover(actor,room,1,1)) throw new InvalidOperationException("Запрет левитации.");
            actor.mana=100;
            bool Cast(bool held)=>magic.Teleport(actor,room,new Vector2(3,2),held,1);
            room.spatialMagicDisabled=true;
            if(Cast(true) || Cast(false) || actor.mana!=100) throw new InvalidOperationException("Запрет телепортации.");
            room.spatialMagicDisabled=false;
            if(Cast(true) || !Cast(false) || actor.x!=3 || actor.mana!=5 || Cast(true) || Cast(false))
                throw new InvalidOperationException("Заряд или перезарядка телепортации.");
            var world=new WorldState {worldId="alarm-check"};
            var box=new ContainerState {id="alarm",mineLevel=2,lockLevel=1,signalTrap=true,inspectionExperience=5,
                extensions=new System.Collections.Generic.Dictionary<string,Newtonsoft.Json.Linq.JToken>{["sourceObjectType"]="safe"}};
            ContainerAppearancePersistence.InitializeNew(box);
            world.containers.Add(box);
            box.items.Add(SharedInventory.Create("item:money",10));
            var hidden=SharedInventory.Create("item:bit",8);
            hidden.requiredLootPerk="test";
            box.items.Add(hidden);
            var catalog=GameAssets.Load<FactoryLootCatalog>("Content/FactoryLoot");
            float damage=(float)catalog.ItemXml("weapon:dinamit").Element("char").Attribute("destroy");
            bool Hit(string id)=>FactoryContainerLoot.DamageAlarm(world,box,catalog,id,damage,2);
            if(!Hit("first") || Hit("first") || box.shell.health!=1100) throw new InvalidOperationException("Повтор повреждения.");
            box=Remains.Serialization.StateJson.Copy(box);
            world.containers[0]=box;
            for(int i=1;i<12;i++) if(!Hit(i.ToString())) throw new InvalidOperationException("Повреждение после загрузки.");
            if(Hit("again") || world.factorySignals.Count!=1 || box.AlarmArmed || box.lockLevel!=0 ||
                box.inspectionExperience!=0 || !box.appearance.opened || box.items.Single().count!=4 ||
                world.containers.Count!=2 || world.containers[1].items.Single().count!=5 ||
                !world.factoryPanels[box.id].resolved) throw new InvalidOperationException("Повторная тревога или потеря лута.");
            Debug.Log("MovementMagic + AlarmContainer PASS");
        }

        public static void CheckRepairs()
        {
            WeaponCatalog.Load();
            Anatomy.Load();
            var hub=RoomLayout.Load("hub");
            var point=hub.stations.First(s=>s.kind=="work");
            var actor=new ActorState {id="player",player=true,connected=true,level="hub",weaponInventoryVersion=1,
                progression=new CharacterProgression(),Position=new Vector2(point.x,point.y)};
            var world=new WorldState();
            world.actors.Add(actor);
            foreach(var id in new[]{"armor.chitin","pistol"})
            {
                var item=SharedInventory.Create(id,1);
                if(id=="pistol") item.weaponState=new WeaponItemState {conditionFraction=.1,rounds=1};
                else item.armorDurability=-1;
                actor.inventory.Add(item);
                var plan=WorkbenchRepair.Preview(actor,item)??throw new InvalidOperationException("Нет ремонта "+id);
                bool Commit()=>WorkbenchRepair.TryCommit(world,actor,point,hub,item.id,"test:"+id);
                if(Commit()) throw new InvalidOperationException("Бесплатный ремонт.");
                var part=SharedInventory.Create(plan.part,2);
                actor.inventory.Add(part);
                actor.inventoryReservations[part.id]=2;
                if(Commit()) throw new InvalidOperationException("Потрачен резерв.");
                actor.inventoryReservations.Clear();
                if(!Commit() || Commit() || InventoryJournal.Count(actor,plan.part)!=1)
                    throw new InvalidOperationException("Ошибка оплаты "+id);
                var result=InventoryStacks.Find(actor,item.id);
                if(id=="pistol" ? result.weaponState.rounds!=1 || result.weaponState.conditionFraction!=plan.after :
                    !(result.armorDurability>0) || !WeaponItemReplication.Merge(actor.inventory,new(){item}) || !(result.armorDurability>0))
                    throw new InvalidOperationException("Ошибка восстановления "+id);
            }
            var piece=actor.inventory.Single(i=>i.definition=="armor.chitin");
            if(WorkbenchRepair.Next(actor,piece)!=null) throw new InvalidOperationException("Улучшение без перка.");
            for(int rank=1;rank<=2;rank++)
            {
                actor.progression.perks["uparmor"]=rank;
                var profile=WorkbenchRepair.Next(actor,piece)??throw new InvalidOperationException("Нет ступени брони "+rank);
                string request=WorkbenchRepair.Upgrade+piece.armorGrade+":"+piece.id;
                InventoryStacks.Add(actor,SharedInventory.Create(profile.RepairPart,profile.UpgradeCost));
                int before=InventoryJournal.Count(actor,profile.RepairPart);
                if(!WorkbenchRepair.Improve(world,actor,point,hub,request,"up"+rank) ||
                    WorkbenchRepair.Improve(world,actor,point,hub,request,"stale"+rank) ||
                    InventoryJournal.Count(actor,profile.RepairPart)!=before-profile.UpgradeCost)
                    throw new InvalidOperationException("Ошибка оплаты улучшения.");
                piece=InventoryStacks.Find(actor,piece.id);
                if(Remains.Serialization.StateJson.Copy(piece).armorGrade!=rank || WorkbenchRepair.Next(actor,piece)!=null)
                    throw new InvalidOperationException("Нарушен предел улучшения.");
            }
            var model=OriginalWeaponIds.Runtime("p10mm",0);
            string parts=ModelParts.Part(model);
            if(ModelParts.BaseModel("weapon:p10mm:grade:1")!=model || model!="pistol")
                throw new InvalidOperationException("Грейды не объединены.");
            var target=actor.inventory.Single(i=>i.definition==model);
            string key=ModelParts.Salvage+target.id;
            bool Run(string request,string op)=>ModelParts.TryCommit(world,actor,point,hub,request,op);
            actor.equippedWeaponItem=target.id;
            if(Run(key,"locked")) throw new InvalidOperationException("Разобран выбранный предмет.");
            actor.equippedWeaponItem=null;
            var saved=target.weaponState.conditionFraction;
            foreach(var pair in new[]{(0d,0),(.09999,0),(.1,1),(.9999,9),(1d,10)})
            {
                target.weaponState.conditionFraction=pair.Item1;
                if(ModelParts.Yield(actor,target)!=pair.Item2) throw new InvalidOperationException("Неверное количество деталей.");
            }
            target.weaponState.conditionFraction=saved;
            int amount=ModelParts.Yield(actor,target);
            int balance=InventoryJournal.Count(actor,parts);
            if(!Run(key,"exchange") || Run(key,"exchange") || amount<1 || amount>ModelParts.Price ||
                InventoryJournal.Count(actor,parts)!=balance+amount || InventoryStacks.Find(actor,target.id)!=null)
                throw new InvalidOperationException("Ошибка разборки.");
            actor.progression=Remains.Serialization.StateJson.Copy(actor.progression);
            if(!actor.progression.learnedModels.Contains(model)) throw new InvalidOperationException("Не сохранена модель.");
            InventoryStacks.Add(actor,SharedInventory.Create(parts,ModelParts.Price-balance-amount));
            string assembly=ModelParts.Restore+model;
            var learned=actor.progression;
            actor.progression=new CharacterProgression();
            if(Run(assembly,"unknown")) throw new InvalidOperationException("Сборка без знания модели.");
            actor.progression=learned;
            if(!Run(assembly,"rebuild") || Run(assembly,"rebuild") || InventoryJournal.Count(actor,parts)!=0 ||
                actor.inventory.Single(i=>i.definition==model).weaponState?.conditionFraction!=1)
                throw new InvalidOperationException("Ошибка обратной сборки.");
            if(!new InventoryArtwork().TryGet(parts,out _) || !DroppedItemShapeCatalog.TryGet(parts,out _))
                throw new InvalidOperationException("Нет изображения или формы деталей.");
            Debug.Log("WorkbenchRepair PASS");
        }

        public static void CheckRecipes()
        {
            WeaponCatalog.Load();
            Anatomy.Load();
            var hub=RoomLayout.Load("hub");
            Debug.Log("Crafting hub "+string.Join(",",hub.stations.Select(s=>s.kind+s.Bounds.center)));
            if(hub.stations.Length!=4 || hub.stations.Select(s=>s.id).Distinct().Count()!=4)
                throw new InvalidOperationException("Станции хаба не найдены.");
            var rules=GameplayRuleSet.CreateDefault();
            foreach(var station in hub.stations)
            {
                var player=new ActorState {id="player",actorType="pony",player=true,connected=true,level="hub",
                    Position=new Vector2(station.x,station.y)};
                var focus=InteractionSelection.Select(new WorldState(),player,rules,station.Bounds.center,room:hub);
                if(focus.station!=station) throw new InvalidOperationException("Станция недоступна по E "+station.id);
            }
            var art=new InventoryArtwork();
            var catalog=CraftingCatalog.Load();
            foreach(string hidden in new[]{"owl","owl_armor","owl_weapon","rollup"})
                if(catalog.Find("item:s_"+hidden)!=null) throw new InvalidOperationException("Доступна неподключённая схема "+hidden);
            int total=0,doubled=0,equipment=0,stackable=0,armor=0;
            foreach(var recipe in catalog.Recipes)
            {
                total++;
                if(recipe.alchemy) doubled++;
                var point=hub.stations.First(s=>s.kind==recipe.station);
                var actor=new ActorState {id="player",actorType="pony",player=true,connected=true,level="hub",
                    progression=new CharacterProgression(),Position=new Vector2(point.x,point.y)};
                var world=new WorldState();
                world.actors.Add(actor);
                if(!point.Accessible(actor,hub)) throw new InvalidOperationException($"Нет доступа к {point.id}, {point.kind}, {actor.BodyPosition}, {point.Bounds.center}");
                if(recipe.skill!=null) actor.progression.skills[recipe.skill]=ProgressionCatalog.Original.MaxSkillPoints(recipe.skill);
                actor.progression.perks["potmaster"]=1;
                void Give(string key,int amount)=>InventoryStacks.Add(actor,ExportedContentCatalog.Load().CreateFormalItem(key,0,amount));
                Give(recipe.scheme,1);
                foreach(var need in recipe.needs) Give(need.Key,need.Value*2);
                if(!recipe.implant && !art.TryGet(recipe.output,out _)) throw new InvalidOperationException("Нет значка "+recipe.output);
                if(recipe.TryCommit(world,actor,hub.stations.First(s=>s.kind!=point.kind),hub,"wrong"))
                    throw new InvalidOperationException("Создание на чужой станции.");
                if(recipe.rank>0)
                {
                    int points=actor.progression.skills[recipe.skill];
                    actor.progression.skills[recipe.skill]=0;
                    if(recipe.TryCommit(world,actor,point,hub,"low")) throw new InvalidOperationException("Не учтён навык "+recipe.scheme);
                    actor.progression.skills[recipe.skill]=points;
                }
                if(!art.TryGet(recipe.scheme,out _)) throw new InvalidOperationException("Нет значка схемы "+recipe.scheme);
                var part=actor.inventory.Last();
                actor.inventoryReservations[part.id]=part.count;
                if(recipe.TryCommit(world,actor,point,hub,"reserved")) throw new InvalidOperationException("Потрачен резерв.");
                actor.inventoryReservations.Clear();
                if(!recipe.TryCommit(world,actor,point,hub,"craft:1") || recipe.TryCommit(world,actor,point,hub,"craft:1") ||
                    (recipe.implant?!actor.progression.installedModules.Contains(recipe.output):InventoryJournal.Count(actor,recipe.output)!=recipe.amount*(recipe.alchemy?2:1)) ||
                    InventoryJournal.Count(actor,recipe.scheme)!=1 ||
                    recipe.needs.Any(pair=>InventoryJournal.Count(actor,pair.Key)!=pair.Value) ||
                    (recipe.unique || recipe.implant) && recipe.TryCommit(world,actor,point,hub,"craft:2"))
                    throw new InvalidOperationException("Ошибка обмена "+recipe.scheme);
                if(recipe.station!="work" || recipe.implant) continue;
                var result=actor.inventory.Single(i=>i.definition==recipe.output);
                if(!art.TryGet(result.definition,out _)) throw new InvalidOperationException("Нет изображения "+result.definition);
                if(ExportedWeaponItems.Working(result.definition) && result.weaponState!=null && result.count==1 && recipe.unique)
                    equipment++;
                else if(result.definition=="armor.chitin" && recipe.unique &&
                    result.armorDurability==ArmorProtectionCatalog.Current.Get(result.definition).MaximumDurability) armor++;
                else if((result.definition==HubTrade.PulseBomb || WeaponCatalog.IsGrenade(result.definition) || MineRules.PlacedWeapon(result.definition)!=null) &&
                    recipe.TryCommit(world,actor,point,hub,"craft:2") && InventoryJournal.Count(actor,recipe.output)==2*recipe.amount)
                    stackable++;
                else throw new InvalidOperationException("Некорректный результат "+recipe.scheme);
            }
            if(total!=71 || doubled!=9 || equipment!=10 || armor!=1 || stackable!=11) throw new InvalidOperationException($"Покрытие {total} / {doubled}");
            Debug.Log($"Crafting PASS recipes={total} alchemy={doubled}");
        }
    }
}
