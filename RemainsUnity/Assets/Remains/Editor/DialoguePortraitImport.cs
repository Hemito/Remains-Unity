using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    // FFDec exports every frame on the same canvas. Copy pixels without resampling or merging layers.
    public static class DialoguePortraitImport
    {
        const string Atlas="Assets/Remains/Art/Empalu/DialoguePortraits.png";
        const string Catalog="Assets/Remains/Resources/Content/DialoguePortraits.asset";
        const int Columns=8,Width=448,Height=416;
        static IEnumerable<(int frame,string label)> Labels(string xml)
        {
            using var reader=XmlReader.Create(xml,new XmlReaderSettings {DtdProcessing=DtdProcessing.Prohibit});
            while(reader.Read())
            {
                if(reader.NodeType!=XmlNodeType.Element || reader.GetAttribute("type")!="DefineSpriteTag" ||
                    reader.GetAttribute("spriteId")!="4796")continue;
                using var sprite=reader.ReadSubtree();
                int frame=1;
                while(sprite.Read())
                {
                    if(sprite.NodeType!=XmlNodeType.Element)continue;
                    if(sprite.GetAttribute("type")=="FrameLabelTag")yield return (frame,sprite.GetAttribute("name"));
                    if(sprite.GetAttribute("type")=="ShowFrameTag")frame++;
                }
                yield break;
            }
            throw new InvalidDataException("В "+xml+" нет клипа portret 4796.");
        }
        public static void Run()
        {
            string input=Environment.GetEnvironmentVariable("REMAINS_PORTRAIT_FRAMES");
            string xml=Environment.GetEnvironmentVariable("REMAINS_PFE_XML");
            if(!File.Exists(xml) || !Directory.Exists(input))
                throw new InvalidDataException("Нужны REMAINS_PFE_XML и REMAINS_PORTRAIT_FRAMES.");
            var sheet=new Texture2D(Width*Columns,Height*Columns,TextureFormat.RGBA32,false);
            var image=new Texture2D(2,2);
            var frames=new List<Content.DialoguePortraits.Frame>();
            try
            {
                sheet.SetPixels32(new Color32[sheet.width*sheet.height]);
                foreach(var (frame,label) in Labels(xml))
                {
                    string path=Path.Combine(input,frame+".png");
                    if(!image.LoadImage(File.ReadAllBytes(path)) || image.width!=860 || image.height!=763)
                        throw new InvalidDataException("Нужен кадр FFDec 2× "+path);
                    var pixels=image.GetPixels32();
                    int left=image.width,right=-1,bottom=image.height,top=-1;
                    for(int i=0;i<pixels.Length;i++)
                    {
                        if(pixels[i].a==0)continue;
                        int x=i%image.width,y=i/image.width;
                        left=Math.Min(left,x);right=Math.Max(right,x);bottom=Math.Min(bottom,y);top=Math.Max(top,y);
                    }
                    int w=right-left+1,h=top-bottom+1;
                    if(w<=0 || h<=0 || w>Width-8 || h>Height-8 || frames.Count>=Columns*Columns)
                        throw new InvalidDataException($"Размер портрета {label} {w}×{h}, кадр {frame}.");
                    int dx=frames.Count%Columns*Width+4,dy=frames.Count/Columns*Height+4;
                    sheet.SetPixels(dx,dy,w,h,image.GetPixels(left,bottom,w,h));
                    frames.Add(new Content.DialoguePortraits.Frame {speaker=label,sourceFrame=frame,
                        uv=new Rect((float)dx/sheet.width,(float)dy/sheet.height,(float)w/sheet.width,(float)h/sheet.height)});
                }
                if(frames.Count!=60)throw new InvalidDataException("Число меток клипа 4796 "+frames.Count);
                File.WriteAllBytes(Atlas,sheet.EncodeToPNG());
            }
            finally {UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(sheet);}
            AssetDatabase.ImportAsset(Atlas,ImportAssetOptions.ForceSynchronousImport);
            var importer=(TextureImporter)AssetImporter.GetAtPath(Atlas);
            importer.textureType=TextureImporterType.Default;
            importer.npotScale=TextureImporterNPOTScale.None;
            importer.maxTextureSize=4096;
            importer.alphaIsTransparency=true;
            importer.mipmapEnabled=false;
            importer.wrapMode=TextureWrapMode.Clamp;
            importer.filterMode=FilterMode.Bilinear;
            importer.textureCompression=TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
            var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(Atlas);
            if(texture.width!=Width*Columns || texture.height!=Height*Columns)
                throw new InvalidDataException("После импорта изменился размер атласа "+Atlas);
            var catalog=AssetDatabase.LoadAssetAtPath<Content.DialoguePortraits>(Catalog);
            if(!catalog)catalog=ScriptableObject.CreateInstance<Content.DialoguePortraits>();
            catalog.Configure(texture,frames.ToArray());
            if(!AssetDatabase.Contains(catalog))AssetDatabase.CreateAsset(catalog,Catalog);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
            Debug.Log($"DialoguePortraitImport PASS, портретов {frames.Count}, атлас {texture.width}×{texture.height}.");
        }
    }
}
