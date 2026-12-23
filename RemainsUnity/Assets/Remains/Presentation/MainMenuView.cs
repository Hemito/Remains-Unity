using System;
using UnityEngine;
using UnityEngine.UI;
namespace Remains.Presentation
{
    public sealed class MainMenuView : MonoBehaviour
    {
        [InspectorName("Двор у костра")] public RawImage Background;
        readonly CampAnimation camp = new CampAnimation();
        Material lighting;
        static bool HasGraphics => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;

        void Awake()
        {
            // В лабораторной сцене фон префаба отключён, её светом управляет стенд.
            if (!HasGraphics || !Background || !Background.gameObject.activeSelf) return;
            lighting = camp.CreateMaterial(Background.material);
            Background.material = lighting;
        }

        void Update()
        {
            if (lighting) camp.Advance(lighting,Time.unscaledDeltaTime,true);
        }

        void OnDestroy()
        {
            if (lighting) Destroy(lighting);
        }

        [InspectorName("Панель подключения")] public GameObject Controls;
        [InspectorName("Имя персонажа")] public InputField Character;
        [InspectorName("Библиотека персонажей")] public Button Characters;
        [InspectorName("Адрес сервера")] public InputField Address;
        [InspectorName("Создать сессию")] public Button Host;
        [InspectorName("Сравнение копий перед совместной игрой")] public Button CompareCopies;
        [InspectorName("Сохранённые миры")] public Button Worlds;
        [InspectorName("Комната сбора группы")] public Button Lobby;
        [InspectorName("Подключиться")] public Button Join;
        [InspectorName("Настройки звука")] public Button Settings;
        [InspectorName("Новая игра")] public Button NewGame;
        [InspectorName("Выход")] public Button Exit;
        [InspectorName("Описание мира")] public Text World;
        [InspectorName("Уведомление")] public Text Notice;
        public void Validate()
        {
            if(!Background || !Background.gameObject.activeSelf || Background.raycastTarget ||
                !Background.texture || !Background.material || (HasGraphics && !Background.material.HasProperty("_Power")))
                throw new InvalidOperationException($"Главное меню {name}: проверьте фон двора, его материал и обработку кликов.");
            if(Controls==null || Character==null || Characters==null || Address==null || Host==null || CompareCopies==null || Worlds==null || Lobby==null || Lobby==Join || Join==null || Settings==null ||
                NewGame==null || Exit==null || World==null || Notice==null)
                throw new InvalidOperationException($"Главное меню {name}: отсутствуют ссылки на элементы интерфейса.");
        }
    }
}
