# Сторонние материалы Remains: Unity

Срез для проверки 25 декабря 2026 года. Пути ниже даны относительно `RemainsUnity/Assets/`, кроме явно указанных файлов репозитория. При совпадении нескольких строк действует более конкретная. Файлы Unity с расширением `.meta` относятся к соответствующим ресурсам.

## Игровые материалы

| Путь | Содержимое и источник | Автор и основание |
| --- | --- | --- |
| `Remains/Art/CampaignFall/{Escape,Ship,Rescue,Descent}.mp4`, `Ending.png`, `Defeat.png` | Финал Remains 1.04, сцена lp_fall. Кадры 876, 946, 947, 951 и 955 из pfeUI.swf. Видео без звуковой дорожки, экспорт и затемнения выполнены для Unity. | Оригинал Empalu и авторы Remains, монтаж для Unity в проекте Hemito. Основание для оригинала указано ниже. |
| `Remains/Art/CampaignFall/music_{fall_1,fall_2,end}.mp3` | Три отдельные записи из DLC/Music оригинала, совпадают побайтно. | Авторы отдельных записей и отдельные музыкальные лицензии не установлены. Согласование в составе оригинала через команду Remains. |
| `Remains/Resources/Original/Audio/Music/*.mp3` | 32 записи из Music и DLC/Music оригинала, включая boss_1–boss_6. В Unity factory, hub, menu и raider-combat соответствуют music_plant_1, music_base, mainmenu и combat_1. Остальные имена совпадают. | Сверены байты всех 32 файлов. Авторы отдельных записей и отдельные музыкальные лицензии не установлены. Согласование в составе оригинала через команду Remains. |
| `Remains/Resources/Original/Pony/rig-motion.asset` | 93 кадра преобразований из [RikkyTikkyTavy/foe-remains-godot](https://gitlab.com/RikkyTikkyTavy/foe-remains-godot) на ревизии `0a04b34314352d52951590c09674f2c28b15008c`. | Авторы Godot-порта разрешили публичное использование данных в личной переписке по подтверждению Hemito от 2 ноября 2026 года. Общая лицензия порта не заявляется. Исходная анимация Remains принадлежит её авторам. |
| `Remains/Resources/Presentation/WeaponArt/`, `ContainerModels/` | Атласы оружия, модели и изображения контейнеров, варианты для новой графики. | Hemito, в том числе с использованием ИИ, на основе оригинала. Подтверждение Hemito от 25 декабря 2026 года. |
| `Remains/Resources/Presentation/StoreKit/` | Окружение, тайлы, вывески и утверждённые на стенде варианты. | Графика проекта Hemito, в том числе с использованием ИИ. По подтверждению Hemito от 25 декабря 2026 года сторонних наборов нет. |
| `Remains/Resources/Original/`, `Remains/Rooms/`, `Remains/ImportedContent/`, `Remains/Resources/Imported/`, `Remains/Art/Empalu/`, `StreamingAssets/VectorArt/` | Изображения, анимации, звуки, геометрия, помещения и производные экспорты Remains 1.04. | Empalu и авторы Remains. Преобразование форматов и интеграция выполнены проектом Hemito. |
| Остальные `Remains/Art/`, `Remains/Resources/`, `Remains/Localization/`, `Remains/FactoryLoot/`, `Remains/Prefabs/`, `Remains/RoomDrafts/`, `Remains/Samples/`, `Remains/Scenes/` и `MenuLightLab/` | Персонажи, предметы, интерфейс, иллюстрации, данные и тексты, освещение, сцены и сборка ресурсов. | Оригинальные материалы Remains и собственная работа проекта Hemito, включая графику с использованием ИИ. Об авторстве новой графики сообщил Hemito 25 декабря 2026 года. Авторы отдельных исходных ресурсов сверх указанных здесь неизвестны. |
| Шрифты интерфейса | Встроенный LegacyRuntime Unity и доступные системные шрифты для японского и китайского. Отдельных файлов TTF, OTF, TTC и WOFF в игровых ресурсах нет. | Встроенный шрифт поставляется в составе Unity. Системные шрифты берутся с компьютера игрока и отдельно не распространяются. |

По сообщению Hemito, разрешение Empalu распространяется на материалы оригинальной игры в составе проекта. В инструкции от 25 декабря 2026 года команда Remains указала, что согласование с Empalu ведёт сама. Совпадение байтов устанавливает происхождение записи. Оно не подтверждает отдельные права на музыку, распространение материалов вне игры или права других авторов.

## Библиотеки и инструменты

| Путь | Автор и условия |
| --- | --- |
| `Mirror/`, `Mirror/Transports/KCP/kcp2k/` | Mirror 96.11.3 и kcp2k. Авторы и условия MIT приведены в `Mirror/LICENSE` и `Mirror/Transports/KCP/kcp2k/LICENSE.txt`. |
| `Mirror/Plugins/Mono.Cecil/` | Редакторские библиотеки Mono.CecilX, условия авторов в `License.txt` в той же папке. |
| `StreamingAssets/Licenses/Newtonsoft-Third-Party-Notices.md` | Уведомления Newtonsoft.Json и включённых компонентов. |
| `AddressableAssetsData/`, `Settings/`, `Resources/`, `Scenes/`, `ScriptTemplates/`, пакеты из `RemainsUnity/Packages/packages-lock.json` | Настройки, сцены, шаблоны и инструменты Unity и проекта. Для пакетов применяются лицензии их авторов в соответствующих пакетах. |

В поставку не входят примеры Mirror, Edgegap, Telepathy, SimpleWeb и Encryption с BouncyCastle. В рабочем архиве зависимостей сохранены исходные лицензии, включая уведомления о шрифтах и примерах. Для собственного кода см. [LICENSING.md](LICENSING.md) и [дополнительные разрешения](ADDITIONAL_PERMISSIONS.md). Эти условия не заменяют лицензии других авторов.
