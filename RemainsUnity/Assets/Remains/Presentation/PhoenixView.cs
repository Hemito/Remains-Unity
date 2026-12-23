using UnityEngine;

namespace Remains.Presentation
{
    public sealed class PhoenixView : MonoBehaviour
    {
        [SerializeField,InspectorName("Жар-феникс")] SpriteRenderer picture;
        [SerializeField,InspectorName("Полёт")] Sprite[] flight;
        public void Configure(SpriteRenderer renderer,Sprite[] frames){picture=renderer;flight=frames;}
        internal SpriteRenderer Picture=>picture;
        Sprite resting;
        internal void Rest() {if(resting)picture.sprite=resting;}
        // UnitPhoenix uses the first cell while perched. UnitPet repeats from fly frame 2.
        internal void Fly(float elapsed)
        {
            if(!resting)resting=picture.sprite;
            int frame=Mathf.Max(0,Mathf.FloorToInt(elapsed*30));
            picture.sprite=flight[frame<flight.Length?frame:1+(frame-1)%(flight.Length-1)];
        }
    }
}
