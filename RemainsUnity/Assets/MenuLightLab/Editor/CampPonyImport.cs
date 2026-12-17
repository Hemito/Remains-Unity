using UnityEditor;
using UnityEngine;

namespace Remains.Experiments
{
    // Учитываем покрытие до фильтрации и построения mip-уровней.
    public sealed class CampPonyImport : AssetPostprocessor
    {
        const string SleepingAtlas = "Assets/MenuLightLab/SleepingPonies.png";
        const string SeatedAtlas = "Assets/MenuLightLab/CampPonies.png";

        void OnPostprocessTexture(Texture2D texture)
        {
            if (assetPath != SleepingAtlas && assetPath != SeatedAtlas) return;
            var pixels = texture.GetPixels32();
            for (int i=0; i<pixels.Length; ++i)
            {
                Color32 c = pixels[i];
                if (c.a == 255) continue;
                if (c.a < 10)
                {
                    pixels[i] = default;
                    continue;
                }
                Color linear = ((Color)c).linear;
                Color premultiplied = (linear * linear.a).gamma;
                premultiplied.a = linear.a;
                pixels[i] = premultiplied;
            }
            texture.SetPixels32(pixels);
            texture.Apply(true, false);
        }
    }
}
