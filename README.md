# Remains: Unity

**[Скачать игру для Windows x64 (ZIP)](https://github.com/Hemito/Remains-Unity/releases/download/test-2026-12-19/Remains-Unity-2026-12-19-windows.zip)** · Тестовая сборка от 19 декабря 2026 года · [Все выпуски](https://github.com/Hemito/Remains-Unity/releases)

Распакуйте архив целиком в новую папку и запустите `Remains.exe`. Для совместной игры всем участникам нужна одна версия.

**Русский** · [English](README.en.md)

[![Участие](https://img.shields.io/badge/Участие-5865F2?style=for-the-badge)](CONTRIBUTING.md)
[![Статус](https://img.shields.io/badge/Статус-Experimental-orange?style=for-the-badge)](PROJECT_STATUS.md)
[![Issues](https://img.shields.io/badge/Issues-Сообщить_об_ошибке-238636?style=for-the-badge)](https://github.com/Hemito/Remains-Unity/issues/new/choose)
[![Pull Requests](https://img.shields.io/badge/Pull_Requests-Предложить_изменения-8957E5?style=for-the-badge)](https://github.com/Hemito/Remains-Unity/pulls)

Экспериментальный независимый фанатский remake игры **Remains** автора **Empalu**
на Unity с сетевым кооперативом. Это не официальный продукт оригинальной команды.
Авторство оригинальных графики, звуков и контента не приписывается Hemito.

Проект незавершён: это рабочий эксперимент, а не полный перенос оригинала или
стабильный релиз. Multiplayer работает на Mirror/KCP; отдельные кооперативные
сценарии проверены двумя процессами на одном ПК. LAN на двух физических ПК,
четыре игрока и большие сеансы пока не объявляются проверенными.

## Исходники и сборка

[Инструкция для сборки и проверки Windows Release](RemainsUnity/Tests/ReviewBuild.md).
Для проверки локализации нужны .NET 8 SDK и каталог Tools/LocalizationSourceScan.
Для проверочных сценариев установите PowerShell 7. У исходников протокол 210,
у ZIP от 19 декабря протокол 161. Для совместной игры используйте одинаковые сборки.

Нужны Windows и **Unity 6000.0.39f1** с поддержкой Windows Build.
Открывайте каталог **RemainsUnity**. Mirror **96.11.3** включён в Assets с
лицензиями; Unity Packages закреплены в manifest.json и packages-lock.json.
Сохраняйте файлы `.meta` и версии зависимостей.

Для скачивания исходников нужен Git LFS:

```powershell
git lfs install
git clone https://github.com/Hemito/Remains-Unity.git
cd Remains-Unity
git lfs pull
```

Вместо текстового LFS-указателя Unity должен получить полный игровой ресурс.
После импорта проекта собирайте платформу Windows x86-64 с единственной
стартовой сценой `Assets/Remains/Scenes/Remains.unity`, включённой в Build Settings.

Для фоновой сборки уже подготовленных ресурсов можно вызвать существующий метод:

```powershell
& '<путь к Unity.exe>' -batchmode -quit -projectPath './RemainsUnity' -executeMethod Remains.Editor.ActorProjectedShadowChecks.BuildVerifiedPlayer -logFile './build.log'
```

Результат — `RemainsUnity/Builds/Windows/Remains.exe` с полным каталогом сборки.
Готовому игроку Git LFS не нужен. Эта поставка позволяет собрать существующую игру;
часть Editor-команд переэкспорта и расширенных проверок требует исходных материалов,
которые не распространяются вместе с игровым проектом. Для обычной сборки их не запускают.
Локальные входы двух команд переимпорта задаются по [инструкции авторинга](AUTHORING_INPUTS.md).

Для локального подключения клиент использует `127.0.0.1`; для LAN — IP компьютера
хоста. Транспорт KCP, обычный порт UDP 7777. Участникам нужны совместимые сборки.

## Режим хоста

В Release-сборке (так собраны выпуски на GitHub) у хоста один мир: сервер и локальный игрок хоста работают с одним графом
состояния, свои тики хост себе не отправляет. В Development-сборке, в том числе собранной командой выше, и в Editor по
умолчанию включена проверочная «самоотправка»: хост разбирает собственные тики как клиент. Параметр запуска
`--host-self-ticks on|off` выбирает режим явно. Выбранный режим пишется в журнал при запуске хоста.

## Редактор комнат

Редактор комнат и карт работает в браузере: <https://hemito.github.io/Remains-Unity/>. Файлы хранятся у вас, сервер не
нужен. Исходники — `Tools/RoomEditor`, сборка и проверки — `python Tools/RoomEditor/build.py`.

## Участие

Сообщество может предлагать Issues и Pull Requests:
[CONTRIBUTING.md](CONTRIBUTING.md). Состояние игры: [PROJECT_STATUS.md](PROJECT_STATUS.md).

## Лицензирование

Собственный код — **PolyForm Noncommercial 1.0.0** с отдельными разрешениями на
добровольные пожертвования, монетизированные видео/стримы и бесплатные зеркала.
Область и стандартные исключения: [LICENSING.md](LICENSING.md).
Дополнительные права: [ADDITIONAL_PERMISSIONS.md](ADDITIONAL_PERMISSIONS.md).
Это модель доступных исходников с ограничениями, не лицензия OSI open source.

Лицензия кода не покрывает оригинальные и другие сторонние ресурсы. Их собственные
условия и права сохраняются: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
