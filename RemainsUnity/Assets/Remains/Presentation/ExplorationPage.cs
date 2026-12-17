using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Remains.Persistence;
using UnityEngine;
using UnityEngine.Rendering;

namespace Remains.Presentation
{
    // The full-resolution page is only a cache. Archive I/O never runs in the render callback.
    internal sealed class ExplorationPage
    {
        // Each REM1 block stores a 4x4 grid of color samples, regardless of the GPU page size.
        int BlockSide=>Texture.width/ExplorationArchive.Blocks;
        static readonly uint[] empty=new uint[ExplorationArchive.Count];
        readonly ExplorationArchive archive;
        readonly string level;
        readonly int x,y;
        Task<uint[]> loading;
        ComputeBuffer cells;
        uint[] last;
        bool restored,reading;
        AsyncGPUReadbackRequest pending;
        public readonly RenderTexture Texture;
        public readonly LinkedListNode<ExplorationPage> QueueNode;
        public bool Dirty {get;private set;}
        public bool Ready=>loading==null || loading.IsCompleted;

        public ExplorationPage(RenderTexture texture,ExplorationArchive archive,string level,int x,int y)
        {
            if(texture.width!=texture.height || texture.width%(ExplorationArchive.Blocks*4)!=0)
                throw new ArgumentException($"Память: размер {texture.width}×{texture.height} несовместим с сеткой REM1.");
            Texture=texture;this.archive=archive;this.level=level;this.x=x;this.y=y;
            QueueNode=new LinkedListNode<ExplorationPage>(this);
            loading=archive?.Load(level,x,y);
        }

        void Restore(CommandBuffer cmd,ComputeShader shader,int kernel)
        {
            if(loading==null)return;
            var data=loading.GetAwaiter().GetResult();
            loading=null;
            if(data==null)return;
            last=data;
            cells=new ComputeBuffer(ExplorationArchive.Count,sizeof(uint));
            cells.SetData(data);
            cmd.SetComputeIntParam(shader,"_SampleSide",BlockSide/4);
            cmd.SetComputeBufferParam(shader,kernel,"_Cells",cells);
            cmd.SetComputeTextureParam(shader,kernel,"_Page",Texture);
            cmd.DispatchCompute(shader,kernel,Texture.width/8,Texture.height/8,1);
            restored=true;
        }

        public void Prepare(CommandBuffer cmd,ComputeShader shader,int restore,int refine,
            Texture scenery,bool record,int width,int height)
        {
            if(archive==null)return;
            if(Ready)Restore(cmd,shader,restore);
            if(!record)return;
            Dirty=true;
            if(!restored)return;
            cmd.SetComputeIntParam(shader,"_SampleSide",BlockSide/4);
            cmd.SetComputeBufferParam(shader,refine,"_Cells",cells);
            cmd.SetComputeTextureParam(shader,refine,"_Page",Texture);
            cmd.SetComputeTextureParam(shader,refine,"_Scenery",scenery);
            // Four blocks per group, including the first partially intersected block.
            int groupSide=4*BlockSide;
            int Groups(int span)=>(span+BlockSide-1+groupSide-1)/groupSide;
            cmd.DispatchCompute(shader,refine,Groups(width),Groups(height),1);
        }

        public void Save(ComputeShader shader,int restore,int pack,bool final)
        {
            if(final && reading)pending.WaitForCompletion();
            if(!Dirty || reading || !final && !Ready)return;
            var cmd=CommandBufferPool.Get("Память: упаковка участка");
            try
            {
                Restore(cmd,shader,restore);
                if(cells==null)
                {
                    cells=new ComputeBuffer(ExplorationArchive.Count,sizeof(uint));
                    cells.SetData(empty);
                }
                cmd.SetComputeIntParam(shader,"_SampleSide",BlockSide/4);
                cmd.SetComputeTextureParam(shader,pack,"_History",Texture);
                cmd.SetComputeBufferParam(shader,pack,"_Cells",cells);
                cmd.DispatchCompute(shader,pack,5,5,1);
                Graphics.ExecuteCommandBuffer(cmd);
            }
            finally{CommandBufferPool.Release(cmd);}
            Dirty=false;
            reading=true;
            pending=AsyncGPUReadback.Request(cells,Complete);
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
            var data=result.GetData<uint>();
            bool changed=false;
            for(int i=0;i<data.Length;i++)
            {
                uint value=data[i];
                if(i%ExplorationArchive.Words==0)value&=65535;
                if(value!=(last==null?0:last[i])){changed=true;break;}
            }
            if(!changed)return;
            last=data.ToArray();
            for(int i=0;i<last.Length;i+=ExplorationArchive.Words)last[i]&=65535;
            archive.Store(level,x,y,last);
        }

        public void Release()
        {
            if(reading)pending.WaitForCompletion();
            cells?.Release();
        }
    }
}
