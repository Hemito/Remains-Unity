using System;
using System.IO;
using Remains.Presentation;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Remains.Editor
{
    // Isolated batch only. Compare full radiance against an unlit sprite on a contrasting background.
    public static class ArtworkLightingChecks
    {
        public static void Run()
        {
            if(!Application.isBatchMode) throw new InvalidOperationException("Проверка света требует отдельного пакетного запуска.");
            var camera=new GameObject("Проверка изображений").AddComponent<Camera>();
            camera.enabled=false;
            camera.orthographic=true;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=Color.magenta;
            camera.cullingMask=1<<30;
            const int size=128;
            var target=new RenderTexture(size,size,24);
            camera.targetTexture=target;
            var read=new Texture2D(size,size,TextureFormat.RGBA32,false);
            var unlit=new Material(Shader.Find("Sprites/Default"));
            var previous=RenderTexture.active;
            int doors=0,props=0,frames=0;
            try
            {
                Shader.SetGlobalFloat("_RemainsIndirectEnabled",0);
                Shader.SetGlobalFloat("_RemainsRadianceEnabled",1);
                Shader.SetGlobalVector("_RemainsAmbient",Vector4.zero);
                foreach(string folder in new[]{"Resources/Presentation/Doors","RoomDrafts/Containers"})
                foreach(string file in Directory.GetFiles("Assets/Remains/"+folder,"*.prefab"))
                {
                    var instance=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(file));
                    try
                    {
                        if(instance.TryGetComponent<DoorView>(out var door))
                        {
                            doors++;
                            door.Show(false);Check(door.Artwork);
                            door.Show(true);Check(door.Artwork);
                            if(door.Definition.Destroyed!=null) {door.Show(false,true);Check(door.Artwork);}
                            door.Show(false);Check(door.Artwork);
                        }
                        else if(instance.TryGetComponent<PropView>(out var prop)) {props++;Check(prop.Artwork);}
                        else throw new InvalidOperationException("Неизвестный вид "+file);
                    }
                    finally {Object.DestroyImmediate(instance);}
                }
                if(doors==0 || props==0) throw new InvalidOperationException("Нет дверей или предметов для проверки.");
                Debug.Log($"PASS свет изображений: дверей {doors}, предметов {props}, состояний {frames}.");
            }
            finally
            {
                Shader.SetGlobalFloat("_RemainsRadianceEnabled",0);
                Shader.SetGlobalTexture("_RemainsRadiance",null);
                RenderTexture.active=previous;
                camera.targetTexture=null;
                Object.DestroyImmediate(camera.gameObject);
                Object.DestroyImmediate(unlit);
                Object.DestroyImmediate(read);
                Object.DestroyImmediate(target);
            }

            Color32[] Capture()
            {
                camera.Render();
                RenderTexture.active=target;
                read.ReadPixels(new Rect(0,0,size,size),0,0);
                return read.GetPixels32();
            }

            void Check(SpriteRenderer renderer)
            {
                renderer.gameObject.layer=30;
                var b=renderer.bounds;
                camera.transform.position=b.center-Vector3.forward*10;
                float r=camera.orthographicSize=Mathf.Max(b.extents.x,b.extents.y)*1.1f;
                Shader.SetGlobalVector("_RemainsRadianceRect",new Vector4(b.center.x-r,b.center.y-r,2*r,2*r));
                Shader.SetGlobalTexture("_RemainsRadiance",Texture2D.blackTexture);
                var dark=Capture();
                Shader.SetGlobalTexture("_RemainsRadiance",Texture2D.whiteTexture);
                var actual=Capture();
                var material=renderer.sharedMaterial;
                renderer.sharedMaterial=unlit;
                var expected=Capture();
                renderer.sharedMaterial=material;
                int wrong=0,visible=0,changed=0;
                for(int i=0;i<actual.Length;i++)
                {
                    var a=actual[i];var e=expected[i];var d=dark[i];
                    if(e.r<250 || e.g>5 || e.b<250) visible++;
                    if(a.r>d.r+3 || a.g>d.g+3 || a.b>d.b+3) changed++;
                    if(Math.Abs(a.r-e.r)>3 || Math.Abs(a.g-e.g)>3 || Math.Abs(a.b-e.b)>3) wrong++;
                }
                // Some open states intentionally have no artwork. Verify the source PNG before accepting an empty frame.
                if(visible==0)
                {
                    var source=new Texture2D(2,2);
                    try
                    {
                        if(!source.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(renderer.sprite))) ||
                            Array.Exists(source.GetPixels32(),pixel=>pixel.a!=0) || changed!=0)
                            throw new InvalidOperationException($"{renderer.name}/{renderer.sprite.name}: неожиданный пустой кадр");
                    }
                    finally {Object.DestroyImmediate(source);}
                }
                else if(changed==0) throw new InvalidOperationException($"{renderer.name}/{renderer.sprite.name}: видно {visible}, свет изменил {changed} пикселей");
                if(wrong!=0) throw new InvalidOperationException($"{renderer.name}/{renderer.sprite.name}, материал {material.name}, отличаются пиксели {wrong}");
                frames++;
            }
        }
    }
}
