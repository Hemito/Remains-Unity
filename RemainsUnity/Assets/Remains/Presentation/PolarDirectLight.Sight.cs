using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace Remains.Presentation
{
    public partial class PolarDirectLight
    {
        // One local observer. Nothing here enters the light sum or evicts a lamp.
        private readonly int sightKernel,sightBuildKernel;
        private RenderTexture sightMap,sightMask;
        private ComputeBuffer sightDistances;
        private float sightReach;
        private long sightRevision=-1;
        private Vector2 sightEye;
        public Rect SightBounds {get;private set;}
        public int SightBuilds {get;private set;}

        public RenderTexture Sight(Vector2 eye,Rect view)
        {
            EnsureBuilt();
            if(!(view.width>0 && view.height>0 && float.IsFinite(eye.x) && float.IsFinite(eye.y)))
                throw new ArgumentException("Обзор: неверная камера или позиция глаз.");
            // Quantise only the texture origin. Camera UVs and the eye retain sub-texel motion.
            float pitch=scene.Texel*.5f;
            int width=Mathf.CeilToInt(view.width/pitch)+4,height=Mathf.CeilToInt(view.height/pitch)+4;
            var bounds=new Rect((Mathf.Floor(view.xMin/pitch)-2)*pitch,(Mathf.Floor(view.yMin/pitch)-2)*pitch,width*pitch,height*pitch);
            if(sightMask!=null && sightRevision==scene.Revision && sightEye.Equals(eye) && SightBounds==bounds)return sightMask;
            using var timing=Remains.Diagnostics.FrameHitchLog.Section("Обзор: полярная маска");
            var offset=eye-bounds.center;
            float reach=(new Vector2(Mathf.Abs(offset.x),Mathf.Abs(offset.y))+bounds.size*.5f).magnitude;
            if(sightMap==null || reach>sightReach)
            {
                float capacity=8*Mathf.Ceil(reach/8);
                int angles=Angles(capacity),rows=Rows(capacity);
                if(angles>SystemInfo.maxTextureSize || rows>SystemInfo.maxTextureSize)
                    throw new InvalidOperationException($"Обзор: поле {angles}×{rows} превышает размер текстуры, глаза {eye}, камера {view}.");
                LightTextureBudget.Release(sightMap);sightDistances?.Dispose();sightDistances=null;
                sightMap=Target(angles,rows,GraphicsFormat.R32_SFloat,"Обзор: пропускание");
                sightDistances=Distances(rows);sightReach=capacity;sightRevision=-1;
            }
            if(sightMask==null || sightMask.width!=width || sightMask.height!=height)
            {
                LightTextureBudget.Release(sightMask);
                sightMask=Target(width,height,GraphicsFormat.R16G16B16A16_SFloat,"Обзор: маска камеры");
            }
            compute.SetVector("_Eye",new Vector4(eye.x,eye.y,0,0));
            if(sightRevision!=scene.Revision || !sightEye.Equals(eye))
            {
                transientPoints[0]=new Vector4(eye.x,eye.y,1,0);
                compute.SetVectorArray("_TransientSamples",transientPoints);
                compute.SetInt("_UseTransientSamples",1);compute.SetInt("_SampleCount",1);
                compute.SetVector("_SourceBounds",new Vector4(eye.x,eye.y,eye.x,eye.y));
                compute.SetInt("_Angles",sightMap.width);compute.SetInt("_RadialSamples",sightMap.height);
                compute.SetTexture(sightBuildKernel,"_MapOut",sightMap);
                compute.SetBuffer(sightBuildKernel,"_MarchDistances",sightDistances);
                try {compute.Dispatch(sightBuildKernel,(sightMap.width+63)/64,1,1);}
                finally
                {
                    compute.SetTexture(buildKernel,"_MapOut",map);
                    compute.SetBuffer(buildKernel,"_MarchDistances",marchDistances);
                }
                sightEye=eye;sightRevision=scene.Revision;SightBuilds++;
            }
            compute.SetFloat("_Radius",sightReach);
            compute.SetInt("_Angles",sightMap.width);compute.SetInt("_RadialSamples",sightMap.height);
            compute.SetVector("_SightRect",new Vector4(bounds.x,bounds.y,bounds.width,bounds.height));
            compute.SetInts("_FieldSize",width,height);
            compute.SetTexture(sightKernel,"_Scene",scene.Texture);
            compute.SetTexture(sightKernel,"_BaseScene",scene.BaseTexture);
            compute.SetTexture(sightKernel,"_Map",sightMap);
            compute.SetBuffer(sightKernel,"_MarchDistances",sightDistances);
            compute.SetTexture(sightKernel,"_Field",sightMask);
            compute.Dispatch(sightKernel,(width+7)/8,(height+7)/8,1);
            SightBounds=bounds;
            return sightMask;
        }
    }
}
