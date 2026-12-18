using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    internal sealed class QuickSelectionView
    {
        private readonly GameObject panel;
        private readonly Text[] lines=new Text[7];
        private readonly ItemTextCatalog catalog;

        public QuickSelectionView(Transform parent,HudElements ui,ItemTextCatalog catalog)
        {
            this.catalog=catalog;
            panel=ui.Panel(parent,"Выбор снаряжения",Vector2.zero,new Vector2(382,220));
            var rect=(RectTransform)panel.transform;
            rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(1,.5f);
            rect.anchoredPosition=new Vector2(-32,0);
            panel.GetComponent<Image>().raycastTarget=false;
            for(int i=0;i<lines.Length;i++)
            {
                var text=lines[i]=ui.Label(rect,"",Vector2.zero,new Vector2(354,28));
                text.rectTransform.anchorMin=text.rectTransform.anchorMax=text.rectTransform.pivot=new Vector2(.5f,.5f);
                text.rectTransform.anchoredPosition=new Vector2(0,30*(3-i));
                text.alignment=TextAnchor.MiddleCenter;
                text.fontSize=i==3?20:17;
                text.resizeTextForBestFit=true;text.resizeTextMinSize=11;text.resizeTextMaxSize=text.fontSize;
                text.color=i==3?new Color(1,.88f,.28f):new Color(.57f,.96f,.76f);
                LocalizedUiText.Bind(text,()=>text.text);
            }
            Hide();
        }

        public void Hide()=>panel.SetActive(false);

        public void Show(ActorState actor,QuickWheel wheel,string itemKey=null,ItemStack item=null)
        {
            int count=item!=null?1:Mathf.Min(wheel.Count,wheel.Ammo?5:7);
            ((RectTransform)panel.transform).SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,40+60*(count/2));
            for(int i=0;i<lines.Length;i++)
            {
                int offset=i-3;
                var entry=offset<-(count-1)/2 || offset>count/2?null:item??wheel.At(offset);
                lines[i].gameObject.SetActive(entry!=null);
                if(entry==null)continue;
                string name=catalog.Name(entry.definition,nameof(QuickSelectionView));
                string amount=entry.weaponState!=null?
                    $"{entry.weaponState.rounds}/{WeaponCatalog.Get(entry.definition).magazineSize}":
                    "× "+InventoryAvailability.Count(actor,entry);
                if(entry.weaponState!=null && WeaponCatalog.Get(entry.definition).magazineSize==0)
                    amount=entry.weaponState.conditionFraction?.ToString("P0")??"";
                string row=name+"   "+amount;
                lines[i].text=item!=null?$"[{itemKey}]  {row}":offset==0?"›  "+row+"  ‹":row;
            }
            panel.SetActive(true);
        }
    }
}
