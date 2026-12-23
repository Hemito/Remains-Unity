using System;
using System.IO;
using Remains.Gameplay;
using Remains.Content;
using Remains.Domain;
using Remains.Presentation;
using UnityEngine.UI;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Remains.Editor
{
    public static class ControlSettingsChecks
    {
        public static void ImportToss()
        {
            WorldCatalogUiAuthoring.RegisterStrings();
            LocalizationOwnAuthoring.Apply("ui.controls.toss");
            LocalizationOwnAuthoring.ValidateCoverage();
            var ui=UnityEditor.Localization.LocalizationEditorSettings.GetStringTableCollection(GameLocalization.UiTable);
            UnityEditor.AssetDatabase.SaveAssetIfDirty(ui.SharedData);
            foreach(var table in ui.StringTables)UnityEditor.AssetDatabase.SaveAssetIfDirty(table);
            Run();
            InventoryItemActionChecks.CheckGuestFlashlight();
        }

        public static void Run()
        {
            GameLocalization.Initialize();
            var defaults=KeyboardBindings.Defaults;
            Require(!defaults.TryAssign(PlayerBinding.Reload,Key.E,out var rejected,out var conflict) &&
                ReferenceEquals(rejected,defaults) && conflict.Contains(KeyboardBindings.ActionName(PlayerBinding.Interact)),"Конфликт не называет существующее действие");
            Require(!defaults.TryAssign(PlayerBinding.Jump,Key.RightShift,out _,out _) &&
                !defaults.TryAssign(PlayerBinding.Heal,Key.Escape,out _,out _),"Не учтены резервные клавиши");
            var changed=Assign(defaults,PlayerBinding.PipSkills,Key.F7);
            changed=Assign(changed,PlayerBinding.PipQuests,Key.F8);
            changed=Assign(changed,PlayerBinding.Interact,Key.K);
            changed=Assign(changed,PlayerBinding.Slot1,Key.F2);
            changed=Assign(changed,PlayerBinding.Left,Key.LeftArrow);
            Require(defaults.KeyFor(PlayerBinding.Careful)==Key.LeftCtrl && !defaults.TryAssign(PlayerBinding.Sprint,Key.LeftCtrl,out _,out _),"Ctrl не защищён от конфликта.");
            changed=Assign(changed,PlayerBinding.Careful,Key.F9);
            changed=Assign(changed,PlayerBinding.Sprint,Key.LeftCtrl);
            changed=Assign(changed,PlayerBinding.Menu,Key.Home);
            changed=Assign(changed,PlayerBinding.Jump,Key.J);
            changed=Assign(changed,PlayerBinding.Dash,Key.LeftAlt);
            changed=Assign(changed,PlayerBinding.TossHeld,Key.F3);
            Require(defaults.KeyFor(PlayerBinding.TossHeld)==Key.None &&
                Assign(changed,PlayerBinding.TossHeld,Key.None).KeyFor(PlayerBinding.TossHeld)==Key.None &&
                !changed.TryAssign(PlayerBinding.TossHeld,Key.F2,out _,out _),"Сброс и конфликт клавиши броска");
            Require(defaults.KeyFor(PlayerBinding.Dash)==Key.None &&
                Assign(changed,PlayerBinding.Dash,Key.None).KeyFor(PlayerBinding.Dash)==Key.None &&
                !changed.TryAssign(PlayerBinding.Dash,Key.J,out _,out _),
                "Рывок должен допускать сброс назначения и проверять конфликты.");
            Require(changed.Label(PlayerBinding.Interact)=="K" && changed.Label(PlayerBinding.Slot1)=="F2" &&
                defaults.Label(PlayerBinding.Interact)=="E" && defaults.Label(PlayerBinding.Slot0)=="0","Неверная подпись или изменение общих стандартных клавиш");

            var path=Path.Combine(Path.GetTempPath(),"Remains-controls-check-"+Guid.NewGuid().ToString("N")+".json");
            try
            {
                var prefs=new InputPreferences(path);int notifications=0;prefs.Changed+=()=>notifications++;
                prefs.Save(changed);
                var reloaded=new InputPreferences(path);
                Require(notifications==1 && reloaded.LoadWarning==null && reloaded.Current.KeyFor(PlayerBinding.Interact)==Key.K &&
                    reloaded.Current.KeyFor(PlayerBinding.Slot1)==Key.F2 &&
                    reloaded.Current.KeyFor(PlayerBinding.Dash)==Key.LeftAlt && reloaded.Current.KeyFor(PlayerBinding.TossHeld)==Key.F3,"Файл не переживает создание нового экземпляра");
                CheckLanguages(reloaded);
                CheckKeyboard(reloaded.Current);
                var toss=new PlayerCommand {tossHeld=true,hasAim=true};
                Require(toss.WantsHeldToss,"Явный бросок заблокирован");
                toss.fire=true;Require(!toss.WantsHeldToss,"ЛКМ одновременно с броском");
                toss.fire=false;toss.sats=true;Require(!toss.WantsHeldToss,"Планирование одновременно с броском");
                toss.sats=false;toss.menu=true;Require(!toss.WantsHeldToss,"Открытие меню одновременно с броском");
                toss.menu=false;toss.hasAim=false;Require(!toss.WantsHeldToss,"Бросок без курсора");
                prefs.Save(defaults);
                Require(notifications==2 && new InputPreferences(path).Current.KeyFor(PlayerBinding.Interact)==Key.E,"Сброс не сохраняется");
                CheckLegacyBindings(path);
                QuickControlChecks.Run();
                File.WriteAllText(path,"{\"Interact\":\"R\"}");
                var invalid=new InputPreferences(path);
                Require(invalid.LoadWarning!=null && invalid.Current.KeyFor(PlayerBinding.Interact)==Key.E &&
                    File.ReadAllText(path)=="{\"Interact\":\"R\"}","Некорректный файл уничтожен или оставил конфликт");
            }
            finally {File.Delete(path);File.Delete(path+".previous");}
            Debug.Log("Управление: PASS — конфликты, профиль и сброс, игровые действия при удержании физической клавиши.");
        }

        private static void CheckLegacyBindings(string path)
        {
            const string legacy="{\"Interact\":\"V\",\"Jump\":\"T\",\"Left\":\"B\",\"Slot1\":\"Y\",\"Dash\":\"LeftAlt\"}";
            File.WriteAllText(path,legacy);
            var prefs=new InputPreferences(path);
            var keys=prefs.Current;
            Require(keys.KeyFor(PlayerBinding.Interact)==Key.V && keys.KeyFor(PlayerBinding.Jump)==Key.T &&
                keys.KeyFor(PlayerBinding.Left)==Key.B && keys.KeyFor(PlayerBinding.Slot1)==Key.Y &&
                keys.KeyFor(PlayerBinding.Dash)==Key.LeftAlt && File.ReadAllText(path)==legacy,
                "Обновление профиля потеряло прежние назначения или перезаписало файл.");
            var sats=keys.KeyFor(PlayerBinding.Sats);
            var teleport=keys.KeyFor(PlayerBinding.Teleport);
            Require(sats==Key.None && teleport!=Key.None && prefs.LoadWarning!=null &&
                prefs.LoadWarning.Contains("T → "+keys.Label(PlayerBinding.Teleport)),"Не показаны новые клавиши.");
            prefs.Save(keys);
            var restored=new InputPreferences(path);
            Require(prefs.LoadWarning==null && restored.LoadWarning==null &&
                restored.Current.KeyFor(PlayerBinding.Sats)==sats && restored.Current.KeyFor(PlayerBinding.Teleport)==teleport,
                "После сохранения переназначение повторилось.");
            File.WriteAllText(path,"{\"Sats\":\"T\",\"Heal\":\"F2\"}");
            prefs=new InputPreferences(path);
            Require(prefs.Current.KeyFor(PlayerBinding.Sats)==Key.None && prefs.Current.KeyFor(PlayerBinding.Teleport)==Key.T &&
                prefs.Current.KeyFor(PlayerBinding.Heal)==Key.F2,"Отключённое назначение заняло клавишу.");
            File.WriteAllText(path,"{\"Sprint\":\"LeftCtrl\",\"Sats\":\"T\"}");
            prefs=new InputPreferences(path);
            Require(prefs.Current.KeyFor(PlayerBinding.Sprint)==Key.LeftCtrl && prefs.Current.KeyFor(PlayerBinding.Careful)!=Key.LeftCtrl &&
                prefs.Current.TryAssign(PlayerBinding.Heal,Key.V,out _,out _),"Потеря назначения Ctrl или блокировка V.");
            File.WriteAllText(path,"{\"Interact\":\"F5\"}");
            var remapped=new InputPreferences(path).Current;
            Require(KeyboardBindings.Defaults.KeyFor(PlayerBinding.Graphics)==Key.F5 &&
                remapped.KeyFor(PlayerBinding.Interact)==Key.F5 && remapped.KeyFor(PlayerBinding.Graphics)==Key.F6,
                "Переключение графики заняло назначенную клавишу старого профиля.");
            Debug.Log("Старое управление: PASS — Ctrl, V/T, занятые B/Y, сохранение, отключение З.П.С.");
        }

        private static void CheckLanguages(InputPreferences prefs)
        {
            // Exercise the runtime tables without writing the user's PlayerPrefs.
            var apply=typeof(GameLocalization).GetMethod("Apply",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
            string original=GameLocalization.CurrentLanguage;
            var failures=new System.Collections.Generic.List<string>();
            try
            {
                foreach(var language in GameLocalization.Languages)
                {
                    apply.Invoke(null,new object[]{language.code});
                    Require(GameLocalization.CurrentLanguage==language.code,"Не применён язык "+language.code);
                    CheckLayout(prefs,failures);
                    CheckKeycaps(failures);
                    CheckPauseHelp(failures);
                }
            }
            finally {apply.Invoke(null,new object[]{original});}
            Require(failures.Count==0,"Обрезан текст управления: "+string.Join(" | ",failures));
            Debug.Log($"Разметка управления PASS: языков {GameLocalization.Languages.Count}, 1280×720, 1024×768, 3440×1440.");
        }

        private static void CheckPauseHelp(System.Collections.Generic.List<string> failures)
        {
            var root=UnityEngine.Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Remains/Resources/Presentation/PauseMenu.prefab"));
            try
            {
                var label=root.GetComponent<PauseMenuView>().Controls;
                label.font=LocalizationFonts.ForLanguage(GameLocalization.CurrentLanguage);
                using var generator=new TextGenerator();
                var remapped=Assign(Assign(KeyboardBindings.Defaults,PlayerBinding.Down,Key.F7),PlayerBinding.Jump,Key.F8);
                foreach(var keys in new[]{KeyboardBindings.Defaults,remapped})
                {
                    PauseMenu.SetControls(label,keys);
                    string drop=GameLocalization.Ui("source.PauseMenu.d7433a4c4029aba9",
                        keys.Label(PlayerBinding.Down),keys.Label(PlayerBinding.Jump));
                    Require(label.text.Contains(drop) && (keys!=remapped || drop.Contains("F7") && drop.Contains("F8")),
                        "Клавиши спуска в меню паузы "+GameLocalization.CurrentLanguage);
                    if(!generator.Populate(label.text,label.GetGenerationSettings(label.rectTransform.rect.size)) ||
                        generator.characterCountVisible<label.text.TrimEnd().Length)
                        failures.Add(GameLocalization.CurrentLanguage+" пауза "+generator.characterCountVisible+"/"+label.text.Length);
                }
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
        }

        private static void CheckKeycaps(System.Collections.Generic.List<string> failures)
        {
            using var generator=new TextGenerator();
            foreach(string name in new[]{"CombatHud","PersonalInventory"})
            {
                var root=UnityEngine.Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/Remains/Resources/Presentation/"+name+".prefab"));
                try
                {
                    var slots=name=="CombatHud"?root.GetComponent<CombatHudView>().Weapons:root.GetComponent<PersonalInventoryView>().Weapons;
                    var labels=slots.Select(b=>b.GetComponentInChildren<Text>(true)).ToArray();
                    var font=LocalizationFonts.ForLanguage(GameLocalization.CurrentLanguage);
                    int i=0;
                    foreach(var key in Enum.GetValues(typeof(Key)).Cast<Key>().Distinct())
                    {
                        if(key<=Key.None || key>=Key.IMESelected)continue;
                        int index=i++%slots.Length;
                        var label=labels[index];
                        label.font=font;
                        ShortcutIconBindings.SetKey(label,key);
                        var rect=label.rectTransform;
                        var slot=(RectTransform)slots[index].transform;
                        var settings=label.GetGenerationSettings(rect.rect.size);
                        generator.Populate(label.text,settings);
                        if(generator.characterCountVisible<label.text.Length || generator.lineCount!=1 ||
                            rect.rect.width-rect.anchoredPosition.x>slot.rect.width)
                            failures.Add(GameLocalization.CurrentLanguage+" "+name+" "+key+" "+label.text);
                    }
                }
                finally {UnityEngine.Object.DestroyImmediate(root);}
            }
        }

        private static void CheckLayout(InputPreferences prefs,System.Collections.Generic.List<string> failures)
        {
            var root=new GameObject("Проверка управления",typeof(RectTransform));
            try
            {
                var camera=root.AddComponent<Camera>();
                camera.enabled=false;camera.orthographic=true;camera.orthographicSize=5;
                int savedZoom=100;
                var zoom=new CameraZoom(camera,savedZoom,p=>savedZoom=p);
                bool fullscreen=true;
                int changes=0;
                var panel=new ControlSettingsPanel(root.transform,new HudElements(LocalizationFonts.ForLanguage(GameLocalization.CurrentLanguage)),
                    prefs,()=>fullscreen,value=>{fullscreen=value;changes++;},zoom);
                panel.Open();
                var buttons=root.GetComponentsInChildren<Button>();
                int slots=0,actions=0,extra=0;
                for(int i=0;i<KeyboardBindings.Count;i++)
                {
                    var action=(PlayerBinding)i;
                    if(!KeyboardBindings.Available(action))
                    {
                        Require(!buttons.Any(b=>b.name==action.ToString()),"Скрытое действие в настройках");
                        continue;
                    }
                    var button=buttons.Single(b=>b.name==action.ToString());
                    var rect=(RectTransform)button.transform;
                    bool shortcut=Enumerable.Range(0,ItemShortcuts.Keys.Count).Any(index=>KeyboardBindings.Shortcut(index)==action);
                    bool additional=action>=PlayerBinding.PipItems;
                    int row=additional?extra++:shortcut?slots++:actions++;
                    Require(rect.anchoredPosition.x==(additional?1075:shortcut?671:267) && rect.anchoredPosition.y==-83-21*row &&
                        rect.sizeDelta.y<=21 && rect.anchoredPosition.y-rect.sizeDelta.y>=-498,"Положение клавиши "+action);
                    var title=rect.parent.GetChild(rect.GetSiblingIndex()-1).GetComponent<Text>();
                    Require(title.text==KeyboardBindings.ActionName(action) && title.GetComponent<LocalizedUiText>()!=null &&
                        button.GetComponentInChildren<Text>().text==prefs.Current.Label(action),"Подпись клавиши "+action);
                }
                Require(slots==ItemShortcuts.Keys.Count,"Число быстрых ячеек");
                var screen=(RectTransform)root.transform;
                foreach(var size in new[]{new Vector2(1280,720),new Vector2(1024,768),new Vector2(3440,1440)})
                {
                    screen.sizeDelta=size/Mathf.Min(size.x/1280,size.y/720);
                    var bounds=RectTransformUtility.CalculateRelativeRectTransformBounds(screen,buttons[0].transform.parent);
                    Require(screen.rect.Contains(bounds.min) && screen.rect.Contains(bounds.max),"Меню выходит за экран "+size);
                }
                using var generator=new TextGenerator();
                var labels=root.GetComponentsInChildren<Text>();
                foreach(var label in labels) CheckText(label);
                var status=labels.Single(t=>t.rectTransform.anchoredPosition.y==-498);
                foreach(PlayerBinding action in Enum.GetValues(typeof(PlayerBinding)))
                {
                    if(!KeyboardBindings.Available(action))continue;
                    var button=buttons.Single(b=>b.name==action.ToString());
                    button.onClick.Invoke();
                    string prompt=action==PlayerBinding.Menu
                        ?GameLocalization.Ui("source.ControlSettingsPanel.5675a25e402f68fc")
                        :GameLocalization.Ui("source.ControlSettingsPanel.18de6d0b1e7a3ee8",KeyboardBindings.ActionName(action));
                    Require(status.text==prompt,"Подсказка при назначении "+action+" / "+GameLocalization.CurrentLanguage);
                    CheckText(status);
                    CheckText(button.GetComponentInChildren<Text>());
                    var target=action==PlayerBinding.Interact?PlayerBinding.Jump:PlayerBinding.Interact;
                    if(!prefs.Current.TryAssign(target,prefs.Current.KeyFor(action),out _,out string error))
                    {
                        LocalizedUiText.Bind(status,()=>error+GameLocalization.Ui("source.ControlSettingsPanel.485ab2ffe6f87969"));
                        CheckText(status);
                    }
                }
                var toggle=buttons.Single(b=>b.name=="Fullscreen");
                var save=buttons.Single(b=>b.name=="Save");
                var caption=toggle.GetComponentInChildren<Text>();
                string modeTitle=GameLocalization.Text("key:keyFull[0]/n[0]","Полноэкранный режим","ControlSettingsChecks");
                Require(caption.text=="[X]  "+modeTitle && (modeTitle=="Полноэкранный режим")==(GameLocalization.CurrentLanguage=="ru"),"Локализация режима экрана");
                toggle.onClick.Invoke();CheckText(caption);
                Require(fullscreen && caption.text=="[  ]  "+modeTitle,"Режим применился до сохранения");
                panel.Cancel();panel.Open();
                Require(changes==0 && caption.text=="[X]  "+modeTitle,"Отмена режима экрана");
                toggle.onClick.Invoke();save.onClick.Invoke();
                Require(!fullscreen && changes==1 && !panel.IsOpen,"Переход в окно");
                panel.Open();fullscreen=true;panel.ReadKeyboard(null);
                Require(caption.text=="[X]  "+modeTitle,"Смена режима через Alt+Enter");
                save.onClick.Invoke();
                Require(changes==1,"Сохранение отменило внешний выбор");
                fullscreen=false;panel.Open();toggle.onClick.Invoke();save.onClick.Invoke();
                Require(fullscreen && changes==2,"Возврат в полноэкранный режим");
                var minus=buttons.Single(b=>b.name=="ZoomOut");
                var plus=buttons.Single(b=>b.name=="ZoomIn");
                var percent=labels.Single(t=>t.name=="ZoomPercent");
                var zoomTitle=GameLocalization.Text("key:keyZoom[0]/n[0]","Масштаб","ControlSettingsChecks");
                var strings=UnityEditor.Localization.LocalizationEditorSettings.GetStringTableCollection(GameLocalization.OriginalTable);
                var localized=strings.StringTables.Single(t=>t.LocaleIdentifier.Code==GameLocalization.CurrentLanguage);
                Require(!string.IsNullOrWhiteSpace(zoomTitle) && zoomTitle==localized.GetEntry("key:keyZoom[0]/n[0]")?.LocalizedValue,
                    "Перевод масштаба "+GameLocalization.CurrentLanguage);
                panel.Open();minus.onClick.Invoke();panel.Cancel();panel.Open();
                Require(percent.text==zoomTitle+"  100%" && camera.orthographicSize==5 && savedZoom==100,"Отмена масштаба");
                foreach(int value in new[]{85,75,60,50,60,75,85,100,115,125})
                {
                    (value>savedZoom?plus:minus).onClick.Invoke();
                    CheckText(percent);
                    Require(percent.text==zoomTitle+"  "+value+"%" && minus.interactable==(value>50) &&
                        plus.interactable==(value<125) && savedZoom!=value && zoom.Percent==savedZoom,"Выбор масштаба "+value);
                    save.onClick.Invoke();
                    Require(!panel.IsOpen && savedZoom==value && Mathf.Approximately(camera.orthographicSize,500f/value),"Применение масштаба");
                    foreach(float aspect in new[]{4f/3,16f/9,3440f/1440,32f/9})
                    {
                        float h=camera.orthographicSize;
                        var pixels=new Rect(0,0,1440*aspect,1440);
                        var look=CameraFollower.LookOffset(pixels.max,pixels,h*aspect,h);
                        var fog=new ExplorationField();
                        var uv=ExplorationView.Viewport(fog.Bounds,fog.Bounds.center+look,h,aspect);
                        // Outside the finite CPU sight radius the mask clamps to its opaque border.
                        if(value>=75 && aspect<=3440f/1440)
                            Require(uv.xMin>=0 && uv.xMax<=1 && uv.yMin>=0 && uv.yMax<=1,"Край тумана при осмотре "+aspect);
                        Require(uv.Contains(Vector2.one*.5f) && Mathf.Approximately(uv.width*fog.Bounds.width,h*aspect*2) &&
                            Mathf.Approximately(uv.height*fog.Bounds.height,h*2),"Искажён обзор "+aspect+" при "+value);
                    }
                    panel.Open();
                }
                buttons.Single(b=>b.name=="Reset").onClick.Invoke();
                Require(percent.text.EndsWith("60%") && savedZoom==125,"Сброс масштаба без сохранения");
                panel.Cancel();
                camera.orthographicSize=5;
                var loaded=new CameraZoom(camera,savedZoom,_=>throw new InvalidOperationException("Запись при загрузке"));
                Require(loaded.Percent==125 && camera.orthographicSize==4,"Загрузка масштаба");
                camera.orthographicSize=5;
                var cycle=new CameraZoom(camera,savedZoom,p=>savedZoom=p);
                foreach(int value in new[]{50,60,75,85,100,115,125})
                {
                    cycle.Cycle();
                    Require(cycle.Percent==value && savedZoom==value && Mathf.Approximately(camera.orthographicSize,500f/value),
                        "Цикл масштабов "+value);
                }
                camera.orthographicSize=5;
                int migrated=0;
                var legacyZoom=new CameraZoom(camera,40,p=>migrated=p);
                Require(migrated==50 && legacyZoom.Percent==50 && camera.orthographicSize==10,
                    "Старые 40% не заменены на 50%");
                camera.orthographicSize=5;
                var restoredZoom=new CameraZoom(camera,migrated,_=>throw new InvalidOperationException("Повторная миграция масштаба"));
                Require(restoredZoom.Percent==50 && CameraZoom.Shift(50,-1)==50,"Нижняя граница масштаба");
                void CheckText(Text label)
                {
                    if(string.IsNullOrEmpty(label.text)) return;
                    var settings=label.GetGenerationSettings(label.rectTransform.rect.size);
                    generator.Populate(label.text,settings);
                    if(generator.characterCountVisible<label.text.TrimEnd().Length)
                        failures.Add(GameLocalization.CurrentLanguage+" "+label.text+" ("+generator.characterCountVisible+"/"+label.text.Length+")");
                }
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
        }

        private static KeyboardBindings Assign(KeyboardBindings previous,PlayerBinding action,Key key)
        {
            if(!previous.TryAssign(action,key,out var next,out var error)) throw new InvalidOperationException(error);
            return next;
        }
        private static void CheckKeyboard(KeyboardBindings bindings)
        {
            var previous=InputSystem.settings.updateMode;
            var keyboard=InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.settings.updateMode=InputSettings.UpdateMode.ProcessEventsManually;
                InputSystem.Update();
                bindings.Read(keyboard);
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.LeftArrow,Key.LeftCtrl,Key.K,Key.F2,Key.J,Key.Home,Key.LeftAlt,Key.F3));
                InputSystem.Update();
                // Editor input updates maintain held state. Play Mode is required
                // for Unity's wasPressedThisFrame edge tracking.
                var command=bindings.Read(keyboard);
                Require(bindings.Held(keyboard,PlayerBinding.TossHeld) && !KeyboardBindings.Defaults.Held(keyboard,PlayerBinding.TossHeld) && command.movement==Vector2.left && command.sprint && command.shortcutWholeStack && command.throwWholeStack &&
                    command.revive && command.jumpHeld && bindings.Held(keyboard,PlayerBinding.Menu) &&
                    bindings.Held(keyboard,PlayerBinding.Slot1) && bindings.Held(keyboard,PlayerBinding.Dash) &&
                    !KeyboardBindings.Defaults.Held(keyboard,PlayerBinding.Dash),"Физические клавиши не дошли до PlayerCommand");
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.A,Key.RightShift,Key.E,Key.Digit1,Key.Space,Key.Escape));
                InputSystem.Update();
                command=bindings.Read(keyboard);
                Require(command.movement==Vector2.zero && !command.sprint && !command.revive && !command.jumpHeld &&
                    !bindings.Held(keyboard,PlayerBinding.Slot1) && bindings.Held(keyboard,PlayerBinding.Menu),
                    "Прежние клавиши остались активны или исчез безопасный Esc");
            }
            finally {InputSystem.RemoveDevice(keyboard);InputSystem.settings.updateMode=previous;}
        }
        private static void Require(bool value,string reason) {if(!value) throw new InvalidOperationException("Управление: "+reason);}
    }
}
