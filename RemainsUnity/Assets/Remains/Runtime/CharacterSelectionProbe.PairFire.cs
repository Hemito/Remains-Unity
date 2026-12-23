using System.Collections;
using System.Collections.Generic;
using System.IO;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        IEnumerator FireTogether(bool host)
        {
            evidence.stage="boarding-fire";
            var session=runtime.Session;
            var combat=runtime.Combat;
            const string id=CampaignFinal.ShipId;
            ActorState Ship()=>session.World.Find(id);
            var room=runtime.Geometry.Get(ThunderBoarding.Level);
            var local=session.LocalActor;
            Require(DeparturePairProbe && boardingMode=="fire" && local.owner==session.LocalOwner &&
                CampaignSuit.Active(local) && Ship().health==200000,"Неверное начало парного боя.");
            var station=CampaignGunneryProbe.Station(room,local,Ship(),session.World.actors).position+
                Vector2.right*(host?-3:3);
            Require(room.IsOpenSkyAt(station),"Позиция вне неба "+station);
            float restored=0,last=Ship().health,confirmed=last;
            int shots=0,reloads=0,rounds=WeaponAmmunition.Magazine(local,local.weapon).rounds;
            var damage=new Dictionary<string,float>();
            void Hit(ActorState victim,AttackEvent attack)
            {
                if(victim.id!=id)return;
                float loss=confirmed-victim.health;
                confirmed=victim.health;
                if(loss<=0 || !attack.sourcePlayer)return;
                damage.TryGetValue(attack.attacker,out float total);
                damage[attack.attacker]=total+loss;
            }
            void Heal(ActorState pilot,bool publish)
            {
                if(pilot.down || !CampaignSuit.Active(pilot))return;
                float limit=PlayerRadiation.HealthLimit(pilot);
                if(pilot.health>=limit)return;
                restored+=limit-pilot.health;
                pilot.health=limit;
                if(publish){pilot.revision++;session.PublishActor(pilot);}
            }
            void Recover(DamageResult result)
            {
                if(session.LocalActor is {} player && result.actor==player.id)Heal(player,false);
            }
            Heal(local,true);
            var saved=runtime.CommandSource;
            combat.DamageApplied+=Recover;
            combat.NpcDamaged+=Hit;
            try
            {
                File.WriteAllText(DeckSignal(host?"gun1":"gun2"),local.id);
                yield return Until(()=>File.Exists(DeckSignal(host?"gun2":"gun1")));
                float start=Time.unscaledTime,nextLog=start;
                deadline=start+90;
                runtime.CommandSource=()=>
                {
                    if(session.LocalActor is not {} player || Ship() is not {down:false} target)return default;
                    bool ready=!combat.Reload.Active;
                    var move=CampaignGunneryProbe.Steer(player,station);
                    return new PlayerCommand{hasAim=true,aim=CampaignGunneryProbe.Aim(target),
                        fire=ready && rounds>0,reload=ready && rounds==0,movement=move,
                        sprint=player.mana>12 && move.sqrMagnitude>.8f,
                        defend=player.shieldCooldown<=0 && player.shieldHealth<=0};
                };
                while(!Ship().down)
                {
                    yield return null;
                    var player=session.LocalActor;
                    if(player==null || player.down || player.level!=room.id || player.equippedWeaponItem!=departureWeapon)
                        throw new System.InvalidOperationException($"Пилот выбыл, HP={player?.health}, цель={last}, выстрелов={shots}.");
                    Heal(player,true);
                    int left=WeaponAmmunition.Magazine(player,player.weapon).rounds;
                    if(left>rounds)reloads++;
                    else shots+=rounds-left;
                    rounds=left;
                    float now=Time.unscaledTime;
                    if(Ship().health<last){last=Ship().health;deadline=now+60;}
                    if(now>=nextLog)
                    {
                        Debug.Log($"PairFire progress {player.id} hp={last} shots={shots} reloads={reloads} pos={player.Position} seconds={now-start:F1}");
                        nextLog=now+20;
                    }
                    if(shots>8000 || now-start>1600 || now>deadline-1 || shots==0 && now-start>15)
                        throw new System.InvalidOperationException($"Бой остановился, цель={last}, выстрелов={shots}, позиция={player.Position}.");
                }
            }
            finally
            {
                runtime.CommandSource=saved;
                combat.NpcDamaged-=Hit;
                combat.DamageApplied-=Recover;
            }
            Require(last==0 && shots>90 && reloads>0,"Нет стрельбы с перезарядкой "+local.id);
            foreach(var pair in damage)
                Debug.Log($"PairHit {pair.Key} damage={pair.Value:F2}");
            Debug.Log($"PairFire PASS {local.id} shots={shots} reloads={reloads} rounds={rounds} restored={restored:F0}");
            deadline=Time.unscaledTime+120;
        }
    }
}
