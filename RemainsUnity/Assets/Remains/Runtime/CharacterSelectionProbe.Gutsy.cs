using System;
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
        // Only the travel prerequisite, position and health of the player are assisted.
        private IEnumerator ObserveDefender(Action<Vector2> place)
        {
            const string level="workshop",plasma="weapon:roboplasma2:grade:0";
            var session=runtime.Session;
            var player=session.LocalActor;
            var guards=session.World.actors.Where(a=>a.level==level && a.actorType==GutsyAttack.Defender).OrderBy(a=>a.x).ToArray();
            Require(guards.Length==2,"Нет пары Защитников в цехе.");
            var layout=FactoryContentSources.Require(session.ServerWorld,level).GetComponent<FactoryLevelRoot>().Prepared.Physics;
            var hull=Anatomy.Movement(player);
            Vector2? Station(ActorState guard,bool far)
            {
                foreach(int side in new[]{-1,1})
                for(int i=0;i<8;i++)
                {
                    float x=guard.x+side*(far?7+i*.4f:3.5f-i*.2f);
                    foreach(var floor in RoomSurfaces.NearStatic(layout,new Rect(x-.1f,guard.y-2,.2f,4)))
                    {
                        var point=new Vector2(x,floor.y+floor.height);
                        if(Mathf.Abs(point.y-guard.y)>1.5f || !ActorTerrainMotion.IsClear(layout,hull,point) ||
                            !ActorTerrainMotion.SupportedByStaticSurface(layout,hull,point) ||
                            !RoomVisibility.Clear(layout,WeaponPose.RangedAnchor(guard),point+Vector2.up*.7f))continue;
                        return point;
                    }
                }
                return null;
            }

            evidence.stage="workshop-sight";
            Debug.Log("Workshop guards "+string.Join(", ",guards.Select(g=>g.id+" "+g.Position)));
            var target=guards.FirstOrDefault(g=>Station(g,true)!=null && Station(g,false)!=null);
            Require(target!=null,"Нет открытой линии огня на обеих дистанциях.");
            string id=target.id;
            var shots=new Dictionary<string,string>();
            int plasmaHits=0,flameHits=0;
            float plasmaLoss=0,flameLoss=0;
            void Shot(AttackEvent attack)
            {
                if(attack.attacker==id && attack.weapon is plasma or GutsyAttack.Flame)
                    shots[attack.id]=attack.weapon;
            }
            void Hit(DamageResult result)
            {
                if(result.actor!=player.id || session.LocalActor is not {} local)return;
                RestoreTestShooter(local);
                if(result.amount<=0 || !shots.TryGetValue(result.attack,out string gun))return;
                if(gun==plasma){plasmaHits++;plasmaLoss+=result.amount;}
                else {flameHits++;flameLoss+=result.amount;}
            }
            // PrototypeRuntime enables simulation in the campaign fixture only with an input source.
            var input=runtime.CommandSource;
            runtime.CommandSource=()=>default;
            session.AttackReceived+=Shot;
            runtime.Combat.DamageApplied+=Hit;
            try
            {
                foreach(bool far in new[]{true,false})
                {
                    evidence.stage=far?"workshop-plasma":"workshop-flame";
                    target=session.World.Find(id);
                    var point=Station(target,far);
                    Require(point.HasValue,"Не найдена позиция "+evidence.stage);
                    place(point.Value);
                    Debug.Log($"Workshop {evidence.stage}, {id} {target.Position} → {point}, уровень {target.factoryEnemy.enemyLevel}");
                    float start=Time.unscaledTime;
                    deadline=start+35;
                    while(Time.unscaledTime-start<25 && (far?plasmaHits<1:flameHits<3))yield return null;
                    target=session.World.Find(id);
                    Debug.Log($"Workshop {evidence.stage} {target.Position} → {session.LocalActor.Position}, " +
                        $"плазма {plasmaHits}/{shots.Values.Count(w=>w==plasma)} ({plasmaLoss}), " +
                        $"огонь {flameHits}/{shots.Values.Count(w=>w==GutsyAttack.Flame)} ({flameLoss}), бак {target.creature?.flameSpent}, цель {target.target}, задержка {target.attackCooldown}");
                    Require(far?plasmaHits>=1:flameHits>=3,"Нет подтверждённых попаданий "+evidence.stage);
                    Capture(evidence.stage);
                }
                runtime.CommandSource=input;
                evidence.stage="workshop-receipt";
                int spent=shots.Values.Count(w=>w==GutsyAttack.Flame);
                Require(spent>0 && spent==target.creature?.flameSpent,"Расход огнемёта не совпадает с выстрелами.");
                yield return Until(()=>session.ServerWorld.Find(id)?.creature?.flameSpent==spent);
                Debug.Log($"Workshop Windows PASS {id} плазма {plasmaLoss}, огонь {flameLoss}, сервер подтвердил {spent}.");
            }
            finally
            {
                runtime.CommandSource=input;
                runtime.Combat.DamageApplied-=Hit;
                session.AttackReceived-=Shot;
            }
            evidence.stage="workshop-load";
            int expected=shots.Values.Count(w=>w==GutsyAttack.Flame);
            var original=session.World.worldId;
            deadline=Time.unscaledTime+70;
            yield return LeaveWorld();
            yield return UiPointerProbe.Click(Rect(menu.Host));
            yield return Until(()=>session.LocalActor!=null && !runtime.Hud.RoomPresentationPending);
            Require(original==session.World.worldId && session.LocalActor.level==level &&
                session.World.Find(id)?.creature?.flameSpent==expected && session.ServerWorld.Find(id)?.creature?.flameSpent==expected,
                "После загрузки потерян расход огнемёта.");
            Debug.Log($"Workshop reload PASS {id}, израсходовано {expected}.");
        }
    }
}
