using System;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using Mirror;
using Remains.Networking;
using UnityEngine;

namespace Remains.Editor
{
    public static class WorldAccessChecks
    {
        static void Require(bool ok,string reason)
        {
            if(!ok)throw new InvalidOperationException(reason);
        }

        public static void RunBatch()
        {
            Require(!NetworkServer.active && !NetworkClient.active,"Для проверки доступа нужна отдельная сессия.");
            var root=new GameObject("Access checks");
            var previous=Transport.active;
            bool listen=NetworkServer.listen;
            try
            {
                var transport=root.AddComponent<RemainsKcpTransport>();
                typeof(RemainsKcpTransport).GetMethod("Awake",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(transport,null);
                var session=root.AddComponent<CoopSession>();
                Transport.active=session.transport=session.Backlog=transport;
                session.maxConnections=4;
                var access=session.Access;
                Require(access.Selected==AccessMode.Solo && access.Select(AccessMode.Lan) && access.Select(AccessMode.Solo),
                    "Ошибка переключения режима перед стартом.");
                for(int pass=0;pass<2;pass++)
                {
                    using(var busy=new Socket(AddressFamily.InterNetworkV6,SocketType.Dgram,ProtocolType.Udp))
                    {
                        busy.DualMode=true;
                        busy.ExclusiveAddressUse=true;
                        busy.Bind(new IPEndPoint(IPAddress.IPv6Any,0));
                        transport.Port=(ushort)((IPEndPoint)busy.LocalEndPoint).Port;
                        if(pass==1)
                        {
                            busy.Close();
                            Require(access.Select(AccessMode.Lan),"Ошибка выбора LAN.");
                        }
                        NetworkServer.listen=false;
                        NetworkServer.Listen(session.maxConnections);
                        NetworkClient.ConnectHost();
                        HostMode.InvokeOnConnected();
                        var local=NetworkServer.localConnection;
                        session.OnStartHost();
                        Require(!access.Select(AccessMode.Solo),"Выбор в главном меню изменил запущенный мир.");
                        if(pass==0)
                        {
                            Require(!transport.ServerActive() && !NetworkServer.listen,"Одиночная игра открыла порт.");
                            try
                            {
                                WorldAccess.StartListening(transport,4);
                                throw new InvalidOperationException("Не выявлен конфликт порта.");
                            }
                            catch(SocketException e) when(e.SocketErrorCode==SocketError.AddressAlreadyInUse || e.SocketErrorCode==SocketError.AccessDenied) {}
                            Require(!transport.ServerActive() && !NetworkServer.listen && NetworkServer.active,"Сбой LAN прервал локальную игру.");
                            busy.Close();
                            Require(access.Open(AccessMode.Lan),"Не удалось открыть текущую игру.");
                        }
                        Require(access.Active==AccessMode.Lan && transport.ServerActive() && NetworkServer.listen &&
                            NetworkServer.maxConnections==4 && !access.Open(AccessMode.Lan),"Неверный запуск LAN.");
                        bool connected=false;
                        var peer=new kcp2k.KcpClient(()=>connected=true,(_,_)=>{},()=>{},(_,reason)=>throw new InvalidOperationException(reason),new kcp2k.KcpConfig());
                        try
                        {
                            peer.Connect("127.0.0.1",transport.Port);
                            var watch=System.Diagnostics.Stopwatch.StartNew();
                            while((!connected || NetworkServer.connections.Count<2) && watch.ElapsedMilliseconds<4000)
                            {
                                peer.TickOutgoing();transport.ServerEarlyUpdate();transport.ServerLateUpdate();peer.TickIncoming();
                                Thread.Sleep(3);
                            }
                            Require(connected && NetworkServer.connections.Count==2 && local!=null && NetworkServer.localConnection==local,
                                "Гость не подключился или сменилось локальное соединение.");
                        }
                        finally {peer.Disconnect();}
                        NetworkClient.Disconnect();NetworkClient.Shutdown();NetworkServer.Shutdown();access.Stopped();
                        Require(access.Selected==AccessMode.Solo && !transport.ServerActive(),"После выхода остался доступ к миру.");
                    }
                }
                Debug.Log("WORLD_ACCESS_PASS solo, occupied port, hot open, LAN start, real loopback KCP peers, shutdown");
            }
            finally
            {
                NetworkClient.Shutdown();NetworkServer.Shutdown();NetworkServer.listen=listen;
                Transport.active=previous;
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }
}
