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
                foreach(var player in world.actors.Where(p=>p.player && p.connected))
                {
                    GiveChiefLoadout(player,level==CampaignSearch.SharpLevel);
                    player.revision++;
                    WorldChanges.Mark(world,player);
                }
                FactoryPreparation.CreateRegion(world,level);
                session.CommitWorld();
            }
            yield return Until(()=>session.World.campaign.Done("storyStable",1) &&
                session.LocalActor.inventory.Any(i=>i.definition==rifle));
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
            else if(sourceId==CampaignProgress.CogitatorSafe)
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
                InventoryJournal.Count(session.LocalActor,definition)==1);
            Debug.Log($"PairClaim PASS {sourceId} {definition} {transaction}");
        }

        IEnumerator FightRiflePair(FactoryLevelRoot root,string weapon,bool host,string id)
        {
            bool ultra=id==CampaignKeys.Ultra;
            string tag=ultra?"Ultra":"Rescue";
            deadline=Time.unscaledTime+(ultra?300:180);
            evidence.stage=tag+"-battle";
            var session=runtime.Session;
            float peakShield=0;
            bool absorbed=false,returnedFire=false;
            var combat=runtime.Combat;
            var saved=runtime.CommandSource;
            var shots=new Dictionary<string,string>();
            var landed=new HashSet<string>();
            int own=0,hits=0;
            float restored=0;
            void Shot(AttackEvent shot)
            {
                if(shot.attacker==id)returnedFire=true;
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
            var hull=Anatomy.Movement(session.LocalActor);
            session.AttackReceived+=Shot;
            combat.DamageApplied+=Hit;
            try
            {
                // Two rifles can kill Butch before Release. Let him complete a cycle first.
                bool placed=false,ready=ultra;
                if(!ready)evidence.stage="rescue-release";
                runtime.CommandSource=()=>
                {
                    if(!placed || !ready || session.World.Find(id) is not {down:false} boss || combat.Reload.Active)return default;
                    var actor=session.LocalActor;
                    var magazine=WeaponAmmunition.Magazine(actor,weapon);
                    bool reload=magazine.rounds==0 || magazine.jammed;
                    bool steady=actor.weaponRecoil==null || Mathf.Abs(actor.weaponRecoil.angleDegrees)<2;
                    return new PlayerCommand{hasAim=true,aim=CampaignGunneryProbe.Aim(boss),fire=!reload && steady,reload=reload};
                };
                float next=0;
                while(!session.World.Find(id).down)
                {
                    var target=session.World.Find(id);
                    if(ultra && target.creature?.ultra is {boosted:true} shield)
                    {
                        Require(target.weapon==UltraCombat.BoostedGun,"Не сменилась пушка при усилении Ультра-стража.");
                        peakShield=Mathf.Max(peakShield,shield.shield);
                        absorbed|=shield.shield<peakShield;
                    }
                    if(!ready && session.World.Find(id+":reinforcement:0")?.actorType=="vortex")
                    {
                        ready=true;
                        evidence.stage="rescue-battle";
                        Debug.Log($"Буч выпустил вертушку до открытия огня, здоровье {target.health}, владелец {target.owner}.");
                    }
                    float distance=Vector2.Distance(target.Position,session.LocalActor.Position);
                    if(!placed || Time.unscaledTime>=next && (distance>7 || !ready && distance<4.5f))
                    {
                        Require(RiflePosition(root.Prepared.Physics,hull,target,out var point,host?1:-1,!ready),
                            "Нет позиции для боя с "+id);
                        PlacePairPlayer(point);
                        placed=true;
                        next=Time.unscaledTime+(ready?1:.25f);
                    }
                    yield return null;
                }
                Require(own>0 && !session.LocalActor.down,"Стрелок выбыл или не стрелял "+session.LocalActor.id);
                Require(ready,"Буч погиб до выпуска вертушки.");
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
            }
        }
    }
}
