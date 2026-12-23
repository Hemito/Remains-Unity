using System.IO;
using Remains.Content;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    internal static class ThunderBatteryAuthoring
    {
        const string Folder="Assets/Remains/Prefabs/Actors/Creatures/";
        const string Hull=Folder+"thunderhead.prefab";
        public static void Run()
        {
            // visualTTurret.osn.korp and .pole, pfeUI, FFDec at 2x.
            Import("BatteryBase",1995,376,356,500);
            Import("BatteryField",1961,126,145,100);
            var root=PrefabUtility.LoadPrefabContents(Hull);
            try
            {
                Attach(root.GetComponent<AtlasActorVisual>(),root.GetComponent<SpriteRenderer>());
                if(!PrefabUtility.SaveAsPrefabAsset(root,Hull))throw new InvalidDataException("Не сохранены установки "+Hull);
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
            ThunderGunChecks.Run();
        }
        static void Import(string name,int symbol,int width,int height,int ppu)
        {
            var path=Path.GetFullPath("../thunder-battery/DefineSprite_"+symbol);
            string file=Folder+name;
            OriginalFrameSheet.Import<ShieldFrames>(path,file+".png",file+".asset",width,height,1,1,new Vector2(.5f,.5f),ppu).Validate(1);
        }

        public static void Attach(AtlasActorVisual visual,SpriteRenderer body)
        {
            var view=visual.GetComponent<ThunderBatteryView>();
            if(!view)view=visual.gameObject.AddComponent<ThunderBatteryView>();
            var guns=new WeaponView[6];
            for(int i=0;i<guns.Length;i++)
            {
                var path="Assets/Remains/Prefabs/Weapons/Original/ttweap"+(i+1)+".prefab";
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if(!prefab || !prefab.TryGetComponent(out guns[i]))throw new InvalidDataException("Не импортировано орудие "+path);
            }
            view.Configure(Part("BatteryBase",1),Part("BatteryField",3),guns);
            visual.SetBattery(view);

            SpriteRenderer Part(string name,int order)
            {
                var clip=AssetDatabase.LoadAssetAtPath<ShieldFrames>(Folder+name+".asset");
                if(!clip)throw new InvalidDataException("Не найден рисунок установки "+name);
                clip.Validate(1);
                SpriteRenderer part=null;
                foreach(var r in visual.GetComponentsInChildren<SpriteRenderer>(true))
                    if(r!=body && r.sprite==clip[0])part=r;
                if(!part)
                {
                    part=new GameObject(name).AddComponent<SpriteRenderer>();
                    part.transform.SetParent(visual.transform,false);
                }
                part.enabled=false;
                part.sprite=clip[0];
                part.sortingOrder=body.sortingOrder+order;
                part.sharedMaterial=body.sharedMaterial;
                return part;
            }
        }
    }
}
