using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Remains.Content;
namespace Remains.Presentation
{
    public sealed class WorldPickerView : MonoBehaviour
    {
        [InspectorName("Выбор копии мира")] public Button[] Choices;
        [InspectorName("Управление миром")] public Button[] Manage;
        [InspectorName("Пустой список")] public Text Empty;
        [InspectorName("Предупреждения списка")] public Text Warning;
        [InspectorName("Номер страницы")] public Text Page;
        [InspectorName("Предыдущая страница")] public Button Previous;
        [InspectorName("Следующая страница")] public Button Next;
        [InspectorName("Закрыть")] public Button Close;
        [InspectorName("Обновить каталог")] public Button Refresh;
        public void ShowChoice(int row,string worldName,string branchId,long revision,string relation,bool selected)
            =>ShowChoice(row,worldName,WorldLobbyView.IdentityLabel(branchId,new[]{branchId}),Remains.Content.GameLocalization.UiText("source.WorldPickerView.db4dbb4b9f6aabbd", "нет данных", "RemainsUnity/Assets/Remains/Presentation/WorldPickerView.cs"),revision,relation,selected);
        public void ShowChoice(int row,string worldName,string branchLabel,string snapshotLabel,long revision,string relation,bool selected)
        {
            var text=Choices[row].GetComponentInChildren<Text>();
            text.supportRichText=false;
            text.text=WorldCopyLabels.ChoiceText(worldName,branchLabel,snapshotLabel,revision,relation,selected);
            OriginalButtonStyle.SetSelected(Choices[row],selected);
        }
        public void Validate()
        {
            if(Choices==null || Manage==null || Choices.Length==0 || Choices.Length!=Manage.Length || Empty==null || Warning==null || Page==null || Previous==null || Next==null || Close==null || Refresh==null)
                throw new InvalidOperationException($"Список миров {name}: не заполнены ссылки или размеры строк различаются.");
            var unique=new HashSet<Button>();
            foreach(var group in new[]{Choices,Manage,new[]{Previous,Next,Close,Refresh}})
                foreach(var button in group)
                    if(button==null || !unique.Add(button) || !button.transform.IsChildOf(transform) || button.GetComponentInChildren<Text>(true)==null)
                        throw new InvalidOperationException($"Список миров {name}: неверные или повторные ссылки кнопок.");
        }
        public static WorldPickerView Create(Transform parent)
        {
            var prefab=GameAssets.Load<WorldPickerView>("Presentation/WorldPicker");
            if(prefab==null) throw new InvalidOperationException("Нет префаба Presentation/WorldPicker.");
            prefab.Validate();return Instantiate(prefab,parent,false);
        }
    }
}
