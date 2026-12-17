using System;
using Remains.Domain;
using UnityEngine;

namespace Remains.Content
{
    [Serializable]
    public sealed class ActiveReloadSettings
    {
        public float windowStart,windowWidth,windowWidthPerGunRank;

        public float WindowWidthFor(CharacterProgression progress,string weaponId)
        {
            int rank = progress == null ? 0 : ProgressionCatalog.Original.WeaponSkillRank(progress,weaponId);
            return windowWidth + rank * windowWidthPerGunRank;
        }
        public static ActiveReloadSettings Load()
        {
            var asset=GameAssets.Load<TextAsset>("Content/active-reload");
            if(asset==null) throw new InvalidOperationException("Нет настроек активной перезарядки Content/active-reload.");
            var result=JsonUtility.FromJson<ActiveReloadSettings>(asset.text);
            if(result==null) throw new InvalidOperationException("Не прочитаны настройки активной перезарядки.");
            ActiveReloadClock.ValidateWindow(result.windowStart,result.windowWidth);
            if(!float.IsFinite(result.windowWidthPerGunRank) || result.windowWidthPerGunRank<0)
                throw new InvalidOperationException("Прирост окна активной перезарядки за ранг должен быть неотрицательным.");
            ActiveReloadClock.ValidateWindow(result.windowStart,result.windowWidth + 5 * result.windowWidthPerGunRank);
            return result;
        }
    }
}
