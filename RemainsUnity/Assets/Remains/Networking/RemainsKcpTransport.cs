using System;
using System.Net.Sockets;
using kcp2k;
using UnityEngine;

namespace Remains.Networking
{
    // KcpTransport with each server connection's reliable backlog visible (kcp2k keeps its server protected). The
    // session pauses world ticks to a peer whose link cannot keep up instead of letting kcp2k disconnect it at
    // 10000 queued segments (KcpPeer.QueueDisconnectThreshold).
    public sealed class RemainsKcpTransport : KcpTransport
    {
        // Planned host migration already owns its retry schedule and its snapshot deadline.
        internal Func<bool> SessionManagesRetry {private get;set;}

        protected override void Awake()
        {
            base.Awake();
            client=new JoiningClient(this,config);
        }

        private sealed class JoiningClient : KcpClient
        {
            private readonly RemainsKcpTransport transport;
            private bool reportedRefusal;

            public JoiningClient(RemainsKcpTransport transport,KcpConfig config) : base(
                ()=>transport.OnClientConnected.Invoke(),
                (data,channel)=>transport.OnClientDataReceived.Invoke(data,FromKcpChannel(channel)),
                ()=>transport.OnClientDisconnected?.Invoke(),
                (error,reason)=>transport.OnClientError?.Invoke(ToTransportError(error),reason),
                config) =>this.transport=transport;

            protected override bool RawReceive(out ArraySegment<byte> segment)
            {
                if(connected || socket==null || transport.SessionManagesRetry?.Invoke()==true) return base.RawReceive(out segment);
                // A UDP refusal before the host binds its port is not a disconnect from a
                // joined session. Keep the same socket, reliable Hello and original KCP deadline.
                try {return socket.ReceiveNonBlocking(rawReceiveBuffer,out segment);}
                catch(SocketException error) when(error.SocketErrorCode is SocketError.ConnectionReset or SocketError.ConnectionRefused)
                {
                    if(!reportedRefusal)
                    {
                        reportedRefusal=true;
                        Debug.LogWarning($"KCP_EARLY_REFUSAL: до подтверждения входа от {remoteEndPoint} получен {error.SocketErrorCode}. Ждём ответ в пределах исходного таймаута {timeout} мс.");
                    }
                    segment=default;
                    return false;
                }
                catch(SocketException error)
                {
                    Debug.LogWarning($"Ошибка KCP при входе на {remoteEndPoint}: {error.SocketErrorCode}. Подключение прекращено.");
                    Disconnect();
                    segment=default;
                    return false;
                }
            }

            protected override void OnDisconnected()
            {
                reportedRefusal=false;
                base.OnDisconnected();
            }
        }

        // Segments queued and in flight to a connection (0 for an unknown one, such as the host's local client).
        public int ServerBacklog(int connectionId)=>
            server!=null && server.connections.TryGetValue(connectionId,out var connection)?connection.SendQueueCount+connection.SendBufferCount:0;
    }
}
