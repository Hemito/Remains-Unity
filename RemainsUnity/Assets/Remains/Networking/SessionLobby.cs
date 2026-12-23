using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Mirror;
using Remains.Persistence;
using Remains.Domain;
using Remains.Content;
using UnityEngine;

namespace Remains.Networking
{
    [Serializable]
    public sealed class LobbyCopy
    {
        public string key,holder;
        public int connection;
        public WorldSummary summary;
    }

    public sealed class SessionLobby
    {
        private readonly CoopSession session;
        private readonly Dictionary<int,JoinMessage> pending=new();
        private readonly HashSet<int> ready=new();
        public ReadyRoomMessage? ClientRoom {get;private set;}
        private bool GroupReady=>NetworkServer.localConnection!=null &&
            pending.ContainsKey(NetworkServer.localConnection.connectionId) && pending.Keys.All(ready.Contains);
        private readonly Dictionary<int,Dictionary<string,WorldSummary>> offers=new();
        private readonly Dictionary<string,RecoverySnapshot> clientCopies=new();
        private string initialHash,selected="",request,error="";
        private int source;
        private SnapshotTransfer transfer;
        private float deadline;
        private bool published,clientStateReceived,offerPublicationRequested;
        private SessionStartupIntent configuredStartup;
        private SessionStartupIntent startup=SessionStartupIntent.ChooseCopies();
        private bool startupRequested;
        private string pendingHostStop;
        private string hostCharacterId;
        public SessionStartupMode StartupMode=>startup.Mode;
        public SessionStartupIntent Startup=>startup;
        private SaveStore.Selection contentPending;
        public List<ContentDifference> ContentDifferences {get;private set;}=new();
        private byte[] outgoing;
        private string outgoingRequest;
        public int SentBytes {get;private set;}
        public bool Waiting {get;private set;}
        public bool Busy=>transfer!=null || contentPending!=null;
        public int ReceivedBytes=>transfer?.ReceivedBytes ?? 0;
        public bool ClientWaiting {get;private set;}
        public bool ClientChoosingCopies {get;private set;}
        public bool ClientContentPending {get;private set;}
        public bool ClientBusy {get;private set;}
        public string ClientSelected {get;private set;}
        public string ClientError {get;private set;}
        public int ClientPlayers {get;private set;}
        public List<LobbyCopy> Copies {get;}=new();
        public event Action Changed;
        public SessionLobby(CoopSession session) {this.session=session;}

        public void ConfigureStartup(SessionStartupIntent intent)
        {
            if(NetworkServer.active || NetworkClient.active) throw new InvalidOperationException("Нельзя менять намерение запуска после начала подключения.");
            configuredStartup=intent??throw new ArgumentNullException(nameof(intent));
        }
        internal void CancelConfiguredStartup()=>configuredStartup=null;
        public void RegisterServer(bool wait)
        {
            pendingHostStop=null;
            startup=configuredStartup??SessionStartupIntent.ChooseCopies();configuredStartup=null;startupRequested=false;
            hostCharacterId=startup.ChoosesCopies?null:session.CharacterId;
            if(!wait && !startup.ChoosesCopies) throw new InvalidOperationException("Явное намерение запуска требует проверки контента через лобби.");
            pending.Clear();ready.Clear();offers.Clear();selected="";error="";transfer=null;Waiting=wait;
            contentPending=null;ContentDifferences.Clear();
            var initial=startup.Mode==SessionStartupMode.ContinueSelected?startup.Selected:
                startup.Mode==SessionStartupMode.NewWorld?null:session.Saves.SelectedSnapshot();
            initialHash=initial?.Id;
            session.RegisterServerHandler<LobbyReadyMessage>(MessageTiming.Server<LobbyReadyMessage>(ReceiveReady));
            session.RegisterServerHandler<SaveOfferMessage>(Remains.Networking.MessageTiming.Server<SaveOfferMessage>(ReceiveOffer));
            session.RegisterServerHandler<SaveChunkMessage>(Remains.Networking.MessageTiming.Server<SaveChunkMessage>(ReceiveChunk));
            session.RegisterServerHandler<SaveTransferErrorMessage>(Remains.Networking.MessageTiming.Server<SaveTransferErrorMessage>((connection,message)=>
            {if(Busy && connection.connectionId==source && message.request==request) Fail(message.error);}));
        }
        public void RegisterClient()
        {
            ResetClient();
            NetworkClient.RegisterHandler<LobbyStateMessage>(Remains.Networking.MessageTiming.Client<LobbyStateMessage>(message=>
            {
                ClientRoom=null;ClientWaiting=message.waiting;ClientBusy=message.busy;ClientSelected=message.selected;
                ClientChoosingCopies=message.choosingCopies;ClientContentPending=message.contentPending;
                ClientError=message.error;ClientPlayers=message.players;Copies.Clear();
                clientStateReceived=true;
                if(offerPublicationRequested)
                {
                    try {PublishOffers();}
                    catch(Exception failure)
                    {
                        Debug.LogError("Не удалось опубликовать копии для совместной игры: "+failure);
                        session.ShowNotice("Не удалось подготовить список копий: "+failure.Message);
                        session.StopClient();
                    }
                }
            }));
            NetworkClient.RegisterHandler<ReadyRoomMessage>(MessageTiming.Client<ReadyRoomMessage>(message=>ClientRoom=message));
            NetworkClient.RegisterHandler<LobbyCopyMessage>(Remains.Networking.MessageTiming.Client<LobbyCopyMessage>(message=>Copies.Add(JsonUtility.FromJson<LobbyCopy>(message.json))));
            NetworkClient.RegisterHandler<LobbyStateEndMessage>(Remains.Networking.MessageTiming.Client<LobbyStateEndMessage>(_=>Changed?.Invoke()));
            NetworkClient.RegisterHandler<SaveRequestMessage>(Remains.Networking.MessageTiming.Client<SaveRequestMessage>(SendCopy));
        }
        public void ResetClient()
        {
            configuredStartup=null;ClientRoom=null;
            outgoing=null;SentBytes=0;published=false;clientStateReceived=false;offerPublicationRequested=false;clientCopies.Clear();Copies.Clear();ClientWaiting=false;ClientBusy=false;
            ClientSelected="";ClientError="";ClientPlayers=0;ClientChoosingCopies=false;ClientContentPending=false;Changed?.Invoke();
        }
        public void PublishOffers()
        {
            if(published) return;
            if(!NetworkServer.active)
            {
                offerPublicationRequested=true;
                // Join admission is not blocked by save enumeration. Wait for an
                // explicit host state; default false is not a received decision.
                if(!clientStateReceived) return;
                if(!ClientWaiting || !ClientChoosingCopies) {published=true;return;}
            }
            // An ordinary local host already owns the exact configured payload.
            // Do not scan its other worlds or send this payload to itself in chunks.
            if(NetworkServer.active && !startup.ChoosesCopies) {published=true;return;}
            var copies=session.Saves.Continuations();
            var active=session.Saves.SelectedSnapshot();
            if(active!=null && copies.All(c=>c.Id!=active.Id)) copies.Add(active);
            if(copies.Count>256) throw new InvalidDataException("В профиле больше 256 продолжений: сетевой список требует отдельного индексирования. Исходные файлы сохранены.");
            foreach(var copy in copies)
            {
                clientCopies[copy.Id]=copy;
                session.SendToServer(new SaveOfferMessage {json=JsonUtility.ToJson(WorldSummary.From(copy))});
            }
            session.SendToServer(new SaveOfferMessage {complete=true});
            published=true;
        }
        private void ReceiveOffer(NetworkConnectionToClient connection,SaveOfferMessage message)
        {
            if(!Waiting || !startup.ChoosesCopies || !session.Admission.IsApproved(connection.connectionId)) return;
            if(message.complete)
            {
                if(!string.IsNullOrEmpty(message.json)) throw new InvalidDataException("Завершение списка копий содержит лишний payload.");
                if(pending.ContainsKey(connection.connectionId)) Broadcast();
                return;
            }
            var summary=JsonUtility.FromJson<WorldSummary>(message.json);
            if(summary==null || !Guid.TryParseExact(summary.worldId,"N",out _) ||
                summary.snapshot==null || summary.snapshot.Length!=64 || summary.snapshot.Any(c=>!Uri.IsHexDigit(c)))
                throw new InvalidDataException($"Некорректное описание сохранения от клиента {connection.connectionId}.");
            if(!offers.TryGetValue(connection.connectionId,out var copies)) offers[connection.connectionId]=copies=new();
            if(copies.Count>=256 && !copies.ContainsKey(summary.snapshot)) throw new InvalidDataException("Превышен размер списка продолжений клиента.");
            copies[summary.snapshot]=summary;
        }
        public void SetReady(bool value)
        {
            if(ClientRoom.HasValue && !ClientBusy && NetworkClient.isConnected)
                session.SendToServer(new LobbyReadyMessage {ready=value});
        }
        private void ReceiveReady(NetworkConnectionToClient connection,LobbyReadyMessage message)
        {
            int id=connection.connectionId;
            if(!Waiting || !startup.ReadyRoom || Busy || !pending.ContainsKey(id)) return;
            if(message.ready?ready.Add(id):ready.Remove(id)) Broadcast();
        }
        public bool HoldJoin(NetworkConnectionToClient connection,JoinMessage join)
        {
            if(!Waiting) return false;
            bool localHost=connection==NetworkServer.localConnection;
            if(!localHost && startup.ReservesHostCharacter(NetworkServer.localConnection!=null,hostCharacterId,join.character))
            {
                session.Admission.Reject(connection,$"Персонаж «{hostCharacterId}» уже выбран хостом для запуска. Выберите другого персонажа и подключитесь снова.");
                return true;
            }
            if(pending.Any(peer=>peer.Key!=connection.connectionId && peer.Value.character==join.character))
            {session.Admission.RejectDuplicateCharacter(connection,join.character);return true;}
            if(startup.ReadyRoom)
            {
                if(!CharacterName.IsProfileName(join.character))
                {connection.Disconnect();return true;}
                ready.Remove(connection.connectionId);
                // New arrivals must also consent before a pending content confirmation can launch.
                contentPending=null;ContentDifferences.Clear();error="";
            }
            pending[connection.connectionId]=join;
            if(localHost && initialHash!=null) selected=connection.connectionId+":"+initialHash;
            if(startup.StartsOnJoin(localHost) && !startupRequested)
            {
                startupRequested=true;Start(startup.Selected);return true;
            }
            Broadcast();return true;
        }
        private List<LobbyCopy> ServerCopies()
        {
            // The direct path has a selected immutable payload, not copy offers.
            // Its content dialog names that payload through Startup.Selected.WorldId.
            if(!startup.ChoosesCopies) return new();
            return pending.SelectMany(peer=>offers.TryGetValue(peer.Key,out var copies)?copies.Values.Select(summary=>new LobbyCopy {
                key=peer.Key+":"+summary.snapshot,holder=peer.Value.displayName,connection=peer.Key,summary=summary}):Enumerable.Empty<LobbyCopy>()).ToList();
        }

        public void Select(string key)
        {
            if(!NetworkServer.active || !Waiting || Busy) return;
            if(!startup.ChoosesCopies) throw new InvalidOperationException("Продолжение выбранного мира не допускает повторного выбора копии.");
            if(key!="" && ServerCopies().All(copy=>copy.key!=key)) {Fail("Выбранная копия больше недоступна.");return;}
            selected=key;error="";Broadcast();
        }
        public void StartSelected()
        {
            if(!NetworkServer.active || !Waiting || Busy) return;
            if(startup.ReadyRoom && !GroupReady) return;
            error="";
            if(!startup.ChoosesCopies) {startupRequested=true;Start(startup.Selected);return;}
            if(selected=="") {Start(null);return;}
            var copy=ServerCopies().Find(c=>c.key==selected);
            if(copy==null || !NetworkServer.connections.TryGetValue(copy.connection,out var connection))
            {Fail("Игрок с выбранной копией отключился. Выберите доступное продолжение.");return;}
            request=Guid.NewGuid().ToString("N");source=copy.connection;
            transfer=new SnapshotTransfer(copy.summary.snapshot);deadline=Time.unscaledTime+30;
            Broadcast();connection.Send(new SaveRequestMessage {request=request,snapshot=copy.summary.snapshot});
        }
        private void SendCopy(SaveRequestMessage message)
        {
            try
            {
                if(!clientCopies.TryGetValue(message.snapshot,out var copy)) throw new InvalidDataException("Предложенная копия больше недоступна.");
                byte[] bytes=Encoding.UTF8.GetBytes(copy.Json);
                if(bytes.Length>SnapshotTransfer.MaximumBytes) throw new InvalidDataException("Сохранение превышает текущий лимит передачи 32 МиБ.");
                outgoing=bytes;outgoingRequest=message.request;SentBytes=0;
            }
            catch(Exception exception) when(exception is InvalidDataException || exception is IOException)
            {session.SendToServer(new SaveTransferErrorMessage {request=message.request,error=exception.Message});}
        }
        private void ReceiveChunk(NetworkConnectionToClient connection,SaveChunkMessage message)
        {
            if(!Waiting || transfer==null || message.request!=request || connection.connectionId!=source) return;
            try
            {
                var snapshot=transfer.Append(message.total,message.offset,message.data);
                deadline=Time.unscaledTime+30;
                if(snapshot==null) return;
                var advertised=ServerCopies().Find(c=>c.key==selected)?.summary;
                if(advertised==null || JsonUtility.ToJson(WorldSummary.From(snapshot))!=JsonUtility.ToJson(advertised))
                    throw new InvalidDataException("Описание выбранной копии не совпадает с переданным сохранением.");
                Start(snapshot);
            }
            catch(Exception exception) when(exception is InvalidDataException || exception is IOException || exception is ArgumentException)
            {Fail("Передача сохранения отменена: "+exception.Message);}
        }
        private void Start(RecoverySnapshot snapshot,SaveStore.Selection accepted=null)
        {
            RecoverySnapshot previous=null;
            try
            {
                bool createNew=startup.ChoosesCopies?selected=="":startup.Mode==SessionStartupMode.NewWorld;
                startup.RequireLoad(snapshot,createNew);
                var selection=accepted??(snapshot==null?null:new SaveStore.Selection(snapshot));
                if(selection!=null && accepted==null)
                {
                    var savedContent=selection.Content;
                    var current=WeaponCatalog.ManifestCopy();
                    ContentDifferences=ContentComparison.Compare(savedContent,current);
                    if(ContentDifferences.Count>0)
                    {
                        ContentDifferences=ContentComparison.Compare(savedContent,current,true);
                        contentPending=selection;transfer=null;error="Хост сравнивает контент сохранения с текущим набором.";Broadcast();return;
                    }
                }
                // Direct continuation uses its frozen local bytes; choose-copy uses
                // the same strict/content gate after a complete verified transfer.
                previous=session.Saves.SelectedSnapshot(snapshot);
                session.StartSelectedWorld(selection,createNew,accepted!=null);
            }
            catch(Exception exception)
            {
                session.DiscardUnstartedWorld();
                if(previous!=null) session.Saves.SelectContinuation(previous);
                Fail("Не удалось загрузить выбранный мир: "+exception.Message);
                return;
            }
            transfer=null;Waiting=false;ready.Clear();Broadcast();
            var joins=pending.ToArray();pending.Clear();
            foreach(var peer in joins)
                if(NetworkServer.connections.TryGetValue(peer.Key,out var connection)) session.AdmitLobbyPlayer(connection,peer.Value);
        }
        public void ConfirmContent(bool accept)
        {
            if(!NetworkServer.active || !Waiting || contentPending==null) return;
            var snapshot=contentPending;contentPending=null;ContentDifferences.Clear();error="";
            if(accept && (!startup.ReadyRoom || GroupReady)) Start(snapshot.Snapshot,snapshot);
            else if(startup.ChoosesCopies || startup.ReadyRoom) Broadcast();
            else CancelDirectStartup("Продолжение мира отменено. Исходная копия сохранена.");
        }
        public void Disconnected(int connection)
        {
            pending.Remove(connection);ready.Remove(connection);offers.Remove(connection);
            if(!Waiting) return;
            if(transfer!=null && source==connection) {Fail("Передача прервана: владелец сохранения отключился. Исходный мир не заменён.");return;}
            if(selected.StartsWith(connection+":",StringComparison.Ordinal)) error="Владелец выбранной копии отключился. Выберите другое продолжение.";
            Broadcast();
        }
        public void Step()
        {
            if(pendingHostStop!=null)
            {
                string reason=pendingHostStop;
                pendingHostStop=null;
                if(NetworkServer.active)session.StopHost();
                session.ShowNotice(reason);
                return;
            }
            if(outgoing!=null && NetworkClient.isConnected)
            {
                var data=new byte[Math.Min(SnapshotTransfer.ChunkSize,outgoing.Length-SentBytes)];
                Buffer.BlockCopy(outgoing,SentBytes,data,0,data.Length);
                session.SendToServer(new SaveChunkMessage {request=outgoingRequest,total=outgoing.Length,offset=SentBytes,data=data});
                SentBytes+=data.Length;
                if(SentBytes==outgoing.Length) outgoing=null;
            }
            if(NetworkServer.active && transfer!=null && Time.unscaledTime>deadline) Fail("Истекло время передачи сохранения. Выбор можно повторить.");
        }
        private void Fail(string reason)
        {
            transfer=null;error=reason;Debug.LogWarning("Лобби сохранений: "+reason);
            if(startup.ChoosesCopies) Broadcast();else CancelDirectStartup(reason);
        }
        private void CancelDirectStartup(string reason)
        {
            Waiting=false;contentPending=null;ContentDifferences.Clear();Broadcast();pending.Clear();
            // The local connection can report a failed startup during Mirror.Broadcast.
            // Stopping there clears Mirror's connection list while it is being enumerated.
            if(NetworkServer.active)pendingHostStop=reason;
            else session.ShowNotice(reason);
        }
        private void Broadcast()
        {
            var copies=ServerCopies();
            var members=Waiting && startup.ReadyRoom ? pending.Select(pair=>new LobbyMember {
                connection=pair.Key,character=pair.Value.character,ready=ready.Contains(pair.Key),
                host=pair.Key==NetworkServer.localConnection?.connectionId
            }).OrderByDescending(member=>member.host).ThenBy(member=>member.connection).ToArray():null;
            foreach(int id in pending.Keys)
            {
                if(!NetworkServer.connections.TryGetValue(id,out var connection)) continue;
                connection.Send(new LobbyStateMessage {waiting=Waiting,choosingCopies=startup.ChoosesCopies,contentPending=contentPending!=null,
                    busy=Busy,selected=selected,error=error,players=pending.Count});
                if(members!=null) connection.Send(new ReadyRoomMessage {members=members,self=id,
                    worldId=startup.Selected?.WorldId,mode=startup.NewWorldMode});
                foreach(var copy in copies) connection.Send(new LobbyCopyMessage {json=JsonUtility.ToJson(copy)});
                connection.Send(new LobbyStateEndMessage());
            }
        }
    }
}
