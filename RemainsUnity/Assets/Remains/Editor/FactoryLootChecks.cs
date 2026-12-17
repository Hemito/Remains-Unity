using System;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using Remains.Serialization;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    public static class FactoryLootChecks
    {
        public static void CheckLightLootAndHud()
        {
            WeaponCatalog.Load();GameLocalization.Initialize();
            CombatHudPrefabChecks.Run();
            Run();
        }
        private static void CheckSafeIntegrity(WorldState world)
        {
            foreach(var (type,expected) in new[]{("safe",16f),("wallsafe",13f),("locker",10f)})
            {
                var boxes=world.containers.Where(c=>c.lockLevel>0 && LockSkillRules.Type(c)==LockSkillRules.Mechanical &&
                    (string)c.extensions["sourceObjectType"]==type).ToArray();
                Require(boxes.Length>0 && boxes.All(c=>FactoryContainerLoot.MechanicalIntegrity(c)==expected),
                    $"Прочность {type}, найдено {boxes.Length}, ожидается {expected}.");
                var copy=StateJson.Copy(boxes[0]);
                copy.signalTrap=false;
                copy.trialSealed=false;
                var viewer=new ActorState {id="visitor",player=true,connected=true,level=copy.level,Position=copy.Position};
                Require(ContainerAccess.Rejection(viewer,copy)!=null,"Доступ к запертому контейнеру "+type);
                int difficulty=copy.lockLevel;
                copy.lockLevel=0;
                Require(ContainerAccess.Rejection(viewer,copy)==null,"Доступ не вернулся после открытия "+type);
                copy.lockLevel=difficulty;
                foreach(float? remaining in new float?[]{null,4.5f,0f})
                {
                    copy.lockHealth=remaining;
                    Require(FactoryContainerLoot.MechanicalIntegrity(StateJson.Copy(copy))==(remaining??expected),
                        $"Потерян износ замка {type} после загрузки.");
                }
                copy.lockHealth=null;
                copy.extensions["sourcePlacementParameters"]["lockhp"]="23";
                Require(FactoryContainerLoot.MechanicalIntegrity(copy)==23,"Переопределение прочности "+type);
                Debug.Log($"Прочность замков PASS {type}: {boxes.Length}, запас {expected}.");
            }
        }
        private static void CheckContainerStrikes(WorldState factory)
        {
            var box=StateJson.Copy(factory.containers.First(c=>c.lockLevel>0 &&
                (string)c.extensions["sourceObjectType"]=="locker" && LockSkillRules.Type(c)==LockSkillRules.Mechanical));
            box.mineLevel=0;
            box.items.Clear();
            box.items.Add(SharedInventory.Create("item:money",20));
            var loot=SharedInventory.Create("spear",1);
            loot.weaponState=new WeaponItemState {conditionFraction=.75};
            box.items.Add(loot);
            var bonus=SharedInventory.Create("item:money",4);
            bonus.requiredLootPerk="test-only";
            box.items.Add(bonus);
            for(int i=0;i<24;i++)box.items.Add(SharedInventory.Create("p10",10));
            var world=new WorldState {worldId="container-strike",seed=104};
            world.containers.Add(box);
            var actor=new ActorState {id="player",player=true,connected=true,level=box.level,weaponInventoryVersion=1};
            var tool=SharedInventory.Create("crowbar",1);
            tool.weaponState=new WeaponItemState {conditionFraction=1};
            actor.inventory.Add(tool);
            actor.equippedWeaponItem=tool.id;
            var origin=Remains.Gameplay.WeaponPose.Origin(actor);
            var center=((InventorySource)box).Bounds.center;
            box.x+=origin.x+.7f-center.x;
            box.y+=origin.y-center.y;
            box.width=.45f;
            var room=new RoomLayout {id=box.level,platforms=new[]{
                new RoomSurface {x=origin.x+.2f,y=origin.y-1,width=.1f,height=2}}};
            RoomSurfaces.Prepare(room);
            var resolver=new ContainerStrikeResolver();
            int wear=0;
            bool Strike(string id,string weapon="crowbar")
            {
                actor.weapon=tool.definition=weapon;
                var attack=new AttackEvent {id=id,attacker=actor.id,level=actor.level,weapon=weapon,weaponItem=tool.id,
                    originX=origin.x+.55f,endX=origin.x+.7f,originY=origin.y,endY=origin.y,
                    radius=Remains.Gameplay.MeleeSweep.ContactRadius,meleeAnchor=new MeleeAttackAnchor(origin,origin)};
                return resolver.Apply(world,room,actor,attack,WeaponCatalog.Get(weapon),10,out wear);
            }
            Require(!Strike("wall"),"Удар сквозь стену.");
            room.platforms=Array.Empty<RoomSurface>();
            RoomSurfaces.Prepare(room);
            box.extensions["sourceLockType"]=LockSkillRules.Electronic;
            Require(!Strike("electronic"),"Удар по электронному замку.");
            box.extensions["sourceLockType"]=LockSkillRules.Mechanical;
            box.trialSealed=true;
            Require(!Strike("trial"),"Удар по запечатанной награде.");
            box.trialSealed=false;
            Require(!Strike("spear","spear") && box.shell==null,"Оружие без crack повредило контейнер.");
            Require(Strike("one",OriginalWeaponIds.Runtime("mont",0)) && wear==1 && box.shell.health==20 &&
                box.lockLevel>0 && !Strike("one"),"Один удар должен снять 80 прочности один раз.");
            world=StateJson.Copy(world);
            box=world.containers.Single();
            resolver=new ContainerStrikeResolver();
            Require(!Strike("one") && Strike("two") && wear==6 && box.shell.Destroyed &&
                box.appearance.opened && box.lockLevel==0 && box.inspectionExperience==0 &&
                !world.factoryPanels.ContainsKey(box.id),"После загрузки замок должен сломаться без ложной тревоги.");
            var drops=world.containers.Skip(1).Select(c=>c.items.Single()).ToList();
            Require(drops.Single(i=>i.definition=="item:money").count==10 &&
                Math.Abs(ModelParts.Condition(drops.Single(i=>i.id==loot.id))-.3)<.00001 &&
                drops.Count(i=>i.definition=="p10") is >0 and <24 && box.items.Single().id==bonus.id &&
                box.items.Single().count==2,"Ошибочная потеря добычи или выдача скрытого бонуса.");
            world=StateJson.Copy(world);
            Require(!ContainerAppearancePersistence.Prepare(world,null) && !Strike("three") &&
                world.containers.Count==drops.Count+1,"Повторное вскрытие или миграция новой добычи после загрузки.");
            Debug.Log("Вскрытие контейнеров PASS: замок, преграда, повтор, загрузка, износ и потери добычи.");
        }

        public static void RunBatch()
        {
            try {Run();EditorApplication.Exit(0);}
            catch(Exception error){Debug.LogError("Проверка лута завода: "+error);EditorApplication.Exit(1);}
        }
        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();FactoryContainerLockChecks.Run();
            foreach(var weapon in WeaponCatalog.All)
                if(weapon.rechargeSeconds>0)Require(FactoryContainerLoot.InitialWeaponState(weapon.id).rounds==weapon.magazineSize,"Самозарядное оружие из контейнера появилось пустым: "+weapon.id);
            int count=0,amount=0;
            FactoryLootRules.Generate("case",4,1,50,()=>.5,request=>{count++;amount=request.count;return true;},message=>throw new Exception(message));
            Require(count==1&&amount==19,"исходная формула денег case");
            count=0;FactoryLootRules.Generate("ammo",4,1,50,()=>.5,request=>{count++;return true;},message=>throw new Exception(message));
            Require(count==1,"три независимые попытки ammo .7/.25/.15");
            var world=new WorldState {worldId="factory-loot-verification-v1",seed=104,mechanismVersion=1};
            var catalog=GameAssets.Load<FactoryCatalogAsset>(FactoryCatalogAsset.ResourceKey);
            FactoryPreparation.Create(world,catalog,0);
            FactoryContentSources.Prepare(world,"factory:0");
            var room=FactoryContentSources.Require(world,"factory:0");
            var layout=RoomPhysicalContent.Read(room,"factory:0");
            var root=room.GetComponent<FactoryLevelRoot>();
            CheckRegistration(root,layout);
            var placement=root.Objects.First(value=>value.Source.Type=="remains:obj:ammobox");
            var sourceParams=placement.Source.Params.ToArray();var sourceItems=placement.Source.Items.ToArray();
            try
            {
                placement.Source.Params["lock"]="0";placement.Source.Params["mine"]="3";placement.Source.Params["cont"]="empty";
                placement.Source.Items.Add(new System.Collections.Generic.SortedDictionary<string,string>{{"id","p10"},{"kol","2"},{"imp","1"}});
                var loot=GameAssets.Load<FactoryLootCatalog>("Content/FactoryLoot");
                var state=FactoryContainerLoot.Generate(loot,world,placement,loot.definitions.Single(value=>value.id=="ammobox"),0,
                    new System.Collections.Generic.Dictionary<string,int>(),new Remains.Presentation.InventoryArtwork());
                Require(state.lockLevel==0&&state.mineLevel==3&&state.items.Count==0,"явный lock0, последующая mine3 и contempty до вложенных предметов");
            }
            finally
            {
                placement.Source.Params.Clear();foreach(var pair in sourceParams)placement.Source.Params.Add(pair.Key,pair.Value);
                placement.Source.Items.Clear();placement.Source.Items.AddRange(sourceItems);
            }
            Require(layout.containers.Length>0&&layout.containers.Any(value=>value.items.Count>0),"настоящие контейнеры и лут seed104");
            Require(layout.containers.Any(value=>value.lockLevel>0),"исходные случайные замки");
            Require(RoomContentInstaller.Apply(world,new RoomContentBatch {physical=layout}),"первая атомарная публикация");
            CheckSafeIntegrity(world);
            CheckContainerStrikes(world);
            CheckLightLoot(world);
            FactoryComponentLootChecks.CheckGenerated(world);
            var available=world.containers.First(value=>value.lockLevel==0&&value.mineLevel==0&&value.items.Any(i=>i.definition==LightTestItems.Ball));
            var actor=new ActorState {id="loot-player",player=true,connected=true,weaponInventoryVersion=1,level=available.level,x=available.x,y=available.y};world.actors.Add(actor);
            var ball=available.items.Single(i=>i.definition==LightTestItems.Ball);
            string definition=ball.definition;int before=available.items.Where(value=>value.definition==definition).Sum(value=>value.count);
            var inventory=new SharedInventory(world);
            Require(inventory.PrepareClaim("loot-proof",available.id,ball.id,actor,out string reason,1),"резерв настоящего лута: "+reason);
            inventory.CommitGrant(world.pendingGrants.Single());
            Require(InventoryJournal.Count(actor,definition)==1&&available.items.Where(value=>value.definition==definition).Sum(value=>value.count)==before-1,"единственный подбор/уменьшение источника");
            Require(!inventory.PrepareClaim("loot-proof",available.id,available.items.FirstOrDefault()?.id,actor),"повтор операции не выдаёт дубль");
            string snapshot=StateJson.ToJson(world);
            string directory=Path.Combine(Path.GetTempPath(),"remains-factory-loot-"+Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(directory);
                string path=Path.Combine(directory,"world.json");
                File.WriteAllText(path,snapshot);world=StateJson.FromJson<WorldState>(File.ReadAllText(path));
            }
            finally {if(Directory.Exists(directory))Directory.Delete(directory,true);}
            FactoryContentSources.Clear();FactoryContentSources.Prepare(world,"factory:0");
            var second=RoomPhysicalContent.Read(FactoryContentSources.Require(world,"factory:0"),"factory:0");
            Require(!RoomContentInstaller.Apply(world,new RoomContentBatch {physical=second}),"повтор посещения не переустанавливает содержимое");
            Require(StateJson.ToJson(world)==snapshot,"содержимое, замки, выдача и мировые лимиты после перезапуска");
            CheckStagedArtwork(world,actor.id);
            Require(InventoryJournal.Count(world.actors.Single(x=>x.id==actor.id),LightTestItems.Ball)==1 &&
                !world.containers.Single(c=>c.id==available.id).items.Any(i=>i.definition==LightTestItems.Ball),
                "Повторный вход вернул мячик в контейнер или потерял его у игрока.");
            Debug.Log($"PASS лут завода: seed104, containers={world.containers.Count}, items={world.containers.Sum(value=>value.items.Count)}, locked={world.containers.Count(value=>value.lockLevel>0)}, mined={world.containers.Count(value=>value.mineLevel>0)}; резерв/выдача/дедупликация/сохранение/повторная подготовка. Это доменная интеграция; обычный игровой ввод проверяется отдельно.");
            FactoryContentSources.Clear();
        }
        private static void CheckStagedArtwork(WorldState world,string actorId)
        {
            const string level="factory:0";
            var ids=world.containers.Where(c=>c.level==level).Select(c=>c.id).ToHashSet(StringComparer.Ordinal);
            var staged=EntryPreparationContext.NarrowView(StateJson.Copy(world),actorId,level);
            Require(staged.containers.Count==0 && FactoryContainerAdapter.LootRecorded(staged,level),"подготовка входа без содержимого");
            var root=FactoryLevelRoot.Create(staged,level);
            try
            {
                root.gameObject.SetActive(false);
                root.InstantiateRooms();
                root.GetComponent<FactoryDoorAdapter>().Install(root);
                root.GetComponent<FactoryPropAdapter>().Install(root);
                var adapter=root.GetComponent<FactoryContainerAdapter>();
                adapter.Install(root,staged);
                Require(adapter.Installed==0 && staged.containers.Count==0,"подготовка повторно создала контейнеры");
                int hidden=0;
                foreach(var obj in root.Objects.Where(o=>ids.Contains(o.Id)))
                {
                    if(root.ObjectArtwork(obj) is not {Count:>0} pictures)continue;
                    Require(pictures.All(r=>!r.enabled),$"Исходное изображение осталось при подготовке входа: {obj.Id}, {obj.Source.Type}");
                    hidden++;
                }
                Require(hidden>0,"не проверено ни одного изображения контейнера");
                Debug.Log($"Подготовка входа без дублей контейнеров PASS, seed=104, скрыто={hidden}.");
            }
            finally {UnityEngine.Object.DestroyImmediate(root.gameObject);}
        }

        private static void CheckLightLoot(WorldState world)
        {
            var artwork=new Remains.Presentation.InventoryArtwork();
            foreach(string id in new[]{LightTestItems.Ball,LightTestItems.Stick})
            {
                var stacks=world.containers.SelectMany(c=>c.items).Where(i=>i.definition==id).ToArray();
                Require(stacks.Length>0 && stacks.All(i=>i.count>=1 && i.count<=(id==LightTestItems.Ball?1:3)) &&
                    stacks.Select(i=>i.id).Distinct().Count()==stacks.Length && artwork.TryGet(id,out _),"Световой лут "+id);
                Debug.Log($"Natural loot {id}: stacks={stacks.Length}, quantity={stacks.Sum(i=>i.count)}");
            }
        }

        public static void CheckRegistration(FactoryLevelRoot root,PhysicalLayout layout)
        {
            var placement=root.Objects.First(value=>value.Source.Type=="remains:obj:instr2" && layout.containers.Any(c=>c.id==value.Id));
            var state=layout.containers.Single(value=>value.id==placement.Id);
            var original=root.Catalog.Prefab(placement.Room.Cell.Template,placement.Room.Cell.Mirror)
                .GetComponentsInChildren<RoomSpriteAuthoring>(true).Single(value=>value.Kind==Remains.RoomFormat.RoomSpriteKind.Object && value.Index==placement.Index)
                .GetComponent<SpriteRenderer>();
            var roomInstance=root.Rooms.Cast<Transform>().Single(value=>Vector2.Distance(value.localPosition,root.Offset(placement.Room))<.0001f);
            var replaced=roomInstance.GetComponentsInChildren<RoomSpriteAuthoring>(true)
                .Single(value=>value.Kind==Remains.RoomFormat.RoomSpriteKind.Object && value.Index==placement.Index).GetComponent<SpriteRenderer>();
            Require(!replaced.enabled,"исходный instr2 должен быть скрыт после замены контейнерным видом: "+state.id);
            var asset=GameAssets.Load<FactoryLootCatalog>("Content/FactoryLoot").definitions.Single(value=>value.id=="instr2").physical;
            var view=UnityEngine.Object.Instantiate(asset.Prefab);
            try
            {
                view.DrawMotion(state,null,false,0);
                var expected=original.bounds;expected.center+=(Vector3)root.Offset(placement.Room);
                var actual=view.Artwork.bounds;
                Require(Vector3.Distance(expected.min,actual.min)<.0001f && Vector3.Distance(expected.max,actual.max)<.0001f,
                    $"регистрация instr2: id={state.id}, source={expected}, actual={actual}");
                var group=view.GetComponent<UnityEngine.Rendering.SortingGroup>()??view.gameObject.AddComponent<UnityEngine.Rendering.SortingGroup>();
                var outline=Remains.Presentation.WorldOutlineSource.ForRenderer(view.Artwork,true);
                InventorySource source=state;var rect=outline.Bounds(source.Bounds);
                Require(Vector2.Distance(rect.min,(Vector2)actual.min)<.0001f && Vector2.Distance(rect.max,(Vector2)actual.max)<.0001f,
                    "рамка instr2 совпадает с рисунком; область доступа остаётся отдельной");
                // The cursor offset intentionally aligns access with the artwork; it does not move the saved pivot.
                Require(Mathf.Abs(state.y-rect.yMin-.24f)<.0001f,"исходный pivot instr2 не заменён нижним краем");
                Require(Vector2.Distance(source.Bounds.min,rect.min)<.0001f && Vector2.Distance(source.Bounds.max,rect.max)<.0001f,
                    $"область доступа instr2 учитывает исходное смещение курсора: access={source.Bounds}, artwork={rect}");
                Debug.Log($"PASS регистрация контейнера: id={state.id}, artwork={rect}, access={source.Bounds}; рамка рисунка отдельно от области доступа.");
            }
            finally {UnityEngine.Object.DestroyImmediate(view.gameObject);}
        }
        private static void Require(bool result,string message){if(!result)throw new InvalidOperationException("Не выполнено: "+message);}
    }
}
