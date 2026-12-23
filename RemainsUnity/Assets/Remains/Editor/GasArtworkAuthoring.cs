using System;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    internal static class GasArtworkAuthoring
    {
        public static void Generate()
        {
            const string dir="Assets/Remains/Resources/Presentation/Effects/";
            var material=AssetDatabase.LoadAssetAtPath<Material>(dir+"gas.mat");
            if(material==null)
            {
                var shader=AssetDatabase.LoadAssetAtPath<Shader>(dir+"gas.shader");
                if(shader==null || ShaderUtil.ShaderHasError(shader))throw new InvalidOperationException("Ошибка шейдера газа");
                material=new Material(shader);
                AssetDatabase.CreateAsset(material,dir+"gas.mat");
            }
            foreach(string key in new[]{"acid","venom","pinkgas"})
            {
                bool acid=key=="acid";
                var root=new GameObject(key);
                try
                {
                    var p=root.AddComponent<ParticleSystem>();
                    p.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                    var main=p.main;
                    main.loop=false;main.playOnAwake=false;main.duration=.1f;
                    main.stopAction=ParticleSystemStopAction.Destroy;
                    main.startLifetime=acid?new ParticleSystem.MinMaxCurve(.25f,.76f):new ParticleSystem.MinMaxCurve(.6f,1f);
                    main.startSpeed=acid?new ParticleSystem.MinMaxCurve(2,7):new ParticleSystem.MinMaxCurve(.16f,.48f);
                    main.startSize=acid?new ParticleSystem.MinMaxCurve(.06f,.24f):new ParticleSystem.MinMaxCurve(.85f,2.4f);
                    main.startColor=acid?new Color(.82f,1,.15f,.95f):key=="pinkgas"?new Color(1,.26f,.63f,.22f):new Color(.55f,.78f,.15f,.22f);
                    main.gravityModifier=acid?1.8f:0;
                    var emission=p.emission;emission.rateOverTime=0;
                    emission.SetBursts(new[]{new ParticleSystem.Burst(0,acid?(short)30:(short)22,acid?(short)35:(short)26)});
                    var shape=p.shape;shape.enabled=true;shape.shapeType=ParticleSystemShapeType.Circle;
                    shape.radius=acid?.08f:3.25f;shape.radiusThickness=1;
                    var fade=p.colorOverLifetime;fade.enabled=true;
                    var gradient=new Gradient();
                    gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                        new[]{new GradientAlphaKey(acid?1:0,0),new GradientAlphaKey(1,.18f),new GradientAlphaKey(0,1)});
                    fade.color=gradient;
                    var renderer=root.GetComponent<ParticleSystemRenderer>();
                    renderer.sharedMaterial=material;
                    if(PrefabUtility.SaveAsPrefabAsset(root,dir+key+".prefab")==null)
                        throw new InvalidOperationException("Не сохранён эффект "+key);
                }
                finally{UnityEngine.Object.DestroyImmediate(root);}
            }
        }
    }
}
