using System;
using Mirror;
using Remains.Content;
using Remains.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    internal sealed class WorldAccessPanel : IDisposable
    {
        readonly CoopSession session;
        readonly WorldAccess access;
        readonly bool inGame;
        readonly GameObject root;
        readonly Text status;
        readonly Button[] buttons=new Button[4];

        internal WorldAccessPanel(HudElements ui,Transform parent,CoopSession session,bool inGame)
        {
            this.session=session;
            this.inGame=inGame;
            access=session.Access;
            float width=inGame?180:250;
            root=ui.Panel(parent,"WorldAccess",inGame?new Vector2(690,0):new Vector2(34,-254),
                new Vector2(width,inGame?232:274));
            Fit(ui.Label(root.transform,()=>inGame?GameLocalization.Ui("ui.access.open"):GameLocalization.Ui("ui.access.title"),
                new Vector2(8,-5),new Vector2(width-16,46)),19);
            int y=54;
            foreach(AccessMode mode in Enum.GetValues(typeof(AccessMode)))
            {
                if(inGame && mode==AccessMode.Solo)continue;
                var button=ui.Button(root.transform,()=>Name(mode),new Vector2(6,-y),new Vector2(width-12,40),()=>
                {
                    if(inGame)access.Open(mode);
                    else access.Select(mode);
                });
                buttons[(int)mode]=button;
                Fit(button.GetComponentInChildren<Text>(true),17);
                y+=42;
            }
            status=ui.Label(root.transform,Status,new Vector2(7,-y),new Vector2(width-14,48));
            Fit(status,15);
            access.Changed+=Refresh;
            Refresh();
        }

        static void Fit(Text label,int size)
        {
            label.alignment=TextAnchor.MiddleCenter;
            label.resizeTextForBestFit=true;
            label.resizeTextMinSize=11;
            label.resizeTextMaxSize=label.fontSize=size;
        }

        static string Name(AccessMode mode)=>mode switch
        {
            AccessMode.Solo=>GameLocalization.Ui("ui.access.solo"),
            AccessMode.Lan=>GameLocalization.Ui("ui.access.lan"),
            AccessMode.Friends=>GameLocalization.Ui("ui.access.friends"),
            AccessMode.Public=>GameLocalization.Ui("ui.access.public"),
            _=>throw new ArgumentOutOfRangeException(nameof(mode))
        };

        string Status()
        {
            if(inGame && access.Active==AccessMode.Lan)
                return GameLocalization.Ui("ui.access.port",session.Backlog.Port);
            if(inGame && access.Active!=AccessMode.Solo)return Name(access.Active);
            return access.Available(AccessMode.Friends)?Name(inGame?access.Active:access.Selected):
                GameLocalization.Ui("ui.access.unavailable");
        }

        void Refresh()
        {
            if(root==null)return;
            root.SetActive(!inGame || NetworkServer.localConnection!=null);
            status.text=Status();
            for(int i=0;i<buttons.Length;i++)
            {
                var button=buttons[i];
                if(button==null)continue;
                var mode=(AccessMode)i;
                bool selected=mode==(inGame?access.Active:access.Selected);
                button.interactable=access.Available(mode) && (!inGame || access.Active==AccessMode.Solo);
                OriginalButtonStyle.SetSelected(button,selected);
                button.GetComponentInChildren<Text>(true).color=selected?new Color32(255,215,42,255):
                    button.interactable?new Color32(166,255,191,255):new Color32(125,142,134,255);
            }
        }

        public void Dispose()=>access.Changed-=Refresh;
    }
}
