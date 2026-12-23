using System;
using System.Linq;
using Remains.Content;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    internal static class PinkCloudAuthoring
    {
        public static void Build()
        {
            const string template="Assets/Remains/Rooms/Original/Prefabs/canter/vkhod.prefab";
            const string path="Assets/Remains/Resources/Presentation/PinkCloud.prefab";
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(template)
                .GetComponentsInChildren<RoomSpriteAuthoring>(true).Single(s=>s.Definition=="remains:obj:pcloud1");
            var picture=UnityEngine.Object.Instantiate(source);
            try
            {
                picture.name="PinkCloud";
                picture.transform.localPosition=Vector3.zero;
                var renderer=picture.GetComponent<SpriteRenderer>();
                if(!renderer.enabled || !renderer.sprite)throw new InvalidOperationException("Нет изображения Розового Облака в "+template);
                var fields=new SerializedObject(picture);
                fields.FindProperty("index").intValue=-1;
                fields.ApplyModifiedPropertiesWithoutUndo();
                if(!PrefabUtility.SaveAsPrefabAsset(picture.gameObject,path))throw new InvalidOperationException("Не создан "+path);
                Debug.Log($"Розовое Облако PASS — {renderer.sprite.name}, размер {renderer.bounds.size}.");
            }
            finally{UnityEngine.Object.DestroyImmediate(picture.gameObject);}
        }
    }
}
