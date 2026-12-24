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
        bool MinePairProbe=>AutoHandoff && Application.isBatchMode && !string.IsNullOrEmpty(runtime.Options.SaveDirectory)
            && File.Exists(runtime.Options.Report+".mine-pair");
        const string MineId="hub:probe-mine",CoveredId="hub:probe-covered",GunnerId="hub:probe-sniper";
        static readonly Vector2 CarrierPoint=new(8.2f,10.4f),FirstPoint=new(14.1f,8.1f),LastPoint=new(16.1f,8.9f);
        int mineRounds;

        // Both ponies stay behind the partition upstairs. The mine passes through the lower opening.
        // Leave the mine unarmed for the duration so its random telekinesis fuse cannot pass the test.
        IEnumerator HeldMineTogether(bool host)
        {
            deadline=Time.unscaledTime+80;
            evidence.stage="mine-position";
            var session=runtime.Session;
            var saved=runtime.CommandSource;
            ActorState Carrier()=>session.World.actors.Single(a=>a.player && a.character=="pony-guest");
            ActorState Gunner()=>session.World.Find(GunnerId);
            MineState Mine()=>session.World.FindMine(MineId);
            var shots=new HashSet<string>();
            string hit=null;
            Vector2? blast=null;
            void Shot(AttackEvent attack)
            {
                if(attack.attacker==GunnerId && shots.Add(attack.id))
                    Debug.Log($"MineShot {attack.id} from={attack.Origin} to={attack.End}");
                if(attack.id==MineId)blast=attack.Origin;
            }
            void Damage(MineState mine,AttackEvent attack)
            {
                if(mine.id!=MineId || attack.attacker!=GunnerId)return;
                Debug.Log($"MineDamage {attack.id} remaining={mine.damageHealth} at={LevitatedObjects.Center(mine)}");
                if(mine.damageHealth==0)hit=attack.id;
            }
            bool Near(Vector2 point)=>Mine() is {} mine && mine.holder==Carrier().id &&
                Vector2.Distance(LevitatedObjects.Center(mine),point)<.07f;
            session.AttackReceived+=Shot;
            if(host)session.Hazards.MineDamaged+=Damage;
            try
            {
                runtime.CommandSource=()=>default;
                PlacePairPlayer(host?new Vector2(9.55f,10.4f):CarrierPoint);
                if(host)
                {
                    yield return Until(()=>Vector2.Distance(Carrier().Position,CarrierPoint)<.2f);
                    var mine=new MineState {id=MineId,definition="hmine",x=6.4f,y=7.2f,level="hub",
                        author=Carrier().id,side=MineRules.PlayerSide,arming=100};
                    MineRules.Validate(mine);
                    session.ServerWorld.mines.Add(mine);
                    WorldChanges.Mark(session.ServerWorld,mine);
                    var covered=new MineState {id=CoveredId,definition=mine.definition,x=12.1f,y=CarrierPoint.y,
                        level=mine.level,author=mine.author,side=mine.side,arming=mine.arming};
                    MineRules.Validate(covered);
                    session.ServerWorld.mines.Add(covered);
                    WorldChanges.Mark(session.ServerWorld,covered);
                    session.CommitWorld();
                }
                evidence.stage="mine-grab";
                yield return Until(()=>Mine()!=null && session.World.FindMine(CoveredId)!=null);
                if(!host)yield return CheckCoveredMine();
                var held=Mine();
                var aim=LevitatedObjects.Center(held);
                Debug.Log($"MineGrab start={aim} carrier={Carrier().Position} local={session.LocalActor.Position}");
                if(!host)
                {
                    var body=MineRules.TelekinesisBody(held,MineRules.Profile(held));
                    string reason=TelekinesisGrab.Rejection(session.Rules.Telekinesis,session.LocalActor,body,runtime.Geometry.Get);
                    Require(reason==null,"Захват мины отклонён. "+reason);
                    runtime.CommandSource=()=>new PlayerCommand {hasAim=true,aim=aim,telekinesis=true};
                }
                yield return Until(()=>Mine()?.holder==Carrier().id);
                Debug.Log($"MineGrab confirmed holder={Mine().holder}");
                evidence.stage="mine-move";
                aim=FirstPoint;
                float last=Time.unscaledTime;
                yield return Until(()=>
                {
                    if(Time.unscaledTime-last>2)
                    {
                        last=Time.unscaledTime;
                        Debug.Log($"MineMoving at={Mine()?.Position} carrier={Carrier().Position} holding={Mine()?.holder}");
                    }
                    return Near(FirstPoint);
                });
                Require(session.World.FindMine(CoveredId).holder==null,"Захвачена мина за стеной.");
                Debug.Log($"MineFirst PASS center={LevitatedObjects.Center(Mine())} holder={Carrier().id}");
                if(host)
                {
                    var marker=new TrainingPlacement {id="probe-sniper",type="raider7-winchester",x=25.8f,y=7.2f,facing=-1};
                    var shooter=CreatureCatalog.Load().Require(marker.type).spawn.Create(marker,"hub");
                    shooter.orders=NpcOrders.Sniper|NpcOrders.KeepWeapon|NpcOrders.IgnoreFootsteps;
                    shooter.owner=session.LocalOwner;
                    var item=SharedInventory.Create(shooter.weapon,1);
                    item.weaponState=new WeaponItemState {rounds=WeaponCatalog.Get(shooter.weapon).magazineSize};
                    shooter.inventory.Add(item);shooter.weaponInventoryVersion=1;
                    Require(WeaponInventory.Select(shooter,item.id,out string reason),reason);
                    var room=session.CurrentServerInteractionRoom("hub");
                    var origin=shooter.Position+Vector2.up*(Anatomy.Movement(shooter).height*.75f);
                    Require(RoomVisibility.Clear(room,origin,FirstPoint) && RoomVisibility.Clear(room,origin,LastPoint) &&
                        !RoomVisibility.Clear(room,origin,Carrier().BodyPosition+Vector2.up*.55f),"Не изолированы игрок и удерживаемая мина.");
                    session.ServerWorld.actors.Add(shooter);
                    WorldChanges.Mark(session.ServerWorld,shooter);
                    session.CommitWorld();
                }
                evidence.stage="mine-target";
                yield return Until(()=>Gunner()?.perception.levitation.mine==MineId);
                var npc=Gunner();
                Require(npc.target==null && npc.perception.levitation.holder==Carrier().id &&
                    npc.owner!=Carrier().owner,"Стрелок выбрал игрока или передан держателю.");
                int before=WeaponInventory.Selected(npc).weaponState.rounds;
                Debug.Log($"MineFocus PASS mine={npc.perception.levitation.mine} owner={npc.owner} carrier={Carrier().owner} rounds={before}");
                aim=LastPoint;
                evidence.stage="mine-track";
                yield return Until(()=>Near(LastPoint));
                Debug.Log($"MineLast PASS center={LevitatedObjects.Center(Mine())}");
                evidence.stage="mine-shot";
                yield return Until(()=>blast.HasValue && Mine()==null && shots.Count>0 && (!host || hit!=null));
                Require(Vector2.Distance(blast.Value,LastPoint)<.08f && (!host || shots.Contains(hit)),
                    $"Не подтверждено попадание в перемещённую мину. Взрыв {blast}, выстрел {hit}.");
                yield return Until(()=>WeaponInventory.Selected(Gunner()).weaponState.rounds<before);
                mineRounds=WeaponInventory.Selected(Gunner()).weaponState.rounds;
                Debug.Log($"MineBlast PASS position={blast.Value} rounds={mineRounds} shots={string.Join("|",shots)} hit={hit}");
            }
            finally
            {
                session.AttackReceived-=Shot;
                if(host)session.Hazards.MineDamaged-=Damage;
                runtime.CommandSource=saved;
            }
            deadline=Time.unscaledTime+90;
        }

        IEnumerator CheckCoveredMine()
        {
            var session=runtime.Session;
            var mine=session.World.FindMine(CoveredId);
            var body=MineRules.TelekinesisBody(mine,MineRules.Profile(mine));
            var rule=session.Rules.Telekinesis;
            var player=session.LocalActor;
            string expected=TelekinesisGrab.Rejection(rule,player,body,runtime.Geometry.Get);
            Require(rule.Rejection(player,body,false)==null && expected!=null,"Проверка требует мину в пределах досягаемости за стеной.");
            bool denied=false;
            void Observe(string message){if(message==expected)denied=true;}
            session.Notice+=Observe;
            try
            {
                // A request sent before the client sees a new obstruction must also fail on the host.
                session.Mines.RequestGrab(mine,false);
                yield return Until(()=>denied || session.World.FindMine(CoveredId)?.holder!=null);
                Require(denied && session.World.FindMine(CoveredId).holder==null,"Хост не отклонил захват за стеной.");
                Debug.Log("MineCovered PASS "+mine.id);
            }
            finally{session.Notice-=Observe;}
        }

        void VerifyMineTransfer(WorldState restored)
        {
            var shooter=restored.Find(GunnerId);
            Require(restored.FindMine(MineId)==null && shooter!=null && !NpcAttackRules.AimingAtMine(shooter) &&
                WeaponInventory.Selected(shooter).weaponState.rounds==mineRounds,
                "После смены хоста вернулась мина, атака или патрон.");
            Debug.Log($"MineRestore PASS rounds={mineRounds}");
        }
    }
}
