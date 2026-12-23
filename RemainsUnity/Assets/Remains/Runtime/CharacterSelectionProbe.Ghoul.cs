using System.Collections;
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
        bool GhoulPairProbe=>Application.isBatchMode && !string.IsNullOrEmpty(runtime.Options.SaveDirectory) &&
            File.Exists(runtime.Options.Report+".ghoul");
        const string PullId="ghoul-pair";
        double spentInPull;
        int releasedEpoch;

        // Both peers derive the test lane from static geometry. No shared position,
        // grant, mana or outcome is injected through the runner's marker.
        static Vector2 PullLane(WorldState world,RoomLayout room)
        {
            var grid=FactoryContentSources.Require(world,room.id).GetComponent<FactoryLevelRoot>().Prepared.Grid;
            var hull=Anatomy.Movement("pony");
            var zombie=Anatomy.Movement("zombie2");
            foreach(var surface in room.platforms.Where(p=>p.slopeDirection==0 && !p.oneWay && p.sourceDoorId==null && p.supportBody==null)
                .OrderByDescending(p=>p.width).ThenBy(p=>p.x).ThenBy(p=>p.y))
            {
                var point=new Vector2(surface.x+.8f,surface.y+surface.height);
                var other=point+Vector2.right*6;
                var placement=grid.At(point.x,point.y);
                if(placement==null || placement!=grid.At(other.x,other.y) || room.IsLevitationDisabledAt(point) ||
                    !ActorTerrainMotion.IsClear(room,hull,point) || !ActorTerrainMotion.IsClear(room,zombie,other) ||
                    !ActorTerrainMotion.SupportedByStaticSurface(room,hull,point) ||
                    !ActorTerrainMotion.SupportedByStaticSurface(room,zombie,other) ||
                    BodyMotion.Sweep(room,hull,point,Vector2.right*6,true,false).BlockedX ||
                    !SafeLanding(world,point) || !SafeLanding(world,other))continue;
                if(Enumerable.Range(0,7).All(i=>ActorTerrainMotion.SupportedByStaticSurface(room,hull,point+Vector2.right*i) &&
                    room.WaterAt(point+Vector2.right*i,hull.height)==WaterDepth.Dry))return point;
            }
            throw new System.InvalidOperationException("Не найден сухой участок для телекинеза в "+room.id);
        }

        IEnumerator HostPull()
        {
            var session=runtime.Session;
            ActorState Guest()=>session.ServerWorld.actors.Single(a=>a.player && a.character=="pony-guest");
            deadline=Time.unscaledTime+140;
            evidence.stage="pull-host-factory";
            yield return Until(()=>Guest().level==HuntLevel);
            var room=session.CurrentServerInteractionRoom(HuntLevel);
            var point=PullLane(session.ServerWorld,room);
            Debug.Log($"GhoulPair host lane {point}");
            evidence.stage="pull-host-position";
            yield return Until(()=>Vector2.Distance(Guest().Position,point)<.3f);
            var guest=Guest();
            guest.progression.perks["selflevit"]=1;
            guest.revision++;
            var start=point+Vector2.right*6;
            var caster=CreatureCatalog.Load().Require("zombie2").spawn.Create(
                new TrainingPlacement {id=PullId,type="zombie2",x=start.x,y=start.y,facing=-1},HuntLevel);
            caster.owner=guest.owner;
            caster.target=guest.id;
            caster.attackCooldown=60;
            caster.perception=new NpcPerceptionMemory {hasKnownPosition=true,knownX=guest.x,knownY=guest.y,remainingSeconds=4};
            var mind=new RaiderMind {state=RaiderState.Prepare,timer=10};
            ZombiePull.Prepare(mind,2,caster,room,guest.id,guest.Position);
            caster.creature=new NpcCreatureState();
            caster.creature.mode=ZombiePull.Record(mind,caster);
            var world=session.ServerWorld;
            world.actors.Add(caster);
            WorldChanges.Mark(world,guest);
            WorldChanges.Mark(world,caster);
            int epoch=guest.holdEpoch;
            double initial=guest.magicExertion;
            session.CommitWorld();
            evidence.stage="pull-host-grant";
            yield return Until(()=>ZombiePull.Holding(Guest()));
            var grant=Guest().hold;
            Require(grant.holder==caster.id && Guest().holdEpoch==epoch+1 &&
                session.ServerWorld.Find(caster.id).owner==Guest().owner && Guest().owner!=session.LocalOwner,
                "Гуль или жертва захвата принадлежат другому участнику.");
            Debug.Log($"GhoulGrantPair host {grant.token}, {Guest().id}, {Guest().owner}");
            evidence.stage="pull-host-hover";
            yield return Until(()=>Guest().hold?.resisting==true || Guest().hold==null);
            Require(Guest().hold?.resisting==true && Guest().magicExertion>initial,
                $"Нет расхода на левитацию у хоста, {Guest().magicExertion}, мана {Guest().mana}.");
            evidence.stage="pull-host-return";
            yield return Until(()=>Guest().hold?.resisting!=true);
            Require(Guest().hold?.token==grant.token,"Потерян захват после сопротивления.");
            Debug.Log($"GhoulReleasePair host {Guest().mana}, {Guest().magicExertion}, {Guest().Position}");
            evidence.stage="pull-host-finish";
            yield return Until(()=>Guest().hold==null);
            Require(Guest().holdEpoch==epoch+2 && !Guest().down && !ZombiePull.Casting(session.ServerWorld.Find(caster.id)),
                "Неверное завершение захвата на хосте.");
            Debug.Log(System.FormattableString.Invariant($"GhoulHostPair PASS token={grant.token} epoch={Guest().holdEpoch} spent={Guest().magicExertion-initial:F5}"));
        }

        IEnumerator GuestPull()
        {
            var session=runtime.Session;
            deadline=Time.unscaledTime+140;
            evidence.stage="pull-guest-factory";
            var map=session.Travel.Find("original:hub:worldMap","hub");
            PlacePairPlayer(map.Arrival);
            yield return new WaitForSecondsRealtime(.4f);
            session.Travel.RequestFactory(map.id,0);
            yield return Until(()=>session.LocalActor?.level==HuntLevel && !runtime.Hud.RoomPresentationPending && !session.Travel.Pending);
            var room=runtime.Geometry.Get(HuntLevel);
            var point=PullLane(session.World,room);
            Debug.Log($"GhoulPair guest lane {point}");
            var previous=runtime.CommandSource;
            double initial=session.LocalActor.magicExertion;
            int epoch=session.LocalActor.holdEpoch;
            float paidTime=0;
            try
            {
                runtime.CommandSource=()=>
                {
                    var player=session.LocalActor;
                    if(player==null || player.down)return default;
                    player.health=PlayerRadiation.HealthLimit(player);
                    bool resist=ZombiePull.Holding(player) && paidTime<.45f;
                    if(resist)paidTime+=Time.deltaTime;
                    return new PlayerCommand {jumpHeld=resist};
                };
                evidence.stage="pull-guest-start";
                PlacePairPlayer(point);
                yield return Until(()=>session.World.Find(HuntLevel+":"+PullId)!=null);
                var caster=session.World.Find(HuntLevel+":"+PullId);
                Require(caster.owner==session.LocalOwner && MovementMagic.HoverRank(session.LocalActor,room)==1,
                    $"Нет владения или навыка, owner={caster.owner}, local={session.LocalOwner}, rank={MovementMagic.HoverRank(session.LocalActor,room)}.");
                evidence.stage="pull-guest-grant";
                yield return Until(()=>ZombiePull.Holding(session.LocalActor));
                var token=session.LocalActor.hold.token;
                Debug.Log($"GhoulGrantPair guest {token}, {session.LocalActor.id}, {session.LocalOwner}");
                evidence.stage="pull-guest-hover";
                yield return Until(()=>session.LocalActor.hold?.resisting==true || session.LocalActor.hold==null);
                Require(session.LocalActor.hold?.resisting==true && session.LocalActor.holdEpoch==epoch+1 &&
                    session.LocalActor.hold.holder==caster.id,"Игрок не включил левитацию.");
                evidence.stage="pull-guest-return";
                yield return Until(()=>paidTime>=.45f && session.LocalActor.hold?.resisting!=true);
                var hero=session.LocalActor;
                float from=hero.x;
                double amount=hero.magicExertion-initial;
                Require(hero.hold?.token==token && System.Math.Abs(amount-3*paidTime)<.01,
                    $"Расход гостя {amount}, за {paidTime} с, захват {hero.hold?.token}.");
                yield return Until(()=>session.LocalActor.x>from+.3f || session.LocalActor.hold==null);
                Require(session.LocalActor.x>from+.3f && session.LocalActor.hold?.token==token,
                    $"Тяга не вернулась от X={from} к {session.LocalActor.Position}.");
                evidence.stage="pull-guest-finish";
                yield return Until(()=>session.LocalActor.hold==null);
                releasedEpoch=session.LocalActor.holdEpoch;
                spentInPull=session.LocalActor.magicExertion;
                Require(releasedEpoch==epoch+2 && !session.LocalActor.down && System.Math.Abs(spentInPull-initial-amount)<.001,
                    "Повторный захват или лишнее списание у гостя.");
                Debug.Log(System.FormattableString.Invariant($"GhoulGuestPair PASS token={token} epoch={releasedEpoch} spent={spentInPull-initial:F5}"));
            }
            finally{runtime.CommandSource=previous;}
        }

        void CheckPullTransfer(WorldState restored)
        {
            var hero=restored.Find(runtime.Session.LocalActor.id);
            var ghoul=restored.Find(HuntLevel+":"+PullId);
            Require(hero.hold==null && !hero.down && hero.holdEpoch==releasedEpoch && ghoul!=null &&
                System.Math.Abs(hero.magicExertion-spentInPull)<.001,
                $"Смена хозяина после телекинеза, эпоха {hero.holdEpoch}/{releasedEpoch}, расход {hero.magicExertion}/{spentInPull}.");
            Debug.Log($"GhoulTransferPair PASS {restored.worldId} {hero.holdEpoch} {hero.magicExertion}");
        }
    }
}
