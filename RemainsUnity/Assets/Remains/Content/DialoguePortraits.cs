using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Remains.Content
{
    // One labelled frame of the original portret clip for each nonempty dialogue speaker.
    public sealed class DialoguePortraits : ScriptableObject
    {
        public const string Key="Content/DialoguePortraits";
        [Serializable] public struct Frame { public string speaker; public int sourceFrame; public Rect uv; }
        [SerializeField] Texture2D texture;
        [SerializeField] Frame[] frames;
        Dictionary<string,Rect> index;
        public Texture2D Texture=>texture;
        public static DialoguePortraits Load()
        {
            var asset=GameAssets.Load<DialoguePortraits>(Key);
            if(!asset)throw new FileNotFoundException("Нет атласа портретов "+Key);
            if(asset.index==null)asset.ValidateFrames();
            return asset;
        }
        void ValidateFrames()
        {
            if(!texture || frames==null || frames.Length==0)throw new InvalidDataException("Пустой атлас "+Key);
            var map=new Dictionary<string,Rect>(StringComparer.Ordinal);
            foreach(var frame in frames)
            {
                Rect r=frame.uv;
                if(string.IsNullOrWhiteSpace(frame.speaker) || frame.sourceFrame<1 ||
                    !(r.xMin>=0 && r.yMin>=0 && r.xMax<=1 && r.yMax<=1 && r.width>0 && r.height>0) ||
                    !map.TryAdd(frame.speaker,r))
                    throw new InvalidDataException($"Портрет {frame.speaker}, кадр {frame.sourceFrame}, область {r}.");
            }
            index=map;
        }
        public Rect Resolve(string who,bool alicorn)
        {
            if(string.IsNullOrEmpty(who))return default;
            string key=alicorn && who.StartsWith("lp",StringComparison.Ordinal)?"lpa":who;
            if(!index.TryGetValue(key,out var rect))throw new InvalidDataException($"Нет портрета {key} в {Key}.");
            return rect;
        }
#if UNITY_EDITOR
        public void Configure(Texture2D atlas,Frame[] content)
        {
            texture=atlas;frames=content;ValidateFrames();
        }
#endif
    }
}
