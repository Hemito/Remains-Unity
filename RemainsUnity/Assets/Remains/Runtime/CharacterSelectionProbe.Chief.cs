using System;
using System.Collections;
using System.Collections.Generic;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        private static bool CheckMchavi=>Environment.GetEnvironmentVariable("REMAINS_TEST_MCHAVI")=="1";
        private static bool CheckAlicorn=>Environment.GetEnvironmentVariable("REMAINS_TEST_ALICORN")=="1";
        private static bool CheckDrone=>Environment.GetEnvironmentVariable("REMAINS_TEST_DRONE")=="1";
        private static bool CheckUltra=>Environment.GetEnvironmentVariable("REMAINS_TEST_ULTRA")=="1";
        private static bool CheckSearch=>Environment.GetEnvironmentVariable("REMAINS_TEST_SEARCH")=="1";
        private static bool CheckButch=>Environment.GetEnvironmentVariable("REMAINS_TEST_BUTCH")=="1";
        private static bool CheckChief=>Environment.GetEnvironmentVariable("REMAINS_TEST_CHIEF")=="1";

        private bool NoMinistryLoot(string id)
        {
            var session=runtime.Session;
            return InventorySource.Resolve(session.ServerWorld,CampaignKeys.Drop(id,"key_necr"))==null &&
                InventorySource.Resolve(session.ServerWorld,CampaignKeys.Drop(id,"blackbook"))==null &&
                InventoryJournal.Count(session.LocalActor,"item:key_necr")== (id==MinistryFight.ArenaBoss?1:0) && InventoryJournal.Count(session.LocalActor,"item:blackbook")==0;
        }

        private IEnumerator AwaitMinistryRevival(string id)
        {
            var session=runtime.Session;
            var boss=session.ServerWorld.Find(id);
            Require(NecromancerCombat.Recovering(boss) && NoMinistryLoot(id),"Нет начала возрождения Мчави "+id);
            evidence.stage="mchavi-revival";
            int ticks=boss.creature.necromancer.ticks;
            var saved=runtime.CommandSource;
            try
            {
                // In campaign probes the owning client's NPC simulation runs only during input.
                runtime.CommandSource=()=>new PlayerCommand();
                yield return Until(()=>session.ServerWorld.Find(id) is {down:false,health:>0} current &&
                    !NecromancerCombat.Recovering(current));
            }
            finally {runtime.CommandSource=saved;}
            Require(NoMinistryLoot(id),"Добыча выдана при возрождении Мчави "+id);
            Debug.Log($"Campaign revival PASS {id}, ticks={ticks}");
        }

        private static void GiveChiefLoadout(ActorState player,bool arena=false)
        {
            var weapon=WeaponCatalog.Get(OriginalWeaponIds.Runtime("autor",0));
            var profile=player.progression??=new CharacterProgression();
            profile.AwardExperience(checked((int)CharacterProgression.ExperienceForNextLevel(4)));
            for(int i=0;i<20;i++)
                Require(profile.IncreaseSkill("smallguns",false,true),"Не удалось подготовить стрелка для проверки главаря.");
            var rifle=SharedInventory.Create(weapon.id,1);
            rifle.weaponState=new WeaponItemState {rounds=weapon.magazineSize,conditionFraction=1};
            InventoryStacks.Add(player,rifle);
            InventoryStacks.Add(player,SharedInventory.Create(weapon.ammo,weapon.magazineSize*(arena || CheckAlicorn || CheckMchavi?130:44)));
        }

        // A hit can exhaust an organ even at full HP. Restore before the owner publishes the hit.
        private static float RestoreTestShooter(ActorState local)
        {
            if(local.organs is {} organs && organs.Heal(0,OrganHealth.Full,OrganHealth.Full))
                organs.Sync(local.progression);
            return RestoreTestHealth(local);
        }

        // Keep injuries for the authority check. A standing test shooter cannot have a depleted organ.
        private static float RestoreTestHealth(ActorState local)
        {
            OrganHealth.RestoreAfterDefeat(local);
            local.down=false;
            float limit=PlayerRadiation.HealthLimit(local);
            if(local.health>=limit)return 0;
            float restored=limit-local.health;
            local.health=limit;
            return restored;
        }

        // The boss can teleport into the alcoves and cross walls. Only move the
        // test shooter to free space, including above or below a corner.
        static readonly float[] heights=new[]{.3f,0f,-.5f,.8f,-1f,1.2f,-1.6f,1.8f,-2.4f,2.6f,-3.2f,3.2f};
        static readonly float[] distances=new[]{3.2f,2.4f,3.8f,2.1f,1.6f,.8f,0f};
        static readonly float[] rangedDistances=new[]{6f,5.5f,5f,4.5f};
        static bool RiflePosition(RoomLayout terrain,MovementHull hull,ActorState target,out Vector2 station,int preferredSide=-1,bool keepDistance=false)
        {
            var bounds=terrain.BoundsAt(target.Position);
            foreach(float height in heights)
            foreach(float distance in keepDistance?rangedDistances:distances)
            {
                if(distance*distance+height*height<4)continue;
                for(int side=-1;side<=1;side+=2)
                {
                    var point=target.Position+new Vector2(-preferredSide*side*distance,height);
                    if(!bounds.Contains(point) || !ActorTerrainMotion.IsClear(terrain,hull,point))continue;
                    station=point;
                    return true;
                }
            }
            station=default;
            return false;
        }

        // Opt-in isolated fixture. Keep normal ownership, NPC decisions, projectiles and loot transactions.
        private IEnumerator FightWithRifle(Action<Vector2> place,string id,Func<string,string,IEnumerator> readAt,bool drone=false)
        {
            var session=runtime.Session;
            var player=session.LocalActor;
            bool ultra=id==CampaignKeys.Ultra;
            bool alicorn=id is CampaignProgress.AlicornBoss or AlicornFight.ArenaBoss;
            bool mchavi=id is CampaignProgress.Mchavi or MinistryFight.ArenaBoss;
            bool resumed=arenaBoss!=null && id==arenaBoss && StartArenaProbe() && session.ServerWorld!=null;
            bool twoPhases=alicorn || mchavi;
            bool flight=drone || twoPhases;
            bool butch=id==CampaignSearch.Butch;
            bool chief=butch || id==CampaignKeys.Chief;
            bool overseer=id==CampaignCaptives.Overseer;
            if(chief)Require(ChiefCombat.Encounter(player.level)==id,"Не та арена для "+id);
            else Require(flight || ultra || overseer || id==CampaignSearch.Sharp,"Неизвестный владелец трофея "+id);
            deadline=Time.unscaledTime+60;
            evidence.stage="rifle-fire-"+id;
            Require((runtime.Options.Smoke=="characters-campaign" || resumed) && player.owner==session.LocalOwner,
                "Для проверки стрельбы нужен локальный хозяин тестовой кампании.");
            yield return Until(()=>session.World.Find(id)?.owner==session.LocalOwner);
            var boss=session.World.Find(id);
            if(chief)Require(boss.actorType==(butch?ChiefCombat.Carbine:ChiefCombat.Flamer),"Неверный тип главаря "+id);
            Require(boss.level==player.level && (resumed?ArenaInCombat(session.ServerWorld):boss.health==boss.factoryEnemy.maxHealth) && !boss.down,
                $"Неверное начальное состояние противника {id}, уровень {boss.level}, здоровье {boss.health}.");
            string trophy=ultra?"item:key_cat":chief?(butch?"item:sl_note1":"item:key_sewer"):(overseer?"item:key_raiders":"item:sl_note2");
            var original=boss.inventory.Find(item=>item.definition==trophy);
            if(mchavi)Require(boss.actorType=="bossnecr" && boss.creature?.secondPhase!=true && NoMinistryLoot(id) &&
                NecromancerCombat.Active(session.World.campaign,boss),"Неверное начало боя с Мчави");
            else if(alicorn)Require(boss.actorType=="bossalicorn" && boss.creature?.secondPhase!=true &&
                InventorySource.Resolve(session.World,CampaignKeys.Drop(id,"key_gruz"))==null &&
                InventorySource.Resolve(session.World,CampaignKeys.Drop(id,"amul_al"))==null,"Неверное начало боя МТН");
            else if(drone)Require(boss.actorType==DroneCombat.Boss && boss.level=="mbase" && boss.factoryEnemy.baseHealth==5000,
                "Неверная цель в конце базы "+id);
            else Require(InventoryJournal.Count(player,trophy)==0 && original?.count==1,
                "Неверное начальное положение трофея "+trophy+" у "+id);
            if(ultra)Require(boss.actorType=="bossultra" && boss.weapon==UltraCombat.Gun &&
                boss.inventory.Exists(i=>i.definition=="item:tmed" && i.count==1) &&
                InventorySource.Resolve(session.World,CampaignKeys.CatacombDrop)==null,"Исходное состояние Ультра-стража");
            var weapon=WeaponCatalog.Get(OriginalWeaponIds.Runtime("autor",0));
            var requirement=ProgressionCatalog.Original.WeaponRequirement(player.progression,weapon.id);
            Require(requirement==WeaponRequirementFailure.None,$"Проверка главаря, условие стрельбы {weapon.id} — {requirement}.");
            var rifle=player.inventory.Find(item=>item.definition==weapon.id);
            Require(rifle?.weaponState!=null && rifle.weaponState.conditionFraction>0,"Не сохранено оружие тестового профиля.");
            var terrain=FactoryContentSources.Require(session.ServerWorld,boss.level).GetComponent<FactoryLevelRoot>().Prepared.Physics;
            var hull=Anatomy.Movement(player);
            bool placed=false;
            if(flight)
            {
                // The prior scripted fights can leave an injury, so prepare the same baseline
                // on the solo host and the test shooter before owner-side restoration starts.
                var host=session.ServerWorld.Find(player.id);
                Require(host.player && host.owner==session.LocalOwner && !host.down,"Нет хозяина тестового стрелка");
                RestoreTestShooter(host);
                RestoreTestShooter(player);
                Require(Stimulants.Use(host.progression,"potion_fly",new System.Random(104)),"Нет зелья полёта");
                if(host!=player)Require(Stimulants.Use(player.progression,"potion_fly",new System.Random(104)),
                    "Нет полёта на клиенте");
                placed=true;
            }
            for(int offset=0;offset<=10 && !placed;offset++)
            for(int side=-1;side<=1;side+=2)
            {
                var point=boss.Position+Vector2.right*(side*(chief && !butch?7-offset*.4f:4-offset*.2f));
                if(!ActorTerrainMotion.IsClear(terrain,hull,point) ||
                    !ActorTerrainMotion.SupportedByStaticSurface(terrain,hull,point))continue;
                place(point);
                placed=true;
                break;
            }
            Require(placed,"Нет позиции для стрельбы рядом с целью "+boss.Position);
            if(player.equippedWeaponItem!=rifle.id)runtime.Hud.EquipWeaponItem(rifle.id);
            yield return Until(()=>session.ServerWorld.Find(player.id).equippedWeaponItem==rifle.id);
            int ammunition=rifle.weaponState.rounds+WeaponAmmunition.Reserve(session.LocalActor,weapon);
            var shots=new HashSet<string>();
            int hits=0,reloads=0,rounds=rifle.weaponState.rounds,commands=0;
            float restored=0,last=boss.health;
            bool killed=false,captured=false;
            float peakShield=0;
            bool absorbed=false,returnedFire=false;
            var origin=boss.Position;
            float travel=0;
            int relocations=0,flightTicks=0;
            int firstPhaseHits=0,repairs=0,casts=0;
            bool PlaceNearBoss(ActorState target)
            {
                if(!RiflePosition(terrain,hull,target,out var point))return false;
                place(point);
                return true;
            }
            if(alicorn)
            {
                // В архиве бой может быть в середине исчезновения вместе со щитом.
                if(resumed)
                {
                    if(boss.creature?.alicorn?.Vanished==true)
                    {
                        Debug.Log("Ждём возвращения Супер-Аликорна перед проверкой щита "+id);
                        // В пробе кампании NPC обновляются только при подключённом вводе.
                        var previousInput=runtime.CommandSource;
                        runtime.CommandSource=()=>default;
                        try{yield return Until(()=>session.World.Find(id)?.creature?.alicorn is {Vanished:false});}
                        finally{runtime.CommandSource=previousInput;}
                        boss=session.World.Find(id);
                        Debug.Log("ArenaReappear PASS "+id);
                    }
                }
                Require(PlaceNearBoss(boss),"Нет начальной позиции рядом с аликорном "+boss.Position);
                yield return Until(()=>runtime.FindActorVisual(id) is Remains.Presentation.AtlasActorVisual);
                yield return null;
                var field=runtime.FindActorVisual(id).GetComponentInChildren<Remains.Presentation.ActorShield>(true);
                Require(field && field.Surface.enabled,"Нет щита у видимого Супер-Аликорна в первой фазе");
                Capture("alicorn-shield");
            }
            if(mchavi)
            {
                Require(PlaceNearBoss(boss),"Нет начальной позиции рядом с Мчави "+boss.Position);
                yield return Until(()=>runtime.FindActorVisual(id)!=null);
                yield return null;
                Capture("mchavi-first");
            }
            var left=origin+new Vector2(-6,.4f);
            var right=origin+new Vector2(6,.4f);
            if(drone)
            {
                var bounds=terrain.BoundsAt(origin);
                foreach(var point in new[]{left,right})
                    Require(bounds.Contains(point) && !terrain.IsLevitationDisabledAt(point) &&
                        ActorTerrainMotion.IsClear(terrain,hull,point),"Недоступная точка над ареной "+point);
                place(left);
                Debug.Log($"CampaignDrone start {left} / {right}, HP={last}, полёт {Stimulants.Add(session.LocalActor.progression,"ableFly")}");
            }
            void Shot(AttackEvent attack)
            {
                if(attack.attacker==player.id && attack.weapon==weapon.id)shots.Add(attack.id);
                if(ultra && attack.attacker==id)returnedFire=true;
                if(attack.attacker==id && ((alicorn && AlicornCombat.Spell(attack.weapon)) ||
                    (mchavi && attack.weapon==NecromancerCombat.Bolt)))casts++;
            }
            void Hit(DamageResult result)
            {
                if(result.actor==id && shots.Contains(result.attack))
                {
                    hits++;
                    killed|=result.confirmedNpcDeath;
                }
                if(result.actor!=player.id || session.LocalActor is not {} local)return;
                restored+=RestoreTestShooter(local);
            }
            int Sounds()=>mchavi?runtime.MchaviSounds:runtime.AlicornSounds;
            int initialSounds=Sounds(),blasts=0,rises=0,preparations=0;
            bool capturedRise=false;
            Remains.Presentation.ExplosionVisual finale=null;
            void ObserveBlast(Remains.Presentation.ExplosionVisual effect)
            {
                string suffix=":"+session.World.worldId+":"+id+":";
                if(mchavi && effect.name.Contains("necrblast2"+suffix))rises++;
                if(mchavi && effect.name.Contains("necrblast3"+suffix))preparations++;
                if(!effect.name.Contains((mchavi?"necrblast":"bloodblast")+suffix))return;
                blasts++;
                finale=effect;
            }
            if(twoPhases)runtime.Explosions.Created+=ObserveBlast;
            var input=runtime.CommandSource;
            session.AttackReceived+=Shot;
            runtime.Combat.DamageApplied+=Hit;
            Debug.Log($"Chief fire {player.Position} → {boss.Position}, HP={last}, {weapon.id}");
            deadline=Time.unscaledTime+35;
            float nextPlacement=0;
            try
            {
                runtime.CommandSource=()=>
                {
                    var target=session.World.Find(id);
                    if(target.down)return default;
                    Vector2 aim;
                    if(ultra || flight)aim=CampaignGunneryProbe.Aim(target);
                    else if(!Anatomy.TryRegion(target,"torso",out aim,out _))return default;
                    commands++;
                    bool ready=!runtime.Combat.Reload.Active && (!alicorn || target.creature?.alicorn?.Vanished!=true);
                    var shooter=session.LocalActor;
                    bool reload=rounds==0 || WeaponAmmunition.Magazine(shooter,weapon.id)?.jammed==true;
                    // Wait for the barrel to settle instead of holding the trigger above the target.
                    bool steady=shooter.weaponRecoil==null || Mathf.Abs(shooter.weaponRecoil.angleDegrees)<2;
                    return new PlayerCommand {hasAim=true,aim=aim,fire=ready && !reload && steady && !NecromancerCombat.Recovering(target),reload=ready && reload,
                        jump=flight && !shooter.flightActive};
                };
                while(!session.ServerWorld.Find(id).down)
                {
                    yield return null;
                    if(overseer && runtime.Hud.Dialogue.Current==FallsSprings.Overseer)
                    {
                        yield return readAt(FallsSprings.Overseer,null);
                        deadline=Time.unscaledTime+35;
                    }
                    var actor=session.LocalActor;
                    Require(!actor.down && actor.equippedWeaponItem==rifle.id,$"Прерван бой с главарём. HP {actor.health}, нокдаун {actor.down}, оружие {actor.weapon}, осталось у цели {last}.");
                    var magazine=WeaponAmmunition.Magazine(actor,weapon.id);
                    Require(magazine!=null,$"Нет магазина {rifle.id}, оружие {actor.weapon}, инвентарь v{actor.weaponInventoryVersion}, выбрано {WeaponInventory.Selected(actor)?.definition}.");
                    int remaining=magazine.rounds;
                    if(remaining>rounds)reloads++;
                    rounds=remaining;
                    var target=session.ServerWorld.Find(id);
                    if(flight && !target.down)
                    {
                        if(actor.flightActive)flightTicks++;
                        if(Stimulants.Add(actor.progression,"ableFly")<=0)
                        {
                            var host=session.ServerWorld.Find(player.id);
                            Require(Stimulants.Use(host.progression,"potion_fly",new System.Random(104)) &&
                                (host==actor || Stimulants.Use(actor.progression,"potion_fly",new System.Random(104))),
                                "Не удалось повторить полёт");
                        }
                        if(twoPhases)
                        {
                            var server=session.ServerWorld.Find(player.id);
                            var live=WeaponAmmunition.Magazine(server,weapon.id);
                            if(live.conditionFraction<.6)
                            {
                                live.conditionFraction=magazine.conditionFraction=1;
                                repairs++;
                            }
                            var delta=actor.Position-target.Position;
                            if(Time.unscaledTime>=nextPlacement && !AlicornGrip.Holding(actor) &&
                                target.creature?.alicorn?.Vanished!=true &&
                                (delta.sqrMagnitude is <4 or >18 || Mathf.Abs(delta.y)>1.3f))
                            {
                                nextPlacement=Time.unscaledTime+.25f;
                                if(PlaceNearBoss(target))relocations++;
                                else Debug.LogWarning($"Проба боя {id} в {target.Position}. Нет свободной позиции рядом, стрелок остаётся в {actor.Position}.");
                            }
                            if(firstPhaseHits==0 && target.creature?.secondPhase==true)
                            {
                                Require(hits>0 && target.health>0 && !killed,"Неверная смена фазы "+id);
                                if(alicorn)Require(blasts==0 && runtime.AlicornSounds==initialSounds,"Финальный эффект МТН при снятии щита");
                                if(mchavi)Require(NoMinistryLoot(id),"Добыча Мчави до окончательной победы");
                                firstPhaseHits=hits;
                                last=target.health;
                                deadline=Time.unscaledTime+35;
                                if(mchavi)Debug.Log($"CampaignMchavi revive PASS hits={hits}, HP={last}");
                                else Debug.Log($"CampaignAlicorn shield PASS hits={hits}, HP={last}");
                            }
                            // The server receives the phase edges. Its owning client advances the timer between them.
                            var observed=mchavi?session.World.Find(id):null;
                            if(NecromancerCombat.Recovering(observed))
                            {
                                Require(blasts==0 && Sounds()==initialSounds && NoMinistryLoot(id),"Ранняя победа над Мчави");
                                if(!capturedRise && rises==1 && observed.creature.necromancer.ticks<=65)
                                {
                                    Capture("mchavi-rise");
                                    capturedRise=true;
                                }
                            }
                            else if(mchavi && !captured && observed?.creature?.secondPhase==true &&
                                observed.creature.necromancer?.ward==NecromancerCombat.Ward.None)
                            {
                                Capture("mchavi-second");
                                captured=true;
                            }
                            if(alicorn && firstPhaseHits>0 && !captured && AlicornFight.At(player.level).Blades(session.World)?.ring==true &&
                                runtime.FindActorVisual(id)?.GetComponentInChildren<Remains.Presentation.ActorShield>(true) is {} field &&
                                !field.Surface.enabled)
                            {
                                Capture("alicorn-unshielded");
                                captured=true;
                            }
                        }
                        // Alternate between two prechecked test positions, keeping the barrel outside the hull.
                        else if((actor.Position-target.Position).sqrMagnitude<16 || Mathf.Abs(actor.y-left.y)>1.5f)
                        {
                            place(target.x>origin.x?left:right);
                            relocations++;
                        }
                    }
                    if(ultra || flight)
                    {
                        travel=Mathf.Max(travel,Vector2.Distance(origin,target.Position));
                        if(target.creature?.ultra is {boosted:true} mind)
                        {
                            Require(target.weapon==UltraCombat.BoostedGun || target.down,"Щит без усиленной пушки");
                            if(peakShield==0 && mind.shield>0)Capture("ultra-shield");
                            peakShield=Mathf.Max(peakShield,mind.shield);
                            if(mind.shield<peakShield && !target.down)absorbed=true;
                        }
                    }
                    if(target.health<last)
                    {
                        last=target.health;
                        deadline=Time.unscaledTime+35;
                        if(!twoPhases && !captured && last<=target.factoryEnemy.maxHealth*.65f)
                        {
                            Capture(drone?"drone":ultra?"ultra":chief?(butch?"butch":"chief"):(overseer?"overseer":"sharp"));
                            captured=true;
                        }
                    }
                    if(Time.unscaledTime>deadline-2 || shots.Count>ammunition)
                        throw new InvalidOperationException($"Нет прогресса боя {actor.Position} → {target.Position}, HP={last}, выстрелов {shots.Count}, попаданий {hits}, магазин {rounds}, перезарядок {reloads}, команд {commands}, ввод заблокирован {runtime.Hud.BlocksGameplayInput}.");
                }
                if(twoPhases)
                {
                    deadline=Time.unscaledTime+10;
                    yield return Until(()=>blasts>0 && Sounds()>initialSounds);
                    yield return new WaitForSeconds(.16f);
                    Require(finale && !finale.TryGetFlash(out _),"Потерян эффект или добавлен свет взрыва "+id);
                    Capture(mchavi?"mchavi-finale":"alicorn-finale");
                    yield return Until(()=>!finale);
                    int finalSounds=Sounds()-initialSounds;
                    Require(blasts==1 && finalSounds==1,$"{id}, эффектов {blasts}, звуков {finalSounds}");
                    if(mchavi)
                    {
                        Require(preparations>0 && rises==1 && capturedRise,$"Мчави, подготовок {preparations}, подъёмов {rises}, кадр {capturedRise}");
                        Debug.Log($"CampaignMchavi finale PASS {id}, effects={blasts}, sounds={finalSounds}, rises={rises}, casts={preparations}");
                    }
                    else Debug.Log($"CampaignAlicorn finale PASS {id}, effects={blasts}, sounds={finalSounds}");
                }
            }
            finally
            {
                if(twoPhases)runtime.Explosions.Created-=ObserveBlast;
                runtime.CommandSource=input;
                runtime.Combat.DamageApplied-=Hit;
                session.AttackReceived-=Shot;
            }
            Debug.Log($"Chief finish HP={last}, shots={shots.Count}, hits={hits}, reloads={reloads}, restored={restored:F0}, killed={killed}");
            Require(killed && last==0 && hits>1 && (!chief || reloads>0),"Не подтверждена победа из винтовки над "+id);
            if(mchavi)
            {
                var dead=session.ServerWorld.Find(id);
                var mind=dead.creature?.necromancer;
                var summons=MinistryFight.At(player.level).Summons(session.ServerWorld);
                Require(firstPhaseHits>0 && hits>firstPhaseHits && captured && casts>0 && CampaignBossLife.Dissolved(dead) &&
                    mind is {curseCount:>0} && summons is {processed:>0},
                    $"Мчави, первая фаза {firstPhaseHits}, показ второй {captured}, атак {casts}, проклятий {mind?.curseCount}, призыв {summons?.processed}.");
                deadline=Time.unscaledTime+10;
                yield return Until(()=>MinistryFight.At(player.level).Summons(session.ServerWorld).children.Count==0);
                Debug.Log($"CampaignMchavi fire PASS {id}, shots={shots.Count}, hits={hits}, reloads={reloads}, casts={casts}, restored={restored:F0}, repairs={repairs}, moves={relocations}, curses={mind.curseCount}, invocation={summons.processed}");
                yield break;
            }
            if(alicorn)
            {
                var dead=session.ServerWorld.Find(id);
                Require(firstPhaseHits>0 && hits>firstPhaseHits && captured && travel>5 && casts>0 &&
                    CampaignBossLife.Dissolved(dead) && AlicornFight.At(player.level).Blades(session.ServerWorld)?.ring==true,
                    $"МТН, попаданий в щит {firstPhaseHits}, показ второй фазы {captured}, путь {travel}, атак {casts}.");
                Debug.Log($"CampaignAlicorn fire PASS {id}, shots={shots.Count}, hits={hits}, reloads={reloads}, casts={casts}, restored={restored:F0}, repairs={repairs}, moves={relocations}");
                yield break;
            }
            if(drone)
            {
                var wreck=session.ServerWorld.Find(id);
                var battle=session.ServerWorld.campaign.droneBattle;
                Require(MachineDestruction.Pending(wreck) && travel>1 && battle!=null && battle.serial>0 &&
                    battle.shots+battle.throws>0 && battle.children.Count<=5 && flightTicks>0 && relocations>0,
                    $"Мега-Дрон, разрушение {wreck.creature?.breakup}, смещение {travel}, тактов {battle?.ticks}, подкреплений {battle?.serial}");
                Debug.Log($"CampaignDrone pilot PASS flight={flightTicks}, moves={relocations}");
                Debug.Log($"CampaignDrone fire PASS {id}, shots={shots.Count}, hits={hits}, reloads={reloads}, rockets={battle.shots}, grenades={battle.throws}, drones={battle.serial}, restored={restored:F0}, breakup={wreck.creature.breakup}");
                yield break;
            }
            if(ultra)
            {
                var wreck=session.ServerWorld.Find(id);
                Require(MachineDestruction.Pending(wreck) && travel>1 && peakShield>0 && absorbed,
                    $"Страж, разрушение {wreck.creature?.breakup}, смещение {travel}, щит {peakShield}, расход {absorbed}");
                Debug.Log($"CampaignUltra fire PASS {id}, shots={shots.Count}, hits={hits}, reloads={reloads}, shield={peakShield:F0}, returnedFire={returnedFire}, restored={restored:F0}, breakup={wreck.creature.breakup}");
                yield break;
            }
            var corpse=InventorySource.Resolve(session.ServerWorld,InventorySource.BodyId(id));
            Require(corpse?.Find(original.id)?.definition==trophy,"После боя потерян "+trophy+" у "+id);
            Debug.Log($"CampaignRaider PASS {id} {trophy}, shots={shots.Count}, hits={hits}, reloads={reloads}, restored={restored:F0}, weapon={rifle.id}");
            if(!chief)yield break;
            evidence.stage="chief-reinforcements";
            int count=butch?session.ServerWorld.Find(id).creature.chief.drones:4;
            Require(count>0 && count<=ChiefCombat.MaxDrones,"Нет выпуска вертушек в бою с Бучем.");
            for(int i=0;i<count;i++)
            {
                string key=id+":reinforcement:"+i;
                yield return Until(()=>session.ServerWorld.Find(key)!=null);
                var reinforcement=session.ServerWorld.Find(key);
                Require((reinforcement.actorType=="vortex")==butch && reinforcement.level==player.level,
                    $"Неожиданное подкрепление {key}, {reinforcement.actorType} в {reinforcement.level}.");
            }
            Debug.Log($"Chief reinforcements PASS {count}, {id}");
        }
    }
}
