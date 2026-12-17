using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Remains.Runtime;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Networking;

namespace Remains.Editor
{
    public static class HostWorldChecks
    {
        public static void RunWeaponManaHostBatch()
        {
            Remains.Content.WeaponCatalog.Load();
            var root=new GameObject("Проверка расхода маны хостом");
            try
            {
                var session=root.AddComponent<CoopSession>();
                var world=new WorldState();
                typeof(CoopSession).GetProperty(nameof(CoopSession.ServerWorld)).SetValue(session,world);
                // ice in 1.04: five projectiles, 200 of 1000 available mana, 70 source pixels per tick.
                var weapon=new Remains.Content.WeaponDefinition {id="ice",manaCost=20,projectileSpeed=42,pellets=5};
                var item=new ItemStack {id="magic-item",definition=weapon.id,count=1,weaponState=new WeaponItemState()};
                var actor=new ActorState {id="caster",owner="caster",player=true,weaponInventoryVersion=1,mana=30,
                    equippedWeaponItem=item.id,progression=new CharacterProgression {
                        experience=(int)CharacterProgression.ExperienceForNextLevel(3)}};
                actor.progression.skills["magic"]=Remains.Content.ProgressionCatalog.Original.MaxSkillPoints("magic");
                var requirement=Remains.Content.ProgressionCatalog.Original.WeaponRequirement(actor.progression,weapon.id);
                Require(requirement==Remains.Content.WeaponRequirementFailure.None,
                    $"Персонаж проверки не может применять {weapon.id}: {requirement}, уровень {actor.progression.Level}.");
                actor.inventory.Add(item);
                world.actors.Add(actor);
                Require(session.HostSpendsShot(actor,weapon),"Снарядное оружие с ценой маны должно ждать хост.");
                var accept=typeof(CoopSession).GetMethod("AcceptWeaponShot",BindingFlags.Instance | BindingFlags.NonPublic);
                bool TryShot(string itemId)
                {
                    var shot=new AttackEvent {id=Guid.NewGuid().ToString("N"),attacker=actor.id,weapon=weapon.id,weaponItem=itemId};
                    return (bool)accept.Invoke(session,new object[] {actor,weapon,null,shot,null});
                }
                Require(!TryShot("wrong-item") && actor.mana==30 && actor.telekineticThrowManaSpent==0,
                    "Хост списал ману с неподтверждённым экземпляром оружия.");
                actor.progression.perks["trauma_mana"]=4;
                Require(!TryShot(item.id) && actor.mana==30 && actor.telekineticThrowManaSpent==0,
                    "Хост разрешил магический выстрел с исчерпанным здоровьем маны.");
                actor.progression.perks["trauma_mana"]=3;
                Require(TryShot(item.id) && actor.mana==10 && actor.telekineticThrowManaSpent==20,
                    "Хост не подтвердил расход маны.");
                Require(!TryShot(item.id) && actor.mana==10 && actor.telekineticThrowManaSpent==20,
                    "Выстрел при недостатке маны изменил состояние.");
                world.projectiles.Add(new ProjectileState {launch=new AttackEvent {id="retained-shot"}});
                var restoredWorld=Remains.Serialization.StateJson.Copy(world);
                var restored=restoredWorld.Find(actor.id);
                Require(restored.mana==10 && restored.telekineticThrowManaSpent==20,
                    "Расход маны потерялся после сериализации.");
                var hasLaunch=typeof(SessionProjectiles).GetMethod("HasLaunch",BindingFlags.Static | BindingFlags.NonPublic);
                Require((bool)hasLaunch.Invoke(null,new object[] {restoredWorld,"retained-shot"}) &&
                    !(bool)hasLaunch.Invoke(null,new object[] {restoredWorld,"new-shot"}),
                    "Хост не распознал сохранённый снаряд без записи о запуске.");
                var join=typeof(SessionProjectiles).GetMethod("CanJoinVolley",BindingFlags.Static | BindingFlags.NonPublic);
                var pellet=new AttackEvent {id="pellet",volley="retained-shot"};
                bool CanJoin()=> (bool)join.Invoke(null,new object[] {restoredWorld,pellet,weapon.Pellets});
                Require(CanJoin(),"Хост отклонил снаряд подтверждённого залпа.");
                pellet.weaponItem="wrong-item";
                Require(!CanJoin(),"Хост принял снаряд от другого экземпляра оружия.");
                pellet.weaponItem=null;
                restoredWorld.projectiles.Add(new ProjectileState {launch=Remains.Serialization.StateJson.Copy(pellet)});
                Require(!CanJoin(),"Хост принял повторный снаряд залпа.");
                for(int index=2;index<weapon.Pellets;index++)
                {
                    pellet.id="pellet-"+index;
                    Require(CanJoin(),"Хост отклонил снаряд внутри лимита залпа.");
                    restoredWorld.projectiles.Add(new ProjectileState {launch=Remains.Serialization.StateJson.Copy(pellet)});
                }
                pellet.id="extra-pellet";
                Require(!CanJoin(),"Хост разрешил превысить число снарядов залпа.");
                pellet.volley="missing-shot";
                Require(!CanJoin(),"Хост принял дополнительный снаряд до подтверждения первого.");
                Debug.Log("WeaponManaHost PASS");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        public static void Run()
        {
            Require(LaunchOptions.Parse(Array.Empty<string>()).HostSelfTicks==null,"Default must follow build type");
            Require(LaunchOptions.Parse(new[]{"--host-self-ticks","on"}).HostSelfTicks==true,"on");
            Require(LaunchOptions.Parse(new[]{"--host-self-ticks","off"}).HostSelfTicks==false,"off");
            foreach(var args in new[]{new[]{"--host-self-ticks"},new[]{"--host-self-ticks","yes"}})
            {
                bool failed=false;try{LaunchOptions.Parse(args);}catch(ArgumentException){failed=true;}
                Require(failed,"Invalid mode must fail");
            }
            CheckPresentationIsolation();
            CheckSharedExperience();
            Debug.Log("HOST_WORLD_OPTIONS_PASS");
        }
        public static void RunPendingPerksBatch()
        {
            Remains.Content.WeaponCatalog.Load();
            var catalog=Remains.Content.ProgressionCatalog.Original;
            var progress=new CharacterProgression {perkPoints=2,experience=100000};
            foreach(string skill in catalog.SkillIds) progress.skills[skill]=catalog.MaxSkillPoints(skill);
            var pending=catalog.VisiblePerkIds(progress).Where(Remains.Content.ProgressionCatalog.IsPerkEffectPending).ToArray();
            Require(pending.Length==1 && pending[0]=="empathy","Изменился список видимых перков без эффекта.");
            foreach(string id in pending)
                Require(!catalog.CanBuyPerk(progress,id) && !catalog.BuyPerk(progress,id) && !progress.perks.ContainsKey(id),
                    $"Доступна покупка перка без эффекта {id}.");
            progress.perks["empathy"]=1;
            progress=Remains.Serialization.StateJson.Copy(progress);
            Require(!catalog.BuyPerk(progress,"empathy") && progress.perks["empathy"]==1 && progress.perkPoints==2,
                "Изменились старый ранг или очки.");
            Require(catalog.BuyPerk(progress,"levitation") && progress.perkPoints==1,"Заблокирован действующий перк.");
            WorldCatalogUiAuthoring.RegisterStrings();
            LocalizationOwnAuthoring.Apply("progression.perk.pending");
            AssetDatabase.SaveAssets();
            Debug.Log("PendingPerks PASS");
        }

        public static void RunProgressionReadingBatch()
        {
            Remains.Content.WeaponCatalog.Load();
            Remains.Content.ActorTypes.Load();
            CheckReadingInventory();
            var catalog = Remains.Content.ProgressionCatalog.Original;
            var progress = new CharacterProgression();
            var actions = new StandardItemActions();
            foreach (string id in new[] {"item:diary", "item:sphera"})
                Require(actions.Action(new ItemStack {definition=id,count=1}) == StandardItemActions.ReadSkillBook,
                    $"Нет действия чтения для {id}.");
            Require(catalog.TryReadBook(progress,"item:diary",null), "Дневник не дал перк.");
            progress = Remains.Serialization.StateJson.Copy(progress);
            Require(!catalog.TryReadBook(progress,"item:diary",null) && catalog.VisiblePerkIds(progress).Contains("dam_zombie")
                && Mathf.Approximately(catalog.PurifierDamageMultiplier(progress,"zombie0"),1.1f),
                "Неверный бонус дневника после повторного чтения.");
            progress.perks["purifier"]=1;
            Require(Mathf.Approximately(catalog.PurifierDamageMultiplier(progress,"zombie0"),1.3f),
                "Бонус дневника должен складываться с бонусом Чистильщика.");
            Require(catalog.TryReadBook(progress,"item:sphera",null) && progress.skillPoints==1,
                "Сфера должна дать одно свободное очко.");
            progress.perks["levitation"]=1;
            progress.perks["trauma_mana"]=3;
            Require(catalog.AirJumpBaseImpulse(progress)>0f,"Третья степень травмы отключила прыжок.");
            progress.perks["trauma_mana"]=4;
            Require(catalog.AirJumpBaseImpulse(progress)==0f,"Четвёртая степень травмы оставила прыжок.");
            Debug.Log("ProgressionReading PASS");
        }

        private static void CheckReadingInventory()
        {
            var world=new WorldState();
            var actor=new ActorState {id="reader",player=true,progression=new CharacterProgression()};
            world.actors.Add(actor);
            var source=Remains.Content.ExportedContentCatalog.Load();
            var rolls=new System.Random(5);
            ItemStack Add(string id,int count=1)=>InventoryStacks.Add(actor,source.CreateFormalItem("item:"+id,0,count));
            bool Use(ItemStack item,string key)=>ProgressionItemUse.TryCommit(world,actor,item,"skill-book:"+key,rolls);
            int Books()=>InventoryJournal.Count(actor,"item:lbook");
            Add("lbook");
            var manual=Add("tele",2);
            actor.progression.perks["dam_alicorn"]=0;
            actor.progression.perks["dam_zombie"]=0;
            actor.inventoryReservations[manual.id]=2;
            Require(!Use(manual,"one") && Books()==1 && manual.count==2,"Прочитан зарезервированный учебник.");
            actor.inventoryReservations.Clear();
            Require(Use(manual,"one") && Books()==2 && manual.count==1 && actor.progression.SkillPointsIn("tele")==1,
                "За чтение учебника не выданы навык и довоенная книга.");
            world=Remains.Serialization.StateJson.Copy(world);
            actor=world.actors.Single();
            manual=InventoryStacks.Find(actor,manual.id);
            Require(!Use(manual,"one") && Books()==2 && manual.count==1 && actor.progression.SkillPointsIn("tele")==1,
                "Повтор операции после загрузки выдал награду дважды.");
            var alicorn=Add("book_alicorn",2);
            Require(Use(alicorn,"two") && !Use(alicorn,"three") && alicorn.count==1 && Books()==3 &&
                actor.progression.perks["dam_alicorn"]==1,"Неверная выдача за книгу об аликорнах.");
            var diary=Add("diary");
            Require(Use(diary,"diary") && actor.progression.perks["dam_zombie"]==1 && InventoryStacks.Find(actor,diary.id)==diary &&
                Use(Add("sphera"),"sphere") && Use(Add("potion_speed"),"speed") && Books()==3,
                "Дневник, сфера или зелье ошибочно превращены в книгу.");
            InventoryStacks.Validate(actor.inventory,actor.inventoryAliases);
        }

        public static void RunProgressionCoopBatch()
        {
            Remains.Content.WeaponCatalog.Load();
            Remains.Content.ActorTypes.Load();
            Anatomy.Load();
            CheckSharedExperience();
            MineChecks.CheckPersonalDetectionAndDoor();
            ContainerChecks.CheckPerkLoot();
            ContainerAppearanceChecks.CheckTrashEncounterIndependence();
            Debug.Log("ProgressionCoop PASS");
        }

        public static void CheckSharedExperience()
        {
            var root = new GameObject("Проверка общего опыта");
            try
            {
                var session = root.AddComponent<CoopSession>();
                var world = new WorldState();
                var bindings = (Dictionary<string,string>)typeof(CoopSession)
                    .GetField("playerIds", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(session);
                void AddPlayer(string id, string level, bool connected)
                {
                    world.actors.Add(new ActorState { id=id, owner=id, level=level, player=true, connected=connected });
                    bindings.Add(id,id);
                }

                AddPlayer("host","factory:0",true);
                AddPlayer("guest","factory:0",true);
                AddPlayer("elsewhere","hub",true);
                AddPlayer("offline","factory:0",false);
                bindings.Add("stale","guest");
                typeof(CoopSession).GetProperty(nameof(CoopSession.ServerWorld)).SetValue(session,world);
                typeof(CoopSession).GetMethod("AwardSharedExperience", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(session,new object[] {"factory:0",20,"test-objective"});
                typeof(CoopSession).GetMethod("AwardSkillPractice", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(session,new object[] {world.Find("guest"),"repair"});

                var restored = Remains.Serialization.StateJson.Copy(world);
                Require(restored.Find("host").progression?.experience==20 && restored.Find("guest").progression?.experience==20,
                    "Оба игрока должны получить по одной награде даже при устаревшей привязке.");
                Require(restored.Find("elsewhere").progression==null && restored.Find("offline").progression==null,
                    "Игрок вне локации или вне сессии получил опыт.");
                Require(restored.Find("guest").progression.SkillPointsIn("repair")==1 &&
                    restored.Find("host").progression.SkillPointsIn("repair")==0,
                    "Общий опыт не должен превращать личную практику гостя в практику всех игроков.");
                Debug.Log("Проверка общего опыта и его сериализации пройдена.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
        private static void CheckPresentationIsolation()
        {
            Anatomy.Load();Remains.Content.WeaponCatalog.Load();
            foreach(int fps in new[]{30,60,144})
            {
                var actor=new ActorState {id="remote",owner="remote",level="hub",player=true,connected=true,vx=4,pose="run",motionSequence=1,motionClockGeneration=0};
                var local=new ActorState {id="local",owner="local",level="hub",player=true,connected=true};
                var world=new WorldState();world.actors.Add(actor);world.actors.Add(local);
                string canonical=Remains.Serialization.StateJson.ToJson(world);
                var motion=new RemoteActorMotion();
                for(int frame=0;frame<fps;frame++)
                {
                    motion.Step(world,"local",1f/fps,_=>false,(double)frame/fps,false,preserveWorld:true);
                    Require(Remains.Serialization.StateJson.ToJson(world)==canonical,"Render interpolation changed authoritative graph");
                }
                var shown=motion.Presentation(actor);
                Require(!ReferenceEquals(shown,actor) && ReferenceEquals(shown.inventory,actor.inventory),"Presentation must be a shallow read-only shell");
                Require(shown.x>actor.x && shown.poseTime>actor.poseTime,"Detached motion and animation did not advance");
                var delta=shown.BodyPosition-actor.BodyPosition;
                Require((HeldItemPose.Mount(shown)-HeldItemPose.Mount(actor)-delta).sqrMagnitude<1e-8f,"Held item detached from rendered body");
                Require((WeaponPose.SampleRanged(shown).Root-WeaponPose.SampleRanged(actor).Root-delta).sqrMagnitude<1e-8f,"Weapon detached from rendered body");
                Require(ReferenceEquals(motion.Presentation(local),local),"Local simulation was projected");
                actor.owner="local";motion.Step(world,"local",1f/fps,_=>false,2,false,preserveWorld:true);
                Require(ReferenceEquals(motion.Presentation(actor),actor),"Stale remote projection survived ownership transfer");
            }
            Debug.Log("HOST_WORLD_PRESENTATION_PASS");
        }
        public static void RunCore()
        {
            Run();CreatureDeathLootChecks.Run();RemoteActorMotionChecks.Run();ActorMotionReplicationChecks.Run();WorldReplicationChecks.Run();
            Debug.Log("HOST_WORLD_CORE_PASS");
        }
        public static void BuildLinuxDevelopment()=>BuildLinux(true);
        public static void BuildLinuxRelease()=>BuildLinux(false);
        private static void BuildLinux(bool development)
        {
            Run();
            var scenes=EditorBuildSettings.scenes.Where(scene=>scene.enabled).Select(scene=>scene.path).ToArray();
            if(scenes.Length!=1) throw new InvalidOperationException("Expected one saved game startup scene.");
            string output=Path.GetFullPath(Path.Combine(Application.dataPath,development?"../Builds/HostWorldDev/Remains":"../Builds/HostWorldRelease/Remains"));
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {scenes=scenes,locationPathName=output,target=BuildTarget.StandaloneLinux64,
                options=development?BuildOptions.Development:BuildOptions.None});
            if(report.summary.result!=BuildResult.Succeeded) throw new InvalidOperationException("Linux diagnostic player build failed: "+report.summary.result);
            Debug.Log("HOST_WORLD_BUILD_PASS: "+output+", Development="+development);
        }
        private static void Require(bool pass,string message){if(!pass)throw new InvalidOperationException(message);}
    }
}
