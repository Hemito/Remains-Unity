using System;
using Remains.Content;
using Remains.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    public sealed class GraphicsSettingsPanel
    {
        private readonly GameObject root;
        private readonly Button original,updated,quick,eco;
        private readonly Text hint;
        private readonly InputPreferences input;
        private readonly Action stateChanged;
        public bool IsOpen=>root.activeSelf;
        public static string Title()=>GameLocalization.UiText("ui.graphics.title","Графика",nameof(GraphicsSettingsPanel));

        public GraphicsSettingsPanel(Transform parent,HudElements ui,InputPreferences input,Action stateChanged)
        {
            this.input=input;this.stateChanged=stateChanged;
            root=new GameObject("Настройки оформления",typeof(RectTransform),typeof(Image));
            var backdrop=(RectTransform)root.transform;backdrop.SetParent(parent,false);
            backdrop.anchorMin=Vector2.zero;backdrop.anchorMax=Vector2.one;backdrop.offsetMin=backdrop.offsetMax=Vector2.zero;
            root.GetComponent<Image>().color=new Color(0,0,0,.65f);
            var panel=(RectTransform)ui.Panel(backdrop,Title(),Vector2.zero,new Vector2(620,314)).transform;
            panel.anchorMin=panel.anchorMax=panel.pivot=Vector2.one*.5f;
            var title=ui.Label(panel,Title,new Vector2(24,-16),new Vector2(572,34));title.fontSize=25;
            Button Option(Func<string> label,int x,int y,Action action)
            {
                var button=ui.Button(panel,label,new Vector2(x,-y),new Vector2(280,44),action);
                var text=button.GetComponentInChildren<Text>(true);
                text.resizeTextForBestFit=true;text.resizeTextMinSize=12;text.resizeTextMaxSize=18;
                return button;
            }
            original=Option(()=>GameLocalization.UiText("ui.graphics.original","Оригинальная",nameof(GraphicsSettingsPanel)),
                24,62,()=>Select(false,EnvironmentGraphics.Quick));
            updated=Option(()=>GameLocalization.UiText("ui.graphics.updated","Обновлённая",nameof(GraphicsSettingsPanel)),
                316,62,()=>Select(true,EnvironmentGraphics.Quick));
            quick=Option(()=>GameLocalization.UiText("ui.graphics.quick","Переключение на лету",nameof(GraphicsSettingsPanel)),
                24,120,()=>Select(EnvironmentGraphics.Updated,true));
            eco=Option(()=>GameLocalization.UiText("ui.graphics.eco","Экономия памяти",nameof(GraphicsSettingsPanel)),
                316,120,()=>Select(EnvironmentGraphics.Updated,false));
            hint=ui.Label(panel,Hint,new Vector2(24,-176),new Vector2(572,63));
            hint.alignment=TextAnchor.MiddleCenter;hint.resizeTextForBestFit=true;hint.resizeTextMinSize=12;hint.resizeTextMaxSize=17;
            Option(()=>GameLocalization.UiText("source.LanguageSettingsPanel.a7a4033657e89fc9","Закрыть",nameof(GraphicsSettingsPanel)),170,249,Close);
            root.SetActive(false);
        }

        private string Hint()=>EnvironmentGraphics.Quick?
            GameLocalization.UiText("ui.graphics.hint","Оба варианта готовы. Во время игры нажмите",nameof(GraphicsSettingsPanel))+"  ["+input.Current.Label(PlayerBinding.Graphics)+"]":
            GameLocalization.UiText("ui.graphics.low","Быстрая смена отключена. При выборе оригинала новые текстуры выгружаются.",nameof(GraphicsSettingsPanel));
        private void Select(bool useUpdated,bool instant)
        {
            EnvironmentGraphics.Set(useUpdated,instant);
            OriginalButtonStyle.SetSelected(original,!useUpdated);OriginalButtonStyle.SetSelected(updated,useUpdated);
            OriginalButtonStyle.SetSelected(quick,instant);OriginalButtonStyle.SetSelected(eco,!instant);
            LocalizedUiText.Bind(hint,Hint);
        }
        public void Open()
        {
            root.SetActive(true);root.transform.SetAsLastSibling();
            Select(EnvironmentGraphics.Updated,EnvironmentGraphics.Quick);stateChanged?.Invoke();
        }
        public void Close(){root.SetActive(false);stateChanged?.Invoke();}
    }
}
