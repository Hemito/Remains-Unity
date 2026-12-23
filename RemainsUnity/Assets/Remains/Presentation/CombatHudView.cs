using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
namespace Remains.Presentation
{
    public sealed class CombatHudView : MonoBehaviour
    {
        [InspectorName("Панель состояния")] public GameObject Vitals;
        [InspectorName("Панель оружия")] public GameObject Loadout;
        [InspectorName("Имя / состояние")] public Text CharacterName;
        [InspectorName("Текст здоровья")] public Text HealthText;
        [InspectorName("Текст маны")] public Text ManaText;
        [InspectorName("Боезапас")] public Text Ammunition;
        [InspectorName("Выбранная вещь и боезапас")] public SelectedItemHudView SelectedItem;
        [InspectorName("Запас гранат")] public Text Grenades;
        [InspectorName("Иконка гранаты")] public Image GrenadeIcon;
        [InspectorName("Шкала здоровья")] public Image Health;
        [InspectorName("Ожидаемое восстановление здоровья")] public Image PendingHealing;
        [InspectorName("Шкала маны")] public Image Mana;
        [InspectorName("Быстрые клавиши предметов")] public Button[] Weapons;
        [InspectorName("Иконки быстрых клавиш")] public Image[] WeaponIcons;
        [InspectorName("Оружие старых данных: первые четыре клавиши (диагностика)")] public string[] WeaponIds;
        [InspectorName("Кадры предупреждения здоровья")] public Sprite[] HealthWarningFrames;
        [InspectorName("Рамка здоровья босса")] public RawImage BossFrame;
        [InspectorName("Здоровье босса")] public RawImage BossFill;
        public void Validate()
        {
            ShortcutIconBindings.Validate(Weapons,WeaponIcons);
            if(!BossFrame || !BossFill || !BossFrame.texture || !BossFill.texture ||
                BossFill.raycastTarget || BossFrame.raycastTarget || BossFill.transform.parent!=BossFrame.transform.parent ||
                BossFill.transform.GetSiblingIndex()>=BossFrame.transform.GetSiblingIndex() ||
                BossFill.rectTransform.pivot!=new Vector2(.5f,.5f) ||
                BossFill.rectTransform.sizeDelta!=new Vector2(400,12) || BossFrame.rectTransform.sizeDelta!=new Vector2(401,13))
                throw new InvalidOperationException("HUD: проверьте рамку и центрированную шкалу здоровья босса.");
            if(Vitals==null || Loadout==null || CharacterName==null || HealthText==null || ManaText==null || Ammunition==null ||
                Grenades==null || GrenadeIcon==null || GrenadeIcon.sprite==null || Health==null || Health.sprite==null || Mana==null || Mana.sprite==null || Weapons==null || WeaponIds==null || Weapons.Length!=Remains.Domain.ItemShortcuts.Keys.Count || WeaponIds.Length!=4)
                throw new InvalidOperationException("HUD: отсутствуют ссылки или не совпадают кнопки и ID оружия.");
            var ids=new HashSet<string>();
            for(int i=0;i<Weapons.Length;i++) if(Weapons[i]==null || !ids.Add(Weapons[i].name))
                throw new InvalidOperationException("HUD: неверная кнопка/ID оружия, позиция "+i);
            if(Array.Exists(WeaponIds,string.IsNullOrWhiteSpace)) throw new InvalidOperationException("HUD: не заполнены старые диагностические определения оружия.");
            if(PendingHealing==null || PendingHealing.sprite!=Health.sprite || PendingHealing.raycastTarget ||
                PendingHealing.transform.parent!=Health.transform.parent ||
                PendingHealing.transform.GetSiblingIndex()>=Health.transform.GetSiblingIndex() ||
                PendingHealing.color.a<=0 || PendingHealing.color.a>=1)
                throw new InvalidOperationException("HUD: проверьте полупрозрачную шкалу лечения под текущим здоровьем.");
            if(HealthWarningFrames==null || HealthWarningFrames.Length==0 || Array.Exists(HealthWarningFrames,frame=>frame==null))
                throw new InvalidOperationException("HUD: отсутствуют кадры предупреждения здоровья.");
            if(SelectedItem==null) throw new InvalidOperationException("HUD: отсутствует сохранённый блок выбранной вещи.");
            SelectedItem.Validate();
            if(SelectedItem.Counter!=Ammunition || !SelectedItem.transform.IsChildOf(Loadout.transform))
                throw new InvalidOperationException("HUD: Counter выбранной вещи должен быть прежним Ammunition внутри Loadout; проверьте сохранённые ссылки и границы панели.");
        }
    }
}
