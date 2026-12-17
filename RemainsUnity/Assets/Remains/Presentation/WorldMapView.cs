using System;
using UnityEngine;
using UnityEngine.UI;
using Remains.Content;

namespace Remains.Presentation
{
    public sealed class WorldMapView : MonoBehaviour
    {
        [InspectorName("Карта оригинала")] public Image Map;
        [InspectorName("Основной завод на карте")] public Button Factory;
        [InspectorName("Канализация")] public Button Sewer;
        [InspectorName("Стойло")] public Button Stable;
        [InspectorName("Подпись номера завода")] public Text NumberLabel;
        [InspectorName("Описание места")] public Text Description;
        [InspectorName("Номер завода")] public InputField Index;
        [InspectorName("Номер меньше")] public Button Previous;
        [InspectorName("Номер больше")] public Button Next;
        [InspectorName("Отправиться")] public Button Travel;
        [InspectorName("Закрыть")] public Button Close;
        [InspectorName("Посещённые заводы")] public Text VisitedLabel;
        [InspectorName("Кнопки посещённых заводов")] public Button[] Visited;
        [InspectorName("Предыдущая страница заводов")] public Button Earlier;
        [InspectorName("Следующая страница заводов")] public Button Later;
        public void Validate()
        {
            if(VisitedLabel==null || Earlier==null || Later==null || Visited==null || Visited.Length==0 ||
                Array.Exists(Visited,b=>b==null || b.GetComponentInChildren<Text>(true)==null))
                throw new InvalidOperationException("Карта мира: не подключены кнопки посещённых заводов.");
            if(Map==null || Map.sprite==null || Factory==null || Sewer==null || Stable==null || NumberLabel==null || Description==null || Index==null || Previous==null || Next==null || Travel==null || Close==null)
                throw new InvalidOperationException("Карта мира: отсутствуют изображения или ссылки интерфейса.");
        }
        public static WorldMapView Create(Transform parent)
        {
            var prefab=GameAssets.Load<WorldMapView>("Presentation/WorldMap");
            if(prefab==null) throw new InvalidOperationException("Не найден сохранённый префаб Presentation/WorldMap.");
            prefab.Validate();return Instantiate(prefab,parent,false);
        }
    }
}
