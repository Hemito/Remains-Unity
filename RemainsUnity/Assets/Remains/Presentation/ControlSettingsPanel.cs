using System;
using Remains.Gameplay;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Remains.Presentation
{
    public sealed class ControlSettingsPanel
    {
        private static string Instructions=>Remains.Content.GameLocalization.UiText("ui.controls.instructions", "Выберите действие и нажмите клавишу. Esc отменяет выбор и закрывает окно.", "ControlSettingsPanel");
        private readonly InputPreferences preferences;
        private readonly GameObject root;
        private readonly Text[] labels=new Text[KeyboardBindings.Count];
        private readonly Text status,fullscreenLabel,zoomLabel;
        private readonly Button zoomOut,zoomIn;
        private readonly CameraZoom zoom;
        private int draftZoom=CameraZoom.DefaultPercent;
        private readonly Func<bool> readFullscreen;
        private readonly Action<bool> setFullscreen;
        private bool observedFullscreen,draftFullscreen;
        private KeyboardBindings draft;
        private PlayerBinding? capturing;
        private int captureFrame,closedFrame=-1;
        public bool IsOpen=>root.activeSelf;
        public bool ConsumesKeyboard=>IsOpen || closedFrame==Time.frameCount;

        public ControlSettingsPanel(Transform parent,HudElements ui,InputPreferences preferences,CameraZoom zoom)
            :this(parent,ui,preferences,()=>Screen.fullScreen,value=>Screen.fullScreen=value,zoom) {}

        public ControlSettingsPanel(Transform parent,HudElements ui,InputPreferences preferences,Func<bool> readFullscreen,Action<bool> setFullscreen,CameraZoom zoom)
        {
            this.zoom=zoom;
            this.readFullscreen=readFullscreen;this.setFullscreen=setFullscreen;
            this.preferences=preferences;draft=preferences.Current;
            root=new GameObject("Настройки управления",typeof(RectTransform),typeof(Image));
            root.transform.SetParent(parent,false);
            var backdrop=(RectTransform)root.transform;
            backdrop.anchorMin=Vector2.zero;backdrop.anchorMax=Vector2.one;backdrop.offsetMin=backdrop.offsetMax=Vector2.zero;
            root.GetComponent<Image>().color=new Color(0,0,0,.68f);
            var panel=ui.Panel(backdrop,"Клавиатура",Vector2.zero,new Vector2(1234,582)).GetComponent<RectTransform>();
            panel.anchorMin=panel.anchorMax=panel.pivot=new Vector2(.5f,.5f);
            panel.GetComponent<Image>().color=new Color(.04f,.08f,.07f,1);
            var title=ui.Label(panel,()=>Remains.Content.GameLocalization.UiText("source.ControlSettingsPanel.a4bba03c40fd1c0a", "Управление", "RemainsUnity/Assets/Remains/Presentation/ControlSettingsPanel.cs"),new Vector2(24,-16),new Vector2(780,32));title.fontSize=25;
            ui.Label(panel,()=>Remains.Content.GameLocalization.UiText("source.ControlSettingsPanel.108079294c4651e9", "ДЕЙСТВИЯ", "RemainsUnity/Assets/Remains/Presentation/ControlSettingsPanel.cs"),new Vector2(24,-54),new Vector2(364,25)).fontSize=16;
            ui.Label(panel,()=>Remains.Content.GameLocalization.UiText("source.ControlSettingsPanel.0ee0b9ea7d6f9e68", "БЫСТРЫЕ ЯЧЕЙКИ", "RemainsUnity/Assets/Remains/Presentation/ControlSettingsPanel.cs"),new Vector2(428,-54),new Vector2(364,25)).fontSize=16;
            ui.Label(panel,()=>Remains.Content.GameLocalization.Text("key:keyPip[0]/n[0]","ПипБак",nameof(ControlSettingsPanel)),
                new Vector2(832,-54),new Vector2(364,25)).fontSize=16;
            int actions=0,slots=0,extra=0;
            for(int i=0;i<KeyboardBindings.Count;i++)
            {
                var action=(PlayerBinding)i;
                bool shortcut=KeyboardBindings.IsShortcut(action);
                bool additional=action>=PlayerBinding.PipItems;
                int row=additional?extra++:shortcut?slots++:actions++;
                float x=additional?832:shortcut?428:24;
                float y=-83-row*21;
                var titleLabel=ui.Label(panel,()=>KeyboardBindings.ActionName(action),new Vector2(x,y),new Vector2(240,21));
                titleLabel.fontSize=16;
                titleLabel.resizeTextForBestFit=true;
                titleLabel.resizeTextMinSize=12;
                titleLabel.resizeTextMaxSize=16;
                var button=CreateButton(ui,panel,()=>KeyCaption(action),new Vector2(x+243,y),new Vector2(137,21),()=>Capture(action));
                button.name=action.ToString();labels[i]=button.GetComponentInChildren<Text>();
                labels[i].fontSize=16;
                HudElements.Rect(labels[i].rectTransform,new Vector2(5,-1),new Vector2(127,19));
            }
            if(zoom!=null)
            {
                zoomOut=CreateButton(ui,panel,()=>"-",new Vector2(428,-380),new Vector2(55,36),()=>ChangeZoom(-1));
                zoomIn=CreateButton(ui,panel,()=>"+",new Vector2(753,-380),new Vector2(55,36),()=>ChangeZoom(1));
                zoomOut.name="ZoomOut";zoomIn.name="ZoomIn";
                zoomLabel=ui.Label(panel,ZoomCaption,new Vector2(488,-380),new Vector2(260,36));
                zoomLabel.name="ZoomPercent";zoomLabel.alignment=TextAnchor.MiddleCenter;
                zoomLabel.resizeTextForBestFit=true;zoomLabel.resizeTextMinSize=12;zoomLabel.resizeTextMaxSize=18;
            }
            var fullscreen=CreateButton(ui,panel,FullscreenCaption,new Vector2(428,-424),new Vector2(380,38),ToggleFullscreen);
            fullscreen.name="Fullscreen";
            fullscreenLabel=fullscreen.GetComponentInChildren<Text>();
            fullscreenLabel.resizeTextForBestFit=true;fullscreenLabel.resizeTextMinSize=12;fullscreenLabel.resizeTextMaxSize=18;
            var shortcutHint=ui.Label(panel,"Alt + Enter",new Vector2(428,-466),new Vector2(380,24));
            shortcutHint.alignment=TextAnchor.MiddleCenter;shortcutHint.fontSize=15;
            status=ui.Label(panel,()=>Instructions,new Vector2(24,-498),new Vector2(1188,33));status.fontSize=15;
            CreateButton(ui,panel,()=>Remains.Content.GameLocalization.UiText("source.ControlSettingsPanel.5d74e9a8efa53246", "Стандартные", "RemainsUnity/Assets/Remains/Presentation/ControlSettingsPanel.cs"),new Vector2(24,-537),new Vector2(187,35),Reset).name="Reset";
            CreateButton(ui,panel,()=>Remains.Content.GameLocalization.UiText("source.ControlSettingsPanel.8fbe9b75cbdfbfa6", "Отмена", "RemainsUnity/Assets/Remains/Presentation/ControlSettingsPanel.cs"),new Vector2(846,-537),new Vector2(173,35),Cancel);
            CreateButton(ui,panel,()=>Remains.Content.GameLocalization.UiText("source.ControlSettingsPanel.b4d30cae52894cf0", "Сохранить", "RemainsUnity/Assets/Remains/Presentation/ControlSettingsPanel.cs"),new Vector2(1036,-537),new Vector2(174,35),Save).name="Save";
            LocalizedUiText.BindTree(root.transform);root.SetActive(false);
        }

        private string ZoomCaption()=>Remains.Content.GameLocalization.Text("key:keyZoom[0]/n[0]","Масштаб",nameof(ControlSettingsPanel))+"  "+draftZoom+"%";
        private void ChangeZoom(int step)
        {
            capturing=null;RefreshLabels();LocalizedUiText.Bind(status,()=>Instructions);
            ShowZoom(CameraZoom.Shift(draftZoom,step));
        }
        private void ShowZoom(int percent)
        {
            draftZoom=percent;
            zoomLabel.text=ZoomCaption();
            zoomOut.interactable=CameraZoom.Shift(percent,-1)!=percent;
            zoomIn.interactable=CameraZoom.Shift(percent,1)!=percent;
        }

        private string FullscreenCaption()=>(draftFullscreen?"[X]  ":"[  ]  ")+
            Remains.Content.GameLocalization.Text("key:keyFull[0]/n[0]","Полноэкранный режим",nameof(ControlSettingsPanel));
        private void ToggleFullscreen()
        {
            capturing=null;RefreshLabels();LocalizedUiText.Bind(status,()=>Instructions);
            draftFullscreen=!draftFullscreen;
            fullscreenLabel.text=FullscreenCaption();
        }

        // Alt+Enter can change the window while the panel is open.
        private void SyncWindow(bool opening=false)
        {
            bool current=readFullscreen();
            if(!opening && current==observedFullscreen)return;
            draftFullscreen=observedFullscreen=current;
            fullscreenLabel.text=FullscreenCaption();
        }

        public void Open()
        {
            if(IsOpen) return;
            SyncWindow(true);
            if(zoom!=null)ShowZoom(zoom.Percent);
            draft=preferences.Current;capturing=null;LocalizedUiText.Bind(status,()=>preferences.LoadWarning??Instructions);
            root.SetActive(true);root.transform.SetAsLastSibling();RefreshLabels();
            EventSystem.current?.SetSelectedGameObject(null);
        }
        public void Cancel()
        {
            if(!IsOpen) return;
            capturing=null;closedFrame=Time.frameCount;root.SetActive(false);
        }
        public void ReadKeyboard(Keyboard keyboard)
        {
            if(!IsOpen)return;
            SyncWindow();
            if(keyboard==null)return;
            if(!capturing.HasValue)
            {
                if(preferences.Current.Pressed(keyboard,PlayerBinding.Menu)) Cancel();
                return;
            }
            if(Time.frameCount==captureFrame) return;
            var action=capturing.Value;
            if(keyboard.escapeKey.wasPressedThisFrame && action!=PlayerBinding.Menu)
            {capturing=null;LocalizedUiText.Bind(status,()=>Instructions);RefreshLabels();return;}
            foreach(var key in keyboard.allKeys)
            {
                if(!key.wasPressedThisFrame) continue;
                var assignment=KeyboardBindings.Optional(action) && key.keyCode==Key.Delete?Key.None:key.keyCode;
                if(!draft.TryAssign(action,assignment,out var updated,out string error))
                {LocalizedUiText.Bind(status,()=>error+Remains.Content.GameLocalization.UiText("source.ControlSettingsPanel.485ab2ffe6f87969", " Выберите другую клавишу.", "RemainsUnity/Assets/Remains/Presentation/ControlSettingsPanel.cs"));return;}
                draft=updated;capturing=null;LocalizedUiText.Bind(status,()=>Remains.Content.GameLocalization.UiText("source.ControlSettingsPanel.95102525e58a9edf", "Назначение изменено. Нажмите «Сохранить», чтобы применить.", "RemainsUnity/Assets/Remains/Presentation/ControlSettingsPanel.cs"));RefreshLabels();return;
            }
        }
        private void Capture(PlayerBinding action)
        {
            capturing=action;captureFrame=Time.frameCount;
            LocalizedUiText.Bind(status,()=>action==PlayerBinding.Menu?Remains.Content.GameLocalization.UiText("source.ControlSettingsPanel.5675a25e402f68fc", "Нажмите новую клавишу меню. Esc можно назначить снова.", "RemainsUnity/Assets/Remains/Presentation/ControlSettingsPanel.cs"):
                Remains.Content.GameLocalization.Format("source.ControlSettingsPanel.18de6d0b1e7a3ee8", $"Нажмите клавишу для «{KeyboardBindings.ActionName(action)}». Esc отменяет выбор.", "RemainsUnity/Assets/Remains/Presentation/ControlSettingsPanel.cs"));
            RefreshLabels();EventSystem.current?.SetSelectedGameObject(null);
        }
        private void Reset()
        {
            if(zoom!=null)ShowZoom(CameraZoom.DefaultPercent);
            draft=KeyboardBindings.Defaults;capturing=null;LocalizedUiText.Bind(status,()=>Remains.Content.GameLocalization.UiText("source.ControlSettingsPanel.7b81584ca738cb47", "Стандартные клавиши восстановлены. Нажмите «Сохранить», чтобы применить.", "RemainsUnity/Assets/Remains/Presentation/ControlSettingsPanel.cs"));RefreshLabels();
        }
        private void Save()
        {
            try
            {
                preferences.Save(draft);
                zoom?.Save(draftZoom);
                SyncWindow();
                if(draftFullscreen!=observedFullscreen)setFullscreen(draftFullscreen);
                Cancel();
            }
            catch(Exception failure) {LocalizedUiText.Bind(status,()=>Remains.Content.GameLocalization.UiText("source.ControlSettingsPanel.3421a68104d9cd2f", "Не удалось сохранить настройки. ", "RemainsUnity/Assets/Remains/Presentation/ControlSettingsPanel.cs")+failure.Message);Debug.LogError(status.text);}
        }
        private string KeyCaption(PlayerBinding action)=>capturing==action?Remains.Content.GameLocalization.UiText("source.ControlSettingsPanel.b1f3d2eb39eee51d", "Нажмите…", "RemainsUnity/Assets/Remains/Presentation/ControlSettingsPanel.cs"):draft.Label(action);
        private void RefreshLabels()
        {
            for(int i=0;i<labels.Length;i++)
            {
                var action=(PlayerBinding)i;
                labels[i].text=KeyCaption(action);
            }
        }
        private static Button CreateButton(HudElements ui,Transform parent,Func<string> text,Vector2 position,Vector2 size,Action action)
        {
            var button=ui.Button(parent,text,position,size,action);
            button.navigation=new Navigation {mode=Navigation.Mode.None};
            return button;
        }
        // Share the authored settings row in both menus.
        internal static void AddEntry(Button audio,Action open,Action language=null,Action graphics=null)
        {
            var rect=(RectTransform)audio.transform;
            int count=2+(language!=null?1:0)+(graphics!=null?1:0);
            float width=(rect.sizeDelta.x-10*(count-1))/count;
            rect.sizeDelta=new Vector2(width,rect.sizeDelta.y);
            int index=0;
            void Entry(string name,Func<string> caption,Action action)
            {
                var button=index==0?audio:UnityEngine.Object.Instantiate(audio,rect.parent,false);
                if(index>0)
                {
                    button.name=name;
                    ((RectTransform)button.transform).anchoredPosition=rect.anchoredPosition+Vector2.right*((width+10)*index);
                    button.onClick.RemoveAllListeners();button.onClick.AddListener(()=>action());
                }
                index++;
                var label=button.GetComponentInChildren<Text>(true);
                LocalizedUiText.Bind(label,caption);
                label.resizeTextForBestFit=true;label.resizeTextMinSize=10;label.resizeTextMaxSize=label.fontSize;
                var child=label.rectTransform;child.anchorMin=Vector2.zero;child.anchorMax=Vector2.one;
                child.offsetMin=new Vector2(5,2);child.offsetMax=new Vector2(-5,-2);
                LocalizedUiText.BindTree(button.transform);
            }
            Entry(audio.name,()=>Remains.Content.GameLocalization.UiText("ui.controls.audio","Звук",nameof(ControlSettingsPanel)),null);
            Entry("Настройки управления",()=>Remains.Content.GameLocalization.UiText("ui.controls.title","Управление",nameof(ControlSettingsPanel)),open);
            if(graphics!=null)Entry("Настройки графики",GraphicsSettingsPanel.Title,graphics);
            if(language!=null)Entry("Настройки языка",()=>Remains.Content.GameLocalization.UiText("source.ControlSettingsPanel.5bd57038dbadd651","Язык",nameof(ControlSettingsPanel)),language);
        }
    }
}
