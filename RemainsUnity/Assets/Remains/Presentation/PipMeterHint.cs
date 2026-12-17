using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Remains.Presentation
{
    public sealed class PipMeterHint : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public Text Label;
        public void OnPointerEnter(PointerEventData e) => Label.transform.parent.gameObject.SetActive(true);
        public void OnPointerExit(PointerEventData e) => Hide();
        private void OnDisable() => Hide();
        private void Hide()
        {
            if(Label && Label.transform.parent.gameObject.activeSelf)
                Label.transform.parent.gameObject.SetActive(false);
        }
    }
}
