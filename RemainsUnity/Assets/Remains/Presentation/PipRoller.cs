using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Remains.Presentation
{
    // One detent in shell coordinates, independent of resolution and CanvasScaler.
    public sealed class PipRoller : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public RawImage Tread;
        public event Action<int> Turn;
        private const float Pitch=15;
        private float origin;
        private int detent;
        private int? pointer;
        private bool Position(PointerEventData e,out float y)
        {
            bool ok=RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform,
                e.position,e.pressEventCamera,out var point);
            y=point.y;
            return ok;
        }
        public void OnBeginDrag(PointerEventData e)
        {
            if(pointer.HasValue || e.button!=PointerEventData.InputButton.Left || !Position(e,out origin))return;
            pointer=e.pointerId;
            if(RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform,
                e.pressPosition,e.pressEventCamera,out var press)) origin=press.y;
        }
        public void OnDrag(PointerEventData e)
        {
            if(pointer!=e.pointerId || !Position(e,out float y))return;
            float travel=origin-y;
            int tick=(int)(travel/Pitch);
            int steps=tick-detent;
            detent=tick;
            float remainder=travel-tick*Pitch;
            Tread.rectTransform.anchoredPosition=new Vector2(0,-remainder*.63f);
            if(steps!=0)Turn?.Invoke(steps);
        }
        public void OnEndDrag(PointerEventData e){if(pointer==e.pointerId)Stop();}
        private void OnDisable()=>Stop();
        private void Stop()
        {
            pointer=null;detent=0;
            if(Tread)Tread.rectTransform.anchoredPosition=Vector2.zero;
        }
        public static int Move(int count,int current,int delta,int size,ref int start)
        {
            if(count==0)return -1;
            if(current<start || current>=start+size)
                current=delta>0?start-1:Math.Min(count,start+size);
            int next=Mathf.Clamp(current+delta,0,count-1);
            start=Mathf.Clamp(start,Math.Max(0,next-size+1),next);
            return next;
        }
    }
}
