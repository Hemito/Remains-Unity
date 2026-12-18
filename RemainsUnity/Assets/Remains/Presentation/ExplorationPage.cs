using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Remains.Persistence;
using UnityEngine;
using UnityEngine.Rendering;

namespace Remains.Presentation
{
    // One staging buffer for all pages. SetBufferData is ordered with the dispatches in the same command buffer.
    internal sealed class ExplorationUpload
    {
        ComputeBuffer buffer;
        public void Restore(CommandBuffer cmd,ComputeShader shader,int kernel,RenderTexture target,uint[] pixels)
        {
            buffer??=new ComputeBuffer(ExplorationSnapshot.Pixels,sizeof(uint));
            cmd.SetBufferData(buffer,pixels);
            cmd.SetComputeBufferParam(shader,kernel,"_Detail",buffer);
            cmd.SetComputeTextureParam(shader,kernel,"_Page",target);
            cmd.DispatchCompute(shader,kernel,target.width/8,target.height/8,1);
        }
        public void Clear(){buffer?.Release();buffer=null;}
    }

    // Only legacy REM1 pages need the small buffer of fingerprints after upload.
    internal sealed class ExplorationPage
    {
        // Each REM1 block stores a 4x4 grid of color samples, regardless of the GPU page size.
        int BlockSide=>Texture.width/ExplorationArchive.Blocks;
        readonly ExplorationUpload upload;
        readonly ExplorationArchive archive;
        readonly string level;
        readonly int x,y;
        Task<uint[]> loading;
        ComputeBuffer cells;
        bool reading;
        AsyncGPUReadbackRequest pending;
        public readonly RenderTexture Texture;
        public readonly LinkedListNode<ExplorationPage> QueueNode;
        public bool Dirty {get;private set;}
        public bool Ready=>loading==null || loading.IsCompleted;

        public ExplorationPage(RenderTexture texture,ExplorationArchive archive,string level,int x,int y,ExplorationUpload upload)
        {
            if(texture.width!=ExplorationSnapshot.Side || texture.height!=texture.width)
                throw new ArgumentException($"Память: размер {texture.width}×{texture.height} несовместим с сеткой REM2.");
            this.upload=upload;
            Texture=texture;this.archive=archive;this.level=level;this.x=x;this.y=y;
            QueueNode=new LinkedListNode<ExplorationPage>(this);
            loading=archive?.Load(level,x,y);
        }

        void Restore(CommandBuffer cmd,ComputeShader shader,int kernel,int detail)
        {
            if(loading==null)return;
            var data=loading.GetAwaiter().GetResult();
            loading=null;
            if(data==null)return;
            if(data.Length==ExplorationSnapshot.Pixels)
            {
                upload.Restore(cmd,shader,detail,Texture,data);
                return;
            }
            cells=new ComputeBuffer(ExplorationArchive.Count,sizeof(uint));
            cells.SetData(data);
            cmd.SetComputeIntParam(shader,"_SampleSide",BlockSide/4);
            cmd.SetComputeBufferParam(shader,kernel,"_Cells",cells);
            cmd.SetComputeTextureParam(shader,kernel,"_Page",Texture);
            cmd.DispatchCompute(shader,kernel,Texture.width/8,Texture.height/8,1);
        }

        public void Prepare(CommandBuffer cmd,ComputeShader shader,int restore,int detail,int refine,
            Texture scenery,bool record,int width,int height)
        {
            if(archive==null)return;
            if(Ready)Restore(cmd,shader,restore,detail);
            if(!record)return;
            Dirty=true;
            if(cells==null)return;
            cmd.SetComputeIntParam(shader,"_SampleSide",BlockSide/4);
            cmd.SetComputeBufferParam(shader,refine,"_Cells",cells);
            cmd.SetComputeTextureParam(shader,refine,"_Page",Texture);
            cmd.SetComputeTextureParam(shader,refine,"_Scenery",scenery);
            // Four blocks per group, including the first partially intersected block.
            int groupSide=4*BlockSide;
            int Groups(int span)=>(span+BlockSide-1+groupSide-1)/groupSide;
            cmd.DispatchCompute(shader,refine,Groups(width),Groups(height),1);
        }

        public void Save(ComputeShader shader,int restore,int detail,bool final)
        {
            if(final && reading)pending.WaitForCompletion();
            if(!Dirty || reading || !final && !Ready)return;
            if(loading!=null)
            {
                // A late disk read must fill the unknown pixels before the page is evicted.
                var cmd=CommandBufferPool.Get("Память: завершение загрузки участка");
                try
                {
                    Restore(cmd,shader,restore,detail);
                    Graphics.ExecuteCommandBuffer(cmd);
                }
                finally{CommandBufferPool.Release(cmd);}
            }
            Dirty=false;
            reading=true;
            pending=AsyncGPUReadback.Request(Texture,0,TextureFormat.RGBA32,Complete);
        }

        void Complete(AsyncGPUReadbackRequest result)
        {
            if(!reading)return;
            reading=false;
            if(result.hasError)
            {
                Dirty=true;
                Debug.LogWarning($"Не удалось получить память участка с GPU: {level} ({x},{y}).");
                return;
            }
            var pixels=archive.RentSnapshot();
            result.GetData<uint>().CopyTo(pixels);
            archive.StoreSnapshot(level,x,y,pixels);
        }

        public void Release()
        {
            if(reading)pending.WaitForCompletion();
            cells?.Release();
        }
    }
}
