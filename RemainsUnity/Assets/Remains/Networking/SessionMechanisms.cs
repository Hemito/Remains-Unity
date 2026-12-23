using System;
using System.Collections.Generic;
using Mirror;
using Remains.Content;
using Remains.Domain;
using UnityEngine;

namespace Remains.Networking
{
    public struct MechanismRequest : NetworkMessage
    {
        public string operation,button,definition,room,group,platform,repairState;
        public InteractionAttempt interaction;
        public int damageSequence;
        public long revision,platformRevision;
        public float x,y;
        public bool repair,pressed;
    }
    public struct MechanismReply : NetworkMessage
    {public string operation,reason;public bool accepted;}

    // Shared mechanism changes are durable coordinated operations; actor motion is
    // still simulated by each entity owner against the same confirmed segment.
    public sealed class SessionMechanisms
    {
        private readonly CoopSession session;
        private readonly Dictionary<string,MovingPlatformDefinition> types=new(StringComparer.Ordinal);
        private MechanismOperations serverOperations;
        TrialNestPlan nests;
        private ThunderEscort escort;
        internal TrialControls Trials {get;private set;}
        private string pending,pendingButton;
        private InteractionAttempt pendingContext;
        public bool PendingFor(string id)=>Pending && pendingButton==id && pendingContext.Current(session.World,session.LocalActor);
        private const string Done="pip:done[0]/n[0]",Fixed="info:unFixLock[0]/n[0]";
        public static string ReplyText(MechanismReply reply)
        {
            if(!reply.accepted)return reply.reason;
            return reply.reason switch
            {
                Done=>GameLocalization.Text(Done,"выполнено",nameof(SessionMechanisms)),
                Fixed=>GameLocalization.Text(Fixed,"Снова работает",nameof(SessionMechanisms)),
                _=>reply.reason
            };
        }
        private double deadline;
        public bool Pending=>pending!=null;
        public event Action<MechanismReply> Finished;
        private readonly Action<string,int,string> award;
        public SessionMechanisms(CoopSession session)
        {
            this.session=session;
            award=session.AwardSharedExperience;
        }
        public void RegisterServer()=>session.RegisterServerHandler<MechanismRequest>(Remains.Networking.MessageTiming.Server<MechanismRequest>(Receive));
        public void RegisterClient()
        {
            ResetClient();
            NetworkClient.RegisterHandler<MechanismReply>(Remains.Networking.MessageTiming.Client<MechanismReply>(reply=>
            {
                if(!Pending || reply.operation!=pending) return;
                if(!pendingContext.Current(session.World,session.LocalActor)){ResetClient();return;}
                pending=null;
                reply.reason=ReplyText(reply);
                session.ShowNotice(reply.reason);Finished?.Invoke(reply);
            }));
        }
        public void ResetClient()=>pending=null;
        public void ResetServer() {types.Clear();serverOperations=null;Trials=null;nests=null;escort=null;}
        public void ReconcileServer()
        {
            if(session.ServerWorld==null) {ResetServer();return;}
            if(session.ServerWorld.campaign!=null)escort??=new ThunderEscort(CreatureCatalog.Load());
            var catalog=MechanismCatalogAsset.Load();
            foreach(var platform in session.ServerWorld.movingPlatforms)
                if(!types.ContainsKey(platform.definition)) types.Add(platform.definition,catalog.Platform(platform.definition).CreateDefinition());
            MechanismPersistence.ValidateWorld(session.ServerWorld,id=>types[id]);
            foreach(var actor in session.ServerWorld.actors)GriffonOrdnance.Register(session.ServerWorld,actor);
            nests=new TrialNestPlan(session.ServerWorld);
            Trials=FactoryContentSources.CreateTrialControls(session.ServerWorld);
            Trials.LaserTriggered+=SessionHazards.EmitLaser;
            Trials.Shot+=shot=>session.Projectiles.Launch(shot);
            serverOperations=new MechanismOperations(session.ServerWorld,session.Rules.ButtonRepair);
        }
        private bool AdvanceNests(string level,TrialProgress state,double now)=>nests.Advance(level,state,now,Visible);
        private bool Visible(ActorState nest)
        {
            if(string.IsNullOrEmpty(nest.target))return false;
            foreach(var player in session.ServerPlayers)
                if(player.id==nest.target && player.level==nest.level && player.connected && !player.down)
                    return RoomVisibility.Clear(session.CurrentServerInteractionRoom(nest.level),NpcNaturalAttack.Origin(nest),
                        player.BodyPosition+Vector2.up*ActorTypes.Get(nest.actorType).perception.targetHeight);
            return false;
        }
        private bool AdvanceWave(string level,TrialProgress state,double now)
        {
            var plan=FactoryContentSources.Waves(session.ServerWorld,level)??
                throw new InvalidOperationException("Не подготовлены волны уровня "+level);
            return plan.Advance(session.ServerWorld,state,now);
        }
        readonly System.Random bladeRandom=new();
        readonly HashSet<string> activeBattles=new(StringComparer.Ordinal);
        public void Step()
        {
            if(Pending && !pendingContext.Current(session.World,session.LocalActor))ResetClient();
            if(Pending && Time.unscaledTimeAsDouble>=deadline)
            {
                string operation=pending;pending=null;
                Debug.LogWarning($"Подтверждение механизма не получено: мир={session.World?.worldId}, operation={operation}.");
                session.ShowNotice("Подтверждение взаимодействия не получено. Проверьте подключение.");
                Finished?.Invoke(new MechanismReply {operation=operation,reason="Время ожидания подтверждения истекло."});
            }
            if(!NetworkServer.active || session.ServerWorld==null) return;
            bool changed=Trials!=null && Trials.Step(session.ServerPlayers,session.LevelTime.ReadServer,AdvanceWave,AdvanceNests,session.CurrentServerInteractionRoom);
            if(session.ServerWorld.campaign!=null)
            {
                if(Trials?.Relief!=null)changed|=Trials.Relief.Step(session.ServerWorld,Trials.GuardMagic,session.ServerPlayers,session.Pause.IsServerPaused);
                if(Trials!=null)changed|=Trials.GuardMagic.Step(session.ServerWorld,session.ServerPlayers,
                    session.CurrentServerInteractionRoom,session.LevelTime.ReadServer,session.Pause.IsServerPaused,bladeRandom);
                if(session.ServerWorld.campaign.rescue is {landed:false} encounter &&
                    FactoryContentSources.Rescue(session.ServerWorld) is { } rescue &&
                    !session.Pause.IsServerPaused("surf"))
                    foreach(var player in session.ServerPlayers)
                    {
                        if(!rescue.Nearby(player))continue;
                        double now=session.LevelTime.ReadServer("surf");
                        if(now>=encounter.nextShot)
                            changed|=rescue.Step(session.ServerWorld,session.CurrentServerInteractionRoom("surf"),now,
                                player.owner,shot=>session.Projectiles.Launch(shot));
                        break;
                    }
                if(escort!=null && !session.Pause.IsServerPaused("thunder"))
                    changed|=escort.Step(session.ServerWorld,session.ServerPlayers,bladeRandom);
                if(Trials?.Drones is {} drones && !session.Pause.IsServerPaused("mbase"))
                    changed|=drones.Step(session.ServerWorld,session.ServerPlayers,session.LevelTime.ReadServer,
                        shot=>session.Projectiles.Launch(shot));
                if(Trials?.ArenaDrones is {} arenaDrones && !session.Pause.IsServerPaused(DroneEncounter.Arena))
                    changed|=arenaDrones.Step(session.ServerWorld,session.ServerPlayers,session.LevelTime.ReadServer,
                        shot=>session.Projectiles.Launch(shot));
                if(Trials?.Wing is {} wing && !session.Pause.IsServerPaused(EnclaveEncounter.Level))
                    changed|=wing.Step(session.ServerWorld,session.ServerPlayers,session.LevelTime.ReadServer(EnclaveEncounter.Level));
                if(Trials?.ArenaWing is {} arenaWing && !session.Pause.IsServerPaused(EnclaveBattle.Arena))
                    changed|=arenaWing.Step(session.ServerWorld,session.ServerPlayers,session.LevelTime.ReadServer(EnclaveBattle.Arena));
                activeBattles.Clear();
                foreach(var player in session.ServerPlayers)
                {
                    string level=player.level;
                    if(!player.connected || !activeBattles.Add(level))continue;
                    if(AlicornFight.At(level) is {} alicorn)
                    {
                        var world=session.ServerWorld;
                        if(session.Pause.IsServerPaused(level) ||
                            !AlicornBlades.Due(world,alicorn) && !AlicornGrip.Due(world,alicorn))continue;
                        var room=session.CurrentServerInteractionRoom(level);
                        double now=session.LevelTime.ReadServer(level);
                        changed|=AlicornBlades.Step(world,alicorn,session.ServerPlayers,room,now,bladeRandom);
                        changed|=AlicornGrip.Step(world,alicorn,session.ServerPlayers,room,Trials?.AlicornProps[level],now,bladeRandom);
                    }
                    else if(MinistryFight.At(level) is {} fight)
                    {
                        if(Trials?.MinistryMarkers.TryGetValue(level,out var markers)!=true || session.Pause.IsServerPaused(level))continue;
                        var world=session.ServerWorld;
                        changed|=MinistrySummons.Step(world,fight,markers);
                        bool casting=MinistryGlyphs.Casting(world,fight);
                        if(casting || fight.Glyphs(world)?.marks.Count>0)
                            changed|=MinistryGlyphs.Step(world,fight,session.ServerPlayers,
                                casting?session.CurrentServerInteractionRoom(level):null,session.LevelTime.ReadServer(level));
                        continue;
                    }
                    if(level is UltraOrdnance.Level or UltraOrdnance.Arena)
                    {
                        if(!session.Pause.IsServerPaused(level))
                            changed|=UltraOrdnance.Step(session.ServerWorld,level,session.LevelTime.ReadServer(level),
                                shot=>session.Projectiles.Launch(shot),bladeRandom);
                        continue;
                    }
                    if(ChiefCombat.Encounter(level) is not { } id || session.Pause.IsServerPaused(level))continue;
                    if(id==CampaignSearch.Butch && Trials?.Falls is {} alarm)
                        changed|=alarm.Step(session.ServerWorld,session.ServerPlayers,session.LevelTime.ReadServer(player.level));
                    changed|=FactoryContentSources.Reinforcements(session.ServerWorld,player.level)?.Step(session.ServerWorld)==true;
                }
            }
            if(session.ServerWorld.griffonOrdnance!=null)
                changed|=GriffonOrdnance.Step(session.ServerWorld,session.ServerPlayers,session.LevelTime.ReadServer,bladeRandom);
            if(nests!=null && session.ServerWorld.factoryNests!=null)
                changed|=nests.StepFactories(session.ServerPlayers,session.LevelTime.ReadServer,Visible);
            foreach(var platform in session.ServerWorld.movingPlatforms)
            {
                if(platform.removed || platform.repeating || platform.segment==null) continue;
                double now=session.LevelTime.ReadServer(platform.level);
                if(now<platform.segment.EndElapsedSeconds) continue;
                var result=(serverOperations??throw new InvalidOperationException("Не загружен координатор механизмов.")).Complete(platform,types[platform.definition],now,platform.segment.sequence);
                if(result.Outcome==MechanismOperationOutcome.Rejected)
                    throw new InvalidOperationException($"Завершение платформы {platform.id} отклонено: {result.Reason}");
                changed|=result.Outcome==MechanismOperationOutcome.Changed;
            }
            if(serverOperations!=null) changed|=serverOperations.StepAreas(session.ServerPlayers,award);
            if(changed) session.CommitWorld();
        }
        public bool RequestActivation(string buttonId)
        {
            var actor=session.LocalActor;var button=session.World?.mechanismButtons.Find(b=>b.id==buttonId);
            if(actor==null || button==null || !NetworkClient.isConnected || Pending) return false;
            if(button.DirectControl) return Send(actor,button,new MechanismRequest {operation="mechanism:"+Guid.NewGuid().ToString("N")});
            var platform=session.World.movingPlatforms.Find(p=>p.id==button.platformId);
            if(platform==null) throw new InvalidOperationException("Нет платформы кнопки "+button.id);
            return Send(actor,button,new MechanismRequest {operation="mechanism:"+Guid.NewGuid().ToString("N"),platformRevision=platform.revision});
        }
        public bool RequestRepair(ButtonRepairCandidate candidate,double heldSeconds)
        {
            var actor=session.LocalActor;var button=session.World?.mechanismButtons.Find(b=>b.id==candidate?.ButtonId);
            if(actor==null || button==null || !NetworkClient.isConnected || Pending) return false;
            if(!candidate.MatchesActor(actor) || !candidate.MatchesTarget(button))
            {session.ShowNotice("Ремонт отменён: состояние персонажа или кнопки изменилось.");return false;}
            return Send(actor,button,new MechanismRequest {operation=candidate.AttemptId,repair=true},heldSeconds);
        }
        private bool Send(ActorState actor,MechanismButtonState button,MechanismRequest request,double heldSeconds=0)
        {
            if(session.Pause.IsPaused(actor.level)) {session.ShowNotice("Локация на паузе: кнопка недоступна.");return false;}
            request.interaction=new InteractionAttempt(session.World,actor,0,heldSeconds);
            if(!request.interaction.Current(session.World,actor) || actor.level!=button.level)return false;
            request.damageSequence=actor.damageSequence;request.button=button.id;
            request.definition=button.definition;request.room=button.roomId;request.group=button.groupId;
            request.platform=button.platformId;request.revision=button.revision;request.repairState=button.repairState;
            request.pressed=button.pressed;request.x=button.x;request.y=button.y;
            pendingContext=request.interaction;pendingButton=request.button;
            pending=request.operation;deadline=Time.unscaledTimeAsDouble+10;
            session.PublishActor(actor);session.SendToServer(request);return true;
        }
        private void Receive(NetworkConnectionToClient connection,MechanismRequest request)
        {
            var world=session.ServerWorld;var actor=session.ConnectedActor(connection);
            string reason=null;
            if(!request.interaction.Current(world,actor))
                reason="Взаимодействие отменено: мир или персонаж изменился.";
            if(reason==null && request.operation!=null && request.operation.StartsWith("mechanism:",StringComparison.Ordinal) &&
                world.completedTransactions.Contains(request.operation))
            {connection.Send(new MechanismReply {operation=request.operation,accepted=true,reason="Взаимодействие уже подтверждено."});return;}
            var button=world?.mechanismButtons.Find(b=>b.id==request.button);
            if(reason==null && (button==null || button.removed || button.level!=request.interaction.level)) reason="Кнопка больше недоступна.";
            if(reason==null && session.Pause.IsServerPaused(actor.level)) reason="Локация на паузе: кнопка недоступна.";
            var result=default(MechanismOperationResult);
            if(reason==null)
            {
                var type=MechanismCatalogAsset.Load().Button(button.definition).CreateDefinition();
                var operations=serverOperations??throw new InvalidOperationException("Не загружен координатор механизмов.");
                if(request.repair)
                {
                    if(request.damageSequence!=actor.damageSequence || request.definition!=button.definition ||
                        request.room!=button.roomId || request.group!=button.groupId ||
                        request.platform!=button.platformId || request.revision!=button.revision || request.repairState!=button.repairState ||
                        request.pressed!=button.pressed || request.x!=button.x || request.y!=button.y ||
                        request.interaction.heldSeconds<button.RepairDuration(type.repairDurationSeconds))
                        reason="Ремонт отменён: захваченное состояние или время удержания изменилось.";
                    else result=operations.ApplyRepair(actor,button,new ButtonRepairCandidate(request.operation,actor,button),type.interactionRadius,request.operation);
                }
                else if(button.DirectControl)
                    result=operations.TryToggleDoors(actor,button,type.interactionRadius,request.revision,request.operation,session.LevelTime.ReadServer(button.level));
                else
                {
                    var platform=world.movingPlatforms.Find(p=>p.id==button.platformId);
                    if(platform==null || platform.revision!=request.platformRevision) reason="Состояние платформы изменилось. Повторите взаимодействие.";
                    else result=operations.TryActivate(actor,button,platform,types[platform.definition],session.LevelTime.ReadServer(platform.level),
                        request.revision,type.interactionRadius,request.operation);
                }
            }
            bool accepted=reason==null && result.Outcome!=MechanismOperationOutcome.Rejected;
            if(accepted && result.Outcome==MechanismOperationOutcome.Changed)
            {
                if(request.repair) session.AwardSkillPractice(actor,"repair");
                else if(button.trial?.emitter is { } emitter)
                    session.Projectiles.Launch(emitter.Create(button,actor.owner));
                session.CommitWorld();
            }
            connection.Send(new MechanismReply {operation=request.operation,accepted=accepted,
                reason=reason??result.Reason??(request.repair?Fixed:Done)});
        }
    }
}
