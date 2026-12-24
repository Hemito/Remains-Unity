using System;
using System.Collections.Generic;
using Mirror;
using Remains.Domain;
using Remains.Content;
using Remains.Diagnostics;
using UnityEngine;

namespace Remains.Networking
{
    public struct TravelRequest : NetworkMessage
    {
        public string id, source, destination,point,rune,liftStop;
        public int generation, lifecycle;
        public double heldSeconds;
    }
    public struct TravelReply : NetworkMessage
    {
        public string id, reason;
        public bool accepted;
    }

    public sealed class SessionTravel
    {
        private readonly CoopSession session;
        private readonly Dictionary<string, TravelReply> replies = new();
        private float deadline;
        private string pending;
        private bool choosingCheckpoint;
        public bool Pending => pending != null;
        public event Action<TravelReply> Replied;

        public SessionTravel(CoopSession session) => this.session = session;
        public void RegisterServer()
        {
            replies.Clear();
            session.RegisterServerHandler<TravelRequest>(Remains.Networking.MessageTiming.Server<TravelRequest>(ReceiveRequest));
        }
        public void RegisterClient()
        {
            pending = null;
            NetworkClient.RegisterHandler<TravelReply>(Remains.Networking.MessageTiming.Client<TravelReply>(ReceiveReply));
        }
        public void ResetClient() => pending = null;

        public void RequestFactory() => Request("factory:0");
        public void RequestHub() => Request("hub");
        public void RequestReturn(string item)
        {
            if(!string.IsNullOrEmpty(item)) Request("hub",rune:item);
        }
        // The hub map names any number; the host creates the factory on the first visit.
        public void RequestRegion(string mapPoint,string level) => Request(level,mapPoint);
        public void RequestFactory(string mapPoint,int index) => Request(WorldFactories.Level(index),mapPoint);
        public void RequestFactory(int index) => Request(WorldFactories.Level(index));
        public TravelPoint[] Points(string level,bool server=false)
        {
            if(level==null) return Array.Empty<TravelPoint>();
            var world=server?session.ServerWorld:session.World;
            return RoomAuthoring.Load(level,world).TravelPoints(level,world);
        }
        public TravelPoint Find(string id,string level,bool server=false)=>Array.Find(Points(level,server),p=>p.id==id);
        public void RequestVia(string id,double heldSeconds=0)
        {
            var point=Find(id,session.LocalActor?.level);
            if(point==null || !point.AcceptsDuration(heldSeconds)) {session.ShowNotice(TravelNotice.Localize(TravelNotice.Unavailable));return;}
            string reason=point.Rejection(session.LocalActor);
            if(reason!=null) {session.ShowNotice(TravelNotice.Localize(reason));return;}
            Request(point.destination,id,heldSeconds:heldSeconds);
        }
        public void RequestLift(TravelPoint lift,TravelPoint stop)
        {
            if(lift?.kind!=TravelPointKind.Lift || stop!=null && !LiftAccess.ValidStop(lift,stop))return;
            Request(stop?.level??"hub",lift.id,liftStop:stop?.id);
        }
        private void Request(string destination,string pointId=null,string rune=null,string liftStop=null,double heldSeconds=0)
        {
            if (Pending) return;
            var actor = session.LocalActor;
            if (actor == null || !NetworkClient.isConnected)
            { session.ShowNotice(TravelNotice.Localize(TravelNotice.Disconnected)); return; }
            // The local snapshot may still contain the lift menu pause. The server checks
            // the actual pause after processing the preceding close intent.
            bool paused=string.IsNullOrEmpty(liftStop) && session.Pause.IsPaused(destination);
            string reason = TravelRules.Rejection(actor, actor.level, destination, actor.generation, actor.lifecycleSequence,paused,
                pointId==null?null:Find(pointId,actor.level),session.World,rune);
            if (reason != null) { session.ShowNotice(TravelNotice.Localize(reason)); return; }
            if(pointId==null && rune==null && !session.DebugTravelAllowed)
            {session.ShowNotice(TravelNotice.Localize(actor.level=="hub"?TravelNotice.UseMap:TravelNotice.Exit));return;}
            choosingCheckpoint=actor.level==destination && liftStop==null && pointId!=null &&
                Find(pointId,actor.level)?.kind==TravelPointKind.Checkpoint;
            pending = Guid.NewGuid().ToString("N");
            deadline = Time.unscaledTime + 10;
            // Reliable ordering publishes pending health changes before the request.
            session.PublishActor(actor);
            session.SendToServer(new TravelRequest { id = pending, source = actor.level, destination = destination,point=pointId,rune=rune,liftStop=liftStop,heldSeconds=heldSeconds,
                generation = actor.generation, lifecycle = actor.lifecycleSequence });
            Debug.Log($"Переход отправлен: request={pending}, actor={actor.id}, destination={destination}, time={Time.unscaledTime}.");
            if(!choosingCheckpoint)session.ShowNotice(GameLocalization.UiText("source.WorldMapPanel.8218d666da6be18a","\n\nОжидание подтверждения перехода…",nameof(SessionTravel)).TrimStart());
        }

        public void Step()
        {
            if (!Pending || Time.unscaledTime < deadline) return;
            Debug.LogWarning($"Не получено подтверждение перехода: actor={session.LocalActorId}, request={pending}.");
            pending = null;
            session.ShowNotice(TravelNotice.Localize(TravelNotice.Timeout));
        }

        private void ReceiveRequest(NetworkConnectionToClient connection, TravelRequest request)
        {
            using var timing=TransitionTiming.Measure("travel.server-request",request.destination);
            var actor = session.ConnectedActor(connection);
            Debug.Log($"Переход получен: request={request.id}, connection={connection.connectionId}, actor={actor?.id}, time={Time.unscaledTime}.");
            string key = connection.connectionId + ":" + request.id;
            if (replies.TryGetValue(key, out var previous)) { connection.Send(previous); return; }
            var point=actor!=null && actor.level==request.source && !string.IsNullOrEmpty(request.point)
                ?Find(request.point,actor.level,true):null;
            string reason = TravelRules.Rejection(actor, request.source, request.destination, request.generation, request.lifecycle,session.Pause.IsServerPaused(request.destination),point,session.ServerWorld,request.rune);
            if(request.rune!=null && (!string.IsNullOrEmpty(request.point) || !Guid.TryParseExact(request.id,"N",out _)))
                reason=TravelNotice.Unavailable;
            if(point!=null && (!point.AcceptsDuration(request.heldSeconds) ||
                point.holdSeconds>0 && session.Pause.IsServerPaused(request.source)))reason=TravelNotice.Unavailable;
            bool riding=point?.kind==TravelPointKind.Lift && request.destination==request.source;
            if(riding!=(request.liftStop!=null))reason=TravelNotice.Destination;
            if (string.IsNullOrEmpty(request.id)) reason = "Не задан идентификатор перехода.";
            if(reason==null)
            {
                if(point==null && request.rune==null && !session.DebugTravelAllowed) reason="Переход требует карты или выходной двери.";
                else if(point!=null)
                {
                    bool chosenOnMap=TravelRules.RegionOnMap(session.ServerWorld,point,request.destination) ||
                        point.kind==TravelPointKind.Map && WorldFactories.IsFactoryLevel(point.destination) && WorldFactories.IsFactoryLevel(request.destination);
                    reason=point.destination!=request.destination && !chosenOnMap && !riding?TravelNotice.Destination:point.Rejection(actor);
                }
            }
            TravelPoint arrival=null;
            RoomLayout destination=null;
            RoomContentBatch content=null;
            DoorCapabilityLayout[] capabilities=null;
            if(reason==null && point?.kind==TravelPointKind.Lift)
            {
                var room=session.CurrentServerInteractionRoom(actor.level);
                if(!LiftAccess.WithinReach(actor,point,room)) reason=TravelNotice.Closer;
                if(reason==null && riding)
                {
                    arrival=Find(request.liftStop,actor.level,true);
                    reason=LiftAccess.ValidStop(point,arrival)
                        ?TravelPoint.LandingRejection(room,Anatomy.Movement(actor),arrival):TravelNotice.Destination;
                    if(reason==null)destination=room;
                }
            }
            if(reason==null && point?.kind==TravelPointKind.Checkpoint)
            {
                bool selected=CampaignCheckpoints.Select(session.ServerWorld,actor,point,true);
                if(selected)session.CommitCampaignArea();
                replies[key]=new TravelReply {id=request.id,accepted=selected,reason=selected?null:TravelNotice.ForReply(TravelNotice.Unavailable)};
                connection.Send(replies[key]);
                return;
            }
            if(reason==null && !riding)
            {
                // Проверка доступа к региону уже пройдена. Слой выбирает только хост.
                var region=ZebraEncounter.Destination(session.ServerWorld,point,request.destination);
                var layer=CampaignCheckpoints.MapLayer(session.ServerWorld.campaign,actor,point,region);
                if(layer!=request.destination && session.Pause.IsServerPaused(layer))reason=TravelNotice.Paused;
                else
                {
                    request.destination=layer;
                    reason=PrepareDestination(actor,point,layer,out arrival,out destination,out content,out capabilities,out _);
                }
            }
            var reply = new TravelReply { id = request.id, accepted = reason == null, reason = TravelNotice.ForReply(reason) };
            if(reply.accepted && riding)
            {
                TravelRules.Apply(actor,actor.level,destination,arrival);
                WorldChanges.Mark(session.ServerWorld,actor);
                session.CommitWorld();
            }
            else if (reply.accepted)
            {
                destination=InstallDestination(request.destination,destination,content,capabilities);
                using(TransitionTiming.Measure("travel.apply",request.destination))
                {
                    if(request.rune==null)
                    {
                        TravelRules.Apply(actor,request.destination,destination,arrival);
                        if(destination.IsOpenSkyAt(actor.Position))
                            CharacterPlacement.Separate(session.ServerWorld,actor,destination,session.ServerPlayers,2,preferLeft:false,preview:false);
                        BunkerVisits.Arrive(session.ServerWorld,request.destination);
                        session.Mechanisms.Trials?.Supply?.Advance(session.ServerWorld.campaign,point);
                        CampaignRoute.Arrive(session.ServerWorld,point);
                        CampaignStorm.EnterFort(session.ServerWorld,actor);
                        CampaignSuit.Equip(session.ServerWorld,actor);
                    }
                    else if(!ReturnRune.TryReturn(session.ServerWorld,actor,request.rune,request.id,destination))
                    {
                        replies[key]=new TravelReply {id=request.id,reason=TravelNotice.Changed};
                        connection.Send(replies[key]);
                        return;
                    }
                    session.Mechanisms.Trials.Leave(request.source,session.ServerPlayers);
                }
                using(TransitionTiming.Measure("travel.commit",request.destination))
                    session.CommitWorld();
                Debug.Log($"Переход подтверждён: actor={actor.id}, request={request.id}, level={actor.level}, lifecycle={actor.lifecycleSequence}.");
            }
            else Debug.LogWarning($"Переход отклонён: actor={actor?.id}, request={request.id}, source={request.source}, destination={request.destination}, причина={reason}.");
            replies[key] = reply;
            connection.Send(reply);
        }

        private RoomLayout InstallDestination(string level,RoomLayout destination,RoomContentBatch content,DoorCapabilityLayout[] capabilities)
        {
            LampContent.Install(session.ServerWorld,level);
            bool deferred=session.StartupRooms?.Deferred(level)==true;
            void Preserve()=>Debug.Log($"Сохранён исходный мир перед восстановлением {level}: {session.Saves.PreserveRecoverySource()}");
            using(TransitionTiming.Measure("travel.content-install",level))
            {
                if(deferred && RoomContentInstaller.NeedsInstall(session.ServerWorld,content))Preserve();
                RoomContentInstaller.Apply(session.ServerWorld,content);
            }
            // Rooms first visited after startup need the same explicit capability
            // journal as loaded rooms. Preserve the saved source before migration;
            // already damaged doors and recorded versions remain untouched.
            using(TransitionTiming.Measure("travel.door-capabilities",level))
                session.PrepareDoorCapabilities(capabilities,true);
            session.ContainerStrikes.Prepare(session.ServerWorld,level);
            session.LevelTime.EnsureLevel(level);
            using(TransitionTiming.Measure("travel.mechanisms",level))
                session.Mechanisms.ReconcileServer();
            // Reuse this request's authored layout already validated for arrival.
            // Content installation changes world entities, not the authored layout.
            using(TransitionTiming.Measure("travel.apply-layout",level))
                destination??=RoomLayout.Load(level,session.ServerWorld);
            if(deferred)
            {
                using var restoreTiming=TransitionTiming.Measure("travel.restore",level);
                session.PropImpacts.PrepareLevel(level,destination);
                session.StartupRooms.Restore(session.ServerWorld,level,destination,
                    session.LevelTime.ReadServer(level),content,Preserve);
            }
            return destination;
        }

        // A single commit publishes the completed line and all arrivals together.
        internal bool FinishDeparture(ActorState actor,string dialogue)
        {
            var world=session.ServerWorld;
            string source=actor?.level,level=CampaignRoute.Departure(dialogue);
            if(level==null || !CampaignRoute.Accompanies(actor,source) ||
                !CampaignRoute.CanDepart(world.campaign,source,dialogue))return false;
            if(session.Pause.IsServerPauseRequested(source) || session.Pause.IsServerPaused(level))
            {
                Debug.LogWarning($"Переход {dialogue} из {source} в {level} отложен, мир {world.worldId}. {TravelNotice.Paused}");
                return false;
            }
            var reason=PrepareDestination(actor,null,level,out var arrival,out var room,out var content,out var capabilities,out var preview,source);
            if(reason!=null)
            {
                Debug.LogWarning($"Переход {dialogue} из {source} в {level} для {actor.id} отклонён, мир {world.worldId}. {reason}");
                return false;
            }
            room=InstallDestination(level,room,content,capabilities);
            if(!CampaignProgress.Finish(world.campaign,source,dialogue,CampaignCatalog.Load(),out _))
                throw new InvalidOperationException($"Не завершён ожидающий диалог {dialogue} в {source}, мир {world.worldId}.");
            // The target may be empty until the first arrival. Reuse the validated
            // floor instead of querying the active level simulation before entry.
            foreach(var member in session.ServerPlayers)
            {
                if(!CampaignRoute.Accompanies(member,source))continue;
                TravelRules.Apply(member,level,room,arrival);
                CharacterPlacement.Separate(world,member,preview,session.ServerPlayers,2,preferLeft:false,preview:false);
                WorldChanges.Mark(world,member);
            }
            return true;
        }

        private string PrepareDestination(ActorState actor,TravelPoint point,string level,out TravelPoint arrival,
            out RoomLayout destination,out RoomContentBatch content,out DoorCapabilityLayout[] capabilities,out RoomLayout preview,string partyFrom=null)
        {
            arrival=null;destination=null;content=null;capabilities=null;preview=null;
            var world=session.ServerWorld;
            int factories=world.factories.Count,rooms=world.rooms.Count;
            bool accepted=false;
            try
            {
                string reason=CreateFactory(level,actor);
                if(reason!=null)return reason;
                FactoryContentSources.Prepare(world,level);
                if(!string.IsNullOrEmpty(point?.arrivalPoint))
                {
                    arrival=point.exitInPlace?point.LayerLanding():Find(point.arrivalPoint,level,true);
                    if((point.kind is TravelPointKind.Interior or TravelPointKind.TrialFinish) &&
                        !TravelRules.MatchesInterior(point,arrival))return TravelNotice.Destination;
                    if(arrival==null)
                    {
                        Debug.LogWarning($"Не найдена точка прибытия: мир={world.worldId}, уровень={level}, точка={point.arrivalPoint}.");
                        return TravelNotice.Destination;
                    }
                }
                using(TransitionTiming.Measure("travel.content-read",level))
                {
                    var authoring=RoomAuthoring.Load(level,world);
                    content=RoomContentBatch.Read(authoring,level);
                    arrival??=CampaignReturns.Arrival(world,actor,point,level,content.travelPoints);
                    capabilities=RoomDoorCapabilityContent.Read(authoring,level);
                }
                if((level=="hub" && point==null) || arrival!=null || FactoryContentSources.IsGenerated(world,level))
                {
                    using var timingArrival=TransitionTiming.Measure("travel.arrival-layout",level);
                    destination=RoomLayout.Load(level,world);
                    preview=TravelLanding.Preview(world,level,destination,content);
                    var hull=Anatomy.Movement(actor);
                    reason=TravelPoint.LandingRejection(preview,hull,arrival);
                    if(reason!=null)Debug.LogWarning($"Прибытие отклонено: уровень={level}, точка={arrival?.id}, позиция={arrival?.Arrival??new Vector2(preview.spawnX,preview.spawnY)}, причина={reason}");
                    // Validate every hull inside the rollback scope of a newly created region.
                    if(reason==null && partyFrom!=null)
                        foreach(var member in session.ServerPlayers)
                        {
                            if(member==actor || !CampaignRoute.Accompanies(member,partyFrom))continue;
                            reason=TravelPoint.LandingRejection(preview,Anatomy.Movement(member),arrival);
                            if(reason==null)continue;
                            Debug.LogWarning($"Нет места для {member.id} при переходе из {partyFrom} в {level}, мир {world.worldId}. {reason}");
                            return reason;
                        }
                }
                accepted=reason==null;
                return reason;
            }
            finally
            {
                // WorldFactories.Add appends synchronously. A rejected first landing must not unlock a map.
                if(!accepted && world.factories.Count>factories)
                {
                    world.factories.RemoveRange(factories,world.factories.Count-factories);
                    world.rooms.RemoveRange(rooms,world.rooms.Count-rooms);
                    FactoryContentSources.Discard(world,level);
                }
            }
        }

        // A number nobody has visited: made here, once, and kept with the world from now on.
        private string CreateFactory(string level,ActorState actor)
        {
            var world=session.ServerWorld;
            if(!WorldFactories.RequiresCreation(world,level)) return null;
            WorldFactories.TryIndex(level,out int index);
            try
            {
                using(TransitionTiming.Measure("travel.factory-create",level))
                {
                    if(WorldFactories.IsRegion(level))FactoryPreparation.CreateRegion(world,level,world.campaign!=null?actor.progression.Level:1);
                    else FactoryPreparation.Create(world,FactoryCatalogAsset.Load(),index,world.campaign!=null?actor.progression.Level:1);
                }
                Debug.Log($"Создан завод {level}: мир={world.worldId}, вид={WorldFactories.Find(world,level).profile}.");
                return null;
            }
            catch(Exception error) when(error is InvalidOperationException || error is ArgumentException || error is System.IO.InvalidDataException)
            {
                Debug.LogError($"Не удалось создать завод {level}: мир={world.worldId}. {error}");
                return TravelNotice.Creation;
            }
        }

        private void ReceiveReply(TravelReply reply)
        {
            Replied?.Invoke(reply);
            if (pending != reply.id) return;
            pending = null;
            if(!reply.accepted || !choosingCheckpoint)
                session.ShowNotice(TravelNotice.Localize(reply.accepted ? TravelNotice.Done : reply.reason));
        }
    }
}
