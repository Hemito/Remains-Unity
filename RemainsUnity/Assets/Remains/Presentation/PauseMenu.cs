using System;
using Mirror;
using Remains.Content;
using Remains.Gameplay;
using Remains.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace Remains.Presentation
{
    public sealed class PauseMenu
    {
        private readonly CoopSession session;
        private readonly Func<bool> inventory;
        private readonly GameObject root;
        private readonly Text status;
        private readonly Text controls;
        private KeyboardBindings keys=KeyboardBindings.Defaults;
        private readonly Button menuSetting,inventorySetting;
        private readonly Func<bool> otherMenus;
        private string actorVersion;
        public bool IsOpen=>root.activeSelf;
        private readonly Transform layer;
        public RectTransform ManualPauseRect {get;}
        public RectTransform ResumeRect {get;}
        public RectTransform SoundRect {get;}
        public RectTransform MenuSettingRect=>menuSetting.GetComponent<RectTransform>();
        public RectTransform InventorySettingRect=>inventorySetting.GetComponent<RectTransform>();
        public PauseMenu(PauseMenuView view,CoopSession session,Func<bool> inventory,Action settings,Func<bool> otherMenus=null,Action controlSettings=null,Action languageSettings=null,Action graphicsSettings=null)
        {
            this.session=session;this.inventory=inventory;this.otherMenus=otherMenus??(()=>false);
            view.Validate();root=view.Panel;layer=view.transform;status=view.Status;controls=view.Controls;
            menuSetting=view.MenuSetting;inventorySetting=view.InventorySetting;
            ManualPauseRect=view.ManualPause.GetComponent<RectTransform>();ResumeRect=view.Resume.GetComponent<RectTransform>();SoundRect=view.Sound.GetComponent<RectTransform>();
            view.ManualPause.onClick.AddListener(()=>session.Pause.SetManual(true));
            view.Resume.onClick.AddListener(()=>session.Pause.SetManual(false));
            menuSetting.onClick.AddListener(()=>session.Pause.SetSettings(!session.Pause.PauseOnMenu,session.Pause.PauseOnInventory));
            inventorySetting.onClick.AddListener(()=>session.Pause.SetSettings(session.Pause.PauseOnMenu,!session.Pause.PauseOnInventory));
            if(controlSettings!=null) ControlSettingsPanel.AddEntry(view.Sound,controlSettings,languageSettings,graphicsSettings);
            foreach(var button in new[]{view.ManualPause,view.Resume,view.Close,view.MenuSetting,view.InventorySetting})
                LocalizedUiText.BindTree(button.transform);
            view.Close.onClick.AddListener(Toggle);view.Sound.onClick.AddListener(()=>settings());
            root.SetActive(false);session.Changed+=Refresh;session.Pause.Changed+=Refresh;Refresh();
        }
        public void Toggle()
        {
            if(session.LocalActor==null) return;
            root.SetActive(!root.activeSelf);if(root.activeSelf) layer.SetAsLastSibling();PublishIntent();Refresh();
        }
        public void PublishIntent()=>session.Pause.SetIntent(IsOpen || otherMenus(),inventory());
        public void SetBindings(KeyboardBindings value)
        {
            keys=value;
            SetControls(controls,keys);
        }

        public static void SetControls(Text controls,KeyboardBindings keys)
        {
            string Key(PlayerBinding action)=>keys.Label(action);
            string down=Key(PlayerBinding.Down),up=Key(PlayerBinding.Up),jump=Key(PlayerBinding.Jump),
                sprint=Key(PlayerBinding.Sprint),strike=Key(PlayerBinding.Strike),menu=Key(PlayerBinding.Menu);
            controls.resizeTextForBestFit=true;
            controls.resizeTextMinSize=10;
            controls.resizeTextMaxSize=14;
            controls.text=GameLocalization.Ui("source.PauseMenu.10309f4b595c1eb9",Key(PlayerBinding.Left),Key(PlayerBinding.Right),sprint)+
                GameLocalization.Ui("source.PauseMenu.53eca11017d25265",up,down,down,up)+
                GameLocalization.Ui("source.PauseMenu.d7433a4c4029aba9",down,jump)+
                GameLocalization.Ui("source.PauseMenu.16f0bac21e0bb469",jump)+
                GameLocalization.Ui("source.PauseMenu.eade222b283e834a")+
                GameLocalization.Ui("source.PauseMenu.308c1d7da7703825",Key(PlayerBinding.Telekinesis))+
                GameLocalization.Ui("source.PauseMenu.1d295be9a370dc95",Key(PlayerBinding.Interact))+
                GameLocalization.Ui("source.PauseMenu.c8b618633d89eb3d",Key(PlayerBinding.Reload),Key(PlayerBinding.Heal))+
                GameLocalization.Ui("source.PauseMenu.4250496aed1ef60b",Key(PlayerBinding.Grenade),strike,sprint,strike)+
                GameLocalization.Ui("source.PauseMenu.5ceaacafaf414929",Key(PlayerBinding.Inventory))+
                GameLocalization.Ui("source.PauseMenu.0b94c491dcee3bf9",sprint)+
                (keys.KeyFor(PlayerBinding.Menu)==UnityEngine.InputSystem.Key.Escape?GameLocalization.Ui("source.PauseMenu.20310506f222f9d4"):GameLocalization.Ui("source.PauseMenu.3cc5c3039864df99",menu));
        }
        private void Refresh()
        {
            var actor=session.LocalActor;
            string version=actor==null?null:$"{actor.id}:{actor.generation}:{actor.lifecycleSequence}";
            if(version!=actorVersion) {actorVersion=version;root.SetActive(false);}
            status.text=actor!=null && session.Pause.IsPaused(actor.level)?GameLocalization.Ui("source.PauseMenu.ddf92dd0970ec899",keys.Label(PlayerBinding.Menu)):"";
            menuSetting.gameObject.SetActive(NetworkServer.active);inventorySetting.gameObject.SetActive(NetworkServer.active);
            menuSetting.GetComponentInChildren<Text>().text=GameLocalization.Ui("source.PauseMenu.b823dc8f124f4877")+(session.Pause.PauseOnMenu?GameLocalization.Ui("source.PauseMenu.a861092dcf475840"):GameLocalization.Ui("source.PauseMenu.36735a542b8bcfab"));
            inventorySetting.GetComponentInChildren<Text>().text=GameLocalization.Ui("source.PauseMenu.6843e35cb2bc4322")+(session.Pause.PauseOnInventory?GameLocalization.Ui("source.PauseMenu.a861092dcf475840"):GameLocalization.Ui("source.PauseMenu.36735a542b8bcfab"));
        }
    }
}
