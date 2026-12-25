using System;
using Mirror;
using Remains.Content;
using UnityEngine;

namespace Remains.Networking
{
    internal enum AccessMode { Solo, Lan, Friends, Public }

    // Only the interactive menu opts into a private host. Explicit hosts, tests and
    // the successor in a LAN handoff retain Mirror's normal listening startup.
    internal sealed class WorldAccess
    {
        readonly CoopSession session;
        internal WorldAccess(CoopSession session) => this.session=session;
        internal AccessMode Selected {get;private set;}
        internal AccessMode Active {get;private set;}
        internal event Action Changed;
        internal bool Available(AccessMode mode)=>mode is AccessMode.Solo or AccessMode.Lan;
        internal bool Select(AccessMode mode)
        {
            if(session.CharacterSelectionLocked || !Available(mode))return false;
            Selected=mode;
            Changed?.Invoke();
            return true;
        }

        internal void StartFromMenu()
        {
            if(NetworkServer.active || NetworkClient.active)return;
            NetworkServer.listen=false;
            try {session.StartHost();}
            finally {if(!NetworkServer.active)NetworkServer.listen=true;}
        }

        internal void HostStarted()
        {
            Active=NetworkServer.listen?AccessMode.Lan:AccessMode.Solo;
            if(Active==AccessMode.Solo && Selected!=AccessMode.Solo)Open(Selected);
            else Changed?.Invoke();
        }

        internal void Stopped()
        {
            Active=AccessMode.Solo;
            Selected=AccessMode.Solo;
            Changed?.Invoke();
        }

        internal bool Open(AccessMode mode)
        {
            if(!NetworkServer.active || NetworkServer.localConnection==null || session.Handoff.Closing ||
                mode!=AccessMode.Lan || Active!=AccessMode.Solo || NetworkServer.listen)return false;
            try
            {
                StartListening(session.transport,session.maxConnections);
            }
            catch(Exception error)
            {
                Debug.LogWarning($"Не удалось открыть мир для LAN, порт {session.Backlog?.port}: {error}");
                session.ShowNotice(GameLocalization.Ui("ui.access.failed"));
                return false;
            }
            Active=mode;
            Changed?.Invoke();
            return true;
        }

        internal static void StartListening(Transport transport,int limit)
        {
            if(transport==null || transport!=Transport.active || transport.ServerActive() || limit<1)
                throw new InvalidOperationException("Не удалось открыть мир: проверьте активный транспорт и лимит группы.");
            // NetworkServer.Listen with listen=false already registered callbacks and
            // created the local connection. Reinitializing the server would lose state.
            try
            {
                transport.ServerStart();
                if(!transport.ServerActive())throw new InvalidOperationException("Транспорт не запущен.");
                NetworkServer.maxConnections=limit;
                NetworkServer.listen=true;
            }
            catch
            {
                NetworkServer.listen=false;
                NetworkServer.maxConnections=0;
                transport.ServerStop();
                throw;
            }
        }
    }
}
