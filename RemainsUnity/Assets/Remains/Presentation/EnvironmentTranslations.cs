using System;
using System.Collections.Generic;
using Remains.Content;
using UnityEngine;

namespace Remains.Presentation
{
    // One opt-in per physical sheet, including every mirrored view and every shared frame.
    internal sealed class EnvironmentTranslations
    {
        internal const string Index="Presentation/StoreKit/localized-textures";
        internal const string Folder="Presentation/Localized/";
        [Serializable] private sealed class Catalog {public string[] files=null;}
        private readonly string[] files;
        private Dictionary<string,Texture2D> active=new(StringComparer.Ordinal);
        private string language;
        internal IReadOnlyList<string> Files=>files;

        internal EnvironmentTranslations(IReadOnlyDictionary<string,Texture2D> sheets)
        {
            var asset=GameAssets.Load<TextAsset>(Index);
            if(!asset || (files=JsonUtility.FromJson<Catalog>(asset.text)?.files)==null)
                throw new InvalidOperationException("Нет списка локализуемых текстур "+Index);
            var unique=new HashSet<string>(StringComparer.Ordinal);
            foreach(string file in files)
                if(string.IsNullOrEmpty(file) || !unique.Add(file) ||
                   !sheets.ContainsKey(file) && !SwingDoorModel.IsTexture(file))
                    throw new InvalidOperationException($"Неизвестная или повторная текстура «{file}» в {Index}.");
        }

        internal Texture2D Find(string file)=>active.TryGetValue(file,out var value)?value:null;

        internal void Select(string code,Action refresh)
        {
            if(language==code || files.Length==0)return;
            var next=new Dictionary<string,Texture2D>(StringComparer.Ordinal);
            foreach(string file in files)
            {
                string path=Folder+code+"/"+file;
                var texture=GameAssets.Load<Texture2D>(path);
                if(!texture)
                {
                    if(code!="ru")texture=GameAssets.Load<Texture2D>(Folder+"ru/"+file);
                    Debug.LogWarning($"Нет перевода текстуры {path}, язык {code}. "+
                        (texture?"Используется русская версия.":"Используется базовый обновлённый рисунок "+file+"."));
                }
                if(texture)next.Add(file,texture);
            }
            var previous=active;
            active=next;
            language=code;
            refresh?.Invoke();
            // The same Russian asset can be retained across two incomplete locales.
            foreach(var pair in previous)
                if(Find(pair.Key)!=pair.Value)Resources.UnloadAsset(pair.Value);
        }

        internal void Release()
        {
            foreach(var texture in active.Values)Resources.UnloadAsset(texture);
            active.Clear();
            language=null;
        }
    }
}
