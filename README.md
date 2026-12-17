# MMCSS Tweaker

**Русский** · [English](README.en.md) &nbsp; | &nbsp; [Руководство](docs/guide.md) · [Сборка](#сборка) · [Лицензия](LICENSE)

MMCSS Tweaker — редактор параметров планировщика мультимедиа Windows (MMCSS), аудиозадач и сетевого адаптера. Программа определяет тип драйвера, показывает ожидаемые приоритеты потоков и сохраняет резервную копию перед записью.

**Windows 11 · x64 и ARM64.** Для изменения настроек нужны права администратора. Если .NET Desktop Runtime 10 не установлен, выберите **Standalone** для своей архитектуры.

![Раздел «Система» с примером параметров для NDIS](docs/images/system-ru.png)

## Начало работы

Standalone включает .NET и WPF. Первый запуск занимает больше времени из-за распаковки в локальный кэш.

1. В разделе **Резервные копии** нажмите **Создать копию**. Запомните имя файла.
2. Проверьте тип драйвера над полями. Выберите **Авто-оптимизация** или измените отдельные параметры вручную.
3. Проверьте [действия профиля](docs/guide.md#profiles), нажмите **Применить** и перезагрузите Windows.
4. Если результат не устраивает, [восстановите свою копию](docs/guide.md#restore).

## Документация

[Параметры редактора](docs/guide.md#editor) · [NDIS и NetAdapterCx](docs/guide.md#network) · [Командная строка](docs/guide.md#cli)

## Сборка

Установите .NET 10 SDK и PowerShell 7. Откройте PowerShell в корне проекта и выполните обе команды.

```powershell
./scripts/build.ps1
./scripts/publish.ps1
```

Первая команда собирает решение, выполняет тесты xUnit и проверяет интерфейс WPF на тестовых данных. Вторая создаёт четыре EXE и `SHA256SUMS.txt` в `artifacts/release`. Для одной архитектуры укажите `-Runtime win-x64` или `-Runtime win-arm64` при публикации.

## Разработчики

- **arsenza** · [GitHub](https://github.com/arsenzaaa) · [Telegram](https://t.me/arsenzaa)
- **Seniro** · [GitHub](https://github.com/Seniroad)

[GNU GPL v3](LICENSE)
