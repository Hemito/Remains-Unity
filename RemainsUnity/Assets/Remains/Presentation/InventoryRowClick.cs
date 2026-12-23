using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Remains.Presentation
{
    // Rows are recycled while scrolling. Two clicks on the same button need not mean the same item.
    public sealed class InventoryRowClick : MonoBehaviour, IPointerClickHandler
    {
        public Func<string> ReadItem;
        public Action Activate;
        private string first;
        private void OnDisable()=>first=null;

        public void OnPointerClick(PointerEventData e)
        {
            if(e.button!=PointerEventData.InputButton.Left || e.dragging){first=null;return;}
            string current=ReadItem();
            bool activate=e.clickCount==2 && current!=null && current==first;
            first=e.clickCount==1?current:null;
            if(activate)Activate();
        }
    }
}
