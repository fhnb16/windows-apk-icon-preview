# APK Icons

Показывает в Проводнике Windows настоящие значки приложений для файлов `.apk`.

## Сборка

Нужна Visual Studio 2022 или .NET SDK 6+:

    dotnet build ApkIcons.sln -c Release

Результат: `ApkIcons\bin\Release\net48\ApkIcons.exe`. Для работы нужен только .NET Framework 4.8 (в Windows 10 1903+ и Windows 11 он уже есть).

## Использование

- Запустить `ApkIcons.exe` и нажать «Включить». Права администратора не нужны.
- Без окна: `ApkIcons.exe /install` и `ApkIcons.exe /uninstall`.
- Двойной щелчок по `.apk` открывает окно с крупным значком, названием, пакетом и версией.

Программа копирует себя в `%LOCALAPPDATA%\ApkIcons`, исходный exe после включения можно удалить.

## Релизы

Каждый пуш в `master`, меняющий код, собирает exe и публикует его в Releases с новым тегом: `v1.0.0`, `v1.0.1` и так далее. Чтобы поднять минорную или мажорную версию, запустите workflow **Release** вручную на вкладке Actions и выберите `minor` или `major`.

## Устройство

| Файл | Что делает |
| --- | --- |
| `ShellExtensions.cs` | COM-классы для Проводника: эскизы (`IThumbnailProvider`) и мелкие значки (`IExtractIconW`) |
| `Installer.cs` | Регистрация в `HKEY_CURRENT_USER` и её отмена |
| `ApkFile.cs`, `BinaryXml.cs`, `ResourceTable.cs` | Чтение манифеста и `resources.arsc` |
| `IconRenderer.cs`, `Gradients.cs`, `PathData.cs`, `ImageDecoder.cs` | Отрисовка PNG, WebP, адаптивных и векторных значков |
