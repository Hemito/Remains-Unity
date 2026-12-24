using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        IEnumerator PrepareRiflePair(bool host,string level,string rifle)
        {
            var session=runtime.Session;
            if(host)
            {
                var world=session.ServerWorld;
                if(level=="hql")SetLegionStart(world.campaign);
                else if(level=="workshop")
                {
                    world.campaign.objectives.Add(CampaignAllies.Camp,new(){1});
                    world.campaign.objectives.Add(CampaignAllies.Community,new());
                    world.campaign.conversations.Add("vendor_armor_help1");
                }
                else
                {
                    // storyDial1 opens the search. Stage the clue on that existing quest.
                    Require(world.campaign.objectives.TryGetValue(CampaignSearch.Quest,out var search) && search.Count==0,
                        $"После storyDial1 ожидалось начатое задание {CampaignSearch.Quest} без улик.");
                    world.campaign.objectives.Add("storyStable",new(){1});
                    search.Add(1);
                    if(level==CampaignSearch.SharpLevel)
                    {
                        world.campaign.objectives["storyStable"].Add(2);
                        search.Add(2);
                        world.campaign.conversations.Add(CampaignSearch.SharpDialogue);
                    }
                }
                foreach(var player in world.actors.Where(p=>p.player && p.connected))
                {
                    if(level=="workshop")EquipWorkshop(player);
                    else GiveChiefLoadout(player,level==CampaignSearch.SharpLevel);
                    player.revision++;
                    WorldChanges.Mark(world,player);
                }
                FactoryPreparation.CreateRegion(world,level);
                session.CommitWorld();
            }
            var (quest,step)=level switch
            {
                "hql"=>(CampaignAllies.Community,3),
                "workshop"=>(CampaignAllies.Camp,1),
                _=>("storyStable",1)
            };
            yield return Until(()=>session.World.campaign.Done(quest,step) && session.LocalActor.inventory.Any(i=>i.definition==rifle));
            var item=session.LocalActor.inventory.Single(i=>i.definition==rifle);
            runtime.Hud.EquipWeaponItem(item.id);
            yield return Until(()=>session.LocalActor.equippedWeaponItem==item.id);
            var map=session.Travel.Find("original:hub:worldMap","hub");
            PlacePairPlayer(map.Arrival);
            yield return new WaitForSecondsRealtime(.4f);
            session.Travel.RequestRegion(map.id,level);
            yield return Until(()=>!session.Travel.Pending && !runtime.Hud.RoomPresentationPending &&
                session.World.actors.Count(p=>p.player && p.connected && p.level==level)==2);
        }

        IEnumerator ClaimPairItem(string sourceId,string definition)
        {
            var session=runtime.Session;
            var source=InventorySource.Resolve(session.World,sourceId);
            var item=source.items.Single(i=>i.definition==definition);
            if(source.IsLooseItem)
            {
                // Drops keep moving after spawn. Read the current replica after every physics update.
                float stillSince=Time.unscaledTime;
                var origin=source.Position;
                do
                {
                    yield return null;
                    source=InventorySource.Resolve(session.World,sourceId);
                    Require(source!=null,"Исчезла добыча до подбора "+sourceId);
                    if(Vector2.Distance(origin,source.Position)>.05f)
                    {
                        origin=source.Position;
                        stillSince=Time.unscaledTime;
                    }
                }while(Time.unscaledTime-stillSince<.5f);
                PlacePairPlayer(source.Position);
            }
            else if(sourceId is CampaignProgress.CogitatorSafe or CampaignProgress.DocumentsSafe)
            {
                var root=FactoryContentSources.Require(session.World,source.level).GetComponent<FactoryLevelRoot>();
                PlacePairPlayer(Approach(root,root.Objects.Single(o=>o.Id==source.id),session.LocalActor));
            }
            else PlacePairPlayer(source.Position);
            yield return new WaitForSecondsRealtime(.3f);
            source=InventorySource.Resolve(session.World,sourceId);
            string reason=ContainerAccess.ClaimRejection(session.LocalActor,source,source?.Find(item.id));
            Require(reason==null,$"Подбор {definition} из {sourceId}, позиция {session.LocalActor.Position}, цель {source?.Position}, {reason}");
            string transaction=session.RequestTrackedClaim(sourceId,item.id);
            Require(transaction!=null,"Не начата выдача "+definition);
            yield return Until(()=>session.World.completedTransactions.Contains(transaction) &&
                InventoryJournal.Count(session.LocalActor,definition)==(definition=="item:secret_doc"?0:1));
            Debug.Log($"PairClaim PASS {sourceId} {definition} {transaction}");
        }

        IEnumerator FightRiflePair(FactoryLevelRoot root,string weapon,bool host,string id)
        {
            var session=runtime.Session;
            bool ultra=id==CampaignKeys.Ultra;
            bool legion=id==CampaignProgress.Centurion;
            bool mtn=id==CampaignProgress.AlicornBoss;
            bool ministry=id==CampaignProgress.Mchavi;
            bool drone=session.World.Find(id).actorType==DroneCombat.Boss;
            bool commander=id==CampaignProgress.ColdSight;
            var savedLanguage=GameLocalization.CurrentLanguage;
            string testLanguage=host?"ru":"en";
            bool captionSeen=false,evaded=false;
            float resume=0,nextThrow=0;
            bool bunker=WorldFactories.BaseRegion(root.Prepared.Level)=="bunker";
            bool flying=mtn || ministry || drone || commander || bunker;
            string tag=bunker?"Bunker":drone?"Drone":commander?"ColdSight":ministry?"Ministry":mtn?"Mtn":legion?"Legion":ultra?"Ultra":"Rescue";
            deadline=Time.unscaledTime+(flying?480:ultra?300:180);
            evidence.stage=tag+"-battle";
            float peakShield=0;
            bool absorbed=false,returnedFire=false;
            var combat=runtime.Combat;
            var saved=runtime.CommandSource;
            var shots=new Dictionary<string,string>();
            var landed=new HashSet<string>();
            int own=0,hits=0;
            bool firstPhase=false,secondPhase=false,recovering=false;
            float restored=0;
            void Shot(AttackEvent shot)
            {
                if(shot.attacker==id && (!ministry || shot.weapon==NecromancerCombat.Bolt) &&
                    (!mtn || AlicornCombat.Spell(shot.weapon)) && (!legion || shot.weapon==OriginalWeaponIds.Runtime("zebr",1)))
                {
                    if(legion && !returnedFire)Debug.Log($"LegionFire PASS {shot.weapon} {shot.id}");
                    returnedFire=true;
                }
                if(shot.weapon==weapon && session.World.Find(shot.attacker) is {player:true} &&
                    shots.TryAdd(shot.id,shot.attacker) && shot.attacker==session.LocalActor.id)own++;
            }
            void Hit(DamageResult result)
            {
                if(result.actor==session.LocalActor.id)restored+=RestoreTestShooter(session.LocalActor);
                if(result.actor!=id || !shots.TryGetValue(result.attack,out var shooter))return;
                hits++;
                if(landed.Add(shooter))Debug.Log($"{tag}Hit PASS {shooter} {result.attack}");
            }
            void Cue(string message)=>Debug.Log("UltraCue "+message);
            using var traffic=ultra && !host?new UltraTraffic(session,weapon):null;
            bool confirmedDown=false;
            void Confirm(ActorState sample)
            {
                if(sample.id==id)confirmedDown=MachineDestruction.Pending(sample);
            }
            if(ultra)
            {
                runtime.UltraSignals.Played+=Cue;
                session.UltraStateConfirmed+=Confirm;
            }
            var hull=Anatomy.Movement(session.LocalActor);
            session.AttackReceived+=Shot;
            combat.DamageApplied+=Hit;
            try
            {
                if(commander)GameLocalization.Apply(testLanguage);
                // Two rifles can kill Butch before Release. Let him complete a cycle first.
                bool waitReload=ultra && System.IO.File.Exists(runtime.Options.Report+".ultra-reload");
                bool placed=false,ready=flying || ultra && !waitReload;
                if(!ready)evidence.stage=ultra?"ultra-reload":legion?"legion-return-fire":"rescue-release";
                runtime.CommandSource=()=>
                {
                    if(!placed || !ready || session.World.Find(id) is not {down:false} boss || combat.Reload.Active)return default;
                    if(commander && (!captionSeen || Time.unscaledTime<resume))return default;
                    if(commander && !evaded)
                    {
                        if(!host || Time.unscaledTime<nextThrow)return default;
                        nextThrow=Time.unscaledTime+2.5f;
                        return new PlayerCommand {hasAim=true,aim=boss.Position+Vector2.up*.6f,grenade=true,sprint=true};
                    }
                    var actor=session.LocalActor;
                    var magazine=WeaponAmmunition.Magazine(actor,weapon);
                    bool reload=magazine.rounds==0 || magazine.jammed;
                    bool steady=actor.weaponRecoil==null || Mathf.Abs(actor.weaponRecoil.angleDegrees)<2;
                    if(mtn && boss.creature?.alicorn?.Vanished==true || ministry && NecromancerCombat.Recovering(boss))return default;
                    return new PlayerCommand{hasAim=true,aim=CampaignGunneryProbe.Aim(boss),fire=!reload && steady,reload=reload,
                        jump=flying && !actor.flightActive};
                };
                float next=0;
                string lastOwner=null;
                bool waitingForSpace=false;
                while(true)
                {
                    var target=session.World.Find(id);
                    if(commander && !captionSeen && target.perception.speech.cue==(byte)SpeechCue.Attack &&
                        runtime.Captions.Shown(id) is string text)
                    {
                        var stamp=target.perception.speech;
                        string key=stamp.Key("ranger",testLanguage);
                        Require(GameLocalization.CurrentLanguage==testLanguage && key!=null &&
                            text==OpponentSpeech.Format(GameLocalization.Original(key),"ranger3",session.LocalActor.character),
                            "Не совпала боевая реплика Колдсайта у "+session.LocalActor.id);
                        Debug.Log($"ColdSpeech PASS key={key} token={stamp.variation} at={stamp.at:R} player={session.LocalActor.id} language={testLanguage} text={text}");
                        captionSeen=true;
                        resume=Time.unscaledTime+1f;
                    }
                    if(commander && captionSeen && !evaded)
                    {
                        var escape=target.perception.escape;
                        if(escape.Active(session.LevelTime.ReadLocal(target.level)))
                        {
                            Debug.Log($"ColdEscape PASS player={session.LocalActor.id} direction={escape.direction} until={escape.until:R} owner={target.owner}");
                            evaded=true;
                        }
                        else Require(Time.unscaledTime<resume+31,"Колдсайт не отреагировал на гранаты.");
                    }
                    // A guest may predict a lethal hit just as the host moves
                    // ownership. Keep shooting if the new owner is still alive.
                    if(target.down && (!ultra || host || target.owner!=session.LocalOwner || confirmedDown))break;
                    if(ministry)
                    {
                        if(NecromancerCombat.Recovering(target))
                        {
                            Require(firstPhase && !secondPhase && !MinistryHasDrops(session.World),
                                "Добыча или неверная фаза во время возрождения Мчави.");
                            if(!recovering)Debug.Log($"MinistryRise PASS hp={target.health} ticks={target.creature.necromancer.ticks} owner={target.owner}");
                            recovering=true;
                        }
                        else if(target.creature?.secondPhase==true)secondPhase=true;
                        else if(target.health<target.factoryEnemy.maxHealth)firstPhase=true;
                    }
                    if(mtn)
                    {
                        if(target.creature?.secondPhase==true)
                        {
                            if(!secondPhase)
                            {
                                Require(firstPhase && target.health>0 && !MtnHasDrops(session.World),"Неверное снятие щита МТН");
                                Debug.Log($"MtnShield PASS hp={target.health} owner={target.owner}");
                                secondPhase=true;
                            }
                        }
                        else if(target.health<target.factoryEnemy.maxHealth)firstPhase=true;
                        if(AlicornGrip.Holding(session.LocalActor) || target.creature?.alicorn?.Vanished==true)
                        {
                            yield return null;
                            continue;
                        }
                    }
                    if(ultra && target.owner!=lastOwner)
                    {
                        Debug.Log($"UltraOwner {lastOwner} -> {target.owner}, generation={target.generation}, health={target.health}, phase={target.creature?.ultra?.phase}, volley={target.creature?.ultra?.volley}, target={target.target}");
                        lastOwner=target.owner;
                    }
                    if(ultra && target.creature?.ultra is {boosted:true} shield)
                    {
                        Require(target.weapon==UltraCombat.BoostedGun,"Не сменилась пушка при усилении Ультра-стража.");
                        peakShield=Mathf.Max(peakShield,shield.shield);
                        absorbed|=shield.shield<peakShield;
                    }
                    if(waitReload && !ready && target.attackBusy && target.npcWeaponAction?.kind==NpcWeaponActions.Reload)
                    {
                        ready=true;
                        evidence.stage="Ultra-battle";
                    }
                    if(legion && !ready && returnedFire)
                    {
                        ready=true;
                        evidence.stage="legion-fire";
                    }
                    if(!flying && !legion && !ultra && !ready && session.World.Find(id+":reinforcement:0")?.actorType=="vortex")
                    {
                        ready=true;
                        evidence.stage="rescue-battle";
                        Debug.Log($"Буч выпустил вертушку до открытия огня, здоровье {target.health}, владелец {target.owner}.");
                    }
                    float distance=Vector2.Distance(target.Position,session.LocalActor.Position);
                    bool relocate=flying?distance is <2 or >4.2f || Mathf.Abs(target.y-session.LocalActor.y)>1.3f:
                        distance>7 || !ready && distance<4.5f;
                    if(!placed || Time.unscaledTime>=next && relocate)
                    {
                        next=Time.unscaledTime+(ready && !flying?1:.25f);
                        if(RiflePosition(root.Prepared.Physics,hull,target,out var point,host?1:-1,!ready))
                        {
                            PlacePairPlayer(point);
                            placed=true;
                            waitingForSpace=false;
                        }
                        else
                        {
                            Require(flying && placed,$"Нет позиции для начала боя с {id} в {target.Position}.");
                            if(!waitingForSpace)Debug.LogWarning($"Парная проверка {id} в {target.Position}. Нет свободной точки рядом, стрелок остаётся в {session.LocalActor.Position}.");
                            waitingForSpace=true;
                        }
                    }
                    yield return null;
                }
                if(commander)Require(captionSeen && evaded,"Нет реплики или реакции Колдсайта на гранату.");
                Require(own>0 && !session.LocalActor.down,"Стрелок выбыл или не стрелял "+session.LocalActor.id);
                if(ministry)Require(recovering && secondPhase && returnedFire,"Пропущено возрождение или ответный огонь Мчави.");
                if(mtn)Require(secondPhase && returnedFire,"Пропущена фаза или ответное заклинание аликорна.");
                Require(ready,ultra?"Босс не начал перезарядку.":legion?"Центурион не открыл огонь.":"Буч погиб до выпуска вертушки.");
                if(ultra)
                {
                    Require(peakShield>0 && absorbed && returnedFire,
                        $"Ультра-страж, щит {peakShield}, расход {absorbed}, ответный огонь {returnedFire}");
                    Debug.Log($"UltraShield PASS peak={peakShield}, absorbed={absorbed}, returnedFire={returnedFire}");
                }
                Debug.Log($"{tag}Battle PASS {session.LocalActor.id} shots={own}, hitsAtOwner={hits}, restored={restored:F1}");
            }
            finally
            {
                runtime.CommandSource=saved;
                combat.DamageApplied-=Hit;
                session.AttackReceived-=Shot;
                if(commander)GameLocalization.Apply(savedLanguage);
                if(ultra)
                {
                    session.UltraStateConfirmed-=Confirm;
                    runtime.UltraSignals.Played-=Cue;
                }
            }
        }
    }
}
