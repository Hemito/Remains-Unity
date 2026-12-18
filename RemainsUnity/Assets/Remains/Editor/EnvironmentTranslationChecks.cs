using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Remains.Content;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    public static class EnvironmentTranslationChecks
    {
        private const string Root="Assets/Remains/Resources/";
        private const string Localized=Root+EnvironmentTranslations.Folder;

        public static void Run()
        {
            GameLocalization.Initialize();
            bool updated=EnvironmentGraphics.Updated,quick=EnvironmentGraphics.Quick;
            try
            {
                EnvironmentGraphics.Set(true,true,false);
                var files=new HashSet<string>(EnvironmentGraphics.LocalizedFiles,StringComparer.Ordinal);
                var languages=GameLocalization.Languages.Select(l=>l.code).ToArray();
                var expected=new HashSet<string>(StringComparer.Ordinal);
                foreach(var file in files)
                {
                    var original=file.StartsWith("SwingDoors/",StringComparison.Ordinal)?
                        "Assets/Remains/Art/"+file+".png":Root+"Presentation/StoreKit/"+file+".png";
                    var source=Importer(original);
                    source.GetSourceTextureWidthAndHeight(out int width,out int height);
                    foreach(var code in languages)
                    {
                        string path=Localized+code+"/"+file+".png";
                        expected.Add(path);
                        var translated=Importer(path);
                        translated.GetSourceTextureWidthAndHeight(out int w,out int h);
                        if(w!=width || h!=height || translated.wrapModeU!=source.wrapModeU ||
                            translated.wrapModeV!=source.wrapModeV || translated.sRGBTexture!=source.sRGBTexture ||
                            translated.mipmapEnabled!=source.mipmapEnabled || translated.textureType!=source.textureType)
                            throw new InvalidOperationException($"Перевод {path} ({w}×{h}) расходится с размером или настройками {original} ({width}×{height}).");
                        if(code==GameLocalization.CurrentLanguage &&
                            AssetDatabase.GetAssetPath(EnvironmentGraphics.Translated(file))!=path)
                            throw new InvalidOperationException($"Выбрана неверная текстура для {code}, ожидалась {path}.");
                    }
                }
                if(Directory.Exists(Localized))
                    foreach(var path in Directory.EnumerateFiles(Localized,"*",SearchOption.AllDirectories))
                        if(!path.EndsWith(".meta",StringComparison.Ordinal) && !expected.Contains(path.Replace('\\','/')))
                            throw new InvalidOperationException($"Неизвестный перевод {path}. Проверьте код языка и список {EnvironmentTranslations.Index}.");
                Debug.Log($"Переводы обновлённых текстур: PASS, рисунков {files.Count}, языков {languages.Length}.");
            }
            finally{EnvironmentGraphics.Set(updated,quick,false);}
        }

        private static TextureImporter Importer(string path)=>AssetImporter.GetAtPath(path) as TextureImporter ??
            throw new InvalidOperationException("Отсутствует текстура для проверки локализации "+path);
    }
}
