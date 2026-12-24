using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;

namespace Remains.Runtime
{
    public sealed partial class CharacterSelectionProbe
    {
        string flightTrial;
        bool flightDefeat;

        static void VerifyFlightDefeat(WorldState world)
        {
            var pilots=world.actors.Where(p=>p.player).ToArray();
            Require(pilots.Length==2 && pilots.All(p=>p.level=="hub" && !p.down && p.health==1 &&
                !p.inventory.Any(i=>CampaignArmory.Issued(i.id)) && !CampaignArmory.Issued(p.equippedWeaponItem)) &&
                !InventorySource.BodyBounds(pilots[0]).Overlaps(InventorySource.BodyBounds(pilots[1])) &&
                world.campaign.boarding==null && !world.campaign.conversations.Contains(ThunderBoarding.Dialogue) &&
                world.Find(CampaignFinal.ShipId) is {down:false,health:>0 and <200000},
                "После поражения потерян урон по кораблю, началась высадка или не вернулись пилоты.");
        }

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
            bool aided=flightTrial==null;
            var sky=room.BoundsAt(local.Position);
            int turns=0,hits=0;
            var circuit=new[]{new Vector2(1,1),new Vector2(-1,1),new Vector2(-1,-1),new Vector2(1,-1)};
            Vector2 Waypoint()=>sky.center+Vector2.Scale(circuit[(turns+(host?0:2))%4],sky.size*.5f-Vector2.one*6);
            float travel=0,received=0;
            var previous=local.Position;
            double clock=0;
            double? survived=null;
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
            void Measure(DamageResult result)
            {
                if(result.actor!=local.id || result.level!=room.id || result.amount<=0)return;
                hits++;
                received+=result.amount;
                Debug.Log($"FlightHit {result.actor} amount={result.amount:F2} hp={session.LocalActor?.health} attack={result.attack}");
            }
            if(aided)Heal(local,true);
            var saved=runtime.CommandSource;
            if(aided)combat.DamageApplied+=Recover;
            else combat.DamageApplied+=Measure;
            combat.NpcDamaged+=Hit;
            try
            {
                File.WriteAllText(DeckSignal(host?"gun1":"gun2"),local.id);
                yield return Until(()=>File.Exists(DeckSignal(host?"gun2":"gun1")));
                float start=Time.unscaledTime,nextLog=start;
                deadline=start+90;
                clock=session.LevelTime.ReadLocal(room.id);
                if(!aided)Require(local.health==PlayerRadiation.HealthLimit(local),"Пилот вылетел раненым "+local.id);
                if(!aided)Debug.Log($"FlightStart {local.id} mode={flightTrial} hp={local.health} max={PlayerRadiation.HealthLimit(local)} mana={local.mana} pos={local.Position}");
                runtime.CommandSource=()=>
                {
                    if(session.LocalActor is not {down:false} player || player.level!=room.id || Ship() is not {down:false} target)return default;
                    bool ready=!combat.Reload.Active;
                    if(flightTrial=="evade" && Vector2.Distance(player.Position,Waypoint())<6)turns++;
                    var move=CampaignGunneryProbe.Steer(player,flightTrial=="evade"?Waypoint():station);
                    return new PlayerCommand{hasAim=true,aim=CampaignGunneryProbe.Aim(target),
                        fire=ready && rounds>0,reload=ready && rounds==0,movement=move,
                        sprint=player.mana>12 && move.sqrMagnitude>.8f,
                        defend=player.shieldCooldown<=0 && player.shieldHealth<=0};
                };
                while(!Ship().down)
                {
                    yield return null;
                    var player=session.LocalActor;
                    if(!aided && player!=null && (player.down || player.level=="hub"))
                    {
                        survived??=session.LevelTime.ReadLocal(room.id)-clock;
                        if(player.level=="hub"){flightDefeat=true;break;}
                        continue;
                    }
                    if(player==null || player.down || player.level!=room.id || player.equippedWeaponItem!=departureWeapon)
                        throw new System.InvalidOperationException($"Пилот выбыл, HP={player?.health}, цель={last}, выстрелов={shots}.");
                    if(aided)Heal(player,true);
                    else
                    {
                        travel+=Vector2.Distance(previous,player.Position);
                        previous=player.Position;
                    }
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
                if(aided)combat.DamageApplied-=Recover;
                else combat.DamageApplied-=Measure;
            }
            if(!aided)
            {
                Require(shots>0 && restored==0 && (!flightDefeat || hits>0),"Нет выстрелов или подтверждённого урона в пробе выживаемости.");
                Debug.Log($"FlightTrial PASS {local.id} mode={flightTrial} defeat={flightDefeat} seconds={survived??session.LevelTime.ReadLocal(room.id)-clock:F2} distance={travel:F1} turns={turns} hits={hits} received={received:F1} shots={shots} restored={restored:F0}");
                if(flightDefeat){deadline=Time.unscaledTime+90;yield break;}
            }
            Require(last==0 && shots>90 && reloads>0,"Нет стрельбы с перезарядкой "+local.id);
            foreach(var pair in damage)
                Debug.Log($"PairHit {pair.Key} damage={pair.Value:F2}");
            Debug.Log($"PairFire PASS {local.id} shots={shots} reloads={reloads} rounds={rounds} restored={restored:F0}");
            deadline=Time.unscaledTime+120;
        }
    }
}
