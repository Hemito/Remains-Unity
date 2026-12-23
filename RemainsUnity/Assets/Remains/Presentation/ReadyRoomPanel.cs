using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    internal static class ReadyRoomPanel
    {
        private static string Destination(ReadyRoomMessage room)
        {
            if(!string.IsNullOrEmpty(room.worldId)) return WorldLobbyView.IdentityLabel(room.worldId,Array.Empty<string>());
            return room.mode==WorldMode.StorySkipIntro?CampaignText.Read("gui:opt1[0]/n[0]"):
                WorldModePanel.WithMode(GameLocalization.Ui("prefab.aae8012ab3a17a3489e06b5a36cf1dc6.6295667527800290936"),
                    room.mode==WorldMode.OriginalStory);
        }

        public static void Draw(WorldLobbyView view,ReadyRoomMessage room,SessionLobby lobby,ref int requestedPage,Action<int> changePage)
        {
            var members=room.members;
            var self=members.Single(member=>member.connection==room.self);
            int ready=members.Count(member=>member.ready);
            int capacity=view.Choices.Length;
            int pages=(members.Length+capacity-1)/capacity;
            int page=requestedPage=Math.Clamp(requestedPage,0,pages-1);
            LocalizedUiText.Bind(view.Instruction,()=>GameLocalization.Ui("ui.readyRoom.title")+"   ·   "+Destination(room)+"   ·   "+
                GameLocalization.Ui("ui.readyRoom.progress",ready,members.Length));
            for(int i=0;i<capacity;i++)
            {
                int index=page*capacity+i;
                var row=view.Choices[i];
                row.gameObject.SetActive(index<members.Length);
                if(index>=members.Length) continue;
                var member=members[index];
                row.interactable=false;
                row.transition=Selectable.Transition.None;
                row.targetGraphic.canvasRenderer.SetColor(Color.white);
                row.targetGraphic.color=member.ready?new Color(.14f,.58f,.34f,.78f):new Color(.16f,.27f,.23f,.65f);
                var text=row.GetComponentInChildren<Text>();
                text.supportRichText=false;
                text.fontSize=22;
                text.color=member.ready?new Color(.53f,1f,.68f):new Color(.8f,.86f,.83f);
                LocalizedUiText.Bind(text,()=>member.character+
                    (member.host?"   ·   "+GameLocalization.Ui("ui.readyRoom.host"):"")+
                    (member.connection==room.self?"   ·   "+GameLocalization.Ui("ui.readyRoom.self"):"")+"\n"+
                    (member.ready?GameLocalization.Ui("ui.readyRoom.ready"):GameLocalization.Ui("ui.readyRoom.waiting")));
            }
            view.Previous.gameObject.SetActive(pages>1);
            view.Page.gameObject.SetActive(pages>1);
            view.Next.gameObject.SetActive(pages>1);
            view.Previous.interactable=page>0;
            view.Next.interactable=page+1<pages;
            view.Page.text=$"{page+1}/{pages}";
            view.Previous.onClick.AddListener(()=>changePage(page-1));
            view.Next.onClick.AddListener(()=>changePage(page+1));
            LocalizedUiText.Bind(view.Status,()=>self.host?
                GameLocalization.Ui("ui.readyRoom.hostHint"):
                GameLocalization.Ui("ui.readyRoom.guestHint"));
            var toggle=view.NewWorld;
            LocalizedUiText.Bind(toggle.GetComponentInChildren<Text>(),()=>self.ready?GameLocalization.Ui("ui.readyRoom.withdraw"):GameLocalization.Ui("ui.readyRoom.ready"));
            toggle.onClick.AddListener(()=>lobby.SetReady(!self.ready));
            view.StartGame.gameObject.SetActive(self.host);
            if(!self.host) return;
            LocalizedUiText.Bind(view.StartGame.GetComponentInChildren<Text>(),()=>GameLocalization.Ui("ui.readyRoom.start"));
            view.StartGame.interactable=ready==members.Length;
            view.StartGame.onClick.AddListener(lobby.StartSelected);
        }
    }
}
