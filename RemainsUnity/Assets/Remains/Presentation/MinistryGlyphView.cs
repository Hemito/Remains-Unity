using System;
using UnityEngine;
using Remains.Domain;

namespace Remains.Presentation
{
    public sealed class MinistryGlyphView : MonoBehaviour
    {
        public const string Asset="Presentation/Effects/MinistryGlyph";
        [InspectorName("Знак Мчави")] public SpriteRenderer image;
        [InspectorName("Кадры знака")] public Sprite[] frames;
        public void Validate()
        {
            if(!image || !image.sharedMaterial || frames==null || frames.Length!=MinistryGlyphs.Frames ||
                Array.Exists(frames,frame=>!frame))
                throw new InvalidOperationException($"Знак Мчави {name}. Требуется материал и {MinistryGlyphs.Frames} кадров.");
        }
        public void Draw(double age)
        {
            int frame=(int)Math.Floor(age*30);
            image.enabled=frame>=0 && frame<frames.Length;
            if(image.enabled && image.sprite!=frames[frame])image.sprite=frames[frame];
        }
    }
}
