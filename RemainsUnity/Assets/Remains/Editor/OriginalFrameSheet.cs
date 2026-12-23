using System.IO;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Remains.Editor
{
    // FFDec exports a constant canvas per symbol. Rows start at the bottom of the texture.
    internal static class OriginalFrameSheet
    {
        public static T Import<T>(string source,string Sheet,string Clip,int W,int H,int Columns,int Rows,Vector2 pivot,float ppu)
            where T:ScriptableObject
        {
            var atlas=new Texture2D(W*Columns,H*Rows,TextureFormat.RGBA32,false);
            var buffer=new Texture2D(2,2);
            try
            {
                for(int i=0;i<Columns*Rows;i++)
                {
                    if(!buffer.LoadImage(File.ReadAllBytes(Path.Combine(source,(i+1)+".png"))) || buffer.width!=W || buffer.height!=H)
                        throw new InvalidDataException($"Неверный размер кадра {Clip} {i+1} в {source}");
                    atlas.SetPixels32(i%Columns*W,i/Columns*H,W,H,buffer.GetPixels32());
                }
                atlas.Apply();
                File.WriteAllBytes(Sheet,atlas.EncodeToPNG());
            }
            finally {Object.DestroyImmediate(atlas);Object.DestroyImmediate(buffer);}
            AssetDatabase.ImportAsset(Sheet,ImportAssetOptions.ForceSynchronousImport);
            var importer=(TextureImporter)AssetImporter.GetAtPath(Sheet);
            importer.maxTextureSize=4096;
            importer.npotScale=TextureImporterNPOTScale.None;
            importer.alphaIsTransparency=true;
            importer.mipmapEnabled=false;
            importer.wrapMode=TextureWrapMode.Clamp;
            importer.SaveAndReimport();
            var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(Sheet);
            if(texture.width!=W*Columns || texture.height!=H*Rows)throw new InvalidDataException("Уменьшен атлас "+Sheet);
            var clip=AssetDatabase.LoadAssetAtPath<T>(Clip);
            if(!clip)
            {
                clip=ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(clip,Clip);
            }
            var frames=new Sprite[Columns*Rows];
            foreach(var asset in AssetDatabase.LoadAllAssetsAtPath(Clip))
                if(asset is Sprite sprite)frames[int.Parse(sprite.name)-1]=sprite;
            var data=new SerializedObject(clip);
            var list=data.FindProperty("frames");
            list.arraySize=frames.Length;
            for(int i=0;i<frames.Length;i++)
            {
                if(!frames[i])
                {
                    frames[i]=Sprite.Create(texture,new Rect(i%Columns*W,i/Columns*H,W,H),pivot,ppu,0,SpriteMeshType.FullRect);
                    frames[i].name=(i+1).ToString();
                    AssetDatabase.AddObjectToAsset(frames[i],clip);
                }
                list.GetArrayElementAtIndex(i).objectReferenceValue=frames[i];
            }
            data.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(clip);
            AssetDatabase.SaveAssets();
            return clip;
        }
    }
}
