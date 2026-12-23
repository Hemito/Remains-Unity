using System.IO;
using Remains.Content;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    internal static class ShieldAuthoring
    {
        const string Folder="Assets/Remains/Prefabs/Actors/Creatures/";
        static readonly string[] Types={"bossultra","alicorn1","alicorn2","alicorn3","bossalicorn"};
        static string PathFor(string type)=>Folder+type+".prefab";

        public static void Run()
        {
            Import("Shield","3783_visShit",194,5,4);
            Import("GreenShield","2061_visShit2",194,5,4);
            Import("QueenShield","2058_visShit3",342,4,3);
            foreach(string type in Types)
            {
                string path=PathFor(type);
                var root=PrefabUtility.LoadPrefabContents(path);
                try
                {
                    Attach(type,root.GetComponent<AtlasActorVisual>(),root.GetComponent<SpriteRenderer>());
                    if(!PrefabUtility.SaveAsPrefabAsset(root,path))throw new InvalidDataException("Не сохранён щит "+path);
                }
                finally {PrefabUtility.UnloadPrefabContents(root);}
            }
            AttachPilot();
            ShieldChecks.Run();
        }

        public static void AttachPilot()
        {
            const string path="Assets/Remains/Prefabs/Actors/pony.prefab";
            var root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                var clip=AssetDatabase.LoadAssetAtPath<ShieldFrames>(Folder+"Shield.asset");
                var reference=AssetDatabase.LoadAssetAtPath<GameObject>(PathFor("alicorn1")).GetComponentInChildren<ActorShield>(true);
                if(!clip || !reference)throw new InvalidDataException("Нет поля visShit для брони аликорна.");
                var field=GetField(root.transform);
                field.transform.localPosition=reference.transform.localPosition;
                field.transform.localScale=reference.transform.localScale;
                var surface=field.GetComponent<SpriteRenderer>();
                surface.sharedMaterial=reference.Surface.sharedMaterial;
                surface.sortingOrder=WorldVisualOrderPolicy.ActorPartOrder+root.GetComponentsInChildren<MeshRenderer>(true).Length+1;
                field.Configure(surface,clip);
                root.GetComponent<PonyVisual>().SetShield(field);
                if(!PrefabUtility.SaveAsPrefabAsset(root,path))throw new InvalidDataException("Не сохранён щит "+path);
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
            CampaignShieldChecks.Run();
        }

        static void Import(string name,string symbol,int size,int columns,int rows)
        {
            var source=Path.GetFullPath("../field-frames/DefineSprite_"+symbol);
            string file=Folder+name;
            var clip=OriginalFrameSheet.Import<ShieldFrames>(source,file+".png",file+".asset",size,size,columns,rows,
                new Vector2(.5f,.5f),100);
            clip.Validate(columns*rows);
        }

        public static void Attach(string id,AtlasActorVisual visual,SpriteRenderer body)
        {
            string key=id switch
            {
                "bossultra" or "alicorn1" or "alicorn2"=>"Shield",
                "alicorn3"=>"GreenShield",
                "bossalicorn"=>"QueenShield",
                _=>null
            };
            if(key==null)return;
            var clip=AssetDatabase.LoadAssetAtPath<ShieldFrames>(Folder+key+".asset");
            if(!clip)throw new InvalidDataException($"Для {id} требуется {key}. Выполните ShieldAuthoring.Run.");
            var field=GetField(visual.transform);
            bool ultra=id=="bossultra";
            field.transform.localPosition=Vector3.up*(ultra?1.4f:1f);
            field.transform.localScale=Vector3.one*(ultra?1.7f:1.5f);
            var renderer=field.GetComponent<SpriteRenderer>();
            renderer.sharedMaterial=body.sharedMaterial;
            renderer.sortingOrder=body.sortingOrder+1;
            field.Configure(renderer,clip);
            visual.SetShield(field);
        }

        static ActorShield GetField(Transform parent)
        {
            var field=parent.GetComponentInChildren<ActorShield>(true);
            if(!field)
            {
                var child=new GameObject("Shield");
                child.transform.SetParent(parent,false);
                field=child.AddComponent<ActorShield>();
                child.AddComponent<SpriteRenderer>();
            }
            return field;
        }
    }
}
