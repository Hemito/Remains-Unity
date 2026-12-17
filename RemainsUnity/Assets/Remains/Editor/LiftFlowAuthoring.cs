using System;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    public static class LiftFlowAuthoring
    {
        public static void Generate()
        {
            string path="Assets/Remains/Resources/"+LiftFlowView.Resource+".prefab";
            if(AssetDatabase.LoadAssetAtPath<GameObject>(path)!=null)return;
            var material=AssetDatabase.LoadAssetAtPath<Material>("Assets/Remains/Resources/Presentation/Effects/lamp-break.mat");
            if(material==null)throw new InvalidOperationException("Нет материала частиц подъёмника.");
            var root=new GameObject("Восходящий поток");
            try
            {
                var stream=root.AddComponent<ParticleSystem>();
                stream.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
                var main=stream.main;
                main.loop=true;main.playOnAwake=false;main.maxParticles=180;
                main.startSpeed=0;main.startSize3D=true;
                main.startSizeX=new ParticleSystem.MinMaxCurve(.014f,.035f);
                main.startSizeY=new ParticleSystem.MinMaxCurve(.08f,.24f);
                main.startSizeZ=.02f;
                main.startColor=new ParticleSystem.MinMaxGradient(new Color(.35f,.86f,1f,.42f),new Color(.78f,1f,.92f,.65f));
                var shape=stream.shape;shape.enabled=true;shape.shapeType=ParticleSystemShapeType.Box;
                var motion=stream.velocityOverLifetime;motion.enabled=true;motion.y=2f;
                var color=stream.colorOverLifetime;color.enabled=true;
                var gradient=new Gradient();
                gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                    new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(1,.08f),new GradientAlphaKey(1,.92f),new GradientAlphaKey(0,1)});
                color.color=gradient;
                var renderer=stream.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial=material;renderer.sortingOrder=WorldVisualOrderPolicy.ActorShadowOrder;
                root.AddComponent<LiftFlowView>().stream=stream;
                if(PrefabUtility.SaveAsPrefabAsset(root,path)==null)throw new InvalidOperationException("Не сохранён поток "+path);
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
        }
    }
}
