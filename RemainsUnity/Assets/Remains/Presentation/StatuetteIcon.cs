using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class StatuetteIcon : MonoBehaviour
    {
        private static readonly Dictionary<string,Sprite> icons=new();
        private Image target;
        private Sprite original;
        private string frame;

        internal static void Set(Image image,string id,Sprite source)
        {
            string key=EnvironmentGraphics.ItemFrame(id);
            if(image.TryGetComponent<StatuetteIcon>(out var link))
            {
                if(link.enabled && link.frame==key && link.original==source)return;
                link.enabled=false;
                link.original=null;
                link.frame=null;
            }
            if(key==null || !source)
            {
                image.sprite=source;
                return;
            }
            if(!link)link=image.gameObject.AddComponent<StatuetteIcon>();
            link.target=image;
            link.original=source;
            link.frame=key;
            image.sprite=source;
            if(!link.enabled)link.enabled=true;
            else if(link.isActiveAndEnabled)link.Refresh();
        }

        private void OnEnable()
        {
            EnvironmentGraphics.Changed+=Refresh;
            Refresh();
        }

        private void OnDisable()
        {
            EnvironmentGraphics.Changed-=Refresh;
            if(target)target.sprite=original;
        }

        private void Refresh()
        {
            if(!target)return;
            if(!EnvironmentGraphics.Updated){target.sprite=original;return;}
            if(!icons.TryGetValue(frame,out var icon))
            {
                var texture=EnvironmentGraphics.ArtworkTexture(frame);
                icon=Sprite.Create(texture,new Rect(0,0,texture.width,texture.height),
                    new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect);
                icon.name=frame;
                icon.hideFlags=HideFlags.HideAndDontSave;
                icons.Add(frame,icon);
            }
            target.sprite=icon;
        }

        internal static void Release()
        {
            foreach(var icon in icons.Values)
                if(Application.isPlaying)Destroy(icon);else DestroyImmediate(icon);
            icons.Clear();
        }
    }
}
