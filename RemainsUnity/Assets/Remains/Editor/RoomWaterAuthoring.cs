using System;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Remains.Editor
{
    public static class RoomWaterAuthoring
    {
        public static void Generate()
        {
            string path="Assets/Remains/Resources/"+RoomWaterView.Resource;
            if(AssetDatabase.LoadAssetAtPath<GameObject>(path+".prefab")!=null)return;
            var shader=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Remains/Resources/Presentation/WorldSprite.shader");
            if(shader==null)throw new InvalidOperationException("Нет шейдера освещения воды.");
            var material=new Material(shader){name="Вода"};
            AssetDatabase.CreateAsset(material,path+".mat");
            var root=new GameObject("Вода");
            try
            {
                var group=root.AddComponent<SortingGroup>();
                group.sortAtRoot=true;
                group.sortingOrder=WorldVisualOrderPolicy.ForegroundFixtureOrder-1;
                var surface=root.AddComponent<MeshFilter>();
                var renderer=root.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=material;
                renderer.shadowCastingMode=ShadowCastingMode.Off;
                renderer.receiveShadows=false;
                root.AddComponent<RoomWaterView>().Configure(surface);
                if(PrefabUtility.SaveAsPrefabAsset(root,path+".prefab")==null)throw new InvalidOperationException("Не сохранён слой воды.");
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
        }
    }
}
