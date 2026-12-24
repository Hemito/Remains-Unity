using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Persistence;
using Remains.Networking;
using Remains.RoomFormat;
using Remains.Presentation;
using Remains.Serialization;
using UnityEngine;

namespace Remains.Editor
{
    internal static class CampArenaChecks
    {
        // Проверяем ту же дверь, что доступна из тира. Переставляем только копию
        // участника, с реальным результатом транзакции или разговора.
        internal static void CheckAccess(WorldState world,ActorState player,string arena,bool granted)
        {
            var hall=RoomLayout.Load("hub",world);
            var gate=hall.travelPoints.Single(p=>p.destination==CampArena.Level(arena));
            var visitor=StateJson.Copy(player);
            visitor.level=gate.level;
            visitor.Position=gate.Arrival;
            bool available=gate.Interactable(world,visitor,hall);
            if(world.trials?.ContainsKey(gate.destination)==true || available!=granted ||
                granted && gate.arenaKey!="item:key_encl" && InventoryJournal.Count(visitor,gate.arenaKey)!=1)
                throw new InvalidOperationException($"Дверь {arena}, ключ {gate.arenaKey}, доступ {available}, ожидался {granted}.");
            if(granted)Debug.Log($"CampArenaKey PASS {arena} {gate.arenaKey}");
        }

        public static void Run()
        {
            var world=NewGameWorld.Create(104,WorldMode.StorySkipIntro);
            MechanismPersistence.Prepare(world,()=>{});
            ContainerAppearancePersistence.Prepare(world,()=>{});
            var hall=RoomLayout.Load("hub",world);
            var gates=hall.travelPoints.Where(p=>CampArena.IsLevel(p.destination)).ToArray();
            if(gates.Length!=7 || RoomLayout.Load("hub").travelPoints.Any(p=>CampArena.IsLevel(p.destination)))
                throw new InvalidOperationException("Неверный состав дверей тира в двух режимах.");
            try
            {
                CheckHall(world,hall,gates);
                foreach(var gate in gates)Visit(world,hall,gate);
            }
            finally { FactoryContentSources.Clear(); }
            Debug.Log("CampArenaChecks PASS");
        }

        static void CheckHall(WorldState world,RoomLayout hall,TravelPoint[] gates)
        {
            var instance=UnityEngine.Object.Instantiate(RoomAuthoring.Load("hub",world));
            try
            {
                var view=instance.GetComponent<HubTemplateLevel>();
                view.Build(hall,true);
                foreach(var gate in gates)
                    if(!view.campDoors.TryGetValue(gate.id,out var image) || !image || !image.gameObject.activeSelf)
                        throw new InvalidOperationException("Нет изображения "+gate.id);
                float cell=(float)view.Hall.Cell;
                var hull=Anatomy.Movement("pony");
                float floor=gates[0].Arrival.y;
                float wall=gates.Max(g=>g.x+g.width)+cell;
                for(float x=(view.Camp.Width+6)*cell;x<wall-hull.width*.5f-.001f;x+=cell*.25f)
                {
                    var p=new Vector2(x,floor);
                    if(!ActorTerrainMotion.IsClear(hall,hull,p) || !ActorTerrainMotion.SupportedByStaticSurface(hall,hull,p))
                        throw new InvalidOperationException("Перекрыт нижний проход тира "+p);
                }
                if(ActorTerrainMotion.IsClear(hall,hull,new Vector2(wall+cell*.5f,floor)))
                    throw new InvalidOperationException("Нет правой стены тира");
            }
            finally { UnityEngine.Object.DestroyImmediate(instance.gameObject); }
        }

        static void Visit(WorldState world,RoomLayout hall,TravelPoint gate)
        {
            string level=gate.destination;
            var trial=CampArena.Trial(level);
            void Check(bool ok,string detail)
            {
                if(!ok)throw new InvalidOperationException("Проверка арены "+level+" — "+detail);
            }
            var actor=new ActorState{id="arena-test",player=true,connected=true,health=100,
                anatomy="pony",level="hub",Position=gate.Arrival,progression=new CharacterProgression()};
            var hull=Anatomy.Movement(actor);
            string Reject(TravelPoint p)=>TravelRules.Rejection(actor,actor.level,p.destination,
                actor.generation,actor.lifecycleSequence,false,p,world);
            Check(!gate.CanSelect(world,actor) && Reject(gate)!=null,"вход без ключа");
            actor.inventory.Add(new ItemStack{id="key",definition="item:key_wrong",count=1});
            Check(Reject(gate)!=null,"вход с чужим ключом");
            actor.inventory.Clear();
            actor.inventory.Add(new ItemStack{id="key",definition=gate.arenaKey,count=1});
            actor.Position=Vector2.zero;
            Check(Reject(gate)!=null,"вход издалека");
            actor.Position=gate.Arrival;
            Check(TravelRules.Rejection(actor,"hub",level,actor.generation,actor.lifecycleSequence,false,null,world)!=null,
                "вход без двери");
            Check(gate.Interactable(world,actor,hall) && Reject(gate)==null,"вход с ключом");
            Check(gate.HasLanding(hall,hull),"нет опоры в тире "+gate.Arrival+" "+TravelPoint.LandingRejection(hall,hull,gate));

            WorldChanges.Track(world);
            var composer=new WorldTickComposer();
            var receiver=new WorldTickReceiver();
            receiver.Reset(StateJson.Copy(world),0);
            Check(composer.Next(world,p=>WorldChanges.IsMarked(world,p))==null,"начальный такт");
            void Replicate(string phase)
            {
                var tick=composer.Next(world,p=>WorldChanges.IsMarked(world,p));
                Check(tick!=null,"нет такта "+phase);
                var result=WorldTickReceiver.Result.Pending;
                WorldTickSender.Send(WorldTickSender.Encode(tick),tick,1024,
                    message=>result=receiver.Receive(message,out _));
                string expected=StateJson.ToJson(world);
                Check(result==WorldTickReceiver.Result.Applied && StateJson.ToJson(receiver.Canonical)==expected &&
                    receiver.Texts.Composition(WorldTickLists.Template(receiver.Canonical)).Json==expected,
                    "расхождение состояния клиента или копии для смены хоста "+phase);
                WorldChanges.Clear(world);
            }
            FactoryPreparation.CreateRegion(world,level);
            FactoryContentSources.Prepare(world,level);
            var source=FactoryContentSources.Require(world,level);
            var prepared=source.GetComponent<FactoryLevelRoot>().Prepared;
            var grid=prepared.Grid.Level;
            var template=prepared.Grid.Rooms.Single().Template;
            var catalog=prepared.Templates;
            var lands=new FactoryTemplateLevel(source.GetComponent<FactoryLevelRoot>()).Lands;
            var table=RoomLightingTable.Read(catalog.Lighting.text,catalog.Lighting.name);
            RoomLightScene Lighting(RoomFile file)=>RoomLightScene.Build(file,catalog.Definitions,lands,
                table,table.RadiancePower,table.RadianceLampSize);
            var expectedLight=Lighting(template);
            var actualLight=Lighting(grid);
            LightRules.TryWindowEmission(table,lands,grid,actualLight.Tint,out _,out var sky);
            LightRules.TryWindowEmission(table,lands,template,expectedLight.Tint,out _,out var background);
            Check(lands.Lands.Single().Id=="rbl" &&
                sky==(template.Options.TryGetValue("fon",out var fon)?fon:"fonWay") &&
                lands.Option(grid,"backwall",null)==(template.Options.TryGetValue("backwall",out var wall)?wall:"tStConcrete") &&
                grid.Template==trial.template && grid.Options.SequenceEqual(template.Options) &&
                actualLight.Darkness==expectedLight.Darkness && actualLight.Tint.SequenceEqual(expectedLight.Tint) &&
                actualLight.LampsOn==expectedLight.LampsOn && sky==background && prepared.Physics.id==level,
                "освещение и идентификатор арены");
            var room=RoomLayout.Load(level,world);
            var exit=room.travelPoints.Single(p=>p.destination=="hub");
            var batch=RoomContentBatch.Read(source,level);
            var preview=TravelLanding.Preview(world,level,room,batch);
            Check(TravelRules.MatchesInterior(gate,exit) && TravelRules.MatchesInterior(exit,gate) &&
                exit.HasLanding(preview,hull),"точка возврата "+exit.Arrival);
            RoomContentInstaller.Apply(world,batch);
            Check(world.trials[level].remaining.Count==trial.targets.Length,"число целей");
            var controls=FactoryContentSources.CreateTrialControls(world);
            Replicate("вход");
            var guest=new ActorState{id="guest",player=true,connected=true,health=100,
                anatomy="pony",level="hub",Position=gate.Arrival,progression=new CharacterProgression()};
            Check(gate.CanSelect(receiver.Canonical,guest) && TravelRules.Rejection(guest,"hub",level,guest.generation,
                guest.lifecycleSequence,false,gate,world)==null,"вход второго игрока");
            if(level==EnclaveBattle.Arena)
            {
                CampaignWingChecks.Run(world,level);
                CampaignWingChecks.Both(world);
            }
            if(level==MinistryFight.Arena)
            {
                MinistrySummonChecks.Run(world,level);
                MinistryGlyphChecks.Run(world,room);
            }
            TrialRewardChecks.Check(world,level,trial);
            TravelRules.Apply(actor,level,room,exit);
            Check(InventoryJournal.Count(actor,gate.arenaKey)==1,"потерян ключ");
            if(level==EnclaveBattle.Arena)
            {
                var pilots=controls.ArenaWing;
                var party=new[]{actor,guest};
                Check(pilots!=null && pilots.Step(world,party,0) && pilots.Step(world,party,2.5) &&
                    world.campaign.enclaveBattle==null && world.doors.Count(d=>d.level==level && d.coverSignal!=0)==6,
                    "сигналы шести укрытий");
                Replicate("предупреждение укрытий");
                var resumed=StateJson.Copy(receiver.Canonical);
                var resumedWing=FactoryContentSources.CreateTrialControls(resumed).ArenaWing;
                resumedWing.Step(resumed,party,2.5);
                resumedWing.Step(resumed,party,5);
                pilots.Step(world,party,5);
                Check(world.doors.Where(d=>d.level==level).All(d=>d.open==resumed.FindDoor(d.id).open && d.coverSignal==0),
                    "смена укрытий после восстановления");
                Replicate("смена укрытий");
            }
            foreach(var t in trial.targets)
            {
                Check(!exit.CanSelect(world,actor) && Reject(exit)!=null,"преждевременный выход");
                var boss=world.Find(level+":0,0:"+t.id);
                Check(boss!=null && !boss.down && boss.health>0,"нет живой цели "+t.id);
                string expected=trial.id switch {
                    "bossraider1"=>ChiefCombat.Flamer,"bossraider2"=>ChiefCombat.Carbine,
                    "bossencl"=>"bossencl"+t.id[^1],_=>trial.id[..^1]
                };
                Check(boss.actorType==expected,"тип цели "+t.id+" "+boss.actorType+" вместо "+expected);
                Check(!TrialProgress.RecordDefeat(world,boss,0),"засчитана живая цель");
                if(level==AlicornFight.Arena)
                {
                    var fight=AlicornFight.Practice;
                    Check(boss.id==fight.Boss && room.alicornArena.HasValue,"зал Супер-Аликорна");
                    actor.actorType="pony";
                    actor.owner="host";
                    actor.Position=room.alicornArena.Value+new Vector2(19.2f,4f);
                    AlicornGripChecks.Run(world,boss,actor,room);
                    AlicornBladeChecks.Run(world,boss,actor,room);
                    world.actors.Add(actor);
                    var party=new[]{guest,actor};
                    var random=new System.Random(1);
                    boss.target=actor.id;
                    boss.creature=new NpcCreatureState {alicorn=new AlicornCombat {
                        ready=true,attack=3,phase=2,grabs=1,emitted=1
                    }};
                    WorldChanges.Mark(world,boss);
                    var boxes=controls.AlicornProps[level];
                    Check(AlicornGrip.Step(world,fight,party,room,boxes,3,random) &&
                        AlicornGrip.Valid(world,actor) && actor.hold.holder==fight.Boss &&
                        AlicornBlades.Step(world,fight,party,room,3,random) &&
                        world.campaign.grip==null && world.campaign.blades==null,"захват и лезвие в тире");
                    Replicate("захват игрока");
                    var resumed=StateJson.Copy(receiver.Canonical);
                    Check(AlicornGrip.Valid(resumed,resumed.Find(actor.id)) && !AlicornBlades.Due(resumed,fight) &&
                        !AlicornGrip.Due(resumed,fight),"продолжение захвата");
                    var damage=new DamageReceiver(new PrototypeDamageRule());
                    Check(damage.SelfDestruct(boss,"shield") && !boss.down && !TrialProgress.RecordDefeat(world,boss,1) &&
                        !exit.CanSelect(world,actor) && AlicornGrip.Step(world,fight,party,room,boxes,4,random) &&
                        actor.hold==null && AlicornBlades.Step(world,fight,party,room,4,random) &&
                        fight.Blades(world).ring && !AlicornBlades.Due(world,fight),"кольцо после разрушения щита");
                    WorldChanges.Mark(world,boss);
                    Replicate("кольцо лезвий");
                    Check(damage.SelfDestruct(boss,"final") && CampaignBossLife.Dissolved(boss),"конец боя с аликорном");
                    world.actors.Remove(actor);
                }
                if(level==MinistryFight.Arena)
                {
                    var fight=MinistryFight.Practice;
                    var markers=controls.MinistryMarkers[level];
                    var party=new[]{actor,guest};
                    boss.creature=new NpcCreatureState {necromancer=new NecromancerCombat {
                        invocation=1,attacks=1,invocationKind=1,curseCount=1
                    }};
                    WorldChanges.Mark(world,boss);
                    Check(MinistrySummons.Step(world,fight,markers) && MinistryGlyphs.Step(world,fight,party,room,10) &&
                        world.campaign.curses==null && world.campaign.summons==null,"смешались два зала Мчави");
                    Replicate("призыв и знаки");
                    var resumed=StateJson.Copy(receiver.Canonical);
                    Check(!MinistrySummons.Step(resumed,fight,markers) && !MinistryGlyphs.Step(resumed,fight,party,room,10),
                        "повтор после передачи боя");
                    var damage=new DamageReceiver(new PrototypeDamageRule());
                    Check(damage.SelfDestruct(boss,"phase") && !boss.down && !TrialProgress.RecordDefeat(world,boss,1) &&
                        !exit.CanSelect(world,actor) && boss.creature.necromancer.AdvanceRevival(3),"первая фаза Мчави");
                    WorldChanges.Mark(world,boss);
                    Replicate("вторая фаза");
                    Check(damage.SelfDestruct(boss,"final") && boss.down && MinistrySummons.Step(world,fight,markers) &&
                        fight.Summons(world).children.Count==0,"завершение боя с Мчави");
                }
                if(ChiefCombat.IsChief(expected))
                {
                    if(expected==ChiefCombat.Carbine)
                        boss.creature=new NpcCreatureState {chief=new ChiefCombat {drones=1}};
                    else {boss.health*=.7f;boss.damageSequence++;}
                    WorldChanges.Mark(world,boss);
                    var reinforcements=FactoryContentSources.Reinforcements(world,level);
                    Check(reinforcements!=null && reinforcements.Step(world) && !reinforcements.Step(world),
                        "первое подкрепление "+boss.id);
                    Replicate("подкрепление "+boss.id);
                    var resumed=StateJson.Copy(receiver.Canonical);
                    Check(!ChiefReinforcements.Prepare(resumed,source.GetComponent<FactoryLevelRoot>()).Step(resumed),
                        "повторное подкрепление на копии хоста "+boss.id);
                }
                if(level==UltraOrdnance.Arena)
                {
                    Check(boss.id==UltraOrdnance.ArenaBoss && boss.weapon==UltraCombat.Gun,"стартовая пушка");
                    CampaignUltraChecks.CheckCombat(boss,room,Check);
                    actor.id="ultra-visitor";
                    world.actors.Add(actor);
                    boss.target=actor.id;
                    var pilot=boss.creature.ultra;
                    pilot.phase=UltraCombat.Phase.Burst;
                    pilot.attack=UltraCombat.Attack.Rockets;
                    pilot.LockSight(actor);
                    pilot.volley++;
                    pilot.ticks=60;
                    bool fired=false;
                    UltraOrdnance.Step(world,level,0,shot=>fired=shot.level==level && shot.attacker==boss.id,new System.Random(104));
                    Check(fired && world.campaign.ultraOrdnance==null,"залп арены");
                    WorldChanges.Mark(world,boss);
                    Replicate("залп");
                    world.actors.Remove(actor);
                }
                if(level==DroneEncounter.Arena)
                {
                    var drones=controls.ArenaDrones;
                    Check(drones!=null && world.campaign.droneBattle==null,"нет отдельного боя Мега-Дрона");
                    actor.owner="host";
                    actor.actorType="pony";
                    actor.Position=boss.Position+Vector2.left;
                    var group=new[]{actor,guest};
                    double Clock(string name,double now)=>name==level?now:throw new InvalidOperationException(name);
                    bool Fire(AttackEvent shot)=>shot.attacker==boss.id && shot.level==level;
                    void Advance(double now)=>drones.Step(world,group,name=>Clock(name,now),Fire);
                    Advance(0);
                    Advance(119/30d);
                    Check(world.trials[level].droneBattle is {ticks:119,serial:0},"ранний вызов");
                    Advance(4);
                    Advance(4);
                    var battle=world.trials[level].droneBattle;
                    Check(battle is {ticks:120,serial:1} && world.Find(battle.children.Single()).level==level &&
                        world.campaign.droneBattle==null,"первый помощник");
                    Replicate("вызов дрона");
                    var resumed=StateJson.Copy(receiver.Canonical);
                    var copyDrones=FactoryContentSources.CreateTrialControls(resumed).ArenaDrones;
                    copyDrones.Step(resumed,group,_=>4,Fire);
                    copyDrones.Step(resumed,group,_=>5,Fire);
                    Check(resumed.trials[level].droneBattle is {ticks:150,serial:1},"дублирование помощника после передачи");
                }
                if(MachineDestruction.Applies(boss))
                {
                    var damage=new DamageReceiver(new PrototypeDamageRule());
                    Check(damage.SelfDestruct(boss,boss.id+":terminal") && MachineDestruction.Pending(boss),
                        "начало разрушения");
                    MachineDestruction.Step(boss,4);
                    Check(!TrialProgress.RecordDefeat(world,boss,1) && !exit.CanSelect(world,actor),"выход до разрушения");
                    WorldChanges.Mark(world,boss);
                    Replicate("разрушение");
                    Check(MachineDestruction.Step(boss,1) && !MachineDestruction.Pending(boss),"конец разрушения");
                }
                else if(level!=MinistryFight.Arena && level!=AlicornFight.Arena) {boss.down=true;boss.health=0;}
                WorldChanges.Mark(world,boss);
                Check(TrialProgress.RecordDefeat(world,boss,1) && !TrialProgress.RecordDefeat(world,boss,2),"зачёт "+t.id);
                Replicate(t.id);
            }
            if(level==EnclaveBattle.Arena)
            {
                Check(controls.ArenaWing.Step(world,new[]{actor},6) && world.trials[level].enclaveBattle==null,
                    "завершение боя в ангаре");
                Replicate("последний командир");
            }
            Check(exit.CanSelect(world,actor),"не открыт выход");
            if(level==DroneEncounter.Arena)Check(Reject(exit)!=null,"выход издалека у Мега-Дрона");
            actor.Position=exit.Arrival;
            if(level==MinistryFight.Arena)
            {
                CurseEffects.Apply(actor,"fetter");
                Check(exit.Rejection(actor)==TravelNotice.Unavailable && Reject(exit)==TravelNotice.Unavailable,
                    "Оковы должны запрещать переход даже после победы");
                var effects=actor.progression.stimulants;
                effects.Advance(effects.effects.Single(effect=>effect.id=="fetter").seconds,actor);
                Check(!CurseEffects.Fettered(actor) && exit.Interactable(world,actor,room),
                    "после окончания Оков дверь не открылась");
            }
            Check(Reject(exit)==null,"отклонён выход у двери");
            TravelRules.Apply(actor,"hub",hall,gate);
            Check(actor.Position==gate.Arrival,"возврат "+actor.Position);
            var copy=StateJson.Copy(receiver.Canonical);
            RoomContentInstaller.Apply(copy,batch);
            Check(TravelPoint.FinishOpen(copy,level) && copy.trials[level].remaining.Count==0,"повторная установка");
            Debug.Log("CampArena PASS "+level);
        }
    }
}
