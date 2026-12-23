using System;
using System.IO;
using Remains.Content;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    // Sprite 2988 visualBaleblast from pfeUI, FFDec sprite:png zoom 1, all thirty frames.
    public static class BaleBlastAuthoring
    {
        const string Folder="Assets/Remains/Resources/Presentation/";
        public static void Run()=>Import("BaleBlast","bale-frames/DefineSprite_2988_visualBaleblast",
            742,648,5,6,new Vector2(370.6f/742,1-323.95f/648));

        public static void Blood()=>Import("BloodBlast","blood-frames/DefineSprite_2982_visualBloodblast",
            742,648,5,6,new Vector2(370.6f/742,1-323.95f/648));

        public static void Wave()=>Import("MagicBlast","wave-frames/DefineSprite_2985_visualBlast",
            800,800,5,3,new Vector2(.5f,.5f));

        // AllData.part quake lives ten ticks. The remaining five frames of symbol 2802 are empty.
        public static void Quake()=>Import("Quake","quake278/DefineSprite_2802_visualQuake",
            194,194,5,2,new Vector2(.5f,.5f));

        // AllData.part necronoise has nine ticks at 30 Hz. Frame ten is empty. FFDec zoom 3.
        public static void Transmitter()=>Import("NecroNoise","tx330/DefineSprite_2309_visualNecroNoise",
            564,564,3,3,new Vector2(.5f,.5f),150);

        public static void Ministry()
        {
            // pfeUI, FFDec sprite:png. The 120-frame sequence uses zoom 0.625 to fit a 4096 atlas.
            Import("NecroBlast","necr-frames/DefineSprite_2859_visualNecrblast",
                742,648,5,6,new Vector2(370.6f/742,1-323.95f/648));
            Import("NecroRise","necr-625/DefineSprite_2858_visualNecrblast2",
                357,332,10,12,new Vector2(285.3f*.625f/357,1-264.85f*.625f/332),31.25f);
            Import("NecroCast","necr-frames/DefineSprite_2855_visualNecrblast3",
                202,202,5,6,new Vector2(.5f,.5f));
        }

        static void Import(string name,string path,int width,int height,int columns,int rows,Vector2 pivot,float ppu=50)
        {
            string source=Path.GetFullPath("../"+path);
            var clip=OriginalFrameSheet.Import<ExplosionAnimationAsset>(source,Folder+name+".png",Folder+name+"Animation.asset",
                width,height,columns,rows,pivot,ppu);
            clip.Validate();
            var root=PrefabUtility.LoadPrefabContents(Folder+"Explosion.prefab");
            try
            {
                var view=root.GetComponent<ExplosionVisual>();
                var component=new SerializedObject(view);
                component.FindProperty("animation").objectReferenceValue=clip;
                component.ApplyModifiedPropertiesWithoutUndo();
                root.GetComponent<SpriteRenderer>().sprite=clip.CreateArtwork().frames[0];
                view.Validate();
                if(!PrefabUtility.SaveAsPrefabAsset(root,Folder+name+".prefab"))
                    throw new InvalidDataException("Не сохранён префаб "+name);
            }
            finally {PrefabUtility.UnloadPrefabContents(root);}
            Debug.Log(name+" PASS "+columns*rows);
        }
    }
}
