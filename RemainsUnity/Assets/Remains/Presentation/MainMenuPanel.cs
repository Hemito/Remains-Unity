using System;
using UnityEngine;
using UnityEngine.UI;
using Remains.Content;

namespace Remains.Presentation
{
    public sealed class MainMenuPanel
    {
        private readonly MainMenuView view;
        public GameObject Root=>view.gameObject;
        public GameObject Controls=>view.Controls;
        public InputField Character=>view.Character;
        public InputField Address=>view.Address;
        public Button Join=>view.Join;
        public Button Lobby=>view.Lobby;
        public Button Host=>view.Host;
        public Button Worlds=>view.Worlds;
        public Text World=>view.World;
        public Text Notice=>view.Notice;
        public Button Characters=>view.Characters;
        public void SetActionsBusy(bool busy)
        {
            foreach(var button in new[]{view.Host,view.Join,view.Lobby,view.Worlds,view.NewGame,view.Characters,view.CompareCopies}) button.interactable=!busy;
            view.Address.interactable=!busy;
            view.Character.interactable=!busy;
        }
        public static string DescribeWorld(string name,string branch,long revision)=>DescribeWorld(name,branch,revision,null);
        public static string DescribeWorld(string name,string branch,long revision,string snapshot)=>
            WorldCopyLabels.SelectedText(name,branch,revision,snapshot);
        public RectTransform SoundRect=>view.Settings.GetComponent<RectTransform>();
        public MainMenuPanel(Transform parent,Action host,Action join,Action worlds,Action settings,Action newGame,Action characters=null,
            Action compareCopies=null,Action controls=null,Action language=null,Action graphics=null,Action lobby=null)
        {
            var prefab=GameAssets.Load<MainMenuView>("Presentation/MainMenu");
            if(prefab==null) throw new InvalidOperationException("Нет префаба главного меню Presentation/MainMenu.");
            prefab.Validate();view=UnityEngine.Object.Instantiate(prefab,parent,false);
            if(controls!=null) ControlSettingsPanel.AddEntry(view.Settings,controls,language,graphics);
            foreach(var button in new[]{view.Host,view.CompareCopies,view.Worlds,view.Join,view.NewGame,view.Exit,view.Characters})
                LocalizedUiText.BindTree(button.transform);
            view.Lobby.interactable=lobby!=null;
            if(lobby!=null) view.Lobby.onClick.AddListener(()=>lobby());
            view.Host.onClick.AddListener(()=>host());view.Join.onClick.AddListener(()=>join());
            view.Worlds.onClick.AddListener(()=>worlds());view.Settings.onClick.AddListener(()=>settings());
            view.NewGame.onClick.AddListener(()=>newGame());view.Exit.onClick.AddListener(()=>Application.Quit());
            view.Characters.interactable=characters!=null;
            if(characters!=null) view.Characters.onClick.AddListener(()=>characters());
            view.CompareCopies.interactable=compareCopies!=null;
            if(compareCopies!=null) view.CompareCopies.onClick.AddListener(()=>compareCopies());
            foreach(var text in view.GetComponentsInChildren<Text>(true))
                if(text!=view.World && text!=view.Notice)LocalizedUiText.Bind(text);
        }
    }
}

