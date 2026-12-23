using System;
using System.Collections.Generic;
using UnityEngine;
namespace Remains.Content
{
    [Serializable]
    public sealed class CombatMusicDefinition
    {
        [InspectorName("ID записи")] public string id;
        [InspectorName("Тип противника")] public string actorType;
        [InspectorName("Дополнительные типы противников")] public string[] additionalActors=Array.Empty<string>();
        [InspectorName("Бой с боссом")] public bool boss;
        [InspectorName("Музыкальная запись")] public AudioClip clip;
        [Min(.01f),InspectorName("Продолжение после боевого события, с")] public float holdSeconds=7;
    }
    [Serializable]
    public sealed class MusicTrackDefinition
    {
        [InspectorName("ID записи")] public string id;
        [InspectorName("Префикс локации (пусто — меню)")] public string levelPrefix;
        [InspectorName("Дополнительные префиксы локаций")] public string[] additionalLevels=Array.Empty<string>();
        [InspectorName("Ключ music комнаты, если отличается от ID или трек только для комнат")] public string roomKey;
        public bool RoomOnly=>string.IsNullOrEmpty(levelPrefix) && !string.IsNullOrEmpty(roomKey);
        public string Key=>string.IsNullOrEmpty(roomKey)?id:roomKey;
        [InspectorName("Музыкальная запись")] public AudioClip clip;
    }
    [CreateAssetMenu(menuName="Remains/Музыка локаций",fileName="MusicCatalog")]
    public sealed class MusicCatalogAsset : ScriptableObject
    {
        [SerializeField,Min(.01f),InspectorName("Переход между записями, с")] private float fadeSeconds=1.5f;
        [SerializeField,Range(0,1),InspectorName("Базовая громкость")] private float volume=.2f;
        [SerializeField,InspectorName("Привязки")] private MusicTrackDefinition[] tracks=Array.Empty<MusicTrackDefinition>();
        [SerializeField,InspectorName("Боевая музыка")] private CombatMusicDefinition[] combatTracks=Array.Empty<CombatMusicDefinition>();
        public float FadeSeconds=>fadeSeconds;
        public float Volume=>volume;
        public CombatMusicDefinition[] CreateCombatTracks()
        {
            Validate();
            var result=new CombatMusicDefinition[combatTracks.Length];
            for(int i=0;i<result.Length;i++) result[i]=new CombatMusicDefinition {id=combatTracks[i].id,
                actorType=combatTracks[i].actorType,additionalActors=(string[])combatTracks[i].additionalActors.Clone(),
                boss=combatTracks[i].boss,clip=combatTracks[i].clip,holdSeconds=combatTracks[i].holdSeconds};
            return result;
        }
        public MusicTrackDefinition[] CreateTracks()
        {
            Validate();
            var result=new MusicTrackDefinition[tracks.Length];
            for(int i=0;i<tracks.Length;i++) result[i]=new MusicTrackDefinition {id=tracks[i].id,levelPrefix=tracks[i].levelPrefix,
                additionalLevels=(string[])tracks[i].additionalLevels.Clone(),roomKey=tracks[i].roomKey,clip=tracks[i].clip};
            return result;
        }
        public void Validate()
        {
            if(!float.IsFinite(fadeSeconds) || fadeSeconds<=0 || !float.IsFinite(volume) || volume<0 || volume>1 || tracks==null || tracks.Length==0)
                throw new InvalidOperationException($"Музыка {name}: неверная громкость, время перехода или пустой список.");
            var ids=new HashSet<string>(StringComparer.Ordinal);var prefixes=new HashSet<string>(StringComparer.Ordinal);
            var roomKeys=new HashSet<string>(StringComparer.Ordinal);
            for(int i=0;i<tracks.Length;i++)
            {
                var track=tracks[i];
                if(track==null || string.IsNullOrWhiteSpace(track.id) || track.clip==null || track.clip.samples<=0)
                    throw new InvalidOperationException($"Музыка {name}: запись {i} без ID или аудиоресурса.");
                if(!ids.Add(track.id) || !roomKeys.Add(track.Key) || track.additionalLevels==null ||
                    (track.RoomOnly?track.additionalLevels.Length!=0:!prefixes.Add(track.levelPrefix??"")))
                    throw new InvalidOperationException($"Музыка {name}: повтор ID/префикса, запись {track.id}, локация {track.levelPrefix}.");
                foreach(var prefix in track.additionalLevels)
                    if(string.IsNullOrWhiteSpace(prefix) || !prefixes.Add(prefix))
                        throw new InvalidOperationException($"Музыка {name}: неверный или повторный префикс {prefix}, запись {track.id}.");
            }
            if(combatTracks==null) throw new InvalidOperationException($"Музыка {name}: отсутствует список боевых привязок.");
            var actorTypes=new HashSet<string>(StringComparer.Ordinal);
            foreach(var track in combatTracks)
            {
                if(track==null || track.additionalActors==null || string.IsNullOrWhiteSpace(track.id) || string.IsNullOrWhiteSpace(track.actorType) ||
                    track.clip==null || track.clip.samples<=0 || !float.IsFinite(track.holdSeconds) || track.holdSeconds<=0 ||
                    !ids.Add(track.id) || !actorTypes.Add(track.actorType))
                    throw new InvalidOperationException($"Музыка {name}: неверная или повторная боевая привязка {track?.id}, тип {track?.actorType}.");
                foreach(var type in track.additionalActors)
                    if(string.IsNullOrWhiteSpace(type) || !actorTypes.Add(type))
                        throw new InvalidOperationException($"Музыка {name}: повторный или пустой тип {type} для {track.id}.");
            }
        }
        private void OnValidate()
        {
            try {Validate();} catch(InvalidOperationException error) {Debug.LogWarning(error.Message,this);}
        }
    }
}
