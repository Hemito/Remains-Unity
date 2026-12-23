using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.RoomFormat;
using UnityEngine;

namespace Remains.Editor
{
    public static class TrialCatalogChecks
    {
        private static void CheckCampArenas(RoomTrialCatalog rules,FactoryCatalogAsset prob)
        {
            var hall=FactoryCatalogAsset.ForLand("rbl").Templates["remains:rbl:room_1_0"];
            var gates=hall.Objects.Where(o=>o.Type=="remains:obj:doorboss" &&
                !o.Code.StartsWith("cheat_",StringComparison.Ordinal) && o.Params.ContainsKey("prob"))
                .ToDictionary(o=>o.Params["prob"],StringComparer.Ordinal);
            var arenas=rules.Trials.Where(t=>t.land=="rbl").ToArray();
            if(gates.Count!=7 || arenas.Length!=gates.Count || gates.Values.Select(o=>o.Params["key"]).Distinct().Count()!=7)
                throw new InvalidOperationException("Расходятся двери, ключи и арены тира.");
            foreach(var arena in arenas)
            {
                var room=prob.Templates[arena.template];
                if(!gates.TryGetValue(arena.id,out var door) || door.Params["lock"]!="1" ||
                    !arena.boss || RoomTrialCatalog.CanAssign(arena) || arena.targets.Length!=(arena.id=="bossencl"?3:1) ||
                    arena.targets.Any(t=>t.kind!="unit") || arena.unlocked || arena.prizes.Length!=1 ||
                    !room.Objects.Any(o=>o.Id==arena.prizes[0] && o.Type is "remains:obj:safe" or "remains:obj:wallsafe") ||
                    room.Objects.Any(o=>o.Items.Count!=0) ||
                    prob.Prefab(arena.template,false)==null || prob.Prefab(arena.template,true)==null)
                    throw new InvalidOperationException("Ошибка арены "+arena.id+
                        $", дверь {door?.Code}, целей {arena.targets.Length}, наград {arena.prizes.Length}, открыта {arena.unlocked}");
            }
            Debug.Log("Проверены семь арен тира, девять целей и четырнадцать префабов.");
        }

        private static void CheckLairLocks(WorldState source,DoorLayout layout)
        {
            var doors=layout.doors.Where(d=>d.definition=="door2" && d.Locked).OrderByDescending(d=>d.skillLock.lockHealth).ToArray();
            if(doors.Length!=6 || doors.Any(d=>d.skillLock.kind!=LockSkillRules.Mechanical || d.skillLock.difficulty!=1) ||
                doors.Count(d=>d.skillLock.lockHealth==10000)!=2)
                throw new InvalidOperationException($"Логово: проверьте шесть замков, включая два усиленных. Найдено {doors.Length}.");
            var world=Remains.Serialization.StateJson.Copy(source);
            var saved=doors.Select(d=>world.FindDoor(d.id)).ToArray();
            if(saved.Any(d=>d==null || !d.Locked))throw new InvalidOperationException("Логово: пропущен установленный замок.");
            foreach(var d in saved)d.skillLock=null;
            saved[1].skillLock=new DoorSkillLock {kind=LockSkillRules.Mechanical,difficulty=1,lockHealth=4.5f};
            saved[2].open=true;
            saved[3].revision=2;
            saved[4].switchLocked=true;
            saved[5].trialSealed=true;
            int backups=0;
            long revision=world.revision;
            void Restore()=>DoorContentInstaller.RestoreUnusedSkillLocks(world,new[]{layout},()=>backups++);
            Restore();
            Restore();
            if(backups!=1 || world.revision!=revision+1 || saved[0].skillLock?.lockHealth!=10000 ||
                saved[0].revision!=1 || ReferenceEquals(saved[0].skillLock,doors[0].skillLock) ||
                saved[1].skillLock?.lockHealth!=4.5f || saved.Skip(2).Any(d=>d.skillLock!=null))
                throw new InvalidOperationException("Логово: повторная установка замков изменила состояние дверей.");
            Debug.Log("Логово PASS: 6 замков, восстановлена только нетронутая дверь, повтор без изменений.");
        }

        static void CheckDirector(WorldState original,string level,RoomAuthoring room)
        {
            var world=Remains.Serialization.StateJson.Copy(original);
            var safe=world.containers.Single(c=>c.id==level+":0,0:directorF1");
            var layout=room.CreateLayout(false);
            var blocks=world.wallBlocks.Where(b=>b.level==level).ToArray();
            if(blocks.Length!=20 || blocks.Any(b=>b.Destroyed) || !safe.AlarmArmed ||
                layout.wallBlocks.Any(b=>b.maxHealth!=5000 || b.damageThreshold!=1200 || b.texture!="texture:tMWall"))
                throw new InvalidOperationException($"Директор: блоков {blocks.Length}, сигнал {safe.AlarmArmed}");
            TrialInteractionChecks.WalkDirector(world,level,room);
            world=Remains.Serialization.StateJson.Copy(original);
            using var geometry=new Remains.Gameplay.SimulationGeometry(_=>room.CreateLayout(false));
            var art=room.GetComponent<FactoryLevelRoot>().Catalog.Art;
            if(art.Texture("texture:tMWall")==null ||
                geometry.PrepareEntry(world,level).platforms.Count(p=>p.sourceWallBlockId!=null)!=20)
                throw new InvalidOperationException("Директор: нет текстуры или коллизий перегородок");
            FactorySecurity.Signal(world,new FactorySignal {level=level,id=safe.id});
            world=Remains.Serialization.StateJson.Copy(world);
            if(geometry.PrepareEntry(world,level).platforms.Any(p=>p.sourceWallBlockId!=null) ||
                world.wallBlocks.Count(b=>b.level==level && b.Destroyed && b.revision==1)!=20 ||
                world.trials[level].completed || layout.wallBlocks.Any(b=>layout.platforms.Any(p=>
                    new Rect(p.x,p.y,p.width,p.height).Contains(new Vector2(b.x+b.width/2,b.y+b.height/2)))))
                throw new InvalidOperationException("Директор: перегородки после события");
            world=Remains.Serialization.StateJson.Copy(original);
            safe=world.containers.Single(c=>c.id==safe.id);
            var prior=Remains.Serialization.StateJson.Copy(world.trials[level]);
            var catalog=GameAssets.Load<FactoryLootCatalog>("Content/FactoryLoot");
            if(!FactoryContainerLoot.DamageAlarm(world,safe,catalog,"director-check",100000,1) ||
                !safe.shell.Destroyed || !world.trials[level].completed ||
                FactoryContainerLoot.DamageAlarm(world,safe,catalog,"repeat",100000,2))
                throw new InvalidOperationException("Директор: разрушенный сейф не засчитан или повторно сработал.");
            world.trials[level]=prior;
            var restored=Remains.Serialization.StateJson.Copy(world);
            var batch=RoomContentBatch.Read(room,level);
            if(!RoomContentInstaller.Apply(restored,batch) || !restored.trials[level].completed ||
                RoomContentInstaller.Apply(restored,batch) || restored.containers.Count!=world.containers.Count)
                throw new InvalidOperationException("Директор: восстановление зачёта разрушенного сейфа.");
            Debug.Log("Director PASS: terminal, 20 cells, texture, collision, destruction and legacy reload");
        }

        // The shipped buttons have no expiry. Exercise a timed group on a copy of each layout.
        static void CheckIndirectTimer(WorldState original,string level,string trialId,string id)
        {
            var world=Remains.Serialization.StateJson.Copy(original);
            var button=world.mechanismButtons.Single(b=>b.id==id);
            var center=button.trial.Bounds(button).center;
            button.trial.duration=4;
            button.trial.action="open";
            var door=new DoorState {id=level+":timed-test",level=level,definition="door",surfaceTexture="door:metal",
                x=-20,y=-20,width=1,height=2,closeDelay=2};
            world.doors.Add(door);
            button.doors.Clear();
            button.doors.Add(door.id);
            var controls=new TrialControls(world);
            const double now=42.5;
            bool pressed=trialId=="buttons1"?
                controls.Flight(level,center-Vector2.right*.2f,center+Vector2.right*.2f,DamageTypes.Bullet,
                    FactoryContentSources.Require(original,level).CreateLayout(),now):
                controls.Blast(level,center,.1f,DamageTypes.Explosion,Array.Empty<GrenadeCoverVolume>(),now);
            if(!pressed || !button.pressed || !door.open || button.trial.until!=now+4 || door.closeAt!=now+2)
                throw new InvalidOperationException($"Таймер {id}, нажатие {now}, сброс {button.trial.until}, дверь {door.closeAt}");
            var visitors=new[]{new ActorState {id="visitor",player=true,connected=true,level=level}};
            controls.Step(visitors,_=>now);
            controls.Step(visitors,_=>now+1.99);
            if(!door.open || !button.pressed)throw new InvalidOperationException("Преждевременное закрытие "+id);
            controls.Step(visitors,_=>now+2);
            if(door.open || !button.pressed)throw new InvalidOperationException("Не разделены таймеры "+id);
            controls.Step(visitors,_=>now+4);
            if(button.pressed || !world.trials[level].remaining.ContainsKey(id))
                throw new InvalidOperationException("Не восстановлена цель "+id);
            Debug.Log($"Trial indirect timer PASS {trialId}, start={now}, door=2, button=4");
        }

        static void CheckSwitches(WorldState original,string level,RoomTrial trial)
        {
            var world=Remains.Serialization.StateJson.Copy(original);
            var buttons=trial.targets.Where(t=>t.type.Contains("knop")).Select(t=>world.mechanismButtons.Single(b=>b.id==level+":0,0:"+t.id)).ToArray();
            if(buttons.Length==0)throw new InvalidOperationException("Нет кнопок "+level);
            if(trial.id is "buttons1" or "buttons3")
                CheckIndirectTimer(original,level,trial.id,buttons[0].id);
            var control=new TrialControls(world);
            var actor=new ActorState {id="tester",level=level,player=true,connected=true};
            world.actors.Add(actor);
            var ops=new MechanismOperations(world);
            void Press(MechanismButtonState b,double now)
            {
                actor.Position=new Vector2(b.x,b.y);
                var result=ops.TryToggleDoors(actor,b,1,b.revision,"mechanism:"+Guid.NewGuid().ToString("N"),now);
                if(!result.Changed)throw new InvalidOperationException(b.id+": "+result.Reason);
            }
            if(trial.id=="buttons1")
            {
                var group=world.mechanismButtons.First(b=>b.level==level && b.trial?.action=="open" && b.doors.Count==3);
                var doors=group.doors.Select(world.FindDoor).ToArray();
                Press(group,42);
                actor.Position=new Vector2(-4,-4);
                if(!group.pressed || group.trial.until!=44 || doors.Any(d=>!d.open || d.closeAt!=44))
                    throw new InvalidOperationException("Таймер группы дверей "+group.id);
                var restored=Remains.Serialization.StateJson.Copy(world);
                var clock=new TrialControls(restored);
                var restoredButton=restored.mechanismButtons.Single(b=>b.id==group.id);
                if(clock.Step(restored.actors,_=>43.99) || !clock.Step(restored.actors,_=>44) ||
                    restoredButton.pressed || restoredButton.doors.Any(id=>restored.FindDoor(id).open) ||
                    clock.Step(restored.actors,_=>44.01))
                    throw new InvalidOperationException("Таймер после восстановления "+group.id);
                Debug.Log("Trial timed doors PASS: buttons1, 3");
            }
            if(trial.id=="buttons2")
            {
                Press(buttons[0],1);
                if(control.Step(world.actors,_=>7.9) || !control.Step(world.actors,_=>8))throw new InvalidOperationException("Таймер кнопки "+level);
                Press(buttons[1],9);
                if(world.trials[level].completed)throw new InvalidOperationException("Зачтена просроченная кнопка "+level);
                Press(buttons[0],10);
            }
            else foreach(var b in buttons)
            {
                if(trial.id=="buttons3")
                {
                    var center=b.trial.Bounds(b).center;
                    if(control.Blast(level,center,.1f,DamageTypes.Bullet,Array.Empty<GrenadeCoverVolume>(),42) ||
                        !control.Blast(level,center,.1f,DamageTypes.Explosion,Array.Empty<GrenadeCoverVolume>(),42))
                        throw new InvalidOperationException("Фильтр попаданий "+b.id);
                }
                else if(trial.id=="buttons1")
                {
                    var center=b.trial.Bounds(b).center;
                    if(!control.Flight(level,center-Vector2.right*.2f,center+Vector2.right*.2f,DamageTypes.Bullet,
                        FactoryContentSources.Require(original,level).CreateLayout(),42))
                        throw new InvalidOperationException("Не засчитано попадание "+b.id);
                }
                else Press(b,1);
            }
            if(trial.id=="radioactive")
            {
                if(world.doors.Single(d=>d.id==buttons[0].doors.Single()).switchLocked || world.trials[level].completed)
                    throw new InvalidOperationException("Ошибка разблокировки "+level);
                var other=world.mechanismButtons.Single(b=>b.level==level && b.trial?.action=="open");
                var field=world.doors.Single(d=>d.id==other.doors.Single());
                Press(other,2);
                if(!field.open || field.CanInteract || field.definition!="door4" || field.closeAt!=7)
                    throw new InvalidOperationException("Нет управляемого поля "+level);
                actor.Position=new Vector2(-4,-4);
                if(!control.Step(world.actors,_=>7) || field.open)throw new InvalidOperationException("Поле не включилось "+level);
                TrialInteractionChecks.Inspect(world,level);
            }
            else if(!world.trials[level].completed)throw new InvalidOperationException("Не завершено "+level);
            Debug.Log("Trial switches PASS "+trial.id);
        }

        static void CheckNests(WorldState original,string level)
        {
            var world=Remains.Serialization.StateJson.Copy(original);
            var plan=new TrialNestPlan(world);
            var state=world.trials[level];
            if(state.nests.Count!=5 || plan.Advance(level,state,0,_=>false))
                throw new InvalidOperationException("Состав гнёзд или видимость "+level);
            var players=new[]{new ActorState {level=level,player=true,connected=true},new ActorState {level=level,player=true,connected=true}};
            var controls=new TrialControls(world);
            bool Step(double time)=>controls.Step(players,_=>time,null,(id,s,t)=>plan.Advance(id,s,t,_=>true));
            var parentId=state.nests.Keys.First();
            var replacement=world.Find(parentId).Copy();
            world.actors[world.actors.FindIndex(a=>a.id==parentId)]=replacement;
            if(!plan.Advance(level,state,0,a=>ReferenceEquals(a,replacement)))
                throw new InvalidOperationException("Не принято состояние владельца "+parentId);
            for(int i=0;i<5;i++)Step(i*4);
            var nest=state.nests.Values.First();
            if(state.nests.Values.Any(n=>n.children.Count!=5 || n.serial!=5) || Step(24))
                throw new InvalidOperationException("Лимит гнезда "+level);
            var child=nest.children.First();
            if(!TrialProgress.Record(world,level,child,"unit") || !Step(25) || nest.serial!=6 || state.remaining.Count!=5)
                throw new InvalidOperationException("Возобновление гнезда "+level);
            foreach(string id in state.remaining.Keys.ToArray())TrialProgress.Record(world,level,id,"unit");
            int before=world.actors.Count;
            world=Remains.Serialization.StateJson.Copy(world);
            plan=new TrialNestPlan(world);
            controls=new TrialControls(world);
            if(!Step(26) || Step(27) || world.actors.Count!=before+25 || !world.trials[level].completed ||
                world.actors.Select(a=>a.id).Distinct().Count()!=world.actors.Count)
                throw new InvalidOperationException("Разрушение гнёзд после загрузки "+level);
            Debug.Log("Trial nests PASS "+state.id);
        }

        static void CheckWaves(RoomTrial trial,RoomFile room,FactoryLayout layout)
        {
            const string level="factory:0:trial:0,4";
            var points=room.Objects.Where(o=>o.Type=="remains:obj:enspawn")
                .Select(o=>new Vector2((float)((o.X+.5)*room.Cell),(float)(o.Y*room.Cell))).ToArray();
            var plan=new TrialWavePlan(104,level,trial,4,points,layout);
            if(!plan.Available)throw new InvalidOperationException("Не собраны волны "+trial.id);
            var world=new WorldState {seed=104,worldId="trial-wave-test",mechanismVersion=1};
            var state=new TrialProgress {id=trial.id,wavesRemaining=trial.waves.Length};
            world.trials=new(){[level]=state};
            var button=new MechanismButtonState {level=level,trial=new TrialSwitch {action="wave",manual=true,size=.8f}};
            TrialSwitch.Press(world,button,1);
            TrialSwitch.Press(world,button,2);
            if(plan.Advance(world,state,3.9) || !plan.Advance(world,state,4) || world.actors.Count!=4 ||
                plan.Advance(world,state,4))throw new InvalidOperationException("Неверный старт волн.");
            if(!plan.Advance(world,state,19) || state.remaining.Count!=9)
                throw new InvalidOperationException("Вторая волна не дождалась таймера.");
            world=Remains.Serialization.StateJson.Copy(world);
            state=world.trials[level];
            var controls=new TrialControls(world);
            var players=new[]{new ActorState {level=level,player=true,connected=true},new ActorState {level=level,player=true,connected=true}};
            bool Step(string id,TrialProgress progress,double now)=>plan.Advance(world,progress,now);
            if(controls.Step(Array.Empty<ActorState>(),_=>40,Step))throw new InvalidOperationException("Пустая комната породила волну.");
            void Clear(double time)
            {
                foreach(string id in state.remaining.Keys.ToArray())
                {
                    if(world.Find(id)==null || !TrialProgress.Record(world,level,id,"unit",time))
                        throw new InvalidOperationException("Нет цели волны "+id);
                }
            }
            Clear(20);
            if(controls.Step(players,_=>29.99,Step) || !controls.Step(players,_=>30,Step) || world.actors.Count!=14)
                throw new InvalidOperationException("Ошибка таймера после зачистки.");
            Clear(31);
            if(!controls.Step(players,_=>41,Step) || world.actors.Count!=19 || state.completed ||
                world.actors.Count(a=>a.factoryEnemy.trialHero)!=2)
                throw new InvalidOperationException("Неверный состав последней волны.");
            Clear(42);
            if(!state.completed || controls.Step(players,_=>100,Step))throw new InvalidOperationException("Повтор волн.");
            Debug.Log("Trial waves PASS: "+trial.id+", 19 целей.");
        }

        public static void Run()
        {
            Anatomy.Load();WeaponCatalog.Load();ActorTypes.Load();
            TrialHudChecks.Check();
            var rules=RoomTrialCatalog.Load();
            var prob=FactoryCatalogAsset.ForLand("prob");
            foreach(var land in new[]{"plant","sewer","stable","mane","canter","encl"})
            {
                var catalog=FactoryCatalogAsset.ForLand(land);
                if(catalog.Templates.Count==0 || !prob.Templates.ContainsKey(rules.ExitTemplate(land)) ||
                    land!="sewer" && !prob.Templates.ContainsKey(rules.ExitTemplate(land,true)))
                    throw new InvalidOperationException("Нет комнат или выхода "+land);
            }
            CheckCampArenas(rules,prob);
            foreach(var t in rules.Trials)
            {
                var room=prob.Templates[t.template];
                var objects=room.Objects.ToDictionary(o=>o.Id,StringComparer.Ordinal);
                if(objects[t.entry].Type!="remains:obj:player" ||
                    t.targets.Any(v=>objects[v.id].Type!=v.type) || t.prizes.Any(id=>!objects[id].Params.ContainsKey("prize")))
                    throw new InvalidOperationException("Не совпадают объекты испытания "+t.id);
            }
            int minimum=int.MaxValue,maximum=0;
            var factory=FactoryCatalogAsset.Load();
            for(int seed=104;seed<=115;seed++)
            {
                var world=new WorldState {mechanismVersion=1,seed=seed,worldId="trial-audit-"+seed};
                foreach(int index in new[]{0,1,-1})
                {
                    var stored=FactoryPreparation.Create(world,factory,index);
                    var layout=FactoryLayoutReader.Read(stored.layout,stored.level);
                    rules.Prepare(layout);
                    if(seed==104 && index==0)
                    {
                        var wave=rules.Require("w_zombie");
                        CheckWaves(wave,prob.Templates[wave.template],layout);
                    }
                    var ids=layout.Cells.Where(c=>c.TrialId!=null).Select(c=>c.TrialId).ToArray();
                    if(layout.Write()!=stored.layout || (index==0)!=(ids.Length>0) || ids.Distinct().Count()!=ids.Length)
                        throw new InvalidOperationException($"Неверная запись испытаний {seed}:{index}.");
                    if(index!=0)continue;
                    if(seed==104)
                    {
                        try
                        {
                            foreach(var gate in layout.Cells.Where(c=>c.TrialId!=null))
                            {
                                string level=RoomTrialCatalog.Level(stored.level,gate);
                                FactoryContentSources.Prepare(world,level);
                                var room=FactoryContentSources.Require(world,level);
                                var prepared=room.GetComponent<FactoryLevelRoot>().Prepared;
                                if(prepared.Trial.id!=gate.TrialId || prepared.Grid.Rooms.Single().Cell.Floor!=gate.Y)
                                    throw new InvalidOperationException("Ошибка подготовки "+level);
                                if(gate.TrialId=="labirint")RegionChecks.CheckPortals(room,gate.TrialId);
                                var physics=prepared.Physics;
                                var reason=FactoryArrival.Rejection(physics,Anatomy.Movement("pony"),new Vector2(physics.spawnX,physics.spawnY));
                                if(reason!=null)throw new InvalidOperationException(gate.TrialId+" "+reason);
                                RoomContentInstaller.Apply(world,RoomContentBatch.Read(room,level));
                                if(gate.TrialId=="buttons1")TrialGalleryChecks.Check(world,level,room);
                                foreach(var obj in prepared.Grid.Rooms.Single().Template.Objects)
                                {
                                    if(!prepared.Trial.prizes.Contains(obj.Id) && obj.Id!="directorF1")continue;
                                    if(obj.Type.StartsWith("remains:obj:door",StringComparison.Ordinal))continue;
                                    if(!world.containers.Any(c=>c.id==level+":0,0:"+obj.Id))
                                        throw new InvalidOperationException($"Нет призового контейнера {gate.TrialId}/{obj.Id}.");
                                }
                                var progress=world.trials[level];
                                if(progress.completed || progress.remaining.Count!=prepared.Trial.targets.Length ||
                                    progress.wavesRemaining!=prepared.Trial.waves.Length)
                                    throw new InvalidOperationException("Преждевременный зачёт "+gate.TrialId);
                                foreach(var key in prepared.Trial.prizes.Select(p=>level+":0,0:"+p))
                                {
                                    var door=world.doors.SingleOrDefault(d=>d.id==key);
                                    bool blocked=door?.trialSealed??world.containers.Single(c=>c.id==key).trialSealed;
                                    if(blocked==prepared.Trial.unlocked || blocked && door?.CanInteract==true)
                                        throw new InvalidOperationException("Неверная блокировка приза "+key);
                                }
                                TrialInteractionChecks.Check(world,level,prepared.Trial);
                                if(gate.TrialId is "buttons1" or "buttons2" or "buttons3" or "radioactive")
                                    CheckSwitches(world,level,prepared.Trial);
                                if(gate.TrialId is "ant_breeding" or "bloat_breeding")CheckNests(world,level);
                                if(gate.TrialId=="buttons2")TrialInteractionChecks.RunBetweenButtons(Remains.Serialization.StateJson.Copy(world),level,room);
                                if(gate.TrialId=="director")CheckDirector(world,level,room);
                                if(gate.TrialId=="w_raiders")RegionChecks.CheckInstalledWaves(world,level);
                                if(gate.TrialId=="lair")
                                {
                                    var saved=Remains.Serialization.StateJson.Copy(world);
                                    CheckLairLocks(world,RoomDoorContent.Read(room,level));
                                    var boss=saved.Find(level+":0,0:raidersF1");
                                    var items=saved.actors.Where(a=>a.level==level).SelectMany(a=>a.inventory);
                                    var prize=saved.containers.Single(c=>c.id==saved.trials[level].prizes.Single());
                                    if(boss?.actorType!="raider8-flamer" || !boss.factoryEnemy.trialHero ||
                                        saved.actors.Count(a=>a.level==level && a.actorType.StartsWith("raider",StringComparison.Ordinal))!=10 ||
                                        items.Count(i=>i.definition=="item:s_rollup")!=1 || !prize.trialSealed ||
                                        !TrialProgress.Record(saved,level,boss.id,"unit") || prize.trialSealed ||
                                        RoomContentInstaller.Apply(saved,RoomContentBatch.Read(room,level)))
                                        throw new InvalidOperationException("Логово: состав, вложения, награда или повторная установка");
                                    Debug.Log("Lair PASS: 10 NPC, item, hero, reload");
                                }
                                if(gate.TrialId=="generator")
                                {
                                    var robot=world.actors.Single(a=>a.id==level+":0,0:generatorU1");
                                    var snapshot=Remains.Serialization.StateJson.Copy(world);
                                    var reward=snapshot.containers.Single(c=>c.id==level+":0,0:"+prepared.Trial.prizes.Single());
                                    if(!robot.actorType.StartsWith("protect1-",StringComparison.Ordinal) || !robot.factoryEnemy.trialHero ||
                                        !reward.trialSealed || !TrialProgress.Record(snapshot,level,robot.id,"unit") ||
                                        !snapshot.trials[level].completed || reward.trialSealed)
                                        throw new InvalidOperationException("Генератор: цель или открытие награды");
                                    Debug.Log("Trial generator PASS");
                                }
                                if(gate.TrialId=="scorpions")
                                {
                                    var targets=prepared.Trial.targets.Select(t=>world.actors.Single(a=>a.id==level+":0,0:"+t.id)).ToArray();
                                    if(targets.Length!=5 || targets.Count(a=>a.actorType=="scorp1")!=2 ||
                                        targets.Count(a=>a.actorType=="scorp2")!=3 || targets.Count(a=>a.factoryEnemy.trialHero)!=1)
                                        throw new InvalidOperationException("Неверные варианты скорпионов.");
                                    var hero=targets.Single(a=>a.factoryEnemy.trialHero);
                                    var scale=hero.factoryEnemy;
                                    FactoryEnemyScaling.ValidatePlacement(scale,scale.seed,hero.id,gate.Y,FactoryEnemyScaling.Unit,scale.baseHealth);
                                    if(!Mathf.Approximately(hero.health,scale.baseHealth*2.5f*FactoryEnemyScaling.HealthFactor(scale.enemyLevel)))
                                        throw new InvalidOperationException("Неверное здоровье героя испытания.");
                                    var prize=world.containers.Single(c=>c.id==level+":0,0:"+prepared.Trial.prizes.Single());
                                    if(!prize.trialSealed || ContainerAccess.Accessible(new ActorState{level=level,connected=true,x=prize.x,y=prize.y},
                                        prize,new NearbyLootRule(),new NearbyDepositRule()))
                                        throw new InvalidOperationException("Приз доступен до завершения.");
                                    foreach(var target in targets.Take(4))
                                        if(!TrialProgress.Record(world,level,target.id,"unit") || TrialProgress.Record(world,level,target.id,"unit"))
                                            throw new InvalidOperationException("Повторный зачёт цели "+target.id);
                                    if(!prize.trialSealed || TrialProgress.Record(world,level,targets.Last().id,"box"))
                                        throw new InvalidOperationException("Досрочное завершение испытания.");
                                    var copy=Remains.Serialization.StateJson.Copy(world);
                                    if(!TrialProgress.Record(copy,level,targets.Last().id,"unit") || !copy.trials[level].completed ||
                                        copy.containers.Single(c=>c.id==prize.id).trialSealed)
                                        throw new InvalidOperationException("После загрузки не выдан приз.");
                                    copy.containers.Single(c=>c.id==prize.id).items.Clear();
                                    RoomContentInstaller.Apply(copy,RoomContentBatch.Read(room,level));
                                    var opened=copy.containers.Single(c=>c.id==prize.id);
                                    if(opened.items.Count!=0 || opened.trialSealed || TrialProgress.Record(copy,level,targets.Last().id,"unit"))
                                        throw new InvalidOperationException("Повторная выдача награды.");
                                    Debug.Log("Trial targets scorpions PASS");
                                }
                                Debug.Log("Trial loaded "+gate.TrialId);
                            }
                        }
                        finally { FactoryContentSources.Clear(); }
                    }
                    minimum=Math.Min(minimum,ids.Length);maximum=Math.Max(maximum,ids.Length);
                    layout.TrialVersion=0;
                    foreach(var cell in layout.Cells)cell.TrialId=null;
                    var legacy=FactoryLayoutReader.Read(layout.Write(),"legacy");
                    rules.Prepare(legacy);
                    if(legacy.Write()!=stored.layout)throw new InvalidOperationException("Потеря привязок старого мира "+seed);
                }
            }
            Debug.Log($"TrialCatalogChecks PASS: испытаний {rules.Trials.Count()}, завод 0 — {minimum}–{maximum}, 24 других завода — 0.");
        }
    }
}
