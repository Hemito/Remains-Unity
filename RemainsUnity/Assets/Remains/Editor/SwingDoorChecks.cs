using System;
using Remains.Content;
using Remains.Presentation;
using Remains.RoomFormat;
using UnityEditor;
using UnityEngine;

namespace Remains.Editor
{
    public static class SwingDoorChecks
    {
        public static void Run()
        {
            if(Application.isPlaying)throw new InvalidOperationException("Проверка распашных дверей предназначена для Edit Mode.");
            var art=AssetDatabase.LoadAssetAtPath<RoomTileArtAsset>("Assets/Remains/Rooms/Original/Tiles/TileArt.asset")
                ?? throw new InvalidOperationException("Нет набора тайлов для проверки дверей.");
            bool updated=EnvironmentGraphics.Updated,quick=EnvironmentGraphics.Quick;
            try
            {
                if(SwingDoorView.Supports("remains:obj:indoor3"))throw new InvalidOperationException("Решётка ошибочно отнесена к распашным дверям.");
                CheckVent(art);
                foreach(var id in new[]{"indoor1","indoor2","indoor4"})Check(id,art);
            }
            finally{EnvironmentGraphics.Set(updated,quick,false);}
            Debug.Log("Проверка распашных дверей пройдена. Три модели, шесть кадров каждой, переключение в движении и выгрузка.");
        }

        private static void CheckVent(RoomTileArtAsset art)
        {
            EnvironmentGraphics.Set(true,true,false);
            var obj=new GameObject("Клапан",typeof(SpriteRenderer));
            var material=new Material(GameAssets.Load<Shader>("Presentation/WorldSprite"));
            try
            {
                var sr=obj.GetComponent<SpriteRenderer>();
                sr.sharedMaterial=material;
                sr.sprite=art.Tile("object:indoor3:1").sprite;
                obj.AddComponent<EnvironmentSprite>().Bind("object:indoor3:1",sr);
                var door=new VentDoorView(sr,art,"vent");
                foreach(int i in new[]{1,2,3,4,5,4,3,2})
                {
                    door.SetPhase((i-1)/4f);
                    string key="object:indoor3:"+i;
                    if(sr.sprite!=art.Tile(key).sprite || sr.sharedMaterial.GetTexture("_UpdatedTex")!=EnvironmentGraphics.ArtworkTexture(key))
                        throw new InvalidOperationException("Ошибка кадра клапана "+key);
                    EnvironmentGraphics.Set(false,true,false);
                    if(sr.sharedMaterial!=material)throw new InvalidOperationException("Ошибка смены стиля клапана "+key);
                    EnvironmentGraphics.Set(true,true,false);
                }
                door.Release();
                if(sr.sprite!=art.Tile("object:indoor3:1").sprite)throw new InvalidOperationException("Клапан остался открытым.");
            }
            finally{UnityEngine.Object.DestroyImmediate(obj);UnityEngine.Object.DestroyImmediate(material);}
        }

        private static void Check(string id,RoomTileArtAsset art)
        {
            void Require(bool ok,string reason)
            {
                if(!ok)throw new InvalidOperationException("Распашная дверь "+id+" — "+reason);
            }
            Require(SwingDoorView.Supports("remains:obj:"+id),"отсутствует привязка модели.");
            EnvironmentGraphics.Set(false,true,false);
            var root=new GameObject(id,typeof(SpriteRenderer)){layer=ExplorationMemory.SceneryLayer};
            try
            {
                var source=root.GetComponent<SpriteRenderer>();
                source.sortingOrder=29;
                var frames=new Sprite[6];
                for(int i=0;i<6;i++)frames[i]=art.Tile(TileManifest.ObjectFrameId(id,i+1)).sprite;
                source.sprite=frames[0];
                var model=new SwingDoorModel(id,art);
                var view=new SwingDoorView(source,model,"destination");
                var renderer=root.GetComponentInChildren<MeshRenderer>(true);
                Require(renderer!=null && !renderer.enabled && view.Visible==source,"ошибка подготовки быстрого переключения.");
                var mat=renderer.sharedMaterial;
                Require(mat!=null && mat.shader.name=="Remains/SwingDoor" && !ShaderUtil.ShaderHasError(mat.shader),"ошибка шейдера.");
                Require(mat.GetTexture("_MainTex")?.name==id+"-face" && mat.GetTexture("_EdgeTex")?.name==id+"-edge","ошибка материалов.");
                Require((mat.GetFloat("_Glazed")>0)==(id=="indoor1"),"неверный тип остекления.");
                var mesh=renderer.GetComponent<MeshFilter>().sharedMesh;
                Require(Array.Exists(mesh.vertices,v=>v.z<-.08f) && Array.Exists(mesh.colors,c=>c.a==0) &&
                    Array.Exists(mesh.colors,c=>c.a==1),"нет объёмного полотна или неподвижной рамы.");
                int prev=0;
                for(int i=0;i<=100;i++)
                {
                    view.SetPhase(i*.01f);
                    int frame=Array.IndexOf(frames,source.sprite);
                    Require(frame==prev || frame==prev+1,"нарушена последовательность кадров при открытии.");
                    prev=frame;
                }
                Require(prev==5,"полное открытие не достигнуто.");
                view.SetPhase(.5f);
                var mid=source.sprite;
                root.SetActive(false);
                EnvironmentGraphics.Set(true,true,false);
                model.Prepare();view.Refresh();
                root.SetActive(true);
                Require(view.Visible==renderer && source.forceRenderingOff && renderer.gameObject.layer==root.layer &&
                    renderer.sortingOrder==source.sortingOrder,"нарушена видимость при переключении.");
                var properties=new MaterialPropertyBlock();
                renderer.GetPropertyBlock(properties);
                var turn=properties.GetVector("_Turn");
                Require(Mathf.Abs(turn.x-.7071f)<.001f && Mathf.Abs(turn.y-.7071f)<.001f,"поворот в середине хода не равен 45°.");
                EnvironmentGraphics.Set(false,false,false);
                model.Prepare();view.Refresh();
                Require(renderer==null && !source.forceRenderingOff && source.sprite==mid,"при выгрузке потеряна фаза.");
                view.Release();
                Require(source.sprite==frames[0],"не восстановлен исходный спрайт.");
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }
    }
}
