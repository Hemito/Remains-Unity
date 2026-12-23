using System;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    public static class AlicornArrivalAuthoring
    {
        const string Path="Assets/Remains/Resources/"+AlicornArrival.Asset;
        const string Spark="Assets/Remains/Resources/Presentation/Effects/alicorn-spark.png";

        public static void Generate()
        {
            if(AssetDatabase.LoadAssetAtPath<AlicornArrival>(Path+".prefab"))
                throw new InvalidOperationException("Уже существует префаб "+Path);
            var importer=(TextureImporter)AssetImporter.GetAtPath(Spark);
            importer.mipmapEnabled=false;
            importer.npotScale=TextureImporterNPOTScale.None;
            importer.wrapMode=TextureWrapMode.Clamp;
            importer.textureCompression=TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            var shader=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Remains/Resources/Presentation/ScreenGlow.shader");
            if(!shader)throw new InvalidOperationException("Не найден ScreenGlow для появления охраны.");
            var material=new Material(shader){mainTexture=AssetDatabase.LoadAssetAtPath<Texture2D>(Spark)};
            AssetDatabase.CreateAsset(material,Path+".mat");
            var root=new GameObject("Появление охраны МТН");
            try
            {
                var view=root.AddComponent<AlicornArrival>();
                var system=view.particles=root.AddComponent<ParticleSystem>();
                system.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                var main=system.main;
                main.loop=false;main.playOnAwake=false;main.maxParticles=AlicornArrival.Count;
                main.duration=.1f;main.gravityModifier=0;main.simulationSpace=ParticleSystemSimulationSpace.Local;
                main.cullingMode=ParticleSystemCullingMode.AlwaysSimulate;
                main.startSize=9f/(float)RoomFormat.RoomSpriteLayout.SourcePixelsPerMeter;
                main.stopAction=ParticleSystemStopAction.Destroy;
                var shape=system.shape;shape.enabled=false;
                var emission=system.emission;emission.enabled=false;
                view.artwork=system.GetComponent<ParticleSystemRenderer>();
                view.artwork.sharedMaterial=material;
                PrefabUtility.SaveAsPrefabAsset(root,Path+".prefab");
                AssetDatabase.SaveAssets();
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
            Check();
        }

        public static void Check()
        {
            var prefab=GameAssets.Load<AlicornArrival>(AlicornArrival.Asset);
            if(!prefab || !prefab.particles || !prefab.artwork ||
                prefab.artwork.sharedMaterial.shader.name!="Remains/ScreenGlow" ||
                prefab.artwork.sharedMaterial.mainTexture is not {width:9,height:9} ||
                prefab.particles.main.stopAction!=ParticleSystemStopAction.Destroy)
                throw new InvalidOperationException("Не собран эффект появления охраны МТН.");
            var instance=UnityEngine.Object.Instantiate(prefab);
            try
            {
                var system=instance.particles;
                var main=system.main;main.stopAction=ParticleSystemStopAction.None;
                instance.Emit(new Vector2(3,4),new MovementHull {width=1.4f,height=2});
                var data=new ParticleSystem.Particle[32];
                if(system.GetParticles(data)!=30 || instance.transform.position!=new Vector3(3,5,0) ||
                    AlicornArrival.Alpha(9/30f)!=255 || AlicornArrival.Alpha(8/30f)!=204 || AlicornArrival.Alpha(0)!=0)
                    throw new InvalidOperationException($"Пачка появления МТН. Частиц {system.particleCount}, центр {instance.transform.position}.");
                for(int i=0;i<30;i++)
                {
                    var p=data[i];
                    if(Mathf.Abs(p.position.x)>.7f || Mathf.Abs(p.position.y)>1 || p.position.z!=0 ||
                        p.velocity.magnitude>3.001f || p.velocity.z!=0 || !Mathf.Approximately(p.startSize,.18f) ||
                        p.startLifetime<10f/30 || p.startLifetime>29f/30)
                        throw new InvalidOperationException($"Искра МТН {i}, позиция {p.position}, скорость {p.velocity}, длительность {p.startLifetime}, размер {p.startSize}.");
                }
                system.Simulate(1.1f,false,false,false);
                if(system.particleCount!=0)throw new InvalidOperationException("Частицы охраны остались после завершения эффекта.");
                Debug.Log("AlicornArrival PASS, 30 искр в габаритах тела, скорость, размер, время жизни и затухание.");
            }
            finally {UnityEngine.Object.DestroyImmediate(instance.gameObject);}
        }
    }
}
