using System.Collections;
using UnityEngine;

namespace Remains.Presentation
{
    public sealed class CaptiveView:MonoBehaviour
    {
        public const string Folder="Presentation/Captives/";
        [SerializeField] SpriteRenderer picture;
        [SerializeField] Sprite[] frames;
        bool initialized,opened;
        public void Bind(SpriteRenderer renderer,Sprite[] sequence)
        {
            picture=renderer;
            frames=sequence;
        }
        public SpriteRenderer Picture=>picture;
        public bool Opened=>opened;
        public void Face(bool left)=>picture.flipX=left;
        public void Refresh(bool free,bool reset)
        {
            if(!reset && initialized && opened==free)return;
            StopAllCoroutines();
            if(!reset && initialized && free && isActiveAndEnabled)StartCoroutine(Open());
            else picture.sprite=frames[free?frames.Length-1:0];
            initialized=true;
            opened=free;
        }
        IEnumerator Open()
        {
            var delay=new WaitForSeconds(5f/30);
            for(int i=1;i<frames.Length;i++)
            {
                yield return delay;
                picture.sprite=frames[i];
            }
        }
        void OnDisable()
        {
            if(opened)picture.sprite=frames[frames.Length-1];
        }
    }
}
