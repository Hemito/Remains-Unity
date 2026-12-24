using System;
using Remains.Domain;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    public static class NpcPerceptionChecks
    {
        public static void CheckSiren()
        {
            var policy=new NpcPerception(new NpcPerceptionSettings {sightDistance=12,closeDistance=1,
                recognitionSeconds=.3f,memorySeconds=4,hearingDistance=8,eyeHeight=.8f,targetHeight=.8f});
            var actor=new ActorState {id="listener",x=11,level="factory:0"};
            HearingResult Pulse()=>SirenPulse.Listen(policy,actor,"siren:1","factory:0",Vector2.zero);
            Require(policy.Listen(actor,actor.perception,actor.level,Vector2.zero)==HearingResult.Inaudible,"Обычный шум слишком далеко.");
            Require(Pulse()==HearingResult.New && actor.target==null,"Первая сирена должна дать место поиска.");
            Vector2 point=actor.perception.KnownPosition;
            Require(Mathf.Abs(point.x)<=4 && Mathf.Abs(point.y)<=4 && Pulse()==HearingResult.Updated &&
                actor.perception.KnownPosition==point,"Повтор сигнала должен воспроизводить точку.");
            actor.target="busy";
            Require(Pulse()==HearingResult.AlreadyEngaged && actor.target=="busy","Сирена сменила текущую цель.");
            actor.x=13;
            Require(Pulse()==HearingResult.Inaudible,"Превышен радиус сирены.");
            actor.x=0;actor.level="hub";
            Require(Pulse()==HearingResult.Inaudible,"Звук пересёк локацию.");
            Debug.Log("Siren PASS");
        }

        public static void CheckStandingSneak()
        {
            var policy=new NpcPerception(new NpcPerceptionSettings {sightDistance=12,closeDistance=1,
                recognitionSeconds=.3f,memorySeconds=4,hearingDistance=8,eyeHeight=.8f,targetHeight=.8f});
            var observer=new ActorState {id="observer",actorType="raider",health=100};
            var subject=new ActorState {id="subject",player=true,connected=true,health=100,x=4f};
            var memory=new NpcPerceptionMemory();
            policy.Step(observer,memory,new[]{subject},(_,_)=>true,.31f);
            Require(observer.target==subject.id,"Без скрытности наблюдатель должен распознать цель.");
            observer.target=null;memory=new NpcPerceptionMemory();
            subject.progression=new CharacterProgression {skills={["sneak"]=20}};
            policy.Step(observer,memory,new[]{subject},(_,_)=>true,.31f);
            Require(observer.target==null && memory.exposureSeconds>0f,
                "Навык должен замедлять распознавание стоящей цели.");
            var catalog=Remains.Content.ProgressionCatalog.Original;
            float reveal=catalog.ShotReveal("p10mm");
            memory=new NpcPerceptionMemory();
            policy.Step(observer,memory,new[]{subject},(_,_)=>true,.31f,reveal:_=>reveal);
            Require(reveal==500f && observer.target==subject.id,
                "Обычный выстрел должен временно снять бонус видимой цели.");
            subject.x=15.5f;
            Require(!policy.CanSee(observer,subject,(_,_)=>true) &&
                policy.CanSee(observer,subject,(_,_)=>true,reveal:reveal) &&
                !policy.CanSee(observer,subject,(_,_)=>false,reveal:reveal),
                "Вспышка должна расширять дальность зрения, сохраняя проверку препятствий.");
            Require(Gameplay.NpcSenses.MovementReveal(6f,6f)==0f &&
                Gameplay.NpcSenses.MovementReveal(0f,-6.1f)==200f &&
                Gameplay.NpcSenses.MovementReveal(6.1f,0f)==200f,
                "Порог засветки движения должен проверяться отдельно по каждой оси.");
            var world=new WorldState();
            world.actors.Add(subject);
            var body=new ActorState {id="held",level=subject.level,hold=new ActorHoldState {holder=subject.id}};
            Require(Gameplay.NpcSenses.BodyRevealSource(world,body)==subject,
                "Удержание должно выдавать держателя тела.");
            body.hold.pendingAttack=true;
            Require(Gameplay.NpcSenses.BodyRevealSource(world,body)==null,
                "Неподтверждённое удержание не должно выдавать игрока.");
            Remains.Content.CosmeticCatalog.Load();
            Remains.Content.ArmorProtectionCatalog.Load();
            subject.x=4f;subject.progression=null;subject.character="check";subject.owner="peer";
            subject.inventory.Add(new ItemStack {id="outfit",definition="armor.intel",count=1});
            observer.target=null;memory=new NpcPerceptionMemory();
            policy.Step(observer,memory,new[]{subject},(_,_)=>true,.31f);
            Require(observer.target==subject.id,"Разведывательный комплект в сумке не влияет на распознавание.");
            Require(CosmeticEquipment.TryEquip(subject,"outfit",false,out var reason),reason);
            observer.target=null;memory=new NpcPerceptionMemory();
            policy.Step(observer,memory,new[]{subject},(_,_)=>true,.31f);
            Require(observer.target==null && Mathf.Approximately(memory.exposureSeconds,.248f),
                "Надетый разведывательный комплект должен снизить скорость распознавания на 20%.");
            subject.inventory.Add(new ItemStack {id="lens",definition="armor.amul_sniper",count=1});
            Require(CosmeticEquipment.TryEquip(subject,"lens",false,out reason),reason);
            observer.target=null;memory=new NpcPerceptionMemory();
            policy.Step(observer,memory,new[]{subject},(_,_)=>true,.31f);
            Require(observer.target==null && Mathf.Approximately(memory.exposureSeconds,.31f*.8f*.8f) &&
                Mathf.Approximately(EquippedArmorProtection.Visibility(subject)*200f,128f),
                "Амулет снайпера и разведывательная броня должны перемножать коэффициенты заметности.");
            Debug.Log("Проверка скрытности стоя пройдена.");
        }

        public static void CheckFootstepNoise()
        {
            var catalog=Remains.Content.ProgressionCatalog.Original;
            var observer=new ActorState {id="listener",health=100};
            var runner=new ActorState {id="runner",player=true,connected=true,health=100,x=4f,vx=8f};
            var memory=new NpcPerceptionMemory();
            var perception=new NpcPerception(new NpcPerceptionSettings {sightDistance=12,closeDistance=1,
                recognitionSeconds=.3f,memorySeconds=4,hearingDistance=8,eyeHeight=.8f,targetHeight=.8f});
            float Radius(ActorState subject,float distance)=>catalog.FootstepNoiseRadius(subject.progression,subject.vx);
            perception.Step(observer,memory,new[]{runner},(_,_)=>false,.1f,footstepRadius:Radius);
            Require(memory.hasKnownPosition && observer.target==null,"Шаг должен выдать место без прямого обнаружения.");
            runner.progression=new CharacterProgression {skills={["sneak"]=20}};
            memory=new NpcPerceptionMemory();
            perception.Step(observer,memory,new[]{runner},(_,_)=>false,.1f,footstepRadius:Radius);
            Require(!memory.hasKnownPosition,"Пятый ранг скрытности должен убрать шум бега.");
            Debug.Log("Проверка шума шагов пройдена: известная точка и бесшумный бег.");
        }

        public static void Run()
        {
            CheckSiren();
            CheckStandingSneak();
            CheckFootstepNoise();
            NpcDarkVisionChecks.Run();
            // Synthetic units and timings test the contract; these are not original-game measurements.
            var settings=new NpcPerceptionSettings {sightDistance=12,closeDistance=1,recognitionSeconds=.3f,
                memorySeconds=4,hearingDistance=8,eyeHeight=.8f,targetHeight=.8f};
            var perception=new NpcPerception(settings);var memory=new NpcPerceptionMemory();
            var npc=new ActorState {id="npc",owner="owner-a",facing=1};
            var a=new ActorState {id="a",player=true,connected=true,owner="owner-a",x=5};
            var b=new ActorState {id="b",player=true,connected=true,owner="owner-b",x=7};
            var subjects=new[]{a,b};bool Clear(Vector2 from,Vector2 to)=>true;
            perception.Step(npc,memory,subjects,Clear,.1f);
            Require(npc.target==null && !memory.hasKnownPosition,"Первый взгляд мгновенно подтвердил цель.");
            perception.Step(npc,memory,subjects,Clear,.21f);
            Require(npc.target==a.id && memory.KnownPosition==a.Position,"Непрерывный контакт не подтвердил ближайшую цель.");

            // Losing sight must retain a snapshot, not follow an invisible actor's new coordinates.
            var last=memory.KnownPosition;a.x=6;
            perception.Step(npc,memory,subjects,(_,_)=>false,.1f);
            Require(npc.target==null && memory.hasKnownPosition && memory.KnownPosition==last,"Поиск читает скрытое положение игрока.");
            perception.Step(npc,memory,subjects,(_,_)=>false,4);
            Require(!memory.hasKnownPosition,"Память контакта не закончилась.");
            a.x=-4;b.level="hub";
            perception.Step(npc,memory,subjects,Clear,1);
            Require(npc.target==null,"Взгляд обнаружил дальнюю цель позади или на другом уровне.");
            a.x=-.5f;perception.Step(npc,memory,subjects,Clear,.31f);
            Require(npc.target==a.id,"Близкий контакт позади не обнаружен.");
            a.down=true;perception.Step(npc,memory,subjects,Clear,.1f);
            Require(npc.target==null,"Лежащий игрок остался боевой целью.");
            memory.hasKnownPosition=false;
            Require(perception.Hear(npc,memory,npc.level,new Vector2(3,0)) && npc.target==null && memory.knownX==3,
                "Шум должен дать место поиска без точной цели.");
            // A repeated noise moves the point without news: a fight does not republish every listener on every shot.
            Require(!perception.Hear(npc,memory,npc.level,new Vector2(4,0)) && memory.knownX==4,"Повторный шум должен сдвинуть точку без новой публикации.");
            Require(!perception.Hear(npc,memory,"hub",Vector2.zero) && !perception.Hear(npc,memory,npc.level,new Vector2(20,0)),
                "Слух пересёк уровень или дальность.");

            a.down=false;a.x=5;b.level=npc.level;b.x=7;
            perception.Step(npc,memory,subjects,Clear,.31f);
            NpcWeaponTestItems.Equip(npc);NpcAttackRules.Begin(npc,a);string attack=npc.attackId;
            b.x=2;perception.Step(npc,memory,subjects,Clear,.31f);
            Require(npc.target==b.id && npc.attackTarget==a.id && npc.attackId==attack && npc.attackBusy,
                "Новая обнаруженная цель переписала уже начатую атаку.");
            var restored=StateJson.FromJson<NpcPerceptionMemory>(StateJson.ToJson(memory));
            var restoredNpc=npc.Copy();restoredNpc.owner="owner-b";restoredNpc.generation++;
            Require(restored.KnownPosition==memory.KnownPosition && restored.remainingSeconds==memory.remainingSeconds &&
                restored.exposureSeconds==memory.exposureSeconds && restored.candidate==memory.candidate,
                "Сериализация потеряла состояние восприятия для передачи владельцу.");
            var restoredPosition=restored.KnownPosition;
            b.x=10;perception.Step(restoredNpc,restored,subjects,(_,_)=>false,.1f);
            Require(restoredNpc.target==null && restored.KnownPosition==restoredPosition,"Новый владелец получил всеведение после потери контакта.");
            var frozen=StateJson.ToJson(restored);perception.Step(restoredNpc,restored,subjects,Clear,0);
            Require(frozen==StateJson.ToJson(restored),"Нулевой шаг изменил память.");
            settings.sightDistance=float.NaN;bool rejected=false;
            try {new NpcPerception(settings);} catch(InvalidOperationException) {rejected=true;}
            Require(rejected,"Некорректные настройки зрения приняты.");
            Debug.Log("NpcPerceptionChecks PASS: взгляд, перекрытие, реакция, память, шум, цель атаки, сериализация и остановка времени.");
        }
        private static void Require(bool condition,string message) {if(!condition) throw new InvalidOperationException(message);}
    }
}
