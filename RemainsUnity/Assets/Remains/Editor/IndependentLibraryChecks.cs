using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Persistence;
using Remains.Networking;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class IndependentLibraryChecks
    {
        public static void RunStandalone()
        {
            Anatomy.Load();
            WeaponCatalog.Load();
            ActorTypes.Load();
            Run();
        }
        public static void Run()=>RunAt(Path.GetFullPath(Path.Combine(Application.dataPath,"../../.reference/tests/independent-libraries",Guid.NewGuid().ToString("N"))));
        public static void RunAt(string root)
        {
            var libraries=new SaveLibraries(root,"Альфа");
            var alpha=new SaveStore(libraries.Characters.ProfilePath("Альфа"));
            var beta=new SaveStore(libraries.Characters.ProfilePath("Бета"));
            var original=new WorldState {historyVersion=1,checkpointSequence=4,revision=8};
            var json=JObject.Parse(StateJson.ToJson(original));json["unknownWorldData"]=new JObject { ["large"]=decimal.MaxValue.ToString(),["nested"]=new JArray(1,"данные мода")};
            var first=new RecoverySnapshot(json.ToString());alpha.SaveRecovery(first);beta.SaveRecovery(first);
            var branch=first.CreateLiveWorld();WorldHistory.BeginContinuation(branch);branch.revision=9;
            var divergent=new RecoverySnapshot(StateJson.ToJson(branch));beta.SaveRecovery(divergent);
            var sibling=first.CreateLiveWorld();WorldHistory.BeginContinuation(sibling);sibling.revision=9;
            var siblingCopy=new RecoverySnapshot(StateJson.ToJson(sibling));alpha.SaveRecovery(siblingCopy);
            new WorldLibrary(alpha).Rename(first.WorldId,"Имя Альфы");new WorldLibrary(beta).Rename(first.WorldId,"Имя Беты");
            string oldAlpha=File.ReadAllText(Path.Combine(alpha.DirectoryPath,"world.json"));
            string oldBeta=File.ReadAllText(Path.Combine(beta.DirectoryPath,"world.json"));
            string corrupt=Path.Combine(alpha.DirectoryPath,"Worlds","damaged.json");File.WriteAllText(corrupt,"повреждённые данные");
            var selected=libraries.ForCharacter("Альфа");var other=libraries.ForCharacter("Бета");
            var before=selected.Catalog.Read();
            Require(before.needsRebuild && before.readPayloads==0,"Просмотр legacy-профилей запустил скрытый перенос");
            var catalog=selected.Catalog.Rebuild();
            Require(selected.SelectedSnapshot().Id==siblingCopy.Id,"Перенос выбрал чужую ветвь вместо исходного выбора");
            Require(catalog.files.Any(entry=>entry.summary?.snapshot==first.Id) && catalog.files.Any(entry=>entry.summary?.snapshot==divergent.Id),"Перенос потерял точный снимок или независимое продолжение");
            Require(catalog.entries.Count==2 && catalog.entries[0].summary.CompareTo(catalog.entries[1].summary)==WorldRelation.Divergent &&
                Directory.EnumerateFiles(Path.Combine(libraries.WorldsDirectory,"Worlds"),"*.json",SearchOption.AllDirectories).Count()==3,"Перенос объединил разные ветви или размножил одинаковый снимок");
            Require(File.ReadAllText(Path.Combine(alpha.DirectoryPath,"world.json"))==oldAlpha && File.ReadAllText(Path.Combine(beta.DirectoryPath,"world.json"))==oldBeta,"Перенос изменил исходные миры");
            Require(Directory.EnumerateFiles(Path.Combine(libraries.WorldsDirectory,"LegacyMigration","Backups"),"damaged.json",SearchOption.AllDirectories).Any(path=>File.ReadAllText(path)=="повреждённые данные"),"Нет точной резервной копии повреждённого файла");
            Require(File.ReadAllText(Path.Combine(libraries.WorldsDirectory,"world-names.json")).Contains("Имя Беты"),"Различающиеся подписи не сохранены");
            var a=Profile("Альфа",71,"alpha-item",3);var b=Profile("Бета",86,"beta-item",5);
            selected.SaveCharacter(a);other.SaveCharacter(b);
            double clock=10;var timer=new CharacterPlayTime(()=>clock);timer.CaptureCheckpoint(selected.CharacterDirectoryPath).Persist();clock=25;timer.CaptureCheckpoint(selected.CharacterDirectoryPath).Persist();timer.Stop();
            string alphaSource=selected.ReadCharacterSource(),alphaTime=File.ReadAllText(Path.Combine(selected.CharacterDirectoryPath,"playtime.json"));
            string personalBackup=selected.PreserveCharacterSource();
            Require(File.ReadAllText(personalBackup)==alphaSource && personalBackup.StartsWith(selected.CharacterDirectoryPath,StringComparison.OrdinalIgnoreCase),"Резервная копия личного профиля записана в мир или потеряла данные");
            other.SelectContinuation(divergent);
            Require(selected.SelectedSnapshot().Id==divergent.Id && other.SelectedSnapshot().Id==divergent.Id,"Выбор мира всё ещё принадлежит персонажу");
            b.health=62;other.SaveCharacter(b);
            Require(selected.ReadCharacterSource()==alphaSource && File.ReadAllText(Path.Combine(selected.CharacterDirectoryPath,"playtime.json"))==alphaTime,"Чужой профиль изменил вещи/состояние/время персонажа");
            Require(selected.LoadCharacter().inventory.Single().id=="alpha-item" && other.LoadCharacter().inventory.Single().id=="beta-item","Личные инвентари смешаны");
            Require(other.Catalog.Read().entries.Select(entry=>entry.summary.snapshot).SequenceEqual(selected.Catalog.Read().entries.Select(entry=>entry.summary.snapshot)),"Список миров отличается между персонажами");
            Require(other.LoadWorld(false).worldId==first.WorldId,"Фактическая загрузка мира не использует общую библиотеку");
            var restarted=new SaveLibraries(root,"Бета");
            Require(restarted.ForCharacter("Бета").SelectedSnapshot().Id==divergent.Id,"Перезапуск или другой персонаж сбросил выбранный мир");
            Require(restarted.RememberedCharacter()==null,"Без сохранённого выбора появился произвольный персонаж");
            libraries.RememberCharacter("Альфа");libraries.RememberCharacter("Бета");
            Require(restarted.RememberedCharacter()=="Бета","Не восстановлен последний выбор личного профиля");
            restarted.Characters.Delete("Бета");
            Require(restarted.RememberedCharacter()==null && selected.SelectedSnapshot().Id==divergent.Id,
                "Удалённый персонаж восстановился или изменил выбор мира");
            new WorldLibrary(selected).Delete(first.WorldId);
            Require(new SaveLibraries(root,"Альфа").ForCharacter("Альфа").Continuations().Count==0,"Старые файлы воскресили удалённый импорт после перезапуска");
            Require(selected.ReadCharacterSource()==alphaSource,"Удаление мира изменило персонажа");
            var checkpoint=libraries.ForCharacter("Альфа");new WorldLibrary(checkpoint).PrepareNewGame();
            Require(checkpoint.ReadCharacterSource()==alphaSource,"Новый мир сбросил личный профиль");
            CheckEntry();
            CheckLongJournal();
            CheckDroppedLight(Path.Combine(root,"drops"));
            CheckPortableProgression();
            Debug.Log("Независимые библиотеки: PASS — общий выбор/загрузка/список после смены профиля и перезапуска, отдельные вещи/время, точный перенос всех профилей с данными модов и подписями, резервирование ошибок, удаление без повторного импорта, вход из хаба и сохранённое тело.");
        }
        private static ActorState Profile(string name,float health,string item,int count)=>new()
        {id="player:"+name,character=name,player=true,level="hub",health=health,loadoutVersion=1,weaponInventoryVersion=1,
            inventory={new ItemStack {id=item,definition="heal",count=count}}};
        private static void CheckDroppedLight(string root)
        {
            var entry=typeof(CoopSession).GetMethod("PrepareEntryActor",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)
                ??throw new MissingMethodException(nameof(CoopSession),"PrepareEntryActor");
            ActorState Enter(WorldState world,string name,ActorState profile)
            {
                var message=new JoinMessage {character=name,characterUtf8=JoinCharacter.Encode(profile==null?null:StateJson.ToJson(profile))};
                return (ActorState)entry.Invoke(null,new object[]{world,message,null});
            }
            bool Lamp(ItemStack item)=>item.definition==LightTestItems.Flashlight;
            var library=new SaveLibraries(root,"Альфа");
            var first=library.ForCharacter("Альфа");
            var world=new WorldState();
            var actor=Enter(world,"Альфа",null);
            actor.connected=true;
            var lamp=actor.inventory.Single(Lamp);
            Require(DroppedItemTransfer.Prepare(world,actor,"lost",lamp.id,1,actor.Position+new Vector2(.3f,.7f),
                Vector2.zero,new NearbyDepositRule(),out var reason) && new SharedDeposits(world).Commit("lost"),
                "Не удалось оставить фонарик в хабе. "+reason);
            actor.connected=false;
            first.SaveCharacter(actor);
            var original=first.SaveWorld(world);
            var dropId=world.containers.Single(c=>c.id=="drop:lost").items.Single(Lamp).id;
            new WorldLibrary(first).PrepareNewGame();
            var next=new WorldState();
            var returned=Enter(next,"Альфа",first.LoadCharacter());
            Require(!returned.inventory.Any(Lamp) && ItemShortcuts.Get(returned,"5")==null && InventoryStacks.Find(returned,lamp.id)==null &&
                !next.containers.Any(c=>c.items.Any(Lamp)),"В новом мире восстановился потерянный фонарик в вещах или в быстрой ячейке.");
            var other=library.ForCharacter("Бета");
            var fresh=Enter(next,"Бета",null);
            var starter=fresh.inventory.Single(Lamp);
            Require(starter.id!=lamp.id && starter.id!=dropId && fresh.weaponShortcuts.Single(s=>s.slot=="5").item==starter.id,
                "Новый персонаж получил чужой фонарик.");
            other.SaveCharacter(fresh);
            other.SaveWorld(next);
            var restarted=new SaveLibraries(root,"Бета");
            var second=restarted.ForCharacter("Бета");
            var loaded=second.LoadWorld(false);
            Require(loaded.worldId==next.worldId && !loaded.containers.Any(c=>c.items.Any(Lamp)) &&
                Enter(loaded,"Бета",second.LoadCharacter()).inventory.Single(Lamp).id==starter.id,
                "Изменился фонарик второго персонажа при загрузке.");
            var back=restarted.ForCharacter("Альфа");
            back.SelectContinuation(original);
            var restored=back.LoadWorld(false);
            Require(restored.worldId==world.worldId && restored.containers.Single(c=>c.id=="drop:lost").items.Single(Lamp).id==dropId &&
                !Enter(restored,"Альфа",back.LoadCharacter()).inventory.Any(Lamp) && ItemShortcuts.Get(restored.Find(actor.id),"5")==null,"При возврате пропал или продублировался фонарик.");
            Debug.Log("Фонарик PASS: два мира, два профиля, повторный вход, отдельный стартовый предмет и сохранённый бросок.");
        }

        public static void CheckLongJournal()
        {
            const int count=4096;
            var world=new WorldState {worldId="journal"};
            var saved=Profile("Альфа",40,"stack",9);
            var profile=Profile("Альфа",80,"stack",12);
            InventoryUse Use(string id)=>new() {id=id,debits={new ItemDebit {item="stack",count=1}}};
            for(int i=0;i<count;i++)
            {
                saved.inventoryUses.Add(Use("done:"+i));
                profile.inventoryUses.Add(Use("done:"+(count-i-1)));
                world.completedTransactions.Add("other:"+i);
                world.completedTransactions.Add("done:"+i);
            }
            saved.inventoryUses.Add(Use("personal"));
            saved.inventoryUses.Add(Use("pending"));
            saved.inventoryUses.Add(Use("late"));
            world.completedTransactions.Add("late");
            world.pendingDeposits.Add(new PendingDeposit {source=saved.id,transaction="pending"});
            world.pendingDeposits.Add(new PendingDeposit {source="another",transaction="personal"});
            var entered=PlayerWorldEntry.Reconcile(world,saved,profile,out _);
            Require(entered.inventory.Single().count==10 && entered.inventoryUses.Count==count+2 &&
                entered.inventoryUses[count].id=="pending" && entered.inventoryUses[count+1].id=="late" &&
                profile.inventory.Single().count==12 && saved.inventory.Single().count==9,"Повтор или пропуск расхода при входе.");
            void Reject(string id)
            {
                try { PlayerWorldEntry.Reconcile(world,saved,profile,out _); }
                catch(InvalidOperationException e) when(e.Message.Contains("transaction="+id+".")) { return; }
                throw new InvalidOperationException("Вход не отклонён для операции "+id);
            }
            profile.inventoryUses[0].debits[0].extensions=new System.Collections.Generic.Dictionary<string,JToken> {["mod"]=1};
            Reject("done:"+(count-1));
            world.pendingDeposits.Add(new PendingDeposit {source=saved.id,transaction="missing"});
            Reject("missing");
            Debug.Log("Журнал входа PASS: 4096 совпадений, 2 новых списания, конфликт мода и пропущенный резерв.");
        }
        private static void CheckEntry()
        {
            var world=new WorldState();var old=Profile("Альфа",40,"same-item",2);old.x=7;old.y=3;old.generation=9;old.lifecycleSequence=11;
            var current=Profile("Альфа",83,"same-item",8);current.hair=4;
            current.appearance=new CharacterAppearance {version=1,hairStyle=2,eyeStyle=3};
            world.actors.Add(old);
            var entered=PlayerWorldEntry.Reconcile(world,old,current,out _);
            Require(entered.health==83 && entered.inventory.Single().count==8 && entered.appearance.hairStyle==2 && entered.x==7 && entered.generation==9 && entered.lifecycleSequence==11,"Хаб не использует личный профиль или потерял мировую позицию/эпохи");
            Require(old.health==40 && current.x!=7,"Согласование изменило исходный мир или профиль");
            var debit=new InventoryUse {id="deposit",debits={new ItemDebit {item="same-item",count=2}}};old.inventoryUses.Add(debit);
            world.pendingDeposits.Add(new PendingDeposit {transaction="deposit",source=old.id,item=new ItemStack {id="reserved",definition="heal",count=2}});
            entered=PlayerWorldEntry.Reconcile(world,old,current,out _);
            Require(entered.inventory.Single().count==6 && entered.inventoryUses.Count==1,"Не восстановлен ровно один подготовленный расход");
            var again=PlayerWorldEntry.Reconcile(world,old,entered,out _);
            Require(again.inventory.Single().count==6,"Повторный вход повторил расход");
            old.level="factory:0";old.health=12;old.inventory.Single().count=1;
            old.progression=new CharacterProgression {experience=1000};
            current.progression=new CharacterProgression {experience=6000,perks={["sparepart"]=1}};
            Require(ReferenceEquals(PlayerWorldEntry.Reconcile(world,old,current,out string notice),old) && notice!=null && old.health==12 && old.inventory.Single().count==1,"Вход переписал последствия оставленного тела");
            Require(old.progression.experience==6000 && old.progression.perks["sparepart"]==1 &&
                !ReferenceEquals(old.progression,current.progression),"Прогрессия профиля не перешла в оставленное тело независимой копией.");
        }
        private static void Require(bool condition,string message) {if(!condition) throw new InvalidOperationException(message);}

        public static void CheckPortableProgression()
        {
            var profile=Profile("Альфа",90,"profile-item",1);
            profile.progression=new CharacterProgression {experience=6000,skills={["repair"]=4},perks={["sparepart"]=1}};
            var firstWorld=new WorldState {worldId="first"};
            var secondWorld=new WorldState {worldId="second"};
            var outside=Profile(profile.character,12,"world-item",1);outside.level="factory:0";
            var hub=Profile(profile.character,30,"old-item",1);
            var first=PlayerWorldEntry.Reconcile(firstWorld,outside,StateJson.Copy(profile),out _);
            var second=PlayerWorldEntry.Reconcile(secondWorld,hub,StateJson.Copy(profile),out _);
            first.progression.skills["repair"]++;
            Require(second.progression.experience==6000 && second.progression.perks["sparepart"]==1 &&
                second.progression.skills["repair"]==4 && profile.progression.skills["repair"]==4 &&
                first.health==12 && first.inventory.Single().id=="world-item",
                "Вход в другой мир должен переносить независимую прогрессию и сохранять последствия оставленного тела.");
            var legacy=StateJson.Copy(profile);legacy.progression=null;
            var resumed=PlayerWorldEntry.Reconcile(secondWorld,second,legacy,out _);
            Require(resumed.progression?.experience==6000 && resumed.progression.perks["sparepart"]==1,
                "Старый профиль без прогрессии не должен обнулять сохранённые перки.");
            Debug.Log("Проверка переносимости прогрессии пройдена: два мира, оставленное тело и старый профиль.");
        }
    }
}
