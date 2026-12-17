using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    public sealed class LiftView : MonoBehaviour
    {
        public Text Title;
        public Button[] Floors;
        public Button Exit,Close;
        Action closeMenu;
        TravelPoint source;
        TravelPoint[] stops;
        CoopSession session;
        public static string Caption(TravelPoint point)=>GameLocalization.UiText("lift.title","Лифт",nameof(LiftView))+
            " № "+LiftAccess.Number(point.level,point.liftBand);

        public static LiftView Create(Transform parent,CoopSession session,Action close)
        {
            var prefab=GameAssets.Load<LiftView>("Presentation/Lift");
            if(!prefab)throw new InvalidOperationException("Не задана панель лифта Presentation/Lift");
            var view=Instantiate(prefab,parent,false);
            view.gameObject.SetActive(false);
            view.session=session;
            view.closeMenu=close;
            view.Close.onClick.AddListener(()=>close());
            view.Exit.onClick.AddListener(()=>view.Go(null));
            LocalizedUiText.Bind(view.Title,()=>view.source==null?"":Caption(view.source));
            LocalizedUiText.Bind(view.Exit.GetComponentInChildren<Text>(true),()=>GameLocalization.UiText("lift.exit","На выход",nameof(LiftView)));
            LocalizedUiText.Bind(view.Close.GetComponentInChildren<Text>(true),()=>GameLocalization.UiText(
                "prefab.97d3ea287adf36e4fbe973821983ab8b.882184288513464139","Закрыть · Esc",nameof(LiftView)));
            for(int i=0;i<view.Floors.Length;i++)
            {
                int index=i;
                var button=view.Floors[i];
                button.onClick.AddListener(()=>view.Go(view.stops[index]));
                LocalizedUiText.Bind(button.GetComponentInChildren<Text>(true),()=>view.Floor(index));
            }
            return view;
        }
        string Floor(int index)=>stops==null || index>=stops.Length?"":GameLocalization.Format(
            "lift.floor",$"Этаж {stops[index].liftBand+1}",nameof(LiftView))+"  ·  "+LiftAccess.Number(source.level,stops[index].liftBand);

        public void Open(TravelPoint point)
        {
            source=point;
            stops=session.Travel.Points(point.level).Where(p=>LiftAccess.ValidStop(source,p)).OrderBy(p=>p.liftBand).ToArray();
            if(stops.Length>Floors.Length)throw new InvalidOperationException($"Лифт {point.id}, недостаточно кнопок для {stops.Length} остановок.");
            for(int i=0;i<Floors.Length;i++)Floors[i].gameObject.SetActive(i<stops.Length);
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
        }
        public void Refresh(bool pending)
        {
            Title.text=Caption(source);
            Exit.interactable=!pending;
            for(int i=0;i<stops.Length;i++)
            {
                Floors[i].interactable=!pending;
                Floors[i].GetComponentInChildren<Text>(true).text=Floor(i);
            }
        }
        void Go(TravelPoint target)
        {
            if(!gameObject.activeSelf || session.Travel.Pending)return;
            // Publish the end of menu pause before travel on the same reliable channel.
            closeMenu();
            session.Travel.RequestLift(source,target);
        }
    }
}
