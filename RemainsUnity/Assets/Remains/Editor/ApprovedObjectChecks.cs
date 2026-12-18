using System;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Remains.Editor
{
    public static class ApprovedObjectChecks
    {
        public static void Run()
        {
            if(Application.isPlaying)throw new InvalidOperationException("Проверка оформления объектов предназначена для Edit Mode.");
            bool updated=EnvironmentGraphics.Updated,quick=EnvironmentGraphics.Quick;
            var root=new GameObject("Проверка оформления объектов");
            try
            {
                GameLocalization.Initialize();PropCatalog.Load();
                EnvironmentGraphics.Set(true,true,false);
                Doors(root.transform);
                Mechanisms(root.transform);
                var art=new PropArtwork();
                Props(root.transform,art);
                Dropped(root.transform,art,"item:lamp","item:pfeUI:4514:114");
                Dropped(root.transform,art,"item:tool_oscilloscope","item:pfeUI:4514:189");
                Dropped(root.transform,art,"item:stat_aj","item:pfeUI:4514:219");
                Dropped(root.transform,art,"item:stat_tw","item:pfeUI:4514:220");
                Dropped(root.transform,art,"item:stat_fl","item:pfeUI:4514:221");
                Dropped(root.transform,art,"item:stat_rd","item:pfeUI:4514:222");
                Dropped(root.transform,art,"item:stat_rr","item:pfeUI:4514:223");
                Dropped(root.transform,art,"item:stat_pp","item:pfeUI:4514:224");
                Dropped(root.transform,art,"item:fan","item:pfeUI:4514:113");
                Dropped(root.transform,art,"item:kofe","item:pfeUI:4514:115");
                Dropped(root.transform,art,"item:p32_2","item:pfeUI:3895:9");
                Dropped(root.transform,art,"item:rocket","item:pfeUI:3895:16");
                InventoryFigures(root.transform);
                EnvironmentGraphics.Set(false,false,false);
                foreach(var renderer in root.GetComponentsInChildren<Renderer>(true))
                    if(renderer.sharedMaterial!=null && renderer.sharedMaterial.IsKeywordEnabled("REMAINS_UPDATED"))
                        throw new InvalidOperationException("Не снято обновлённое оформление: "+renderer.name);
                Debug.Log("Проверено оформление проёмов, кнопок, камеры робота, контейнеров и выпавших предметов.");
            }
            finally
            {
                Object.DestroyImmediate(root);
                EnvironmentGraphics.Set(updated,quick,false);
            }
        }

        private static void InventoryFigures(Transform root)
        {
            var inventory=new InventoryArtwork();
            var image=new GameObject("Статуэтка",typeof(UnityEngine.UI.Image)).GetComponent<UnityEngine.UI.Image>();
            image.transform.SetParent(root,false);
            int frame=219;
            foreach(var name in new[]{"aj","tw","fl","rd","rr","pp"})
            {
                string id="item:stat_"+name;
                var original=inventory.Require(id);
                var texture=EnvironmentGraphics.ArtworkTexture("item:pfeUI:4514:"+frame++);
                inventory.Set(image,id);
                if(!image.enabled || image.sprite.texture!=texture || inventory.Require(id)!=original)
                    throw new InvalidOperationException("Неверная иконка "+id);
                EnvironmentGraphics.Set(false,true,false);
                if(image.sprite!=original)throw new InvalidOperationException("Не восстановлена иконка "+id);
                EnvironmentGraphics.Set(true,true,false);
                if(image.sprite.texture!=texture)throw new InvalidOperationException("Нет смены иконки "+id);
            }
            inventory.Set(image,"item:p32_2");
            if(image.sprite.texture!=EnvironmentGraphics.ArtworkTexture("item:pfeUI:3895:9"))
                throw new InvalidOperationException("Не подключён вариант патронов .32.");
            inventory.Set(image,"item:p10");
            EnvironmentGraphics.Set(false,true,false);
            EnvironmentGraphics.Set(true,true,false);
            if(image.sprite!=inventory.Require("item:p10"))throw new InvalidOperationException("Старая привязка ячейки");
        }

        private static void Doors(Transform root)
        {
            foreach(var id in new[]{"door1","door1a","door1b","door2","door3","door4","grate","hatch1","hatch2",
                "office-door1","office-door1a","office-door1b","office-hatch1","warehouse-metal-door",
                "window1","window2","office-window1","septum","office-septum"})
            {
                var door=Object.Instantiate(GameAssets.Load<DoorView>("Presentation/Doors/"+id),root);
                var source=door.Artwork.sharedMaterial;
                door.BindEnvironment();
                string prefix="object:"+(id=="warehouse-metal-door"?"door2":id.Replace("office-",""))+":";
                foreach(var frame in new[]{1,2,3,1})
                {
                    door.Show(frame==2,frame==3);
                    Check(door.Artwork,prefix+frame);
                    var sprite=door.Artwork.sprite;var bounds=door.Artwork.bounds;
                    EnvironmentGraphics.Set(false,true,false);
                    if(door.Artwork.sharedMaterial!=source || door.Artwork.sprite!=sprite || door.Artwork.bounds!=bounds)
                        throw new InvalidOperationException($"При переключении изменилась дверь {id}, кадр {frame}.");
                    EnvironmentGraphics.Set(true,true,false);
                    Check(door.Artwork,prefix+frame);
                }
            }
        }

        private static void Mechanisms(Transform root)
        {
            var catalog=MechanismCatalogAsset.Load();
            foreach(string id in new[]{"knop1","knop2","knop3"})
            {
                var type=catalog.Button("base:"+id);
                var closed=Object.Instantiate(type.ClosedPrefab,root).GetComponentInChildren<Renderer>(true);
                var opened=Object.Instantiate(type.OpenedPrefab,root).GetComponentInChildren<Renderer>(true);
                MechanismArtwork.Bind(type.Id,closed,opened);
                Check(closed,"object:"+id+":1");Check(opened,"object:"+id+":2");
            }
            var view=Object.Instantiate(GameAssets.Load<FactoryDeviceView>("Presentation/FactoryRobotCell"),root);
            view.Prepare(FactoryCatalogAsset.Load().Art.Tile("object:robocell:2").sprite,true);
            var cell=view.GetComponent<SpriteRenderer>();
            foreach(var frame in new[]{1,2,3,1})
            {
                view.SetActiveFrame(frame==3,frame==2);
                Check(cell,"object:robocell:"+frame);
            }
        }

        private static void Props(Transform root,PropArtwork art)
        {
            foreach(var definition in PropCatalog.All)
            {
                string prefix="object:"+definition.id+":";
                if(!EnvironmentGraphics.Supports(prefix+"1") && !EnvironmentGraphics.Supports(prefix+"2"))continue;
                var state=new ContainerState {id="test:"+definition.id,definition=definition.id,width=definition.width,
                    height=definition.height,appearance=new ContainerAppearanceState {version=1}};
                var view=art.CreateView(definition.id,state.id,state.width);
                view.transform.SetParent(root,false);
                var glow=view.GetComponentInChildren<HeldPropGlow>(true);
                Check(view.Artwork,prefix+"1");Check(glow.Renderer,prefix+"1");
                if(view.ContainerArtwork==null || view.ContainerArtwork.Mode!=ContainerArtworkMode.ClosedOpened)continue;
                foreach(var frame in new[]{2,1})
                {
                    state.appearance.opened=frame==2;state.appearance.revision=frame==2?1:0;
                    view.ApplyContainerAppearance(state);
                    Check(view.Artwork,prefix+frame);Check(glow.Renderer,prefix+frame);
                }
            }
        }

        private static void Dropped(Transform root,PropArtwork art,string id,string key)
        {
            var shape=DroppedItemShapeCatalog.Require(id);var bounds=shape.WorldBounds(0,false);
            var view=art.CreateContainerView(new ContainerState {id="test:"+id,definition="loose-item",
                presentationItem=id,width=bounds.width,height=bounds.height});
            view.transform.SetParent(root,false);
            Check(view.Artwork,key);
            if(id.StartsWith("item:stat_",StringComparison.Ordinal))
            {
                var layer=view.Artwork.sharedMaterial.GetTexture("_UpdatedTex");
                if(!layer || layer.width!=200 || layer.height!=200)
                    throw new InvalidOperationException($"Для статуэтки {id} ожидается слой 200 × 200, кадр {key}.");
            }
            var uv=view.Artwork.sharedMaterial.GetVector("_UpdatedUV");
            // The rocket spans the entire source width, unlike the small 4514 layers.
            float minimum=key.StartsWith("item:pfeUI:3895:",StringComparison.Ordinal) ? .99f : 2;
            if(view.Artwork.sprite!=shape.sprite || Mathf.Abs(uv.x)<minimum || Mathf.Abs(uv.y)<minimum)
                throw new InvalidOperationException($"Неверная область слоя {key}, UV={uv}, предмет {id}.");
        }

        private static void Check(Renderer renderer,string key)
        {
            var material=renderer.sharedMaterial;
            bool expected=EnvironmentGraphics.Supports(key);
            if(material.IsKeywordEnabled("REMAINS_UPDATED")!=expected ||
                expected && material.GetTexture("_UpdatedTex")!=EnvironmentGraphics.ArtworkTexture(key))
                throw new InvalidOperationException($"Неверное оформление {renderer.name}: {key}, материал {material.name}.");
        }
    }
}
