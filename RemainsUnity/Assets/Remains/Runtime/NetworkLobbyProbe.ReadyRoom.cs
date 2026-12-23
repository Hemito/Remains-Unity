using System.Collections;
using System.Linq;
using Remains.Networking;
using UnityEngine.UI;

namespace Remains.Runtime
{
    public sealed partial class NetworkLobbyProbe
    {
        private bool FreshRoom=>runtime.Options.Smoke.Contains("-new-");
        private IEnumerator CheckRoom()
        {
            var hud=runtime.Hud;
            var session=runtime.Session;
            var lobby=session.Lobby;
            var panel=hud.NetworkLobby;
            int count=runtime.Options.ProbePeers;
            bool firstGuest=runtime.Options.Character=="lobby-client-1";
            yield return null;
            if(Host)
            {
                hud.Menu.Lobby.onClick.Invoke();
                if(FreshRoom)
                {
                    while(!hud.Modes.IsOpen) yield return null;
                    hud.Modes.Free.onClick.Invoke();
                }
            }
            else
            {
                hud.Menu.Address.text="127.0.0.1";
                hud.Menu.Join.onClick.Invoke();
            }
            while(lobby.ClientRoom?.members.Length!=count) yield return null;
            bool HostReady()=>lobby.ClientRoom?.members.Any(m=>m.host && m.ready)==true;
            int ReadyCount()=>lobby.ClientRoom?.members.Count(m=>m.ready)??-1;
            void Toggle()=>panel.ReadyButton.onClick.Invoke();
            Button StartButton()=>panel.StartButtonRect.GetComponent<Button>();
            var room=lobby.ClientRoom.Value;
            if(room.members.Count(m=>m.host)!=1 || room.members.Single(m=>m.connection==room.self).character!=runtime.Options.Character ||
                (panel.StartButtonRect!=null)!=Host || panel.ReadyButton==null || panel.CopyPickerVisible ||
                session.LocalActor!=null || session.ServerWorld!=null || (Host && room.worldId!=original?.WorldId))
            {Finish(false,"Неверный список участников, выбранный мир или действия перед запуском.");yield break;}
            if(Host)
            {
                while(ReadyCount()!=count-1) yield return null;
                if(StartButton().interactable){Finish(false,"Запуск доступен до готовности хоста.");yield break;}
                Toggle();
                while(!HostReady() || ReadyCount()!=count-1) yield return null;
                lobby.StartSelected();
                if(StartButton().interactable || !lobby.Waiting || session.ServerWorld!=null)
                {Finish(false,"Гость снял готовность, но сервер разрешил запуск.");yield break;}
                Toggle();
                while(HostReady() || ReadyCount()!=count-1) yield return null;
                Toggle();
                while(ReadyCount()!=count) yield return null;
                if(!StartButton().interactable){Finish(false,"Группа готова, запуск заблокирован.");yield break;}
                StartButton().onClick.Invoke();
            }
            else
            {
                Toggle();
                if(firstGuest)
                {
                    while(!HostReady()) yield return null;
                    Toggle();
                    while(HostReady()) yield return null;
                    Toggle();
                }
            }
            while(session.LocalActor==null || session.World?.actors.Count(a=>a.player && a.connected)!=count) yield return null;
            bool correct=lobby.ClientRoom==null && !lobby.ClientWaiting && panel.ReadyButton==null &&
                (FreshRoom || session.World.seed==143 && (!Host || session.World.worldId==original.WorldId));
            Finish(correct,"Сбор группы через меню, отзыв готовности и запуск общего мира. Игроков "+count+", мир "+session.World.worldId);
        }
    }
}
