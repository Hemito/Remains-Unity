using System;
using System.Collections.Generic;
using System.Linq;
using Mirror;
using Remains.Domain;
using UnityEngine;

namespace Remains.Networking
{
    public struct ActorHoldRequest : NetworkMessage
    {
        public string id,body,token;
        public int bodyGeneration,bodyLifecycle,holderGeneration,holderLifecycle;
        public bool release,powerThrow;
    }
    public struct ActorHoldReply : NetworkMessage {public string id,reason;public bool accepted;}
    public struct ActorHoldTargetMessage : NetworkMessage
    {public string body,holder;public int epoch;public uint sequence;public float x,y;}
    public sealed class SessionActorHolds
    {
        private readonly CoopSession session;
        private readonly Dictionary<string,ActorHoldReply> replies=new();
        public event Action<ActorHoldReply> Replied;
        public SessionActorHolds(CoopSession session)=>this.session=session;
        public void RegisterServer()
        {replies.Clear();session.RegisterServerHandler<ActorHoldRequest>(Remains.Networking.MessageTiming.Server<ActorHoldRequest>(Receive));session.RegisterServerHandler<ActorHoldTargetMessage>(Remains.Networking.MessageTiming.Server<ActorHoldTargetMessage>(ReceiveTarget));}
        public void RegisterClient()
        {
            NetworkClient.RegisterHandler<ActorHoldReply>(Remains.Networking.MessageTiming.Client<ActorHoldReply>(reply=>
            {if(!reply.accepted) session.ShowNotice(reply.reason);Replied?.Invoke(reply);}));
            RegisterTargetClient();
        }
        // A resistance update belongs to one specific grant. The owner has
        // already paid for the first hover frame in its cumulative exertion.
        internal static void MergeResistance(ActorState actor,ActorState incoming,double exertion,RoomLayout room)
        {
            if(!actor.player || !ActorHoldRules.Enemy(actor) || incoming.holdEpoch!=actor.holdEpoch ||
                incoming.hold==null || incoming.hold.token!=actor.hold.token || incoming.hold.holder!=actor.hold.holder)return;
            actor.hold.resisting=incoming.hold.resisting && (!ZombiePull.Holding(actor) ||
                room!=null && (actor.hold.resisting || exertion>actor.magicExertion) &&
                Gameplay.MovementMagic.CanCounterPull(actor,room));
        }

        public void Step()
        {
            if(!NetworkServer.active || session.ServerWorld==null) return;
            if(ActorHoldRules.Reconcile(session.ServerWorld,session.ServerWorld.actors
                .Where(a=>a.player && a.connected).Select(a=>a.owner).ToArray(),
                Time.deltaTime,session.Pause.IsServerPaused)) session.CommitWorld();
        }
        public string Grab(string body,string token=null,bool release=false,bool powerThrow=false)
        {
            var holder=session.LocalActor;var target=session.World?.Find(body);
            if(holder==null || target==null || !NetworkClient.isConnected) return null;
            string id=Guid.NewGuid().ToString("N");
            session.SendToServer(new ActorHoldRequest {id=id,body=body,token=token,release=release,powerThrow=powerThrow,
                bodyGeneration=target.generation,bodyLifecycle=target.lifecycleSequence,
                holderGeneration=holder.generation,holderLifecycle=holder.lifecycleSequence});
            return id;
        }
        private void Receive(NetworkConnectionToClient connection,ActorHoldRequest request)
        {
            string key=connection.connectionId+":"+request.id;
            if(replies.TryGetValue(key,out var previous)) {connection.Send(previous);return;}
            var holder=session.ConnectedActor(connection);var body=session.ServerWorld?.Find(request.body);
            string reason=null;
            if(string.IsNullOrEmpty(request.id) || holder==null || body==null) reason="Не найдены участники захвата тела.";
            else if(holder.generation!=request.holderGeneration || holder.lifecycleSequence!=request.holderLifecycle)
                reason="Состояние держателя изменилось. Повторите захват.";
            else if(request.release && !request.powerThrow)
            {
                if(!ActorHoldRules.Release(body,holder.id,request.token)) reason="Этот захват уже завершён или принадлежит другому игроку.";
            }
            else if(session.Pause.IsServerPaused(holder.level)) reason="Уровень остановлен: новый захват тела недоступен.";
            else if(body.generation!=request.bodyGeneration || body.lifecycleSequence!=request.bodyLifecycle)
                reason="Состояние тела изменилось. Повторите захват.";
            else if(request.powerThrow)
            {
                if(!request.release || session.Rules.Telekinesis is not MassLimitedTelekinesisRule rule ||
                    !ActorHoldRules.TryPowerThrow(holder,body,request.token,rule,session.LevelTime.ReadServer(holder.level)))
                    reason="Состояние тела изменилось. Повторите захват.";
                else
                {
                    WorldChanges.Mark(session.ServerWorld,holder);
                    WorldChanges.Mark(session.ServerWorld,body);
                }
            }
            else
            {
                reason=ActorHoldRules.Rejection(session.ServerWorld,holder,body);
                if(reason==null)
                {
                    if(session.Rules.Telekinesis is not IActorTelekinesisRule rules)
                        reason="Текущее правило телекинеза не поддерживает перенос актёров.";
                    else
                    {
                        var target=new TelekinesisTarget(body);
                        reason=TelekinesisGrab.Rejection(rules,holder,target,session.CurrentServerInteractionRoom);
                    }
                }
                if(reason==null)
                {
                    float limit=session.Rules.Telekinesis is MassLimitedTelekinesisRule && !body.player
                        ?Remains.Content.ProgressionCatalog.Original.LivingLevitationLimit(body.actorType,holder.progression):0f;
                    ActorHoldRules.Begin(holder,body,request.id,limit);
                }
            }
            var reply=new ActorHoldReply {id=request.id,accepted=reason==null,reason=reason};
            if(reply.accepted) session.CommitWorld();
            replies.Add(key,reply);connection.Send(reply);
        }
        public void SendTarget(ActorState body,Vector2 target)
        {
            var holder=session.LocalActor;
            if(holder==null || body.hold?.holder!=holder.id) return;
            var message=new ActorHoldTargetMessage {body=body.id,holder=holder.id,epoch=body.holdEpoch,
                sequence=unchecked(body.hold.sequence+1),x=target.x,y=target.y};
            if(!session.SharedHostWorld) ActorHoldRules.SetTarget(body,holder.id,message.epoch,message.sequence,target);
            session.SendToServer(message,Channels.Unreliable);
        }
        private void ReceiveTarget(NetworkConnectionToClient connection,ActorHoldTargetMessage message)
        {
            var holder=session.ConnectedActor(connection);var body=session.ServerWorld?.Find(message.body);
            if(holder==null || holder.id!=message.holder || holder.down || holder.level!=body?.level ||
                session.Pause.IsServerPaused(holder.level) || !float.IsFinite(message.x) || !float.IsFinite(message.y)) return;
            Vector2 target=session.Rules.Telekinesis.Target(holder,new Vector2(message.x,message.y));
            if(!ActorHoldRules.SetTarget(body,holder.id,message.epoch,message.sequence,target)) return;
            message.x=target.x;message.y=target.y;
            WorldChanges.Mark(session.ServerWorld,body);
            NetworkServer.SendToAll(message,Channels.Unreliable);
        }
        public void RegisterTargetClient()=>NetworkClient.RegisterHandler<ActorHoldTargetMessage>(Remains.Networking.MessageTiming.Client<ActorHoldTargetMessage>(message=>
            ActorHoldRules.SetTarget(session.World?.Find(message.body),message.holder,message.epoch,message.sequence,new Vector2(message.x,message.y))));
    }
}
