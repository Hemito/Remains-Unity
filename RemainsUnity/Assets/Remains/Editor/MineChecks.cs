using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Persistence;
using Remains.Networking;
using Remains.Serialization;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    // Mines on seed 104: content install (once per patch), the original's sensing zone and sides, countdown, blast through
    // the common explosion record, interim visibility/disarm rules, the artwork and sounds the view needs, save text and
    // the world delta of a trigger and of a removal.
    //   batch -executeMethod Remains.Editor.MineChecks.RunBatch
    public static class MineChecks
    {
        public static void CheckDamageBatch()
        {
            WeaponCatalog.Load();
            var first=new MineState {id="first-mine",definition="hmine",level="factory:0",side=MineRules.LevelSide};
            var profile=MineRules.Profile(first);
            var nearer=new MineState {id="nearer-mine",definition="mine",level=first.level,side=MineRules.LevelSide,x=-1};
            var shot=new AttackEvent {id="mine-shot",level=first.level,weapon="pistol",originX=-2,originY=.2f,endX=2,endY=.2f};
            var line=new[]{first,nearer};
            float? contact=MineRules.FirstProjectileContact(line,shot,float.PositiveInfinity,out var firstContact);
            Require(contact.HasValue && firstContact==nearer &&
                !MineRules.FirstProjectileContact(line,shot,contact.Value,out _).HasValue,
                "Снаряд не выбрал ближайшую мину до других контактов или зацепил мину на плоскости преграды.");
            nearer.damageHealth=0;
            Require(MineRules.FirstProjectileContact(line,shot,float.PositiveInfinity,out firstContact).HasValue && firstContact==first,
                "Уничтоженная мина остановила следующий снаряд.");
            shot.projectileAccuracy=new ProjectileAccuracyProfile {precision=.01f,originX=shot.originX,originY=shot.originY};
            Require(Enumerable.Range(0,32).Any(index=>
            {
                shot.id=$"mine-accuracy-{index}";
                return !MineRules.FirstProjectileContact(line,shot,float.PositiveInfinity,out _).HasValue;
            }),"Промах по мине остановил снаряд.");
            Require(profile.health==10 && MineRules.ApplyDamage(first,profile,DamageTypes.Bullet,3) &&
                first.damageHealth==7 && !first.triggered,"Прямое попадание не списало прочность мины.");
            Require(MineRules.ApplyDamage(first,profile,DamageTypes.Bullet,7) && first.triggered && first.remaining==0,
                "Смертельное попадание не поставило мину в очередь подрыва.");
            var world=new WorldState();world.mines.Add(first);
            var explosion=MineRules.Detonate(world,first,Array.Empty<string>());
            Require(explosion!=null && MineRules.Detonate(world,first,Array.Empty<string>())==null,
                "Один экземпляр мины взорвался повторно.");
            var neighbor=new MineState {id="neighbor",definition="mine",level=first.level,side=MineRules.PlayerSide,
                author="owner",sapperProtected=true,arming=2,x=1};
            var weapon=WeaponCatalog.Get(explosion.attack.weapon);
            var cover=new [] {new GrenadeCoverVolume {x=.4f,y=-1,width=.2f,height=2}};
            Require(!MineRules.ApplyBlastDamage(neighbor,explosion.attack,null,DamageTypes.Explosion,weapon.damage,weapon.range) &&
                !MineRules.ApplyDamage(neighbor,MineRules.Profile(neighbor),DamageTypes.Plasma,100),
                "Защита «Сапёра» пропустила взрыв или плазму.");
            neighbor=StateJson.Copy(neighbor);
            Require(neighbor.sapperProtected,"Защита пропала из снимка.");
            neighbor.sapperProtected=false;
            Require(!MineRules.ApplyBlastDamage(neighbor,explosion.attack,cover,DamageTypes.Explosion,weapon.damage,weapon.range) &&
                MineRules.ApplyBlastDamage(neighbor,explosion.attack,null,DamageTypes.Explosion,weapon.damage,weapon.range) &&
                neighbor.triggered && neighbor.arming==0 && neighbor.remaining==0,
                "Цепной взрыв прошёл сквозь укрытие или не взорвал соседнюю мину.");
            Debug.Log("MineDamage PASS");
        }

        public static void CheckPersonalDetectionAndDoor()
        {
            Anatomy.Load();ActorTypes.Load();
            const string level="detection-room";
            var skilled=new ActorState {id="skilled",level=level,player=true,connected=true,health=100,
                actorType="pony",anatomy="pony",progression=new CharacterProgression {skills={["explosives"]=5}}};
            var beginner=skilled.Copy();beginner.id="beginner";beginner.progression=null;
            var mine=new MineState {id="mine",level=level,side=MineRules.LevelSide,x=1.5f};
            var hazard=new HazardState {id="trap",level=level,side=MineRules.LevelSide,x=1.5f};
            var mineProfile=new MineProfile {visibility=1};
            var hazardProfile=new HazardDefinition {visibility=1,title="Капкан"};
            var world=new WorldState();
            world.actors.Add(skilled);world.actors.Add(beginner);
            var door=new DoorState {id="door",definition="check",level=level,x=.7f,y=-1,width=.1f,height=4,surfaceTexture="metal"};
            world.doors.Add(door);
            using var geometry=new SimulationGeometry(_=>new RoomLayout {left=-5,right=5,bottom=-2,top=5,
                platforms=Array.Empty<RoomSurface>(),ladders=Array.Empty<RoomLadder>()});
            geometry.Reconcile(world,WorldChangeKind.Doors);
            var room=geometry.Get(level);

            Require(MineRules.Visible(mine,skilled,mineProfile) && HazardRules.Visible(hazard,skilled,hazardProfile) &&
                !MineRules.Visible(mine,beginner,mineProfile) && !HazardRules.Visible(hazard,beginner,hazardProfile),
                "Одна дистанция должна по-разному проверяться для разных навыков.");
            // Original visiTrap: 1 + .4 per rank. Five spent points give rank two.
            Require(MineRules.WithinDetectionRange(level,new Vector2(1.799f,0f),skilled,1f) &&
                !MineRules.WithinDetectionRange(level,new Vector2(1.801f,0f),skilled,1f) &&
                !MineRules.WithinDetectionRange("another-room",skilled.Position,skilled,1f),
                "Личная дальность обнаружения второго ранга должна заканчиваться на 1,8 м.");
            Require(MineRules.DisarmRejection(mine,skilled,mineProfile,room)!=null &&
                HazardRules.DisarmRejection(hazard,skilled,hazardProfile,room)!=null,
                "Закрытая дверь должна перекрывать доступ к обеим ловушкам.");

            door.open=true;
            geometry.Reconcile(world,WorldChangeKind.Doors);
            Require(MineRules.DisarmRejection(mine,skilled,mineProfile,room)==null &&
                HazardRules.DisarmRejection(hazard,skilled,hazardProfile,room)==null &&
                MineRules.DisarmRejection(mine,beginner,mineProfile,room)!=null,
                "Открытие двери должно вернуть доступ только игроку в личном радиусе.");
            Debug.Log("Проверка ловушек пройдена: личная дальность и открытие двери.");
        }

        public static void CheckDisarmProgression()
        {
            var catalog = ProgressionCatalog.Original;
            var actor = new CharacterProgression { skills = { ["explosives"] = 4 } };
            Require(catalog.MineDisarmRating(null) == 1, "Отсутствующий профиль должен использовать базовый рейтинг.");
            int firstRank = catalog.MineDisarmRating(actor);
            actor.skills["explosives"] = 5;
            int secondRank = catalog.MineDisarmRating(actor);
            Require(firstRank == 2 && secondRank == 3, "Обезвреживание должно учитывать ранги, а не пункты.");
            Require(MineRules.ResolveDisarm(3, firstRank, .2, .5) == MineRules.DisarmOutcome.Trigger &&
                MineRules.ResolveDisarm(3, secondRank, .2, .5) == MineRules.DisarmOutcome.Success &&
                MineRules.ResolveDisarm(3, secondRank, .2, .3) == MineRules.DisarmOutcome.Retry,
                "Переход ранга должен убирать риск срабатывания при равной сложности, сохраняя шанс повторной попытки.");
            Debug.Log("Проверка прогрессии обезвреживания мин пройдена.");
        }

        public static void RunBatch()
        {
            try {Run();EditorApplication.Exit(0);}
            catch(Exception error) {Debug.LogException(error);EditorApplication.Exit(1);}
        }

        public static void CheckSchedules()
        {
            HazardChecks.Run();
            Run();
        }

        private static void CheckSchedule(WorldState factory)
        {
            var items=factory.mines.ToList();
            var connected=new ConnectedPlayers();
            var player=new ActorState {player=true,connected=true,level="factory:0"};
            connected.RefreshActors(new[]{player});
            var schedule=new ActiveLevelSchedule<MineState>(item=>item.level);
            for(int batch=1;batch<=2;batch++)
            {
                for(int i=0;i<5000;i++)items.Add(new MineState {level="factory:1"});
                for(int step=0;step<120;step++)
                    Require(schedule.Select(items,connected).SequenceEqual(factory.mines),"изменился порядок активного уровня");
                Require(schedule.IndexedEntries==items.Count && schedule.SelectionChanges==batch,"повторный обход пустых локаций");
            }
            var removed=items[0];
            items.RemoveAt(0);schedule.Removed(items,removed);
            items.Add(new MineState {level=player.level});
            Require(schedule.Select(items,connected).SequenceEqual(items.Where(item=>item.level==player.level)),"замена при том же размере списка");
            player.level="hub";connected.RefreshActors(new[]{player});
            Require(schedule.Select(items,connected).Count==0,"завод остался активным");
            schedule.Clear();
            player.level="factory:0";connected.RefreshActors(new[]{player});
            Require(schedule.Select(factory.mines,connected).SequenceEqual(factory.mines),"сброс сессии");
            Debug.Log($"TD-36 PASS: seed 104, объектов {factory.mines.Count}, 240 шагов с 5000/10000 спящими, замена и сброс.");
        }

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();
            CheckRules();CheckArtwork();CheckDisarmProgression();CheckPersonalDetectionAndDoor();
            var world=new WorldState {worldId=Guid.NewGuid().ToString("N"),seed=104,mechanismVersion=1};
            FactoryPreparation.Create(world,GameAssets.Load<FactoryCatalogAsset>(FactoryCatalogAsset.ResourceKey),0);
            try
            {
                FactoryContentSources.Prepare(world,"factory:0");
                var batch=RoomContentBatch.Read(FactoryContentSources.Require(world,"factory:0"),"factory:0");
                Require(batch.mines!=null && batch.mines.mines.Length>0,"на заводе seed 104 нет мин");
                Require(batch.mines.mines.Select(m=>m.id).Distinct().Count()==batch.mines.mines.Length,"повтор ID мин");
                Require(RoomContentInstaller.Apply(world,batch),"первая установка содержимого");
                int installed=world.mines.Count;
                CheckSchedule(world);
                // Template mines are hmine; the random ones of the trap points are mine or hmine (randomCid).
                Require(installed==batch.mines.mines.Length && world.mines.All(m=>m.side==MineRules.LevelSide && (m.definition==FactoryMineAdapter.LevelMine || m.definition=="mine")),"установлены не все мины уровня");
                Require(!MineContentInstaller.Apply(world,batch.mines),"повторная установка мин");
                string saved=StateJson.ToJson(world);
                var loaded=StateJson.FromJson<WorldState>(saved);
                Require(StateJson.ToJson(loaded)==saved && loaded.mines.Count==installed,"мины после сохранения");
                CheckDelta(world);
                Debug.Log($"PASS мины: seed104 factory:0 мин={installed} (одиночных {batch.mines.mines.Count(m=>!m.id.Contains('/'))}, минных полей {batch.mines.mines.Count(m=>m.id.Contains('/'))/3}); зона/стороны/отсчёт/взрыв/обезвреживание, изображение, сохранение, дельта срабатывания и удаления.");
            }
            finally {FactoryContentSources.Clear();}
        }

        public static void CheckCampaign(WorldState world,MineLayout layout,FactoryLevelRoot root)
        {
            string level=layout.level;
            // The military base shuffles its rooms. Resolve the authored IDs against this world's layout.
            string[] sources=level=="mbase"?new[]{"wvp5tFmLWrSn05ZL"}:new[]{
                "bx6ITSmCGiOunlqU","fNpJLP5xZ6f14wCJ","gq9kRxYbPiBz2KQa","pAkdlNSD7PzDuU0t",
                "Tyfh78drASFakVGx","7jrXjTVIdOR30X6f","obewgug20gI34y1q","RXWkfuKGnm7Fk0xI","ceAo2SgN4Wo1iso0"};
            var points=sources.Select(source=>root.Objects.Single(p=>p.Source.Id==source)).ToArray();
            var expected=points.Select(p=>p.Id).ToArray();
            string previous=level+":"+(level=="mbase"?FactoryMineAdapter.Patch:FactoryMineAdapter.PatchV1);
            Require(layout.patch==level+":"+FactoryMineAdapter.TypedPatch && layout.expansion.previousPatch==previous,
                "Версия расстановки "+level);
            // Old world with all previous mines removed. Updating must add only the omitted template IDs.
            var old=new WorldState {seed=world.seed,worldId="cleared-"+level};
            old.contentPatches.Add(previous);
            var batch=new RoomContentBatch {mines=layout};
            Require(RoomContentInstaller.Apply(old,batch) && old.mines.Count==expected.Length,"Повтор старых мин "+level);
            for(int i=0;i<expected.Length;i++)
            {
                string id=expected[i],weapon=level=="mbase"?"mine":i<7?"zebmine":"balemine";
                var installed=world.mines.Single(m=>m.id==id);
                var added=old.mines.Single(m=>m.id==id);
                Require(installed.definition==weapon && added.definition==weapon && installed.Position==added.Position && added.Position==points[i].Position &&
                    added.factoryEnemy!=null && installed.factoryEnemy!=null && added.side==MineRules.LevelSide,"Установка "+id);
                MineRules.Profile(added);
                var item=ExportedContentCatalog.Load().CreateFormalItem("weapon:"+weapon,0,1);
                Require(MineRules.PlacedWeapon(item.definition)==weapon,"Повторная установка из инвентаря "+weapon);
            }
            if(level=="hql")CheckChain(old,expected[0],expected[7]);
            old.mines.RemoveAt(0);
            var copy=StateJson.Copy(old);
            Require(!RoomContentInstaller.Apply(copy,batch) && copy.mines.Count==expected.Length-1,"Возврат снятой мины "+level);
            Debug.Log($"Мины кампании {level} PASS, добавлено {expected.Length}, после снятия и загрузки {copy.mines.Count}.");
        }

        static void CheckChain(WorldState world,string chainId,string fireId)
        {
            var chain=world.mines.Single(m=>m.id==chainId);
            var fire=world.mines.Single(m=>m.id==fireId);
            foreach(var mine in new[]{chain,fire})
                Require(MineRules.RollDisarmDifficulty(mine,0)==5 && MineRules.RollDisarmDifficulty(mine,.5)==6 &&
                    MineRules.RollDisarmDifficulty(mine,.999)==7,"Сложность "+mine.id);
            var player=new ActorState {id="visitor",player=true,connected=true,level=chain.level,health=100,
                actorType="pony",anatomy="pony",Position=chain.Position+Vector2.right*3.61f};
            var profile=MineRules.Profile(chain);
            Require(!MineRules.Visible(chain,player,profile),"Дальняя видимость цепи");
            player.x-=.02f;
            Require(MineRules.Visible(chain,player,profile),"Ближняя видимость цепи");
            player.Position=fire.Position;
            world.actors.Add(player);
            Require(MineRules.SenseContact(world,fire,player,MineRules.Profile(fire)) && fire.triggered &&
                !CurseEffects.Fettered(player),"Огненная мина привязала игрока");
            player.Position=chain.Position+Vector2.right*.1f;
            var recovered=StateJson.Copy(chain);
            recovered.side=MineRules.PlayerSide;recovered.author=player.id;
            Require(!MineRules.SenseContact(world,recovered,player,profile) && MineRules.RollDisarmDifficulty(recovered,0)==1,
                "Снятая мина сохранила свойства ловушки");
            var remote=StateJson.Copy(chain);
            Require(MineRules.Trigger(remote,profile) && !MineRules.SenseContact(world,remote,player,profile) &&
                !CurseEffects.Fettered(player),"Повторное срабатывание от близости");
            var npc=new ActorState {id="npc",actorType="tarakan",health=100,level=chain.level,Position=chain.Position};
            Require(MineRules.SenseContact(world,recovered,npc,profile) && recovered.triggered &&
                !CurseEffects.Fettered(player),"Снятая мина не сработала против NPC");
            player.progression=new CharacterProgression {perks={["lightstep"]=1}};
            for(int i=1;i<=10;i++)
                Require(MineRules.SenseContact(world,chain,player,profile) && chain.lightStepDetections==i &&
                    !chain.triggered && !CurseEffects.Fettered(player),"Преждевременная цепь на шаге "+i);
            WorldChanges.Track(world);
            var composer=new WorldTickComposer();
            composer.Next(world,part=>WorldChanges.IsMarked(world,part));
            var guest=StateJson.Copy(world);
            WorldChanges.Clear(world);
            var before=player.revision;
            Require(MineRules.SenseContact(world,chain,player,profile) && chain.triggered && player.revision==before+1 &&
                !MineRules.SenseContact(world,chain,player,profile),"Цепь должна сработать один раз");
            world.revision++;
            var tick=composer.Next(world,part=>WorldChanges.IsMarked(world,part));
            Require(tick.lists.Sum(list=>list.keys?.Length??0)==2,"При срабатывании должны передаваться только мина и игрок");
            WorldTickApplier.Apply(guest,WorldTickApplier.Parse(guest,tick),ValidatedStateCopy.Copy);
            Require(StateJson.ToJson(guest)==StateJson.ToJson(world),"Цепь у гостя отличается от состояния хоста");
            var effect=guest.actors.Single().progression.stimulants.effects.Single(e=>e.id=="fetter");
            Require(effect.seconds==10 && effect.tether.level==chain.level && effect.tether.x==chain.x && effect.tether.y==chain.y,
                "Привязка на десять секунд в точке мины");
        }

        private static void CheckRules()
        {
            var world=new WorldState {worldId="mine-rules"};
            var mine=new MineState {id="m",level="l",definition="hmine",side=MineRules.LevelSide,x=0,y=0};
            MineRules.Validate(mine);var profile=MineRules.Profile(mine);float s=profile.sensitivity;
            var player=new ActorState {id="p",player=true,connected=true,level="l",x=s*.5f,y=s*.5f,health=100};
            var npc=new ActorState {id="n",player=false,level="l",x=0,y=0,health=100,actorType="tarakan"};
            world.mines.Add(mine);world.actors.Add(player);world.actors.Add(npc);
            Require(MineRules.Senses(mine,player,profile),"игрок в зоне над миной");
            Require(!MineRules.Senses(mine,npc,profile),"мина уровня реагирует на NPC");
            player.y=-.5f*s;Require(!MineRules.Senses(mine,player,profile),"ниже 0.4×зоны мина не чувствует");
            player.y=-.3f*s;Require(MineRules.Senses(mine,player,profile),"немного ниже мины в зоне");
            player.x=s*1.01f;Require(!MineRules.Senses(mine,player,profile),"за краем зоны");
            player.down=true;player.x=0;player.y=0;Require(!MineRules.Senses(mine,player,profile),"упавший игрок не задевает мину");player.down=false;
            var own=new MineState {id="o",level="l",definition="hmine",side=MineRules.PlayerSide,author="p"};
            Require(MineRules.Senses(own,npc,profile) && !MineRules.Senses(own,player,profile),"мина игрока реагирует на NPC, а не на игроков");
            own.arming=MineRules.PlacedArmingSeconds;MineRules.Validate(own);
            Require(!MineRules.Senses(own,npc,profile),"взводящаяся мина игрока уже чувствует");own.arming=0;
            Require(MineRules.Trigger(own,profile) && Mathf.Approximately(own.remaining,profile.delaySeconds*MineRules.PlacedDelayFactor),"укороченный отсчёт мины игрока");
            Require(MineRules.PlacedWeapon("hmine")=="hmine" && MineRules.PlacedWeapon("weapon:mine:grade:0")=="mine" &&
                MineRules.PlacedWeapon("weapon:mine:grade:1")==null && MineRules.PlacedWeapon("grenade")==null && MineRules.PlacedWeapon("weapon:grenade:grade:0")==null,
                "предметы, которые ставят мину");
            Require(DroppedItemTransfer.Size("weapon:hmine:grade:0")==new Vector2(profile.width,profile.height) &&
                DroppedItemTransfer.Size("grenade")==DroppedItemShapeCatalog.Require("grenade").WorldBounds(0,false).size,"размер выброшенной мины — её собственный, остальных вещей — по непрозрачной графике");
            bool rejected=false;
            try {MineRules.Validate(new MineState {id="x",level="l",definition="hmine",side=MineRules.LevelSide,arming=1});}
            catch(InvalidOperationException) {rejected=true;}
            Require(rejected,"взведение у мины уровня");

            player.x=MineRules.DisarmRadius+.5f;
            Require(!MineRules.Visible(mine,new ActorState {level="l",x=profile.visibility+.1f},profile),"мина видна дальше радиуса");
            Require(MineRules.DisarmRejection(mine,player,profile)!=null,"обезвреживание издали");
            player.x=.5f;Require(MineRules.DisarmRejection(mine,player,profile)==null,"обезвреживание рядом");

            mine.holder="p";
            Require(MineRules.CanTriggerHeld(mine) && MineRules.DisarmRejection(mine,player,profile)!=null &&
                MineRules.Visible(mine,new ActorState {level="l",x=profile.visibility+5},profile),"удерживаемая мина: риск срабатывания, видна, не обезвреживается");
            var body=MineRules.TelekinesisBody(mine,profile);
            Require(body.Position==mine.Position && body.Center==MineRules.HitBounds(mine,profile).center,
                "луч захвата должен идти в центр мины над опорой");
            Require(body.mass>0 && body.movable && body.hasPhysicalBody && body.id==mine.id && Mathf.Approximately(body.mass,profile.mass),"мина для правил телекинеза");
            // A new session turns a saved hold into a lost one (dropped by the host), never a mine hanging in the air.
            var session=new WorldState {worldId="mines-session"};session.mines.Add(mine);
            Remains.Networking.SessionMines.BeginSession(session);
            Require(mine.holder==MineRules.LostHolder && !MineRules.CanTriggerHeld(mine) && MineRules.DisarmRejection(mine,player,profile)!=null,
                "сохранённое удержание становится потерянным: не взрывается от телекинеза, не обезвреживается до падения");
            mine.holder=null;Require(!MineRules.CanTriggerHeld(mine),"лежащая мина не срабатывает от телекинеза");
            Require(MineRules.Trigger(mine,profile) && !MineRules.Trigger(mine,profile) && Mathf.Approximately(mine.remaining,profile.delaySeconds),"отсчёт с задержкой из оружия");
            Require(MineRules.DisarmRejection(mine,player,profile)!=null,"обезвреживание сработавшей мины");
            var explosion=MineRules.Detonate(world,mine,new[] {"n","p"});
            Require(world.mines.Count==0 && world.explosions.Count==1 && explosion.stationary,"взрыв убирает мину и записывается");
            Require(explosion.attack.weapon=="hmine" && WeaponCatalog.IsExplosive(explosion.attack.weapon) &&
                Mathf.Approximately(explosion.attack.End.y,profile.height*.5f),"взрыв по оружию мины из центра корпуса");
            Require(explosion.players.SequenceEqual(new[] {"p"}) && explosion.enemies.SequenceEqual(new[] {"n"}),"игроки решают сами, хост перечисляет NPC");
            Require(MineRules.Detonate(world,mine,null)==null,"повторный взрыв");
        }

        private static void CheckArtwork()
        {
            var exported=ExportedContentCatalog.Load();
            foreach(string id in MineContentAuthoring.Mines)
            {
                var profile=WeaponCatalog.Get(id).mine;
                var frames=exported.Resource(profile.artwork).frames.Where(f=>f.frame>=2).Select(exported.FrameSprite).ToArray();
                Require(frames.Length>=2 && frames.All(f=>f!=null && f.bounds.size.x>0),"кадры мины "+id);
                Require(exported.Resource(profile.artwork).frames.Any(f=>f.frame==1 && exported.FrameSprite(f)!=null),"кадр взведения мины "+id);
                foreach(string sound in new[] {profile.beepSound,profile.defuseSound,profile.placeSound})
                    Require(exported.Resource(sound).sounds?.FirstOrDefault()!=null,$"звук {sound} мины {id}");
                Require(exported.TryIcon("weapon:"+id,0,out _),"значок предмета мины "+id);
                // The blast is heard through the combat sound table by weapon (GameplayAudio): a missing entry is silent.
                Require(GameAssets.Load<TextAsset>("Presentation/combat-audio").text.Contains("{\"weapon\":\""+id+"\",\"clip\":\"grenade-explosion\",\"kind\":\"explosion\""),
                    "звук взрыва мины "+id+" (expl_e, как у гранаты)");
            }
        }

        // Transport v2: a triggered mine reaches clients as one part of a world tick; unchanged mines keep their live objects.
        private static void CheckDelta(WorldState host)
        {
            WorldChanges.Track(host);
            var composer=new WorldTickComposer();composer.Next(host,part=>WorldChanges.IsMarked(host,part));
            var client=StateJson.FromJson<WorldState>(StateJson.ToJson(host));
            var mine=host.mines[0];MineRules.Trigger(mine,MineRules.Profile(mine));WorldChanges.Mark(host,mine);host.revision++;
            var tick=composer.Next(host,part=>WorldChanges.IsMarked(host,part));WorldChanges.Clear(host);
            int parts=tick?.lists.Sum(list=>list.keys?.Length??0)??0;
            Require(parts==1,"срабатывание мины — одна часть тика, а не "+parts);
            var next=WorldTickLists.ShallowCopy(client);WorldTickApplier.Apply(next,WorldTickApplier.Parse(next,tick),ValidatedStateCopy.Copy);
            Require(StateJson.ToJson(next)==StateJson.ToJson(host),"клиент собрал другой мир после срабатывания");
            Require(next.mines[0].triggered && (next.mines.Count<2 || ReferenceEquals(next.mines[1],client.mines[1])),"сработавшая мина разобрана, остальные переиспользованы");
            MineRules.Detonate(host,mine,null);host.revision++;
            var removal=composer.Next(host,part=>WorldChanges.IsMarked(host,part));WorldChanges.Clear(host);
            var after=WorldTickLists.ShallowCopy(next);WorldTickApplier.Apply(after,WorldTickApplier.Parse(after,removal),ValidatedStateCopy.Copy);
            Require(StateJson.ToJson(after)==StateJson.ToJson(host) && after.mines.Count==host.mines.Count,"удаление мины по тику");
        }

        private static void Require(bool value,string message) {if(!value) throw new InvalidOperationException("Мины: "+message);}
    }
}
