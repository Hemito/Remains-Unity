using System;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    public sealed class PipDeviceView : MonoBehaviour
    {
        public Button Information;
        public RawImage[] Lamps;
        public Text Section;
        public PipRoller Roller;
        public Text[] Meters,Values;
        public Text[] Headers,Keys,Condition,Ammo;
        public GameObject Info;
        public Button[] Tabs,Rows;
        public RawImage Map;
        public Image World;
        public Text Message;
        public InventoryDescriptionView Body;
        public Scrollbar List;
        private bool LampsReady()=>Lamps!=null && Array.TrueForAll(Lamps,l=>l && l.GetComponent<PipLamp>());
        public void Validate(int count)
        {
            bool Bad<T>(T[] a,int n) where T:UnityEngine.Object=>a==null || a.Length!=n || Array.Exists(a,x=>!x);
            if(!Information || !LampsReady() || !Section || !Roller || !Roller.Tread || !Info || !Map || !World || !Message ||
                !Body || !List || Bad(Lamps,3) || Bad(Meters,9) || Bad(Values,9) || Bad(Headers,4) ||
                Bad(Keys,count) || Bad(Condition,count) || Bad(Ammo,count) || Bad(Tabs,5) || Bad(Rows,12))
                throw new InvalidOperationException("ПипБак: проверьте органы управления, показатели, столбцы и вкладки информации.");
            Body.Validate();
        }
    }
}
