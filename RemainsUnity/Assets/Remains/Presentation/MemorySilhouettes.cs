using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RendererUtils;

namespace Remains.Presentation
{
    // Reuse the artwork's fragment alpha (sprite atlas, cutouts, animated poses).
    // Coverage moves neutral alpha towards 1 for items and towards 0 for actors.
    internal static class MemorySilhouettes
    {
        static readonly ShaderTagId[] passes={new("Universal2D"),new("SRPDefaultUnlit"),new("UniversalForward")};
        static readonly RenderStateBlock items=Coverage(BlendMode.One), actors=Coverage(BlendMode.Zero);

        static RenderStateBlock Coverage(BlendMode source)
        {
            var blend=new BlendState
            {
                blendState0=new RenderTargetBlendState(writeMask:ColorWriteMask.Alpha,
                    sourceAlphaBlendMode:source,destinationAlphaBlendMode:BlendMode.OneMinusSrcAlpha)
            };
            return new RenderStateBlock(RenderStateMask.Blend){blendState=blend};
        }

        public static void Draw(ScriptableRenderContext context,Camera camera,RenderTexture target)
        {
            if(!camera.TryGetCullingParameters(out var parameters))
                throw new InvalidOperationException($"Память: не удалось определить область силуэтов камеры {camera.name}.");
            int layers=camera.cullingMask & ~(1<<ExplorationMemory.SceneryLayer);
            parameters.cullingMask=(uint)layers;
            parameters.cullingOptions=CullingOptions.None;
            var visible=context.Cull(ref parameters);
            var cmd=CommandBufferPool.Get("Память: силуэты видимых предметов и персонажей");
            try
            {
                cmd.SetRenderTarget(target);
                cmd.ClearRenderTarget(false,true,new Color(0,0,0,.5f));
                // SetViewProjectionMatrices handles the render target's Y orientation.
                cmd.SetViewProjectionMatrices(camera.worldToCameraMatrix,camera.projectionMatrix);
                void Layer(int layer,RenderStateBlock coverage)
                {
                    if((layers & (1<<layer))==0)return;
                    var desc=new RendererListDesc(passes,visible,camera)
                    {
                        renderQueueRange=RenderQueueRange.all,layerMask=1<<layer,
                        sortingCriteria=SortingCriteria.CommonTransparent,stateBlock=coverage
                    };
                    cmd.DrawRendererList(context.CreateRendererList(desc));
                }
                Layer(ExplorationMemory.DetailLayer,items);
                Layer(ExplorationMemory.ActorLayer,actors);
                cmd.SetRenderTarget(camera.targetTexture);
                context.ExecuteCommandBuffer(cmd);
                context.Submit();
            }
            finally{CommandBufferPool.Release(cmd);}
        }
    }
}
