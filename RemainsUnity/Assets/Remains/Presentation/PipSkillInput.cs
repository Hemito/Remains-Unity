using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Remains.Presentation
{
    public sealed class PipSkillInput : MonoBehaviour, IPointerEnterHandler, IPointerClickHandler
    {
        public Action Preview, Undo;
        public void OnPointerEnter(PointerEventData e) => Preview?.Invoke();
        public void OnPointerClick(PointerEventData e)
        {
            if(e.button == PointerEventData.InputButton.Right) Undo?.Invoke();
        }
    }
}
