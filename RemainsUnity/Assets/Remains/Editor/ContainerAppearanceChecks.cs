using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Persistence;
using Remains.Networking;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class ContainerAppearanceChecks
    {
        public static void CheckFactoryEncounters()
        {
            var art=new InventoryArtwork();
            foreach(string id in new[]{"item:tlevit","item:detoxin"})
                if(!art.TryGet(id,out _) || !DroppedItemShapeCatalog.TryGet(id,out _))
                    throw new InvalidOperationException("Нет изображения или формы "+id);
            foreach(string category in new[]{"food","fridge","bloat","safe"})
            {
                var world=new WorldState {worldId="encounter-"+category,seed=104};
                var viewer=new ActorState {id="viewer",owner="viewer",player=true,connected=true,level="factory:0",health=100};
                world.actors.Add(viewer);
                var box=new ContainerState {id="box",level=viewer.level,lootCategory=category,appearance=new ContainerAppearanceState {version=1}};
                string type=category=="safe"?"bloat0":null;
                FactoryLootRules.Generate(category,1,1,50,()=>0,r=>{
                    if(r.pool=="food")box.items.Add(SharedInventory.Create("caps",1));
                    return true;
                },reason=>throw new InvalidOperationException(reason),id=>type=id);
                if(type==null || ((category=="food" || category=="fridge") && box.items.Count==0))
                    throw new InvalidOperationException("Встреча потеряла лут или существо "+category);
                box.extensions=new System.Collections.Generic.Dictionary<string,JToken>{{"factoryEncounter",type}};
                box=StateJson.Copy(box);
                world.containers.Add(box);
                if(category=="safe")
                {
                    viewer.inventory.Add(SharedInventory.Create("caps",2));
                    box.items.Add(SharedInventory.Create("caps",3));
                    box.signalTrap=true;
                    box.mineLevel=1;
                    CheckProtectedEncounter(world,viewer,box,FactoryPanel.SignalText());
                    box.mineLevel=0;
                    box.extensions["sourceLockType"]=LockSkillRules.Mechanical;
                    box.lockLevel=1;
                    CheckProtectedEncounter(world,viewer,box,NearbyLootRule.LockActionText());
                    box.lockLevel=0;
                }
                int before=box.items.Count;
                var guest=StateJson.Copy(world);
                var receiver=new WorldTickReceiver();
                receiver.Reset(WorldTickLists.ShallowCopy(guest),0);
                var recovery=new WorldTickTexts(guest);
                var composer=new WorldTickComposer();
                if(composer.Next(world,_=>true)!=null)throw new InvalidOperationException("Ошибка исходного снимка "+category);
                WorldChanges.ClearState(world);
                var request=new ContainerInspectionContext(guest,guest.Find(viewer.id),guest.containers.Single());
                string message=StateJson.ToJson(request);
                var fork=StateJson.Copy(world);
                fork.branchId=Guid.NewGuid().ToString("N");
                var forkViewer=fork.Find(viewer.id);
                string unchanged=StateJson.ToJson(fork);
                if(ContainerInspectionRules.Apply(fork,forkViewer,StateJson.FromJson<ContainerInspectionContext>(message),
                    false,new NearbyLootRule(),new NearbyDepositRule(),out _)!=ContainerInspectChange.Rejected ||
                    unchanged!=StateJson.ToJson(fork))
                    throw new InvalidOperationException("Осмотр перенёс встречу между ветками "+category);
                if(ContainerInspectionRules.Apply(fork,forkViewer,new ContainerInspectionContext(fork,forkViewer,fork.containers.Single()),
                    false,new NearbyLootRule(),new NearbyDepositRule(),out _)!=ContainerInspectChange.Changed)
                    throw new InvalidOperationException("Новый осмотр отклонён в собственной ветке "+category);
                for(int i=0;i<2;i++)
                    if(ContainerInspectionRules.Apply(world,viewer,StateJson.FromJson<ContainerInspectionContext>(message),
                        false,new NearbyLootRule(),new NearbyDepositRule(),out _,out _,out long revision)==ContainerInspectChange.Rejected ||
                        revision!=box.appearance.revision)
                        throw new InvalidOperationException("Отказ или неверная ревизия при открытии "+category);
                if(world.actors.Select(a=>a.id).Distinct().Count()!=world.actors.Count ||
                    world.actors.Count!=(category=="safe"?5:2) || box.items.Count!=before)
                    throw new InvalidOperationException("Повтор встречи или потеря лута "+category);
                var tick=composer.Next(world,part=>WorldChanges.IsMarked(world,part));
                if(tick==null)throw new InvalidOperationException("Нет обновления встречи "+category);
                var result=WorldTickReceiver.Result.Pending;
                int chunks=0;
                WorldTickSender.Send(WorldTickSender.Encode(tick),tick,256,part=>{
                    chunks++;
                    result=receiver.Receive(part,out _);
                });
                if(result!=WorldTickReceiver.Result.Applied)
                    throw new InvalidOperationException($"Не принят тик встречи {category}, seq={tick.seq}, результат={result}");
                WorldTickApplier.Apply(guest,receiver.LastParsed,ValidatedStateCopy.Copy);
                recovery.Apply(StateJson.FromJson<WorldTick>(StateJson.ToJson(tick)));
                string expected=StateJson.ToJson(world);
                string json=recovery.Composition(WorldTickLists.Template(guest)).Json;
                if(StateJson.ToJson(guest)!=expected || StateJson.ToJson(receiver.Canonical)!=expected || json!=expected)
                    throw new InvalidOperationException("Встреча разошлась у гостя или в восстановлении "+category);
                var restored=StateJson.FromJson<WorldState>(json);
                if(ContainerInspectionRules.Apply(restored,restored.Find(viewer.id),request,false,
                    new NearbyLootRule(),new NearbyDepositRule(),out _)!=ContainerInspectChange.Unchanged ||
                    StateJson.ToJson(restored)!=expected)
                    throw new InvalidOperationException("Повтор встречи после восстановления "+category);
                Debug.Log($"Встреча PASS {category}, существ {guest.actors.Count-1}, частей {chunks}, лут {before}");
            }
        }

        private static void CheckProtectedEncounter(WorldState world,ActorState viewer,ContainerState box,string reason)
        {
            string snapshot=StateJson.ToJson(world);
            var request=new ContainerInspectionContext(world,viewer,box);
            if(ContainerInspectionRules.Apply(world,viewer,request,false,new NearbyLootRule(),new NearbyDepositRule(),out var inspection)
                !=ContainerInspectChange.Rejected || inspection!=reason)
                throw new InvalidOperationException($"Осмотр защищённого сейфа {box.id}, причина {inspection}, ожидалась {reason}, актёров {world.actors.Count}");
            if(new SharedInventory(world).PrepareClaim("take",box.id,box.items[0].id,viewer,out var take) || take!=reason ||
                new SharedDeposits(world).Prepare("put",viewer,box.id,viewer.inventory[0].id,1,out var put) || put!=reason ||
                StateJson.ToJson(world)!=snapshot)
                throw new InvalidOperationException($"Изменение защищённого сейфа {box.id}, ожидался отказ {reason}");
        }

        public static void CheckTrashEncounterIndependence()
        {
            var world=new WorldState {worldId="trash-independence",seed=104};
            var viewer=new ActorState {id="viewer",owner="viewer",player=true,connected=true,level="factory:0",health=100};
            world.actors.Add(viewer);
            var container=new ContainerState {level=viewer.level,x=0,lootCategory="trash",appearance=new ContainerAppearanceState {version=1}};
            var basic=SharedInventory.Create("caps",1);
            var bonus=SharedInventory.Create("caps",1);bonus.requiredLootPerk="sparepart";
            container.items.Add(basic);container.items.Add(bonus);
            world.containers.Add(container);
            ActorState encounter=null;
            for(int i=0;i<64 && encounter==null;i++)
            {
                container.id="trash:"+i;
                encounter=FactoryContainerLoot.PrepareTrashEncounter(world,container,viewer);
            }
            if(encounter==null) throw new InvalidOperationException("Не найдена встреча в тестовых контейнерах.");
            viewer.progression=new CharacterProgression {perks={["sparepart"]=1}};
            var withPerk=FactoryContainerLoot.PrepareTrashEncounter(world,container,viewer);
            if(withPerk?.id!=encounter.id || withPerk.actorType!=encounter.actorType)
                throw new InvalidOperationException("Перк изменил появление существа из мусора.");
            ContainerInspectChange Inspect(WorldState state,ActorState player,ContainerState source)
                =>ContainerInspectionRules.Apply(state,player,new ContainerInspectionContext(state,player,source),
                    false,new NearbyLootRule(),new NearbyDepositRule(),out _);
            if(Inspect(world,viewer,container)!=ContainerInspectChange.Changed || world.Find(encounter.id)==null ||
                container.items.Count!=2 || !container.items.Contains(basic) || !container.items.Contains(bonus))
                throw new InvalidOperationException("Открытие с живностью должно сохранять обычный и бонусный лут.");
            var restored=StateJson.Copy(world);
            if(Inspect(restored,restored.Find(viewer.id),restored.containers[0])!=ContainerInspectChange.Unchanged ||
                restored.actors.Count!=2)
                throw new InvalidOperationException("Повторный осмотр после загрузки не должен создавать вторую встречу.");
            Debug.Log("Проверка мусора пройдена: встреча не зависит от перка и сохраняется вместе с добычей.");
        }

        public static void CheckInspectionExperience()
        {
            var world=new WorldState {worldId="inspection-experience"};
            var actor=new ActorState {id="viewer",owner="viewer",player=true,connected=true,level="factory:0",health=100};
            var container=new ContainerState {id="safe",level=actor.level,x=0,lockLevel=3,inspectionExperience=200,
                appearance=new ContainerAppearanceState {version=1}};
            world.actors.Add(actor);world.containers.Add(container);
            ContainerInspectChange Inspect(out int amount)=>ContainerInspectionRules.Apply(world,actor,
                new ContainerInspectionContext(world,actor,container),false,new NearbyLootRule(),new NearbyDepositRule(),out _,out amount);
            if(Inspect(out int locked)==ContainerInspectChange.Rejected || locked!=0 || container.inspectionExperience!=200)
                throw new InvalidOperationException("Осмотр закрытого контейнера не должен расходовать награду.");
            container.lockLevel=0;
            if(Inspect(out int unlocked)!=ContainerInspectChange.Changed || unlocked!=200 ||
                Inspect(out int repeated)!=ContainerInspectChange.Unchanged || repeated!=0 ||
                StateJson.Copy(world).containers[0].inspectionExperience!=0)
                throw new InvalidOperationException("Награда за осмотр должна выдаваться однократно и переживать сохранение.");
            Debug.Log("Проверка XP за контейнер пройдена: закрытый замок, подтверждённый осмотр и повтор.");
        }

        public static void Run()
        {
            CheckFactoryEncounters();CheckTrashEncounterIndependence();
            int conditions=RunDomain();ContainerArtworkAuthoring.Check();RunNative();
            Debug.Log($"Вид контейнеров: PASS — {conditions} доменных условий, первый общий просмотр, миграция/backup/unknowns, дубликаты/отказы, сохранённый opened, профили и кэш свечения.");
        }
        public static int RunDomain()
        {
            int count=0;
            void Require(bool value,string reason) {count++;if(!value) throw new InvalidOperationException("Вид контейнера: "+reason);}
            const string worldId="ddd08088b3934e698bcfc4e96ae15751";
            var world=new WorldState {worldId=worldId};
            var actor=new ActorState {id="viewer",owner="connection:0",player=true,connected=true,level="factory:0",health=100};
            world.actors.Add(actor);
            var old=StateJson.FromJson<ContainerState>("{\"id\":\"source\",\"definition\":\"case\",\"level\":\"factory:0\",\"x\":0,\"y\":0,\"held\":true,\"owner\":\"connection:1\",\"generation\":4,\"sequence\":8,\"items\":[{\"id\":\"loot\",\"definition\":\"caps\",\"count\":3}],\"modOuter\":{\"number\":17}}");
            world.containers.Add(old);
            Require(old.appearance.version==0 && !old.appearance.opened,"Отсутствующее legacy поле не стало explicit0/closed.");
            string contents=StateJson.ToJson(old.items);string aliases=StateJson.ToJson(old.itemAliases);int backup=0;
            old.appearance.extensions=new System.Collections.Generic.Dictionary<string,Newtonsoft.Json.Linq.JToken>
                {{"modAppearance",Newtonsoft.Json.Linq.JToken.Parse("{\"state\":\"custom\",\"number\":23}")}};
            string nested=StateJson.ToJson(old.appearance.extensions);
            var invalid=new ContainerState {id="invalid",appearance=new ContainerAppearanceState {version=2}};world.containers.Add(invalid);
            string before=StateJson.ToJson(world);bool rejected=false;
            try {ContainerAppearancePersistence.Prepare(world,()=>backup++);} catch(InvalidOperationException) {rejected=true;}
            Require(rejected && backup==0 && StateJson.ToJson(world)==before,"Late invalid container разрешил частичную миграцию/backup.");
            world.containers.Remove(invalid);before=StateJson.ToJson(world);
            rejected=false;try {ContainerAppearancePersistence.Prepare(world,()=>throw new InvalidOperationException("backup unavailable"));}
            catch(InvalidOperationException) {rejected=true;}
            Require(rejected && StateJson.ToJson(world)==before,"Ошибка backup изменила мир.");
            Require(ContainerAppearancePersistence.Prepare(world,()=>{Require(StateJson.ToJson(world)==before,"Backup вызван после мутации.");backup++;}),"Legacy не мигрировал.");
            Require(backup==1 && old.appearance.version==1 && !old.appearance.opened && old.appearance.revision==0,"Миграция открыла/повторно отметила старый источник.");
            Require(old.held && old.owner=="connection:1" && old.generation==4 && old.sequence==8 && contents==StateJson.ToJson(old.items) &&
                aliases==StateJson.ToJson(old.itemAliases) && nested==StateJson.ToJson(old.appearance.extensions) && old.extensions["modOuter"]["number"].Value<int>()==17,
                "Миграция изменила тело/loot/aliases/unknown fields.");
            Require(!ContainerAppearancePersistence.Prepare(world,()=>backup++) && backup==1,"Повтор миграции снова вызвал backup.");
            var request=new ContainerInspectionContext(world,actor,old);
            ContainerInspectChange Apply(ContainerInspectionContext context=null,bool paused=false)=>
                ContainerInspectionRules.Apply(world,actor,context??request,paused,new NearbyLootRule(),new NearbyDepositRule(),out _);
            void Denied(Action alter,Action undo,string reason)
            {alter();string unchanged=StateJson.ToJson(world);Require(Apply()==ContainerInspectChange.Rejected && unchanged==StateJson.ToJson(world),reason);undo();}
            Denied(()=>actor.generation++,()=>actor.generation--,"Старое поколение открыло источник.");
            Denied(()=>actor.lifecycleSequence++,()=>actor.lifecycleSequence--,"Старый lifecycle открыл источник.");
            Denied(()=>actor.owner="other",()=>actor.owner="connection:0","Другой owner открыл источник.");
            Denied(()=>actor.level="hub",()=>actor.level="factory:0","Переход уровня открыл источник.");
            Denied(()=>actor.connected=false,()=>actor.connected=true,"Отключённый зритель открыл источник.");
            Denied(()=>actor.down=true,()=>actor.down=false,"Недееспособный зритель открыл источник.");
            Denied(()=>actor.x=10,()=>actor.x=0,"Просмотр вне радиуса открыл источник.");
            Denied(()=>world.worldId="other",()=>world.worldId=worldId,"Другой мир открыл источник.");
            Denied(()=>old.definition="chest",()=>old.definition="case","Повторно занятый source/type открыл другой тип.");
            Denied(()=>old.presentationItem="caps",()=>old.presentationItem=null,"Свободная вещь получила флаг настоящего контейнера.");
            Require(Apply(paused:true)==ContainerInspectChange.Rejected && !old.appearance.opened,"Пауза открыла источник.");
            var bodyRequest=StateJson.Copy(request);bodyRequest.source=InventorySource.BodyId(actor.id);
            Require(Apply(bodyRequest)==ContainerInspectChange.Rejected,"Инвентарь тела получил container artwork.");
            var inventory=new SharedInventory(world);long revision=world.revision;
            Require(inventory.PrepareClaim("reserve","source","loot",actor,out _,1) && !old.appearance.opened,"Первый claim открыл рисунок без просмотра.");
            inventory.CommitGrant(world.pendingGrants.Single());Require(!old.appearance.opened,"Commit claim открыл рисунок без просмотра.");
            contents=StateJson.ToJson(old.items);aliases=StateJson.ToJson(old.itemAliases);revision=world.revision;
            Require(Apply()==ContainerInspectChange.Changed && old.appearance.opened && old.appearance.revision==1 && world.revision==revision+1,"Первый просмотр не открыл canonical flag один раз.");
            Require(contents==StateJson.ToJson(old.items) && aliases==StateJson.ToJson(old.itemAliases) && world.pendingGrants.Count==0,"Просмотр удалил/резервировал содержимое.");
            before=StateJson.ToJson(world);Require(Apply()==ContainerInspectChange.Unchanged && StateJson.ToJson(world)==before,"Дубликат изменил мир/флаг.");
            Denied(()=>actor.generation++,()=>actor.generation--,"Открытый флаг разрешил ответ старому поколению.");
            Require(Apply(paused:true)==ContainerInspectChange.Rejected,"Открытый флаг разрешил новый просмотр на паузе.");
            var incoming=StateJson.Copy(old);incoming.appearance.opened=false;incoming.appearance.revision=0;
            PropReplication.PreserveNewerPose(old,incoming,old.owner);
            Require(!incoming.appearance.opened && incoming.appearance.revision==0,"Локальная поза перезаписала canonical artwork.");
            var second=StateJson.Copy(actor);second.id="viewer-2";second.owner="connection:1";world.actors.Add(second);
            before=StateJson.ToJson(world);
            Require(ContainerInspectionRules.Apply(world,second,new ContainerInspectionContext(world,second,old),false,new NearbyLootRule(),new NearbyDepositRule(),out _)==ContainerInspectChange.Unchanged && before==StateJson.ToJson(world),"Одновременный второй зритель повторно меняет opened.");
            var deposits=new SharedDeposits(world);
            var item=actor.inventory.Single();
            Require(deposits.Prepare("deposit",actor,old.id,item.id,1,out _) && deposits.Commit("deposit") && old.appearance.opened && old.appearance.revision==1,"Внесение закрыло рисунок.");
            var copy=StateJson.Copy(world);var restored=copy.containers.Single();
            Require(StateJson.ToJson(restored)==StateJson.ToJson(old) && restored.appearance.opened && restored.appearance.revision==1,"Reload JSON потерял opened/unknown/body/items.");
            // A recovery snapshot is independent evidence, captured BEFORE a reload/continuation.
            var snapshot=new RecoverySnapshot(StateJson.ToJson(world));var live=snapshot.CreateLiveWorld();
            Require(StateJson.ToJson(live.containers.Single())==StateJson.ToJson(old),"Recovery copy потеряла opened.");
            before=StateJson.ToJson(old);world.containers.Remove(old);world.containers.Add(new ContainerState {id="empty",definition="case",level=actor.level});
            ContainerAppearancePersistence.Prepare(world,()=>{});var empty=world.containers.Single();
            Require(!empty.appearance.opened && empty.items.Count==0,"Empty count сам открыл новый источник.");
            Require(ContainerInspectionRules.Apply(world,actor,new ContainerInspectionContext(world,actor,empty),false,new NearbyLootRule(),new NearbyDepositRule(),out _)==ContainerInspectChange.Changed && empty.items.Count==0,"Просмотр empty source не отметил открытие/создал вещи.");
            return count;
        }
        private static void RunNative()
        {
            PropCatalog.Load();var artwork=new PropArtwork();int pairs=0,statics=0;
            foreach(var definition in PropCatalog.All)
            {
                var state=new ContainerState {id="art-check:"+definition.id,definition=definition.id,width=definition.width,height=definition.height,
                    mass=definition.mass,movable=definition.movable,hasPhysicalBody=definition.hasPhysicalBody,anchorHeight=0,x=3,y=4,
                    appearance=new ContainerAppearanceState {version=1}};
                var view=artwork.CreateContainerView(state);
                try
                {
                    view.DrawMotion(state,null,false,0);var profile=view.ContainerArtwork;var scale=view.transform.localScale;var position=view.transform.position;
                    var closed=view.Artwork.bounds;var glow=view.GetComponentInChildren<HeldPropGlow>(true);int cached=glow.PreparedFrameCount;
                    if(view.Artwork.sprite!=profile.Closed) throw new InvalidOperationException("Исходный кадр контейнера изменён: "+definition.id);
                    state.appearance.opened=true;state.appearance.revision=1;state.held=true;
                    view.ApplyContainerAppearance(state);view.DrawMotion(state,null,false,0);
                    if(view.Artwork.sprite!=profile.Select(true) || glow.CurrentFrame!=view.Artwork.sprite || !view.HeldGlowVisible ||
                        glow.PreparedFrameCount!=cached || view.transform.localScale!=scale || view.transform.position!=position ||
                        view.Order!=ActorVisualLayers.WorldObjectOrder)
                        throw new InvalidOperationException("Open кадр/halo изменил anchor, scale, cache или held layer: "+definition.id);
                    view.ApplyContainerAppearance(state);state.held=false;view.DrawMotion(state,null,false,0);
                    if(view.HeldGlowVisible || view.Order!=ActorVisualLayers.RestingObjectOrder || glow.PreparedFrameCount!=cached)
                        throw new InvalidOperationException("Повтор/отпускание пересоздали halo или закрыли слой: "+definition.id);
                    if(profile.Mode==ContainerArtworkMode.Static)
                    {statics++;if(view.Artwork.bounds!=closed || cached!=1) throw new InvalidOperationException("Статический тип получил выдуманный кадр: "+definition.id);}
                    else {pairs++;if(cached!=2) throw new InvalidOperationException("Не подготовлены оба halo кадра: "+definition.id);}
                }
                finally {UnityEngine.Object.DestroyImmediate(view.gameObject);}
            }
            var factoryLoot=GameAssets.Load<FactoryLootCatalog>("Content/FactoryLoot");
            var added=factoryLoot.definitions.Where(entry=>entry.physical!=null &&
                UnityEditor.AssetDatabase.GetAssetPath(entry.physical).StartsWith("Assets/Remains/FactoryLoot/",StringComparison.Ordinal)).ToArray();
            int newStatics=added.Count(e=>e.physical.Prefab.ContainerArtwork.Mode==ContainerArtworkMode.Static);
            // 15 static: the 14 before plus the factory radioactive barrel (FactoryRadBarrelAuthoring, 2026-10-30).
            if(pairs!=12+added.Length-newStatics || statics!=15+newStatics) throw new InvalidOperationException($"Неверное покрытие каталога контейнеров: pair={pairs}, static={statics}, новых исходных статических типов={newStatics}.");
        }
    }
}
