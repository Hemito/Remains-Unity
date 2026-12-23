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
        const string GarageLevel="garages";
        bool GaragePairProbe=>AutoHandoff && File.Exists(runtime.Options.Report+".garage-pair");

        static bool GarageGuard(ActorState actor)=>actor.level==GarageLevel && !actor.player &&
            (actor.actorType.StartsWith("ranger1-") || actor.actorType.StartsWith("protect1-"));

        static bool GarageCleared(WorldState world)=>world.campaign.completed.Count(id=>id=="storyMeet")==1 &&
            world.campaign.Done("storyMeet",1) && world.campaign.Done("storyMeet",3) && !world.campaign.Done("storyMeet",2) &&
            world.campaign.objectives.ContainsKey("storyMane") && world.actors.Count(a=>GarageGuard(a) && a.down && a.health<=0)==3;

        IEnumerator HostGaragePair()
        {
            deadline=Time.unscaledTime+160;
            evidence.stage="garage-grant";
            var session=runtime.Session;
            var world=session.ServerWorld;
            var guest=world.actors.Single(a=>a.player && a.connected && a.character=="pony-guest");
            // Skip the earlier chapters and supply the test visitor. Use real travel and enemy spawns.
            world.campaign.objectives.Add("storyStable",new(){1,2,3,4});
            world.campaign.completed.Add("storyStable");
            world.campaign.objectives.Add("storyMeet",new());
            GiveChiefLoadout(guest);
            guest.revision++;
            WorldChanges.Mark(world,guest);
            session.CommitWorld();
            evidence.stage="garage-host-dialogue";
            yield return Until(()=>world.campaign.conversations.Contains("meetDial1"));
            evidence.stage="garage-host-result";
            yield return Until(()=>world.campaign.conversations.Contains("meetDial2"));
            Require(GarageCleared(world),"На сервере потеряны противники или результат осмотра спрайт-бота.");
            Debug.Log("GarageHost PASS "+world.worldId);
        }

        IEnumerator GuestGaragePair()
        {
            deadline=Time.unscaledTime+145;
            evidence.stage="garage-map";
            var session=runtime.Session;
            string weapon=OriginalWeaponIds.Runtime("autor",0);
            yield return Until(()=>session.World.campaign.objectives.ContainsKey("storyMeet") &&
                session.LocalActor.inventory.Any(i=>i.definition==weapon));
            var rifle=session.LocalActor.inventory.Single(i=>i.definition==weapon);
            runtime.Hud.EquipWeaponItem(rifle.id);
            yield return Until(()=>session.LocalActor.equippedWeaponItem==rifle.id);
            var map=session.Travel.Find("original:hub:worldMap","hub");
            PlacePairPlayer(map.Arrival);
            yield return new WaitForSecondsRealtime(.4f);
            session.Travel.RequestRegion(map.id,GarageLevel);
            yield return Until(()=>session.LocalActor?.level==GarageLevel && !runtime.Hud.RoomPresentationPending &&
                !session.Travel.Pending && session.World.campaign.Done("storyMeet",1));
            var room=FactoryContentSources.Require(session.World,GarageLevel).GetComponent<FactoryLevelRoot>();
            var zone=room.Objects.Single(p=>p.Source.Code=="slf3WcY3wVcVFLez");
            var wreck=room.Objects.Single(p=>p.Source.Code=="zpSiQPNi4cpbf2Ec");
            var guards=session.World.actors.Where(GarageGuard).OrderBy(a=>a.x).Select(a=>a.id).ToArray();
            Require(guards.Length==3 && !session.World.campaign.conversations.Contains("meetDial1"),"Неверное начало встречи в гаражах.");
            evidence.stage="garage-meeting";
            PlacePairPlayer(Approach(room,zone,session.LocalActor));
            yield return Until(()=>runtime.Hud.Dialogue.Current=="meetDial1");
            Require(runtime.Music.CurrentTrack=="pre_1","При встрече с рейнджерами играет "+runtime.Music.CurrentTrack);
            yield return ReadPairLines("meetDial1","GarageDialogue");
            yield return Until(()=>guards.All(id=>session.World.Find(id).owner==session.LocalOwner));
            yield return FightGaragePair(guards,room,weapon);
            evidence.stage="garage-wreck";
            PlacePairPlayer(Approach(room,wreck,session.LocalActor));
            var panel=FactoryContentSources.Security(session.World,GarageLevel).Panel(wreck.Id);
            Require(panel is {RequiresHold:true,Dialogue:"meetDial2"},"Нет удержания для осмотра обломков.");
            double seconds=panel.HoldSeconds(session.LocalActor);
            yield return new WaitForSecondsRealtime((float)seconds);
            session.RequestPanel(wreck.Id,seconds);
            yield return ReadPairLines("meetDial2","GarageDialogue");
            Require(GarageCleared(session.World),"У гостя потеряны победа или следующее задание.");
            Debug.Log("GarageGuest PASS осмотр обломков и задание на Мэйнхэттен.");
        }

        IEnumerator FightGaragePair(string[] guards,FactoryLevelRoot room,string weapon)
        {
            var session=runtime.Session;
            var shots=new HashSet<string>();
            var hits=new HashSet<string>();
            var fired=new HashSet<string>();
            float restored=0;
            void Shot(AttackEvent attack)
            {
                if(attack.attacker==session.LocalActor.id && attack.weapon==weapon)shots.Add(attack.id);
                if(guards.Contains(attack.attacker) && attack.weapon==session.World.Find(attack.attacker).weapon &&
                    fired.Add(attack.attacker))Debug.Log($"GarageFire {attack.attacker}, {attack.weapon}");
            }
            void Hit(DamageResult result)
            {
                if(result.actor==session.LocalActor.id)restored+=RestoreTestShooter(session.LocalActor);
                if(shots.Contains(result.attack) && guards.Contains(result.actor))hits.Add(result.actor);
            }
            var saved=runtime.CommandSource;
            session.AttackReceived+=Shot;
            runtime.Combat.DamageApplied+=Hit;
            try
            {
                foreach(string id in guards)
                {
                    var guard=session.World.Find(id);
                    evidence.stage="garage-fire-"+guard.actorType;
                    Require(!guard.down,"Погиб до начала перестрелки "+id);
                    var terrain=room.Prepared.Physics;
                    var hull=Anatomy.Movement(session.LocalActor);
                    bool ready=false;
                    float started=Time.unscaledTime,moveAt=0;
                    runtime.CommandSource=()=>
                    {
                        if(!ready || session.World.Find(id) is not {down:false} target || runtime.Combat.Reload.Active)return default;
                        var player=session.LocalActor;
                        var magazine=WeaponAmmunition.Magazine(player,weapon);
                        bool reload=magazine.rounds==0 || magazine.jammed;
                        bool steady=player.weaponRecoil==null || Mathf.Abs(player.weaponRecoil.angleDegrees)<2;
                        return new PlayerCommand{hasAim=true,aim=CampaignGunneryProbe.Aim(target),fire=!reload && steady,reload=reload};
                    };
                    while(!session.World.Find(id).down)
                    {
                        var target=session.World.Find(id);
                        float elapsed=Time.unscaledTime-started;
                        Require(!session.LocalActor.down && elapsed<27 && (elapsed<12 || fired.Contains(id)),
                            $"{id}, цель {target.target}, HP {target.health}, оружие {target.weapon}, позиция {target.Position}, гость {session.LocalActor.Position}, выстрелов гостя {shots.Count}, ответ {fired.Contains(id)}.");
                        if(Time.unscaledTime>=moveAt && (moveAt==0 || Vector2.Distance(target.Position,session.LocalActor.Position)>6))
                        {
                            Require(RiflePosition(terrain,hull,target,out var point),"Нет позиции для стрельбы по "+id);
                            PlacePairPlayer(point);
                            moveAt=Time.unscaledTime+1;
                        }
                        ready=fired.Contains(id);
                        yield return null;
                    }
                    Require(hits.Contains(id),"Нет попаданий из винтовки по "+id);
                }
                Require(restored>0 && fired.Count==3,"Нет ответного урона или выстрела одного из противников.");
                Debug.Log($"GarageFire PASS противников {fired.Count}, выстрелов гостя {shots.Count}, восстановлено {restored:F1} здоровья.");
            }
            finally
            {
                runtime.CommandSource=saved;
                session.AttackReceived-=Shot;
                runtime.Combat.DamageApplied-=Hit;
            }
        }

        void VerifyGaragePair()
        {
            var session=runtime.Session;
            Require(GarageCleared(session.Lobby.Startup.Selected.CreateLiveWorld()) &&
                GarageCleared(session.ServerWorld) && GarageCleared(session.World),"После передачи пропал исход встречи в гаражах.");
            Debug.Log("GarageRestore PASS "+session.World.worldId);
        }
    }
}
