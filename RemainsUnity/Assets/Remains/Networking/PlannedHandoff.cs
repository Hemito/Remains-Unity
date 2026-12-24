using System;
using System.Collections.Generic;
using Mirror;
using Remains.Content;
using Remains.Persistence;
using UnityEngine;

namespace Remains.Networking
{
    internal struct HostConsent : NetworkMessage { public string world,branch; public bool willing; }
    internal struct HostPrepare : NetworkMessage { public string world,branch,actor,transfer; public long revision; }
    internal struct HostGrant : NetworkMessage { public HostPrepare offer; public string snapshot; }
    internal struct HostGrantAck : NetworkMessage { public string snapshot; }

    // Only the outgoing authority orders offers. A later receipt can never replace an issued grant.
    internal sealed class HostVolunteers
    {
        readonly List<int> willing=new();
        internal void Consent(int peer,bool accepted)
        {
            if(!accepted)willing.Remove(peer);
            else if(!willing.Contains(peer))willing.Add(peer);
        }

        internal bool Contains(int id)=>willing.Contains(id);
        internal int? First(Predicate<int> eligible)
        {
            foreach(int id in willing)if(eligible(id))return id;
            return null;
        }
    }

    // Graceful handover only. Loss of transport by itself is never permission to start a host.
    internal sealed class PlannedHandoff
    {
        readonly CoopSession session;
        HostVolunteers volunteers;
        int? chosen;
        HostPrepare offer;
        RecoverySnapshot final,receipt,authorized;
        double deadline;
        bool sent,delivered;
        readonly HashSet<int> followers=new();
        HostContinuation serving,expected,seen;
        string followAddress,followCharacter;
        double followUntil;
        int retries;
        internal float BatchSuccessorDelay {private get;set;}
        internal float SuccessorDelay=>Application.isBatchMode && authorized!=null?BatchSuccessorDelay:0;

        // KCP on Windows can report a closed port before the next host has opened its listener.
        // Never repeat a cancelled connection, a protocol rejection or a profile submission.
        internal static float RetryDelay(bool connecting,int retries,double remaining)
        {
            if(!connecting || retries>=5)return 0;
            float delay=Math.Min(2f,.5f*(retries+1));
            return remaining>delay?delay:0;
        }

        internal float LostConnection(bool connecting)
        {
            if(expected.transfer==null)return 0;
            var delay=RetryDelay(connecting,retries,followUntil-Time.realtimeSinceStartupAsDouble);
            if(delay>0)
            {
                retries++;
                Debug.LogWarning($"Новый хост {followAddress} ещё не принял соединение. Повтор {retries} через {delay} с, снимок {expected.snapshot}.");
            }
            else
            {
                if(connecting)session.ShowNotice(Failed());
                CancelFollow();
            }
            return delay;
        }

        internal void CancelFollow()
        {
            expected=seen=default;
            followAddress=followCharacter=null;
        }

        internal bool Retry()
        {
            if(expected.transfer==null || session.CharacterId!=followCharacter || session.networkAddress!=followAddress ||
                NetworkClient.active || NetworkServer.active || Time.realtimeSinceStartupAsDouble>=followUntil)return false;
            session.BeginJoinSelection();
            session.StartClient();
            return true;
        }
        HostFollow? redirect;
        internal bool ReadyGuest(int id)=>volunteers!=null && volunteers.Contains(id) && session.EligibleSuccessor(id);
        internal bool Following=>expected.transfer!=null;
        internal bool Closing=>chosen.HasValue;
        internal bool Waiting {get;private set;}
        internal bool Willing {get;private set;}
        internal bool Frozen=>Closing || Waiting;
        internal bool Ready=>volunteers?.First(session.EligibleSuccessor)!=null;

        internal PlannedHandoff(CoopSession session)=>this.session=session;

        internal void StartServer()
        {
            volunteers=new HostVolunteers();
            chosen=null;sent=delivered=false;final=null;
            followers.Clear();
            session.RegisterServerHandler<HostConsent>(MessageTiming.Server<HostConsent>((c,m)=>
            {
                if(Closing || c==NetworkServer.localConnection || session.ServerWorld is not {} world ||
                    m.world!=world.worldId || m.branch!=world.branchId || session.ConnectedActor(c)==null)return;
                volunteers.Consent(c.connectionId,m.willing);
            }));
            session.RegisterServerHandler<HostGrantAck>(MessageTiming.Server<HostGrantAck>((c,m)=>
            {
                if(!sent || m.snapshot!=final.Id)return;
                if(c.connectionId==chosen && !delivered)
                {
                    delivered=true;
                    foreach(int id in followers)
                        if(NetworkServer.connections.TryGetValue(id,out var other))
                            other.Send(new HostFollow {address=c.address,snapshot=final.Id,transfer=offer.transfer});
                }
                else if(delivered)followers.Remove(c.connectionId);
            }));
        }

        internal void StartClient()
        {
            Waiting=Willing=false;
            authorized=receipt=null;
            redirect=null;
            seen=default;
            NetworkClient.RegisterHandler<HostContinuation>(MessageTiming.Client<HostContinuation>(m=>seen=m));
            NetworkClient.RegisterHandler<HostFollow>(MessageTiming.Client<HostFollow>(Follow));
            NetworkClient.RegisterHandler<HostPrepare>(MessageTiming.Client<HostPrepare>(Prepare));
            NetworkClient.RegisterHandler<HostGrant>(MessageTiming.Client<HostGrant>(Accept));
        }

        internal void Identify(NetworkConnectionToClient connection)
        {
            if(serving.transfer!=null && serving.snapshot==session.Lobby.Startup.Selected?.Id)
                connection.Send(serving);
        }

        internal string CheckDestination()
        {
            if(expected.transfer==null)return null;
            bool matches=HandoffRoute.Matches(expected,seen);
            CancelFollow();
            if(matches)return null;
            Debug.LogWarning($"Узел {session.networkAddress} не подтвердил продолжение переданного мира. Профиль не отправлен.");
            return Failed();
        }

        internal void Toggle()
        {
            if(Frozen || NetworkServer.active || !NetworkClient.isConnected || session.LocalActor==null)return;
            Willing=!Willing;
            session.SendToServer(new HostConsent {world=session.World.worldId,branch=session.World.branchId,willing=Willing});
        }

        internal void Left(int peer)
        {
            volunteers?.Consent(peer,false);
            followers.Remove(peer);
            if(peer==chosen)deadline=0;
        }

        internal void Leave()
        {
            if(Frozen)return;
            if(!NetworkServer.active){session.StopClient();return;}
            if(volunteers.First(session.EligibleSuccessor) is not int id){session.StopHost();return;}
            chosen=id;
            deadline=Time.realtimeSinceStartupAsDouble+12;
            var world=session.ServerWorld;
            var connection=NetworkServer.connections[id];
            offer=new HostPrepare {world=world.worldId,branch=world.branchId,
                actor=session.ConnectedActor(connection).id,revision=++world.revision};
            offer.transfer=Guid.NewGuid().ToString("N");
            connection.Send(offer);
            foreach(var pair in NetworkServer.connections)
            {
                if(pair.Key==id || !session.EligibleSuccessor(pair.Key))continue;
                followers.Add(pair.Key);
                pair.Value.Send(offer);
            }
            final=session.FinalHandoffCopy();
            Notice();
        }

        static string Failed()=>GameLocalization.UiText("handoff.failed",
            "Передать мир не удалось. Проверьте копии в меню сохранений.",nameof(PlannedHandoff));
        void Notice()=>session.ShowNotice(GameLocalization.UiText("handoff.wait",
            "Передача мира новому хосту…",nameof(PlannedHandoff)));

        // This runs only after the canonical file and the matching guest pair are durable.
        internal void Confirmed(int peer,BackupAckMessage ack)
        {
            if(sent || chosen!=peer || final==null || ack.revision!=offer.revision ||
                ack.snapshot!=final.Id || !NetworkServer.connections.TryGetValue(peer,out var connection) ||
                session.ConnectedActor(connection)?.id!=offer.actor)return;
            sent=true;
            connection.Send(new HostGrant {offer=offer,snapshot=ack.snapshot});
            Debug.Log($"Передача мира {offer.world} → {offer.actor}, снимок {ack.snapshot}, ревизия {offer.revision}.");
        }

        internal void Pump()
        {
            if((delivered && followers.Count==0) || Time.realtimeSinceStartupAsDouble>=deadline)
            {
                if(!delivered)
                {
                    Debug.LogWarning($"Нет подтверждения передачи мира {offer.world}, ревизия {offer.revision}, игрок {offer.actor}. Выход без повторного назначения.");
                    session.ShowNotice(Failed());
                }
                else if(followers.Count>0)
                    Debug.LogWarning($"Мир {offer.world} передан, без подтверждения адреса осталось игроков: {followers.Count}.");
                session.StopHost();
            }
        }

        internal void EndServer()
        {
            chosen=null;
            volunteers=null;
            serving=default;
            followers.Clear();
            sent=delivered=false;
            final=null;
        }

        bool Matches(HostPrepare message)=>!NetworkServer.active && Willing &&
            session.World is {} world && world.worldId==message.world && world.branchId==message.branch &&
            session.LocalActorId==message.actor;

        void Prepare(HostPrepare message)
        {
            if(Waiting || NetworkServer.active || session.World is not {} world || session.LocalActor==null ||
                world.worldId!=message.world || world.branchId!=message.branch ||
                !Guid.TryParseExact(message.transfer,"N",out _) ||
                !world.actors.Exists(a=>a.player && a.connected && a.id==message.actor) ||
                (session.LocalActorId==message.actor && !Willing))return;
            offer=message;
            Waiting=true;
            Notice();
        }

        internal void Saved(RecoverySnapshot copy)
        {
            if(Waiting && copy.WorldId==offer.world && copy.Revision==offer.revision)receipt=copy;
        }

        void Accept(HostGrant message)
        {
            if(!Waiting || !Matches(message.offer) || authorized!=null || receipt==null ||
                offer.transfer!=message.offer.transfer || offer.revision!=message.offer.revision || receipt.Id!=message.snapshot)return;
            authorized=receipt;
            session.SendToServer(new HostGrantAck {snapshot=receipt.Id});
        }

        void Follow(HostFollow message)
        {
            if(!Waiting || NetworkServer.active || session.LocalActorId==offer.actor || redirect.HasValue ||
                offer.transfer!=message.transfer || string.IsNullOrEmpty(message.snapshot))return;
            if(HandoffRoute.TryAddress(session.networkAddress,message.address,out var address))
            {
                message.address=address;
                redirect=message;
            }
            else Debug.LogWarning($"Автопереход мира {offer.world} с {session.networkAddress} на {message.address} недоступен. Подключитесь вручную.");
            session.SendToServer(new HostGrantAck {snapshot=message.snapshot});
        }

        internal void Stopped(bool failed)
        {
            var copy=authorized;
            var follow=redirect;
            bool canFollow=follow.HasValue && receipt!=null && receipt.Id==follow.Value.snapshot;
            redirect=null;
            CancelFollow();
            bool prepared=Waiting;
            Willing=Waiting=false;
            receipt=authorized=null;
            if(!prepared)return;
            if(failed || (copy==null && !canFollow) || NetworkClient.active || NetworkServer.active)
            {
                Debug.LogWarning($"Передача мира {offer.world} остановлена до назначения, игрок {offer.actor}.");
                session.ShowNotice(Failed());
                return;
            }
            if(canFollow)
            {
                var route=follow.Value;
                followUntil=Time.realtimeSinceStartupAsDouble+12;
                retries=0;
                followAddress=route.address;followCharacter=session.CharacterId;
                expected=new HostContinuation {snapshot=route.snapshot,transfer=route.transfer};
                session.BeginJoinSelection();
                session.networkAddress=route.address;
                Debug.Log($"Переход мира {offer.world} к {offer.actor}, снимок {route.snapshot}.");
                session.StartClient();
                return;
            }
            serving=new HostContinuation {snapshot=copy.Id,transfer=offer.transfer};
            Debug.Log($"Принимаю мир {copy.WorldId}, игрок {offer.actor}, снимок {copy.Id}, ревизия {copy.Revision}.");
            session.BeginJoinSelection();
            session.ConfigureHostStartup(SessionStartupIntent.Continue(copy));
            session.StartHost();
        }
    }
}
