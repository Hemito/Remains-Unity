using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        bool WorkshopPairProbe=>AutoHandoff && File.Exists(runtime.Options.Report+".workshop-pair");
        internal static readonly string[] WorkshopGuards={"pNkBKDQDnl3AZqWB","DpHcOovj6a3uXTg0","nJlSFD4AWttlVu0U","lbrEDnoTOG84L8J7"};
        const string ShaftId="workshop:0,2:";
        static readonly string[] ShaftDoors={"plat1m","plat2m","plat3m","plat4","plat5"};

        // The editor walk checks the budget and shopping. Start the network fight equipped.
        static void EquipWorkshop(ActorState player)
        {
            var profile=player.progression;
            profile.AwardExperience(checked((int)CharacterProgression.ExperienceForNextLevel(10)));
            for(int i=0;i<14;i++)
                Require(ProgressionCatalog.Original.IncreaseSkill(profile,"energy",true),"Подготовка энергетического оружия.");
            var gun=WeaponCatalog.Get(OriginalWeaponIds.Runtime("pulser",0));
            var item=SharedInventory.Create(gun.id,1);
            item.weaponState=new WeaponItemState{rounds=gun.magazineSize,conditionFraction=1};
            InventoryStacks.Add(player,item);
            InventoryStacks.Add(player,SharedInventory.Create(gun.ammo,gun.magazineSize*8));
        }

        static bool ShaftCleared(WorldState world)=>WorkshopGuards.All(key=>
            world.Find(ShaftId+key) is {down:true,health:<=0}) &&
            ShaftDoors.All(key=>world.FindDoor(ShaftId+key) is {open:true,Blocks:false});

        IEnumerator WorkshopTogether(bool host)
        {
            deadline=Time.unscaledTime+175;
            evidence.stage="workshop-map";
            var session=runtime.Session;
            string weapon=OriginalWeaponIds.Runtime("pulser",0);
            yield return PrepareRiflePair(host,"workshop",weapon);
            var room=FactoryContentSources.Require(session.World,"workshop").GetComponent<FactoryLevelRoot>();
            Require(WorkshopGuards.All(key=>session.World.Find(ShaftId+key) is {down:false,health:>0}) &&
                ShaftDoors.All(key=>session.World.FindDoor(ShaftId+key).Blocks),"Шахта открыта до боя.");
            evidence.stage="workshop-briefing";
            if(!host)
            {
                var zone=room.Objects.Single(o=>o.Source.Params.TryGetValue("scr",out string key) && key=="workshopIn");
                PlacePairPlayer(Approach(room,zone,session.LocalActor));
                yield return ReadPairLines("dialHelpCamp1","WorkshopRead");
                yield return ReadPairLines("dialHelpCamp2","WorkshopRead");
            }
            yield return Until(()=>session.World.campaign.conversations.Contains("dialHelpCamp2") && !runtime.Hud.Dialogue.IsOpen);
            yield return WithFortHealing(FightWorkshop(host,weapon));
            Require(!session.World.campaign.Done(CampaignAllies.Camp,2),"Зачёт до использования терминала.");
            Debug.Log("WorkshopBeforeTransfer PASS "+session.LocalActor.id);
        }

        IEnumerator FightWorkshop(bool host,string weapon)
        {
            var session=runtime.Session;
            var combat=runtime.Combat;
            var saved=runtime.CommandSource;
            int cost=WeaponCatalog.Get(weapon).ammoPerShot;
            var shots=new Dictionary<string,string>();
            var shooters=new HashSet<string>();
            int own=0;
            bool fired=false,launched=false,rammed=false;
            string target=null;
            void Shot(AttackEvent attack)
            {
                if(WorkshopGuards.Any(key=>ShaftId+key==attack.attacker))
                {
                    if(attack.weapon==SentinelAttack.Rocket)
                    {
                        launched=true;
                        Debug.Log($"WorkshopRocket PASS {attack.attacker} {attack.id}");
                    }
                    else if(NpcNaturalAttack.IsNatural(attack))
                    {
                        rammed=true;
                        Debug.Log($"WorkshopRam PASS {attack.attacker} {attack.naturalAttackTarget} {attack.id}");
                    }
                    else if(!fired && attack.weapon==session.World.Find(attack.attacker).weapon)
                    {
                        fired=true;
                        Debug.Log($"WorkshopDefense PASS {attack.attacker} {attack.weapon}");
                    }
                }
                if(attack.weapon==weapon && shots.TryAdd(attack.id,attack.attacker) && attack.attacker==session.LocalActor.id)own++;
            }
            void Hit(DamageResult damage)
            {
                if(damage.amount>0 && WorkshopGuards.Any(key=>ShaftId+key==damage.actor) && shots.TryGetValue(damage.attack,out string shooter) &&
                    shooters.Add(shooter))Debug.Log($"WorkshopHit PASS {shooter} {damage.actor} {damage.attack}");
            }
            session.AttackReceived+=Shot;
            combat.DamageApplied+=Hit;
            try
            {
                evidence.stage="workshop-deck";
                var room=FactoryContentSources.Require(session.World,"workshop").GetComponent<FactoryLevelRoot>().Prepared.Physics;
                PlacePairPlayer(new Vector2(host?24.97f:25.85f,.8f));
                yield return Until(()=>session.World.actors.Count(p=>p.player && p.connected && p.level=="workshop" &&
                    p.x>23 && p.x<27 && p.y<2)==2);
                runtime.CommandSource=()=>
                {
                    if(target==null || session.World.Find(target) is not {down:false} guard || combat.Reload.Active)return default;
                    var magazine=WeaponAmmunition.Magazine(session.LocalActor,weapon);
                    bool reload=magazine.rounds<cost || magazine.jammed;
                    return new PlayerCommand{hasAim=true,aim=CampaignGunneryProbe.Aim(guard),fire=!reload,reload=reload};
                };
                for(int i=0;i<WorkshopGuards.Length;i++)
                {
                    target=ShaftId+WorkshopGuards[i];
                    evidence.stage="workshop-guard-"+i;
                    float until=Time.unscaledTime+35,next=0;
                    while(!session.World.Find(target).down || session.World.FindDoor(ShaftId+ShaftDoors[i]).Blocks)
                    {
                        if(Time.unscaledTime>=next)
                        {
                            var guard=session.World.Find(target);
                            var policy=new NpcPerception(ActorTypes.Get(guard.actorType).perception);
                            bool sees=policy.CanSee(guard,session.LocalActor,(a,b)=>RoomVisibility.Clear(room,a,b));
                            Debug.Log($"WorkshopCombat {target} {guard.Position} hp={guard.health} target={guard.target} candidate={guard.perception.candidate} cd={guard.attackCooldown} owned={guard.owner==session.LocalOwner} sees={sees} paused={session.Pause.IsPaused(guard.level)} player={session.LocalActor.Position} shots={own}");
                            next=Time.unscaledTime+5;
                        }
                        Require(Time.unscaledTime<until,$"{target} здоровье {session.World.Find(target).health}, {ShaftDoors[i]}, выстрелов {own}, позиция {session.LocalActor.Position}.");
                        yield return null;
                    }
                    Debug.Log($"WorkshopGate PASS {target} {ShaftDoors[i]} shots={own}");
                }
                yield return Until(()=>ShaftCleared(session.World));
                Require(fired && launched && rammed,$"Стражи. Оружие {fired}, ракеты {launched}, удар {rammed}.");
                Require(own>0 && !session.LocalActor.down,"Стрелок выбыл или не стрелял.");
                if(!host)Capture("workshop-shaft");
            }
            finally
            {
                runtime.CommandSource=saved;
                combat.DamageApplied-=Hit;
                session.AttackReceived-=Shot;
            }
        }

        IEnumerator FinishWorkshop()
        {
            deadline=Time.unscaledTime+130;
            evidence.stage="workshop-successor";
            var session=runtime.Session;
            foreach(var world in new[]{session.Lobby.Startup.Selected.CreateLiveWorld(),session.ServerWorld,session.World})
                Require(ShaftCleared(world) && world.campaign.conversations.Contains("dialHelpCamp2") &&
                    !world.campaign.Done(CampaignAllies.Camp,2),"После передачи изменилось состояние цеха.");

            var room=FactoryContentSources.Require(session.ServerWorld,"workshop").GetComponent<FactoryLevelRoot>();
            var point=room.Objects.Single(o=>o.Source.Params.TryGetValue("scr",out var key) && key=="helpCampOk");
            var terminal=FactoryContentSources.Security(session.ServerWorld,"workshop").Panel(point.Id);
            Require(terminal?.Dialogue=="dialHelpCamp3","Нет диалога терминала цеха.");
            PlacePairPlayer(Approach(room,point,session.LocalActor));
            evidence.stage="workshop-terminal";
            yield return Until(()=>terminal.Available(session.ServerWorld,session.ServerWorld.Find(session.LocalActor.id),
                session.CurrentServerInteractionRoom("workshop")));
            double hold=terminal.HoldSeconds(session.LocalActor);
            if(hold>0)yield return new WaitForSecondsRealtime((float)hold);
            session.RequestPanel(point.Id,hold);
            yield return ReadPairLines("dialHelpCamp3","WorkshopRead");
            yield return Until(()=>session.World.campaign.Done(CampaignAllies.Camp,2) && !runtime.Hud.Dialogue.IsOpen);
            var exit=session.Travel.Points("workshop").Where(p=>p.requiresOverlap && p.destination=="hub")
                .OrderBy(p=>p.Distance(session.LocalActor)).First();
            yield return CrossLegion(exit.id,"hub");
            evidence.stage="workshop-armourer";
            var oak=CampResidents.Load(session.ServerWorld).Panels.Single(p=>p.Dialogue==CampDialogue.Armourer);
            PlacePairPlayer(new Vector2(oak.area.center.x,oak.area.yMin));
            yield return Until(()=>oak.Available(session.ServerWorld,session.ServerWorld.Find(session.LocalActor.id),
                session.CurrentServerInteractionRoom("hub")));
            long caps=HubTrade.Caps(session.LocalActor);
            session.RequestPanel(oak.id,0);
            yield return ReadPairLines("vendor_armor_help2","WorkshopRead");
            yield return Until(()=>HubTrade.Caps(session.LocalActor)==caps+10000);
            var state=session.ServerWorld.campaign;
            Require(state.completed.Contains(CampaignAllies.Camp) && state.Done(CampaignAllies.Community,1) &&
                ShaftCleared(session.ServerWorld),"Сдача задания Оуку.");
            Debug.Log($"WorkshopRestore PASS {session.ServerWorld.worldId} caps={caps}->{HubTrade.Caps(session.LocalActor)}");
        }
    }
}
