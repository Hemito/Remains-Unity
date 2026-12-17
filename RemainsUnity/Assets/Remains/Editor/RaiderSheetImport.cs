using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    // sprRaider1..9: 24 square cells per row, die has 20 frames in the fifth row.
    // Keep source PNGs intact. Both sprite rendering and held-body masks use this import.
    public sealed class RaiderSheetImport : AssetPostprocessor
    {
        internal const string Root="Assets/Remains/Resources/Original/";
        internal const string Manual=Root+"Raider/raider5.png";
        internal static string Variant(int i)=>Root+"Creatures/raider"+i+"/sheet.png";
        private void OnPostprocessTexture(Texture2D texture)
        {
            if(assetPath!=Manual)
            {
                if(!assetPath.StartsWith(Root+"Creatures/raider",StringComparison.Ordinal))return;
                int variant=1;
                while(variant<=9 && assetPath!=Variant(variant))variant++;
                if(variant>9)return;
            }
            int size=texture.width/24;
            if(size is not (120 or 130) || size*24!=texture.width || texture.height%size!=0 || texture.height<5*size)
                throw new InvalidOperationException($"Лист рейдера {assetPath}: неизвестная сетка {texture.width}×{texture.height}.");
            int bottom=texture.height-5*size;
            var pixels=texture.GetPixels32();
            int removed=0;
            for(int frame=1;frame<20;frame++)
                removed+=ClearOverhang(pixels,texture.width,frame*size+bottom*texture.width,size);
            if(removed==0)return;
            texture.SetPixels32(pixels);
            Debug.Log($"Лист рейдера {assetPath}: отделены пиксели соседних кадров падения, всего {removed}.");
        }

        // Only a detached island continuing across the left seam belongs to the previous cell.
        // Never clip a component reaching the centre line of the current body.
        internal static int ClearOverhang(Color32[] pixels,int stride,int start,int size)
        {
            List<int> island=null;
            bool[] visited=null;
            int removed=0;
            for(int row=0;row<size;row++)
            {
                int edge=start+row*stride;
                if(pixels[edge].a==0 || pixels[edge-1].a==0)continue;
                visited??=new bool[size*size];
                if(visited[row*size])continue;
                island??=new List<int>();
                island.Clear();
                island.Add(row*size);
                visited[row*size]=true;
                bool body=false;
                for(int i=0;i<island.Count;i++)
                {
                    int x=island[i]%size,y=island[i]/size;
                    if(x>=size/2)body=true;
                    for(int v=Math.Max(0,y-1);v<=Math.Min(size-1,y+1);v++)
                    for(int u=Math.Max(0,x-1);u<=Math.Min(size-1,x+1);u++)
                    {
                        int index=v*size+u;
                        if(visited[index] || pixels[start+v*stride+u].a==0)continue;
                        visited[index]=true;
                        island.Add(index);
                    }
                }
                if(body)continue;
                foreach(int index in island)pixels[start+index/size*stride+index%size].a=0;
                removed+=island.Count;
            }
            return removed;
        }
    }
}
