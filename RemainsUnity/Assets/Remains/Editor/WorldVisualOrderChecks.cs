using System;
using Remains.Domain;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;
using UnityEngine.Rendering;

namespace Remains.Editor
{
    public static class WorldVisualOrderChecks
    {
        public static void Run()
        {
            RunPure();CheckGroups();
            Debug.Log("Слои мира: PASS — категории, независимость от позиции/владельца/порядка снимка, падение/смерть/телекинез, цельный актёр с оружием, смена уровня/мира и отложенное удаление старого эффекта.");
        }
        public static void RunPure()
        {
            CheckPriorityAndStability();CheckStateTransitions();CheckTransientLifecycle();CheckSparseReconcile();CheckCrowdedRoom();
        }
        private static void CheckCrowdedRoom()
        {
            var world=new WorldState();
            for(int i=0;i<1400;i++) world.props.Add(new PropState {id="drop:"+i,level="hub"});
            world.containers.Add(new ContainerState {id="box",level="hub"});
            world.movingPlatforms.Add(new MovingPlatformState {id="lift",level="hub"});
            world.mechanismButtons.Add(new MechanismButtonState {id="button",level="hub"});
            world.grenades.Add(new GrenadeState {id="flight",level="hub"});
            var fast=new WorldVisualOrderTable();var full=new WorldVisualOrderTable();
            fast.Reconcile(world,"hub");
            string[] parts={"props:drop:1399","containers:box"};
            for(int i=0;i<60;i++)
            {
                world.props[1399].x+=.1f;
                fast.Reconcile(world,"hub",parts);
            }
            Require(fast.SparseReconciles==60,"Механизмы вызвали полный обход при движении предмета.");
            void Compare()
            {
                fast.Reconcile(world,"hub",parts);full.Reconcile(world,"hub");
                void Check(WorldVisualKind kind,string id)
                {
                    bool found=fast.TryGet(kind,id,out int order,out var category);
                    bool expected=full.TryGet(kind,id,out int other,out var otherCategory);
                    Require(found==expected && (!found || order==other && category==otherCategory),"Расхождение порядка: "+id);
                }
                foreach(var prop in world.props) Check(WorldVisualKind.Prop,prop.id);
                Check(WorldVisualKind.Container,"box");Check(WorldVisualKind.Platform,"lift");
                Check(WorldVisualKind.Button,"button");Check(WorldVisualKind.Grenade,"flight");
            }
            Compare();
            int all=0,ordinary=0;
            fast.Changed+=()=>all++;
            fast.NonEffectChanged+=()=>ordinary++;
            const WorldVisualKind effect=WorldVisualKind.Effect;
            const WorldVisualCategory band=WorldVisualCategory.Effect;
            int first=WorldVisualOrderPolicy.FirstOrder(band);
            fast.RegisterTransient(effect,"outside","factory:0",band);
            for(int i=63;i>=0;i--)
            {
                string key="effect:"+i.ToString("D2");
                fast.RegisterTransient(effect,key,"hub",band);
                Require(fast.GetOrder(effect,key)==first && fast.GetOrder(effect,"effect:63")==first+63-i,
                    "Нарушена сортировка эффекта "+key);
            }
            Require(!fast.TryGet(effect,"outside",out _,out _),"Эффект другого уровня попал в кадр.");
            for(int i=0;i<64;i++)
            {
                fast.ReleaseTransient(effect,"effect:"+i.ToString("D2"),world.worldId);
                if(i<63) Require(fast.GetOrder(effect,"effect:63")==first+62-i,"Пропуск в порядке после удаления.");
            }
            fast.ReleaseTransient(effect,"outside",world.worldId);
            Require(all==128 && ordinary==0,"Эффекты обновили привязки остальных объектов.");
            string registered=fast.RegisterTransient(WorldVisualKind.Grenade,"extra","hub",WorldVisualCategory.OrdinaryObject);
            fast.ReleaseTransient(WorldVisualKind.Grenade,"extra",registered);
            Require(ordinary==2,"Пропущено изменение обычного слоя.");
            world.props[1399].held=true;Compare();
            Require(ordinary==3,"Полная перестройка не обновила привязки.");
            Debug.Log("Слои эффектов: PASS — 128 смен, 0 уведомлений обычных объектов, обычный слой и удержание обновлены.");
            world.containers[0].held=true;Compare();
            world.mechanismButtons[0].removed=true;Compare();
            world.movingPlatforms[0].level="factory:0";Compare();
            world.grenades.Clear();Compare();
            world.mechanismButtons[0].removed=false;Compare();
            Debug.Log("Порядок отрисовки: PASS — 1400 предметов, 60 частичных обновлений, смена удержания и состава механизмов.");
        }
        private static void CheckSparseReconcile()
        {
            var world=new WorldState();var actor=new ActorState {id="sparse-player",player=true,connected=true,level="hub"};
            var npc=new ActorState {id="sparse-npc",actorType="sparse-order-policy",level="hub"};
            world.actors.Add(actor);world.actors.Add(npc);world.props.Add(new PropState {id="sparse-prop",level="hub"});
            var fast=new WorldVisualOrderTable();var full=new WorldVisualOrderTable();fast.Reconcile(world,"hub");full.Reconcile(world,"hub");
            void Compare(string visible,params string[] parts)
            {
                fast.Reconcile(world,visible,parts);full.Reconcile(world,visible);
                foreach(WorldVisualKind kind in Enum.GetValues(typeof(WorldVisualKind)))
                    foreach(string id in new[]{actor.id,npc.id,"sparse-prop","grenade-a","grenade-b"})
                    {
                        bool actual=fast.TryGet(kind,id,out int order,out var category),expected=full.TryGet(kind,id,out int expectedOrder,out var expectedCategory);
                        Require(actual==expected && (!actual || order==expectedOrder && category==expectedCategory),"Sparse/full порядок расходится: "+kind+":"+id);
                    }
            }
            actor.x+=3;actor.owner="changed-owner";actor.pose="walk";Compare("hub","actors:"+actor.id);
            Require(fast.SparseReconciles==1,"Motion/owner вызвали полный reconcile");
            world=new WorldState {worldId=world.worldId,actors=world.actors,props=world.props};Compare("hub","actorsExtra:"+actor.id);
            Require(fast.SparseReconciles==2,"Новый root/похожее имя списка отменили безопасный sparse");
            actor.down=true;Compare("hub","actors:"+actor.id);
            actor.hold=new ActorHoldState {holder="holder"};world.props[0].held=true;Compare("hub","actors:"+actor.id,"props:sparse-prop");
            actor.hold=null;actor.down=false;actor.connected=false;Compare("hub","actors:"+actor.id);
            actor.level="factory:0";Compare("factory:0","actors:"+actor.id);
            actor.connected=true;Compare("factory:0","actors:"+actor.id);
            world.actors.Remove(npc);Compare("factory:0","actors:"+npc.id);
            world.actors.Insert(0,npc);Compare("hub","actors:"+npc.id);
            WorldVisualOrderPolicy.RegisterActorCategory(npc.actorType,WorldVisualCategory.Scenery,true);Compare("hub");
            Require(fast.GetCategory(WorldVisualKind.Actor,npc.id)==WorldVisualCategory.Scenery,"Policy generation не инвалидировал sparse");
            WorldVisualOrderPolicy.RegisterActorCategory(npc.actorType,WorldVisualCategory.Npc,true);Compare("hub");
            world.grenades.Add(new GrenadeState {id="grenade-a",level="hub"});Compare("hub");
            world.grenades[0]=new GrenadeState {id="grenade-b",level="hub"};Compare("hub");
            Require(!fast.TryGet(WorldVisualKind.Grenade,"grenade-a",out _,out _) && fast.TryGet(WorldVisualKind.Grenade,"grenade-b",out _,out _),"Same-count skeleton замена пропущена");
            world.grenades.Clear();Compare("hub");Compare("hub");
            world.actors.Reverse();fast.Reconcile(world,"hub",null);full.Reconcile(world,"hub");Compare("hub");
            world.worldId=Guid.NewGuid().ToString("N");Compare("hub");
        }
        private static void CheckPriorityAndStability()
        {
            var world=new WorldState();
            world.actors.Add(new ActorState {id="z-target",actorType="training-dummy",level="hub"});
            world.actors.Add(new ActorState {id="a-armored-target",actorType="training-armored-dummy",health=500,level="hub"});
            world.actors.Add(new ActorState {id="z-body",down=true,level="hub"});
            world.actors.Add(new ActorState {id="a-npc",level="hub"});
            world.actors.Add(new ActorState {id="0-player",player=true,connected=true,level="hub"});
            world.props.Add(new PropState {id="z-prop",level="hub"});
            world.props.Add(new PropState {id="000-held",level="hub",held=true});
            world.containers.Add(new ContainerState {id="a-container",level="hub"});
            world.doors.Add(new DoorState {id="b-door",level="hub"});
            world.actors.Add(new ActorState {id="other-level",level="factory:0"});
            var table=new WorldVisualOrderTable();table.Reconcile(world,"hub");
            string effectWorld=table.RegisterTransient(WorldVisualKind.Effect,"000-effect","hub",WorldVisualCategory.Effect);
            int[] ordered={WorldVisualOrderPolicy.SceneryRoomOrder,table.GetOrder(WorldVisualKind.Actor,"z-target"),
                table.GetOrder(WorldVisualKind.Door,"b-door"),table.GetOrder(WorldVisualKind.Container,"a-container"),
                table.GetOrder(WorldVisualKind.Prop,"z-prop"),table.GetOrder(WorldVisualKind.Actor,"z-body"),
                table.GetOrder(WorldVisualKind.Actor,"a-npc"),table.GetOrder(WorldVisualKind.Actor,"0-player"),
                table.GetOrder(WorldVisualKind.Prop,"000-held"),table.GetOrder(WorldVisualKind.Effect,"000-effect")};
            for(int i=1;i<ordered.Length;i++) Require(ordered[i]>ordered[i-1],"ID или позиция отменили категорию / общий tie-breaker предметов и дверей");
            Require(!table.TryGet(WorldVisualKind.Actor,"other-level",out _,out _),"Другой уровень попал в видимую таблицу");
            Require(table.GetCategory(WorldVisualKind.Actor,"a-armored-target")==WorldVisualCategory.Scenery &&
                table.GetOrder(WorldVisualKind.Actor,"a-armored-target")<table.GetOrder(WorldVisualKind.Actor,"z-body"),
                "Настоящий тип броневой мишени закрывает лежащего персонажа как живой NPC");
            int rebuilds=table.Rebuilds;string before=StateJson.ToJson(world);
            world.actors.Reverse();world.props.Reverse();world.containers.Reverse();world.doors.Reverse();
            table.Reconcile(world.Copy(),"hub");Require(table.Rebuilds==rebuilds,"Перестановка снимка пересобрала одинаковые категории");
            Require(table.GetOrder(WorldVisualKind.Prop,"z-prop")==ordered[4],"Снимок изменил tie-breaker");
            // Render policy never writes category/order into persistent gameplay state.
            world.actors.Reverse();world.props.Reverse();world.containers.Reverse();world.doors.Reverse();
            Require(StateJson.ToJson(world)==before,"Таблица изменила сериализованное состояние");
            for(int i=0;i<400;i++)
            {
                var actor=world.Find("a-npc");actor.x+=.01f;actor.facing=-actor.facing;actor.weaponAngle++;
                actor.owner="handoff-owner";actor.generation++;table.Reconcile(world,"hub");
            }
            Require(table.Rebuilds==rebuilds,"Движение/наведение/смена владельца требуют пересортировки");
            table.ReleaseTransient(WorldVisualKind.Effect,"000-effect",effectWorld);
        }
        private static void CheckStateTransitions()
        {
            var world=new WorldState();var actor=new ActorState {id="actor",player=true,connected=true,level="hub"};
            var npc=new ActorState {id="npc",level="hub"};var prop=new PropState {id="cargo",level="hub"};
            world.actors.Add(actor);world.actors.Add(npc);world.props.Add(prop);
            var table=new WorldVisualOrderTable();table.Reconcile(world,"hub");
            Require(table.GetOrder(WorldVisualKind.Actor,actor.id)>table.GetOrder(WorldVisualKind.Actor,npc.id),"Игрок ниже живого NPC");
            actor.down=true;table.Reconcile(world,"hub");
            Require(table.GetOrder(WorldVisualKind.Actor,actor.id)<table.GetOrder(WorldVisualKind.Actor,npc.id),"Нокдаун оставил тело перед живым NPC");
            actor.hold=new ActorHoldState {holder="holder",token="hold",pendingAttack=true};table.Reconcile(world,"hub");
            Require(table.GetCategory(WorldVisualKind.Actor,actor.id)==WorldVisualCategory.Body,"Ещё ожидающий окончания атаки хват поднял тело в слой TK");
            actor.hold.pendingAttack=false;prop.held=true;table.Reconcile(world,"hub");
            Require(table.GetCategory(WorldVisualKind.Actor,actor.id)==WorldVisualCategory.Telekinesis &&
                table.GetCategory(WorldVisualKind.Prop,prop.id)==WorldVisualCategory.Telekinesis,"Активный хват не поднял тело/груз");
            actor.hold=null;prop.held=false;table.Reconcile(world,"hub");
            Require(table.GetCategory(WorldVisualKind.Actor,actor.id)==WorldVisualCategory.Body &&
                table.GetCategory(WorldVisualKind.Prop,prop.id)==WorldVisualCategory.OrdinaryObject,"Отпускание оставило передний слой");
            actor.down=false;actor.health=100;table.Reconcile(world,"hub");
            Require(table.GetCategory(WorldVisualKind.Actor,actor.id)==WorldVisualCategory.Player,"Подъём не вернул слой игрока");
            npc.health=0;table.Reconcile(world,"hub");
            Require(table.GetCategory(WorldVisualKind.Actor,npc.id)==WorldVisualCategory.Body,"Нулевое HP без down оставило живой слой");
            actor.level="factory:0";actor.connected=false;table.Reconcile(world,"factory:0");
            Require(table.GetCategory(WorldVisualKind.Actor,actor.id)==WorldVisualCategory.Body,"Отключённое тело с HP100 осталось в слое живого игрока");
            actor.level="hub";table.Reconcile(world,"hub");
            Require(!table.TryGet(WorldVisualKind.Actor,actor.id,out _,out _),"Отключённый персонаж хаба видим");
        }
        private static void CheckTransientLifecycle()
        {
            var world=new WorldState();var table=new WorldVisualOrderTable();table.Reconcile(world,"hub");
            string first=table.RegisterTransient(WorldVisualKind.Grenade,"flight","hub",WorldVisualCategory.OrdinaryObject);
            int order=table.GetOrder(WorldVisualKind.Grenade,"flight");
            string second=table.RegisterTransient(WorldVisualKind.Grenade,"flight","hub",WorldVisualCategory.OrdinaryObject);
            table.ReleaseTransient(WorldVisualKind.Grenade,"flight",first);
            Require(table.GetOrder(WorldVisualKind.Grenade,"flight")==order,"Отложенный Destroy старого view удалил новый полёт");
            world.grenades.Add(new GrenadeState {id="flight",level="hub"});table.Reconcile(world,"hub");
            table.ReleaseTransient(WorldVisualKind.Grenade,"flight",second);
            Require(table.GetOrder(WorldVisualKind.Grenade,"flight")==order,"Удаление view изменило авторитетную гранату");
            world.grenades.Clear();table.Reconcile(world,"hub");
            Require(!table.TryGet(WorldVisualKind.Grenade,"flight",out _,out _),"Законченный полёт сохранил регистрацию");
            string oldWorld=table.RegisterTransient(WorldVisualKind.Effect,"same-id","hub",WorldVisualCategory.Effect);
            var replacement=new WorldState();table.Reconcile(replacement,"hub");
            Require(!table.TryGet(WorldVisualKind.Effect,"same-id",out _,out _),"Эффект другого мира попал в новый мир");
            string newWorld=table.RegisterTransient(WorldVisualKind.Effect,"same-id","hub",WorldVisualCategory.Effect);
            table.ReleaseTransient(WorldVisualKind.Effect,"same-id",oldWorld);
            Require(table.TryGet(WorldVisualKind.Effect,"same-id",out _,out _),"Старый мир удалил новое представление с тем же ID");
            table.ReleaseTransient(WorldVisualKind.Effect,"same-id",newWorld);
        }
        private static void CheckGroups()
        {
            var root=new GameObject("Проверка слоёв целых объектов");
            try
            {
                var world=new WorldState();var actor=new ActorState {id="z-player",level="hub",player=true,connected=true};
                world.actors.Add(actor);world.actors.Add(new ActorState {id="a-npc",level="hub"});
                var table=new WorldVisualOrderTable();table.Reconcile(world,"hub");var layers=new ActorVisualLayers(root.transform,table);
                var body=new GameObject("Тело");var inner=body.AddComponent<SortingGroup>();inner.sortingOrder=20;
                var part=new GameObject("Часть тела").AddComponent<SpriteRenderer>();part.transform.SetParent(body.transform);part.sortingOrder=20;
                var weapon=new GameObject("Оружие").AddComponent<SpriteRenderer>();weapon.sortingOrder=100;
                var group=layers.Attach(actor.id,body.transform);layers.Attach(actor.id,weapon.transform);
                Require(ReferenceEquals(RenderSorting.FindOwner(part),group.Sorting) && ReferenceEquals(RenderSorting.FindOwner(weapon),group.Sorting),"Часть или оружие не принадлежат внешней группе актёра");
                Require(group.Depth.Orders==table && group.Depth.Category==WorldVisualCategory.Player,"Группа использует иной источник порядка");
                int partOrder=part.sortingOrder,weaponOrder=weapon.sortingOrder;actor.down=true;table.Reconcile(world,"hub");
                Require(group.Depth.Category==WorldVisualCategory.Body && group.Order<table.GetOrder(WorldVisualKind.Actor,"a-npc"),"Группа не переместилась целиком при нокдауне");
                Require(part.sortingOrder==partOrder && weapon.sortingOrder==weaponOrder,"Мировой слой переписал внутреннюю позу частей");
                body.transform.localScale=new Vector3(-1,1,1);actor.hold=new ActorHoldState {holder="a-npc",token="hold"};table.Reconcile(world,"hub");
                Require(group.Depth.Category==WorldVisualCategory.Telekinesis && group.transform.localScale==Vector3.one && weapon.transform.parent==group.transform,"Поворот тела или TK нарушили независимое оружие/группу");
                actor.owner="new-owner";actor.generation++;int order=group.Order;table.Reconcile(world.Copy(),"hub");
                Require(group.Order==order,"Передача владельца перемешала составного актёра");
                layers.Synchronize(world,"hub");Require(layers.TryGetGroup(actor.id,out var found) && found==group,"Resolver не возвращает целую группу");
                var oldEffect=new GameObject("Старый эффект").AddComponent<SpriteRenderer>();oldEffect.transform.SetParent(root.transform);
                oldEffect.gameObject.AddComponent<WorldVisualOrderBinding>().Initialize(table,WorldVisualKind.Effect,"world-effect",null,oldEffect,"hub");
                table.Reconcile(new WorldState(),"hub");Require(oldEffect.forceRenderingOff,"Эффект прошлого мира остался видим");
                var newEffect=new GameObject("Новый эффект").AddComponent<SpriteRenderer>();newEffect.transform.SetParent(root.transform);
                newEffect.gameObject.AddComponent<WorldVisualOrderBinding>().Initialize(table,WorldVisualKind.Effect,"world-effect",null,newEffect,"hub");
                Require(oldEffect.forceRenderingOff && !newEffect.forceRenderingOff,"Повтор ID в новом мире воскресил старый renderer");
                UnityEngine.Object.DestroyImmediate(oldEffect.gameObject);
                Require(table.TryGet(WorldVisualKind.Effect,"world-effect",out _,out _) && !newEffect.forceRenderingOff,"Отложенное удаление старого мира удалило новый renderer");
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
        }
        private static void Require(bool valid,string reason)
        {if(!valid) throw new InvalidOperationException("Слои мира: "+reason);}
    }
}
