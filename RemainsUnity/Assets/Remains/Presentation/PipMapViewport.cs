using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Remains.Presentation
{
    // One window in the same half-metre grid as the HUD. A dragged map stays fixed in world space.
    public sealed class PipMapViewport : MonoBehaviour, IBeginDragHandler, IDragHandler, IScrollHandler, IPointerClickHandler
    {
        private static readonly Vector2 Grid=new(ExplorationField.MapWidth,ExplorationField.MapHeight);
        private RawImage image;
        private ExplorationField field;
        private object identity;
        private Texture mini;
        private Texture2D buffer;
        private Color32[] pixels;
        private Vector2 focus,last;
        private Vector2Int drawn;
        private float zoom=1;
        private bool detached;

        internal void Initialize(RawImage target){image=target;image.raycastTarget=true;}

        internal bool Bind(Texture texture,ExplorationField source,bool refreshed)
        {
            bool changed=identity!=source?.MapIdentity || mini!=texture;
            field=source;identity=source?.MapIdentity;mini=texture;
            if(changed)Recenter();
            else if(refreshed && detached && image.isActiveAndEnabled)Render(true);
            return changed;
        }

        public void Recenter()
        {
            zoom=1;detached=false;
            image.texture=mini;image.uvRect=new Rect(0,0,1,1);
        }

        private void OnDisable(){if(image)Recenter();}
        private void OnDestroy()
        {
            if(!buffer)return;
            if(Application.isPlaying)Destroy(buffer);else DestroyImmediate(buffer);
        }

        private Vector2 Local(PointerEventData e)
        {
            var t=image.rectTransform;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(t,e.position,e.pressEventCamera??e.enterEventCamera,out var point);
            var p=point-t.rect.center;
            return new Vector2(p.x/t.rect.width,p.y/t.rect.height);
        }

        public void OnPointerClick(PointerEventData e)
        {
            if(e.button==PointerEventData.InputButton.Left && e.clickCount==2 && !e.dragging)Recenter();
        }
        public void OnBeginDrag(PointerEventData e)
        {
            if(e.button!=PointerEventData.InputButton.Left)return;
            last=Local(e);e.eligibleForClick=false;
        }
        public void OnDrag(PointerEventData e)
        {
            if(e.button!=PointerEventData.InputButton.Left || identity==null)return;
            var point=Local(e);
            Pan((last-point)/zoom);last=point;
        }
        public void OnScroll(PointerEventData e)
        {
            if(identity==null || e.scrollDelta.y==0)return;
            float old=zoom;
            zoom=Mathf.Clamp(zoom*(e.scrollDelta.y>0?1.25f:.8f),1,4);
            if(old!=zoom)Pan(Local(e)*(1/old-1/zoom));
            e.Use();
        }
        private void Pan(Vector2 shift)
        {
            if(!detached)focus=field.MapCenter;
            focus=field.ClampCenter(focus+Vector2.Scale(Grid,shift));
            Render(!detached);detached=true;
        }
        private void Render(bool dirty)
        {
            if(!buffer)
            {
                buffer=new Texture2D((int)Grid.x,(int)Grid.y,TextureFormat.RGBA32,false)
                    {name="Карта ПипБака",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
                pixels=new Color32[field.Map.Length];
            }
            var center=Vector2Int.RoundToInt(focus);
            if(dirty || drawn!=center)
            {
                field.DrawMap(pixels,center);
                buffer.SetPixels32(pixels);buffer.Apply(false);drawn=center;
            }
            float side=1/zoom;
            image.texture=buffer;
            image.uvRect=new Rect((1-side)*.5f,(1-side)*.5f,side,side);
        }
    }
}
