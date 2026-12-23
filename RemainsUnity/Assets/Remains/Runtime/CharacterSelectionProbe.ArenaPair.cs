using System.Collections;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Runtime
{
    // Только изолированные Windows-процессы verify_campaign_pair с отдельными профилями.
    public sealed partial class CharacterSelectionProbe
    {
        string arenaLevel,arenaBoss;
        float arenaHealth;
        bool waitForVanish;

        bool StartArenaProbe()
        {
            if(!AutoHandoff)return false;
            var path=runtime.Options.Report+".arena-pair";
            if(!File.Exists(path))return false;
            arenaLevel=CampArena.Level(File.ReadAllText(path).Trim());
            arenaBoss=ArenaTargets().First();
            waitForVanish=arenaLevel==AlicornFight.Arena && File.Exists(runtime.Options.Report+".vanished");
            return true;
        }

        string[] ArenaTargets()=>CampArena.Trial(arenaLevel).targets.Select(t=>arenaLevel+":0,0:"+t.id)
            .OrderBy(id=>id,System.StringComparer.Ordinal).ToArray();

        TravelPoint ArenaDoor(WorldState world,string level)=>RoomLayout.Load(level,world).travelPoints
            .Single(p=>p.destination==(level=="hub"?arenaLevel:"hub"));

        bool ArenaInCombat(WorldState world)
        {
            if(world.Find(arenaBoss) is not {down:false,health:>0} boss ||
                boss.health>=boss.factoryEnemy.maxHealth || boss.creature?.secondPhase==true ||
                !world.trials.TryGetValue(arenaLevel,out var trial) || trial.completed || !trial.remaining.ContainsKey(arenaBoss))
                return false;
            return arenaLevel switch
            {
                ChiefCombat.FlamerArena or ChiefCombat.CarbineArena=>
                    world.Find(arenaBoss+":reinforcement:0")?.level==arenaLevel,
                DroneEncounter.Arena=>trial.droneBattle is {serial:>0} battle && battle.children.Count>0,
                UltraOrdnance.Arena=>boss.creature?.ultra is {boosted:false} && trial.ultraOrdnance is {serial:>0},
                EnclaveBattle.Arena=>trial.remaining.Count==3 && trial.enclaveBattle is {closedMask:>0},
                MinistryFight.Arena=>trial.summons is {processed:>0} && trial.summons.children.Count>0,
                AlicornFight.Arena=>boss.creature?.alicorn is {ready:true} && trial.grip?.active!=true &&
                    (waitForVanish ? boss.creature.alicorn.Vanished && trial.blades is {processed:>0} :
                        trial.blades is {processed:>0} || trial.grip is {serial:>0}),
                _=>throw new InvalidDataException("Нет проверки боя "+arenaLevel)
            };
        }

        IEnumerator HostArenaPair()
        {
            deadline=Time.unscaledTime+(waitForVanish?360:180);
            evidence.stage="arena-grant";
            var session=runtime.Session;
            var world=session.ServerWorld;
            var visitor=world.actors.Single(a=>a.player && a.connected && a.character=="pony-guest");
            var gate=ArenaDoor(world,"hub");
            Require(!gate.CanSelect(world,visitor),"Дверь открыта до выдачи ключа "+gate.id);
            GiveChiefLoadout(visitor,true);
            InventoryStacks.Add(visitor,SharedInventory.Create(gate.arenaKey,1));
            visitor.revision++;
            WorldChanges.Mark(world,visitor);
            session.CommitWorld();
            evidence.stage="arena-host";
            yield return Until(()=>world.Find(visitor.id)?.connected!=true ||
                ArenaInCombat(world) && world.Find(visitor.id).level==arenaLevel);
            Require(world.Find(visitor.id)?.connected==true,"Гость отключился до подтверждения боя "+arenaLevel);
            Require(world.Find(session.LocalActor.id).level=="hub" && world.Find(arenaBoss).owner==world.Find(visitor.id).owner,
                "Бой не перешёл к гостю "+arenaLevel);
            Debug.Log($"ArenaHost PASS {arenaLevel} hp={world.Find(arenaBoss).health}");
        }

        IEnumerator ArenaTravel(string source)
        {
            var session=runtime.Session;
            var gate=ArenaDoor(session.World,source);
            evidence.stage="arena-travel-"+gate.destination;
            if(CurseEffects.Fettered(session.LocalActor))
            {
                Require(gate.Rejection(session.LocalActor)==TravelNotice.Unavailable,
                    "Оковы не блокируют переход "+gate.id);
                evidence.stage="arena-wait-fetter";
                yield return Until(()=>!CurseEffects.Fettered(session.LocalActor));
                evidence.stage="arena-travel-"+gate.destination;
                Debug.Log("ArenaFetter PASS "+gate.id);
            }
            PlacePairPlayer(gate.Arrival);
            var rejection=gate.Rejection(session.LocalActor);
            Require(gate.CanSelect(session.World,session.LocalActor) && rejection==null,
                $"Недоступна дверь {gate.id}, причина {rejection??"условие перехода"}, игрок {session.LocalActor.Position}");
            if(gate.holdSeconds>0)yield return new WaitForSecondsRealtime((float)gate.holdSeconds);
            session.Travel.RequestVia(gate.id,gate.holdSeconds);
            yield return Until(()=>!session.Travel.Pending && !runtime.Hud.RoomPresentationPending);
            Require(session.LocalActor?.level==gate.destination,"Переход отклонён "+gate.id+" в "+gate.destination);
        }

        // Граната может взорваться в первом сетевом такте, до возобновления корутины.
        // Подписка сохраняется от входа гостя до возврата в лагерь, включая смену хоста.
        float arenaRestored;
        bool rifleRecovery;
        IEnumerator ProtectArenaVisitor(IEnumerator visit)
        {
            var combat=runtime.Combat;
            void Protect(DamageResult result)
            {
                if(!rifleRecovery && runtime.Session.LocalActor is {} player && result.actor==player.id && result.level==arenaLevel)
                    arenaRestored+=RestoreTestShooter(player);
            }
            combat.DamageApplied+=Protect;
            try{yield return visit;}
            finally{combat.DamageApplied-=Protect;}
        }

        IEnumerator GuestArenaPair()
        {
            deadline=Time.unscaledTime+(waitForVanish?340:160);
            evidence.stage="arena-key";
            var session=runtime.Session;
            var gate=ArenaDoor(session.World,"hub");
            yield return Until(()=>InventoryJournal.Count(session.LocalActor,gate.arenaKey)==1);
            var rifle=session.LocalActor.inventory.Single(i=>i.definition==OriginalWeaponIds.Runtime("autor",0));
            runtime.Hud.EquipWeaponItem(rifle.id);
            yield return Until(()=>session.LocalActor.equippedWeaponItem==rifle.id);
            yield return ArenaTravel("hub");
            evidence.stage="arena-combat";
            yield return Until(()=>session.World.Find(arenaBoss)?.owner==session.LocalOwner);
            Require(!ArenaDoor(session.World,arenaLevel).CanSelect(session.World,session.LocalActor),"Выход до победы "+arenaLevel);
            var prize=session.World.trials[arenaLevel].prizes.Single();
            Require(InventorySource.Resolve(session.World,prize)?.Part is ContainerState {trialSealed:true},
                "Приз доступен до победы "+prize);
            yield return ArenaShooting(arenaBoss,false);
            arenaHealth=session.World.Find(arenaBoss).health;
            Debug.Log($"ArenaGuest PASS {arenaLevel} hp={arenaHealth}");
        }

        // До передачи ждём первую обработанную атаку или подкрепление, после неё добиваем цель.
        IEnumerator ArenaShooting(string id,bool finish)
        {
            var session=runtime.Session;
            evidence.stage=(finish?"arena-finish-":"arena-start-")+id;
            yield return Until(()=>session.World.Find(id)?.owner==session.LocalOwner);
            var rifle=session.LocalActor.inventory.Single(i=>i.definition==OriginalWeaponIds.Runtime("autor",0));
            if(finish)
            {
                var serverPlayer=session.ServerWorld.Find(session.LocalActor.id);
                Require(!serverPlayer.down && serverPlayer.health>0 && !session.LocalActor.down && session.LocalActor.health>0,
                    "Стрелок выбыл до продолжения боя "+id);
                RestoreTestShooter(serverPlayer);
                RestoreTestShooter(session.LocalActor);
            }
            if(session.LocalActor.equippedWeaponItem!=rifle.id)runtime.Hud.EquipWeaponItem(rifle.id);
            yield return Until(()=>session.LocalActor.equippedWeaponItem==rifle.id);
            var combat=runtime.Combat;
            var saved=runtime.CommandSource;
            float initialHealing=arenaRestored;
            int hits=0;
            bool killed=false;
            var shots=new System.Collections.Generic.HashSet<string>();
            void Shot(AttackEvent shot)
            {
                if(shot.attacker==session.LocalActor.id && shot.weapon==rifle.definition)shots.Add(shot.id);
            }
            void RecordHit(DamageResult result)
            {
                if(result.actor==id && shots.Contains(result.attack))
                {
                    hits++;
                    killed|=result.confirmedNpcDeath;
                }
            }
            var room=runtime.Geometry.Get(arenaLevel);
            var hull=Anatomy.Movement(session.LocalActor);
            // У огнемётчика первый вызов привязан к потере четверти HP.
            bool NeedsFire(ActorState actor)=>finish || actor.health>=actor.factoryEnemy.maxHealth*
                (arenaLevel==ChiefCombat.FlamerArena ? .75f : 1f);
            float peakShield=0;
            bool absorbed=false;
            combat.DamageApplied+=RecordHit;
            session.AttackReceived+=Shot;
            try
            {
                float moveAt=0,reportAt=0;
                runtime.CommandSource=()=>
                {
                    if(session.World.Find(id) is not {down:false} boss || combat.Reload.Active)return default;
                    var magazine=WeaponAmmunition.Magazine(session.LocalActor,rifle.definition);
                    bool reload=magazine.rounds==0 || magazine.jammed;
                    bool steady=session.LocalActor.weaponRecoil==null || Mathf.Abs(session.LocalActor.weaponRecoil.angleDegrees)<2;
                    return new PlayerCommand {hasAim=true,aim=CampaignGunneryProbe.Aim(boss),
                        fire=!reload && steady && NeedsFire(boss),reload=reload};
                };
                float lastHealth=-1,lastShield=-1,progressAt=Time.unscaledTime;
                while(finish ? !session.ServerWorld.Find(id).down : !ArenaInCombat(session.World) || session.LocalActor.hold!=null)
                {
                    yield return null;
                    Require(session.LocalActor!=null && session.World!=null && (!finish || session.ServerWorld!=null),
                        "Во время боя потеряно соединение с миром "+id);
                    var target=session.World.Find(id);
                    Require(target!=null && (finish || !target.down) && !session.LocalActor.down,"Участник выбыл до конца проверки "+id);
                    float shield=target.creature?.ultra?.shield??0;
                    if(target.health!=lastHealth || shield!=lastShield)
                    {
                        lastHealth=target.health;lastShield=shield;progressAt=Time.unscaledTime;
                    }
                    if(finish && Time.unscaledTime-progressAt>35)
                        Require(false,$"Нет урона по {id}, HP {target.health}, щит {shield}, выстрелов {shots.Count}, попаданий {hits}");
                    if(target.creature?.ultra is {boosted:true} mind)
                    {
                        if(mind.shield<peakShield && !target.down)absorbed=true;
                        peakShield=Mathf.Max(peakShield,mind.shield);
                    }
                    if(Time.unscaledTime>=reportAt)
                    {
                        Debug.Log($"ArenaPair {id} hp={target.health} shield={peakShield} owner={target.owner} target={target.Position} visitor={session.LocalActor.Position} shots={shots.Count} hits={hits}");
                        reportAt=Time.unscaledTime+10;
                    }
                    if(!NeedsFire(target) || target.down || Time.unscaledTime<moveAt || session.LocalActor.hold!=null ||
                        target.creature?.alicorn?.Vanished==true)continue;
                    moveAt=Time.unscaledTime+.25f;
                    if(RiflePosition(room,hull,target,out var station))PlacePairPlayer(station);
                }
                if(!finish)yield break;
                var defeated=session.ServerWorld.Find(id);
                Require(defeated.health==0 && hits>0 && killed,$"Не подтверждён смертельный выстрел {id}, попаданий {hits}");
                if(arenaLevel==UltraOrdnance.Arena)
                    Require(peakShield>0 && absorbed,"Ультра-страж не использовал щит "+id);
                if(MachineDestruction.Applies(defeated))
                {
                    Require(MachineDestruction.Pending(defeated) && !TravelPoint.FinishOpen(session.World,arenaLevel),
                        "Нет периода разрушения "+id);
                    yield return Until(()=>!MachineDestruction.Pending(session.ServerWorld.Find(id)));
                }
                Debug.Log($"ArenaKill PASS {id} shots={shots.Count} hits={hits} healed={arenaRestored-initialHealing} shield={peakShield}");
            }
            finally
            {
                runtime.CommandSource=saved;
                combat.DamageApplied-=RecordHit;
                session.AttackReceived-=Shot;
            }
        }

        void CheckArenaBattle(WorldState world)
        {
            var trial=world.trials[arenaLevel];
            var boss=world.Find(arenaBoss);
            if(arenaLevel is ChiefCombat.FlamerArena or ChiefCombat.CarbineArena)
            {
                bool carbine=arenaLevel==ChiefCombat.CarbineArena;
                int count=carbine?boss.creature.chief.drones:3;
                Require(count>0 && count<=ChiefCombat.MaxDrones && boss.actorType==(carbine?ChiefCombat.Carbine:ChiefCombat.Flamer),
                    "Неверные подкрепления "+arenaBoss);
                for(int i=0;i<count;i++)
                {
                    var child=world.Find(arenaBoss+":reinforcement:"+i);
                    Require(child?.level==arenaLevel && (child.actorType=="vortex")==carbine,"Потерян помощник "+arenaBoss+"/"+i);
                }
                Require(world.Find(arenaBoss+":reinforcement:"+count)==null,"Лишнее подкрепление "+arenaBoss);
                Debug.Log($"ArenaSupport PASS {arenaLevel} count={count}");
            }
            if(arenaLevel==DroneEncounter.Arena)
                Require(trial.droneBattle is {serial:>0} battle && battle.shots+battle.throws>0 &&
                    battle.children.Count<=5 && world.campaign.droneBattle==null,"Потеряны атаки Мега-Дрона");
            if(arenaLevel==UltraOrdnance.Arena)
                Require(trial.ultraOrdnance is {serial:>0} && world.campaign.ultraOrdnance==null,
                    "Потерян залп Ультра-стража");
            if(arenaLevel==EnclaveBattle.Arena)
                Require(world.campaign.enclaveBattle==null && ArenaTargets().Length==3,"Смешались два ангара");
        }

        string arenaItem,arenaDefinition;
        int arenaCount;

        IEnumerator TakeArenaPrize(string prize)
        {
            var session=runtime.Session;
            var root=FactoryContentSources.Require(session.ServerWorld,arenaLevel).GetComponent<FactoryLevelRoot>();
            var point=root.Objects.Single(o=>o.Id==prize);
            PlacePairPlayer(Approach(root,point,session.LocalActor));
            var source=InventorySource.Resolve(session.World,prize);
            var item=source.items.Where(i=>ContainerAccess.VisibleTo(session.LocalActor,i,source))
                .OrderByDescending(i=>i.definition=="item:sphera").FirstOrDefault();
            Require(item!=null,"Пустой призовой сейф "+prize);
            var error=ContainerAccess.ClaimRejection(session.LocalActor,source,item);
            Require(error==null,$"Подбор награды {prize} у {source.Position}, игрок {session.LocalActor.Position}, {error}");
            arenaDefinition=item.definition;
            arenaItem=item.id;
            arenaCount=InventoryJournal.Count(session.LocalActor,arenaDefinition)+item.count;
            string transaction=session.RequestTrackedClaim(prize,arenaItem);
            Require(transaction!=null,"Не отправлен запрос награды "+prize);
            yield return Until(()=>session.World.completedTransactions.Contains(transaction));
            Require(!session.World.pendingGrants.Any(g=>g.transaction==transaction) &&
                InventoryJournal.Count(session.LocalActor,arenaDefinition)==arenaCount &&
                InventorySource.Resolve(session.World,prize).Find(arenaItem)==null,"Ошибка выдачи приза "+prize);
            Debug.Log($"ArenaClaim PASS {arenaLevel} {arenaDefinition} {arenaItem} {transaction}");
        }

        IEnumerator ResumeArenaPair()
        {
            var session=runtime.Session;
            var world=session.ServerWorld;
            var archived=session.Lobby.Startup.Selected.CreateLiveWorld();
            Require(ArenaInCombat(archived) && ArenaInCombat(world) && session.LocalActor.level==arenaLevel &&
                archived.Find(arenaBoss).health<=arenaHealth && world.Find(arenaBoss).health==archived.Find(arenaBoss).health,
                "После передачи потерян бой "+arenaLevel);
            Debug.Log($"ArenaSuccessor PASS {arenaLevel} hp={world.Find(arenaBoss).health} revision={archived.revision}");
            if(arenaLevel is MinistryFight.Arena or AlicornFight.Arena)
            {
                rifleRecovery=true;
                try{yield return FightWithRifle(PlacePairPlayer,arenaBoss,null);}
                finally{rifleRecovery=false;}
            }
            else
            {
                foreach(string id in ArenaTargets())
                {
                    deadline=Time.unscaledTime+180;
                    Require(!TravelPoint.FinishOpen(world,arenaLevel) && world.trials[arenaLevel].remaining.ContainsKey(id),
                        "Преждевременная победа до поражения "+id);
                    yield return ArenaShooting(id,true);
                    yield return Until(()=>!world.trials[arenaLevel].remaining.ContainsKey(id));
                }
                CheckArenaBattle(world);
            }
            deadline=Time.unscaledTime+60;
            evidence.stage="arena-prize";
            yield return Until(()=>TravelPoint.FinishOpen(session.World,arenaLevel));
            var trial=world.trials[arenaLevel];
            Require(trial.completed && trial.remaining.Count==0 && trial.prizes.Count==1 &&
                world.containers.Any(c=>c.id==trial.prizes[0] && c.level==arenaLevel && !c.trialSealed && c.lockLevel==0) &&
                world.campaign.blades==null && world.campaign.grip==null && world.campaign.summons==null && world.campaign.curses==null,
                "Потерян приз или изменён сюжетный бой "+arenaLevel);
            string prize=trial.prizes[0];
            yield return TakeArenaPrize(prize);
            yield return ArenaTravel(arenaLevel);
            var gate=ArenaDoor(session.World,"hub");
            Require(Vector2.Distance(session.LocalActor.Position,gate.Arrival)<.1f &&
                InventoryJournal.Count(session.LocalActor,gate.arenaKey)==1,"Потерян ключ или неверная дверь возврата "+gate.id);
            yield return ArenaTravel("hub");
            Require(InventorySource.Resolve(session.World,prize)?.Find(arenaItem)==null &&
                InventoryJournal.Count(session.LocalActor,arenaDefinition)==arenaCount &&
                ArenaTargets().All(id=>session.World.Find(id).down) && TravelPoint.FinishOpen(session.World,arenaLevel),
                "Повторный вход сбросил бой "+arenaLevel);
            yield return ArenaTravel(arenaLevel);
            Debug.Log($"ArenaReturn PASS {arenaLevel} prize={trial.prizes[0]}");
        }
    }
}
