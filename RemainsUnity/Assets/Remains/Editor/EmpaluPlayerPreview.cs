using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using UnityEngine;
using UnityEngine.Rendering;

namespace Remains.Editor
{
    // Transparent reference for the local XFL comparison, 50 source pixels/m, 8x.
    public static class EmpaluPlayerPreview
    {
        const int Size=1120;
        public static void Render()
        {
            WeaponCatalog.Load(); Anatomy.Load(); PonyVisual.Prepare();
            Capture(1,"idle",true);
        }

        public static void CheckHair()
        {
            WeaponCatalog.Load(); Anatomy.Load(); PonyVisual.Prepare();
            for(int style=RaiderHair.First;style<=RaiderHair.Last;style++)
            {
                Capture(style,"idle",false);
                Capture(style,"run",false);
            }
            Debug.Log("Empalu Hair PASS");
            CharacterInterfaceChecks.Run();
        }

        private static void Capture(int style,string pose,bool split)
        {
            var actor=new ActorState {id="empalu-preview",pose=pose,facing=1,
                appearance=new CharacterAppearance {version=CharacterAppearance.CurrentVersion,hairStyle=style,secondaryHairEnabled=!split && pose=="run",secondaryHair=0x854609}};
            var visual=(PonyVisual)ActorVisualFactory.Create(actor);
            var target=RenderTexture.GetTemporary(Size,Size,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var image=new Texture2D(Size,Size,TextureFormat.RGBA32,false);
            var previous=RenderTexture.active;
            var light=Shader.GetGlobalFloat("_WorldLightEnabled");
            try
            {
                visual.ConfigureMagicPreview(0); visual.Bind(actor); visual.DrawPose(0,true);
                var parts=(PonyRenderPart[])typeof(PonyVisual).GetField("drawnParts",BindingFlags.Instance|BindingFlags.NonPublic)?.GetValue(visual);
                var layers=visual.GetComponentsInChildren<MeshRenderer>().Where(x=>x.enabled && !x.forceRenderingOff).OrderBy(x=>x.sortingOrder).ToArray();
                if(parts==null || layers.Length==0) throw new InvalidOperationException("Не найдены слои стойки ГГ.");
                var folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../../.reference/Empalu/Player"));
                if(!split)
                {
                    folder=Path.Combine(folder,"Hair");
                    var key=PonyAppearance.Snapshot(actor);
                    var plan=PonyRenderSelection.PrepareEquipment(actor);
                    foreach(var clip in PonyAnimationData.Library.clips)
                    {
                        var bare=PonyRenderSelection.Frames(key,clip.id);
                        var equipped=plan.Frames(clip.id);
                        for(int f=0;f<bare.Length;f++)
                        {
                            var hair=bare[f].Where(p=>p.hairStyle==style).ToArray();
                            var tail=hair.Single(p=>p.sourcePath.StartsWith("tail/",StringComparison.Ordinal));
                            // bedBack uses the laid-out tail 778 with a standing mane.
                            var source=clip.frames[f].parts.Single(p=>p.hairStyle==1 && p.slot=="hair" && p.path.StartsWith("tail/",StringComparison.Ordinal));
                            string expected="Raider"+(style-RaiderHair.First+1)+"-tail"+(source.shape!="125" && (style is 6 or 8)?"-run":"");
                            if(hair.Length!=(style==13?2:3) || hair.Any(p=>!equipped[f].Contains(p)) ||
                               bare[f].Any(p=>p.hairStyle==1) || tail.sourceShape!=expected ||
                               tail.slot!=(key.SecondaryEnabled?"hairSecondary":"hair"))
                                throw new InvalidOperationException($"Причёска {style}, {clip.id}/{f}, слоёв {hair.Length}, хвост {source.shape} → {tail.sourceShape}, ожидался {expected}, цвет {tail.slot}.");
                        }
                    }
                    if(!parts.Any(p=>p!=null && p.hairStyle==style && p.sourceShape.EndsWith(pose=="run" && (style is 8 or 10)?"-run":"-back")))
                        throw new InvalidOperationException($"Нет рисунка гривы {style}, {pose}");
                }
                Directory.CreateDirectory(folder);
                Shader.SetGlobalFloat("_WorldLightEnabled",0);
                using var cmd=new CommandBuffer {name="Эталон ГГ для сравнения с Empalu"};
                var block=new MaterialPropertyBlock();
                var paths=new string[layers.Length];
                for(int pass=-1;pass<(split?layers.Length:0);pass++)
                {
                    cmd.Clear(); cmd.SetRenderTarget(target); cmd.ClearRenderTarget(false,true,Color.clear);
                    cmd.SetViewProjectionMatrices(Matrix4x4.identity,GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(-1.4f,1.4f,-.5f,2.3f,-10,10),false));
                    for(int i=0;i<layers.Length;i++)
                    {
                        if(pass>=0 && i!=pass)continue;
                        var r=layers[i];
                        var part=parts[r.sortingOrder-WorldVisualOrderPolicy.ActorPartOrder];
                        if(r.GetComponent<MeshFilter>().sharedMesh!=part.mesh)throw new InvalidOperationException("Не совпадают слои "+i);
                        paths[i]=part.sourcePath+"\t"+part.slot+"\t"+part.sourceShape;
                        r.GetPropertyBlock(block);
                        cmd.DrawMesh(part.mesh,visual.transform.worldToLocalMatrix*r.localToWorldMatrix,r.sharedMaterial,0,0,block);
                    }
                    Graphics.ExecuteCommandBuffer(cmd);
                    RenderTexture.active=target;
                    image.ReadPixels(new Rect(0,0,Size,Size),0,0);
                    // WorldLit writes premultiplied linear colour. PNG stores straight sRGB.
                    var pixels=image.GetPixels32();
                    for(int i=0;i<pixels.Length;i++)
                    {
                        if(pixels[i].a==0 || pixels[i].a==255)continue;
                        var c=((Color)pixels[i]).linear;
                        pixels[i]=new Color(c.r/c.a,c.g/c.a,c.b/c.a,c.a).gamma;
                    }
                    image.SetPixels32(pixels);image.Apply();
                    File.WriteAllBytes(Path.Combine(folder,!split?style+"-"+pose+".png":pass<0?"idle.png":pass+".png"),image.EncodeToPNG());
                }
                if(split)File.WriteAllLines(Path.Combine(folder,"layers.tsv"),paths);
                Debug.Log("Стенд Empalu, сохранено слоёв ГГ: "+layers.Length);
            }
            finally
            {
                Shader.SetGlobalFloat("_WorldLightEnabled",light); RenderTexture.active=previous;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(image);
                UnityEngine.Object.DestroyImmediate(visual.gameObject);
            }
        }
    }
}
