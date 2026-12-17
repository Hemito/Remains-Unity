using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    public static class RaiderSheetChecks
    {
        public static void Run()
        {
            for(int i=0;i<=9;i++)
            {
                string path=i==0?RaiderSheetImport.Manual:RaiderSheetImport.Variant(i);
                var source=new Texture2D(2,2);
                try
                {
                    if(!source.LoadImage(File.ReadAllBytes(path)))throw new InvalidDataException(path);
                    int size=source.width/24, stride=source.width;
                    var pixels=source.GetPixels32();
                    int start=(source.height-size*5)*stride;
                    int removed=0;
                    for(int frame=1;frame<20;frame++)
                        removed+=RaiderSheetImport.ClearOverhang(pixels,stride,start+frame*size,size);
                    if(removed!=(i is 0 or 5 or 9?13:0))throw new InvalidDataException($"{path}: изменено {removed} пикселей.");
                    int count=0;
                    for(int y=0;y<size;y++)
                    for(int x=0;x<size;x++)
                        if(pixels[start+y*stride+19*size+x].a>0)count++;
                    if((i is 0 or 5) && count!=3353 || i==9 && count!=3286)
                        throw new InvalidDataException($"{path}: повреждён силуэт {count}.");
                    var imported=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    if(imported==null || imported.width!=stride || imported.height!=source.height)
                        throw new InvalidDataException($"{path}: масштаб при импорте изменился.");
                    if(i is 0 or 5 or 9)CheckImported(imported,size,path);
                }
                finally {UnityEngine.Object.DestroyImmediate(source);}
            }
            Debug.Log("Импорт рейдеров PASS: 10 листов, проверены альфа и границы силуэта down:19.");
        }

        private static void CheckImported(Texture2D sheet,int size,string path)
        {
            var previous=RenderTexture.active;
            var rt=RenderTexture.GetTemporary(size,size,0);
            var cell=new Texture2D(size,size);
            try
            {
                Graphics.Blit(sheet,rt,new Vector2((float)size/sheet.width,(float)size/sheet.height),
                    new Vector2(19f*size/sheet.width,1f-5f*size/sheet.height));
                RenderTexture.active=rt;
                cell.ReadPixels(new Rect(0,0,size,size),0,0);
                var colors=cell.GetPixels32();
                int body=0;
                for(int i=0;i<colors.Length;i++)
                {
                    if(colors[i].a<16)continue;
                    if(i%size<3)throw new InvalidOperationException($"{path}: остаток соседнего кадра в {i%size},{i/size}.");
                    body++;
                }
                if(body<3000)throw new InvalidOperationException($"{path}: потерян силуэт, осталось {body}.");
            }
            finally
            {
                RenderTexture.active=previous;
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.DestroyImmediate(cell);
            }
        }
    }
}
