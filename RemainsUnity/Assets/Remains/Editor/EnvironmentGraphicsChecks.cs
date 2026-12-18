using System;
using System.Linq;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Editor
{
    public static class EnvironmentGraphicsChecks
    {
        public static void Run()
        {
            if(Application.isPlaying)throw new InvalidOperationException("Проверка оформления предназначена для Edit Mode.");
            bool updated=EnvironmentGraphics.Updated,quick=EnvironmentGraphics.Quick;
            var root=new GameObject("Проверка оформления",typeof(RectTransform));
            try
            {
                GameLocalization.Initialize();PropCatalog.Load();
                EnvironmentGraphics.Set(false,false,false);
                var input=new InputPreferences(null);
                var ui=new HudElements(LocalizationFonts.ForLanguage(GameLocalization.CurrentLanguage));
                var settings=new GraphicsSettingsPanel(root.transform,ui,input,null);
                var panel=root.transform.GetChild(0);
                var menu=new MainMenuPanel(root.transform,()=>{},()=>{},()=>{},()=>{},()=>{},controls:()=>{},language:()=>{},graphics:settings.Open);
                var button=menu.Root.GetComponentsInChildren<Button>(true).Single(b=>b.name=="Настройки графики");
                button.onClick.Invoke();
                Require(settings.IsOpen && !EnvironmentGraphics.Toggle() && EnvironmentGraphics.TextureCount==0,
                    "Панель не открылась или экономный режим загрузил комплект.");
                var artwork=new PropArtwork();
                var prop=artwork.CreateView("radbarrel","Бочка",.8f);
                prop.transform.SetParent(root.transform);
                var original=prop.Artwork.sharedMaterial;
                var sprite=prop.Artwork.sprite;var bounds=prop.Artwork.bounds;
                var options=panel.GetComponentsInChildren<Button>(true);
                Require(options.Length==5,"Не все варианты графики доступны.");
                options[2].onClick.Invoke();
                Require(EnvironmentGraphics.Quick && EnvironmentGraphics.TextureCount==EnvironmentGraphics.FrameKeys.Select(EnvironmentGraphics.ArtworkTexture).Distinct().Count()+EnvironmentTerrain.Tiles.Count && prop.Artwork.sharedMaterial==original,
                    "Не подготовлен второй комплект.");
                Require(EnvironmentGraphics.Toggle() && prop.Artwork.sharedMaterial.GetTexture("_UpdatedTex")?.name=="barrel" &&
                    prop.Artwork.sprite==sprite && prop.Artwork.bounds==bounds,"Переключение изменило геометрию или не применило оформление.");
                prop.gameObject.SetActive(false);
                Require(EnvironmentGraphics.Toggle() && EnvironmentGraphics.Toggle(),"Повторное переключение не сработало.");
                prop.gameObject.SetActive(true);
                Require(prop.Artwork.sharedMaterial.IsKeywordEnabled("REMAINS_UPDATED"),"При возврате в комнату потеряно оформление.");
                var box=artwork.CreateView("case","Контейнер",.72f);box.transform.SetParent(root.transform);
                var state=new ContainerState {id="check",definition="case",appearance=new ContainerAppearanceState {opened=true,revision=1,version=1}};
                box.ApplyContainerAppearance(state);
                if(box.ContainerArtwork.Mode==ContainerArtworkMode.ClosedOpened)
                    Require(box.Artwork.sprite==box.ContainerArtwork.Opened && !box.Artwork.sharedMaterial.IsKeywordEnabled("REMAINS_UPDATED"),
                        "Открытый контейнер перекрыт закрытым кадром.");
                options[3].onClick.Invoke();
                Require(!EnvironmentGraphics.Toggle() && EnvironmentGraphics.Updated,"Отключение клавиши сбросило оформление.");
                options[0].onClick.Invoke();
                Require(EnvironmentGraphics.TextureCount==0 && prop.Artwork.sharedMaterial==original &&
                    !prop.HeldGlowRenderer.sharedMaterial.IsKeywordEnabled("REMAINS_UPDATED"),"Комплект не освобождён.");
                options[4].onClick.Invoke();Require(!settings.IsOpen,"Панель не закрылась.");
                Debug.Log("Графика: PASS — выбор, переключение, активация, геометрия, контейнеры, экономия памяти.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                EnvironmentGraphics.Set(updated,quick,false);
            }
        }
        private static void Require(bool condition,string message)
        {if(!condition)throw new InvalidOperationException("Графика: "+message);}
    }
}
