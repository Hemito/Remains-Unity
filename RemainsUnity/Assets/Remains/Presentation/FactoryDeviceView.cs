using System;
using Remains.Domain;
using UnityEngine;

namespace Remains.Presentation
{
    public sealed class FactoryDeviceView : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer picture;
        [SerializeField] private Sprite ready,used;
        private Sprite disabledFrame;
        private EnvironmentSprite style;
        private bool activated,disabled;
        public void Configure(SpriteRenderer renderer,Sprite first,Sprite last)
        {
            picture=renderer;ready=first;used=last;
            picture.sprite=ready;picture.sortingOrder=RoomTerrainView.ObjectOrder;
        }

        public void Prepare(Sprite disabledSprite=null,bool robotCell=false)
        {
            if(!picture || !ready || !used) throw new InvalidOperationException("Отсутствуют кадры устройства "+name);
            disabledFrame=disabledSprite;
            if(disabledFrame) SpriteArtworkMaterial.Prepare(disabledFrame);
            SpriteArtworkMaterial.Prepare(ready);SpriteArtworkMaterial.Prepare(used);
            SpriteArtworkMaterial.Apply(picture,ready);
            if(robotCell)
            {
                style=gameObject.AddComponent<EnvironmentSprite>();
                style.Bind("object:robocell:1",picture);
            }
        }

        public void SetActiveFrame(bool value,bool disarmed=false)
        {
            if(activated==value && disabled==disarmed) return;
            if(disarmed && !disabledFrame) throw new InvalidOperationException("Нет кадра отключения "+name);
            activated=value;disabled=disarmed;
            SpriteArtworkMaterial.Apply(picture,disarmed?disabledFrame:value?used:ready);
            style?.SetFrame(disarmed?"object:robocell:2":value?"object:robocell:3":"object:robocell:1");
        }
    }
}
