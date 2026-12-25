<!-- SiaGlobe · Документ ИИ · MANIFEST-DOC-AI · описывает: SiaTaskRun — локальный планировщик дел, скриптов и голосовых напоминаний · дата: 2026-12-25 -->

# SiaTaskRun

🏠 **Все программы экосистемы SiaGlobe:** [github.com/SiaGlobe-dev](https://github.com/SiaGlobe-dev)
· 🌐 **Сайт:** [siaplc.ru](https://siaplc.ru)
· 📦 **Релизы:** [SiaTaskRun / Releases](https://github.com/SiaGlobe-dev/SiaTaskRun/releases)

**Локальный планировщик дел, расписаний, команд и голосовых напоминаний для Windows.** Программа работает на одном ПК, не требует учётной записи и не отправляет расписание в облако. Интерфейс — C# / Avalonia, RU / EN / ZH, темы LUMA-1, VECTRA-9 и KIBER-7.

![SiaTaskRun — главное окно](showcase/screenshot.png)

## Что умеет

- **Расписания и триггеры:** каждый день, по выбранным дням недели, диапазон дат с несколькими часами, при включении ПК или только по кнопке. У каждого дела свой список запусков; его можно включать и приостанавливать.
- **Повторы:** интервал в секундах, минутах или часах и ограниченное число повторов; `0` — без повторов. При первом срабатывании и при повторах используется один и тот же текст озвучки.
- **Действия дела:** ссылка, файл, ярлык, команда Windows или Python-скрипт. Удобные обёртки `scripts\balance.py` и `scripts\balance_polza.py` показывают баланс API и умеют продиктовать его голосом.
- **Уведомления и голос Silero:** настраиваемые текст и время плашки, масштаб, ширина и громкость; громкость `0%` отключает озвучку. Плашка не крадёт фокус у текущего окна.
- **Стандартная оболочка SiaGlobe:** темы LUMA-1, VECTRA-9 и KIBER-7, три языка интерфейса, немодальные настройки, редактор дела на `Slider.aged`, работа в трее и запуск в одном экземпляре.
- **Локальное управление:** HTTP API на `127.0.0.1:48899` и именованный канал `\\.\pipe\sia.taskrun` для запуска, остановки и просмотра дел; журнал с фильтрами доступен прямо в окне.

## Скачать и запустить

1. Откройте [последний релиз](https://github.com/SiaGlobe-dev/SiaTaskRun/releases/latest) и скачайте `SiaTaskRun-<версия>-release_*.zip` (рядом лежит `SHA256SUMS.txt`).
2. Распакуйте архив в отдельную папку. Нужны Windows x64 и [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).
3. Запустите `SiaTaskRun.exe`. Настройки и список дел хранятся рядом с программой в `config.json` и `tasks.json`; эти файлы создаются при первом запуске и в репозиторий не входят.

ZIP программы компактный — около **12 МБ**. В нём нет интерпретатора Python, Torch, моделей Silero и сгенерированного кэша. Всё тяжёлое вынесено в отдельные комплекты:

| Комплект | Где взять | Что внутри |
|---|---|---|
| Python runtime для голоса | [GitHub Release `runtime-python-3.14.5`](https://github.com/SiaGlobe-dev/SiaTaskRun/releases/tag/runtime-python-3.14.5) · запасной склад `siaplc.ru/kits` | Python 3.14.5, Torch 2.12.1+cpu, NumPy 2.4.6, silero-tts. Четыре части по 48 МиБ (последняя меньше), всего 161 594 025 байт. |
| Голосовая модель `v5_6_ru` | `https://siaplc.ru/kits/silero/v5_6_ru/manifest.json` | `latest_silero_models.yml` и `silero_models/v5_6_ru_ru.pt` (~140,8 МБ). Модель сторонняя, распространяется отдельно от программы. |

**Первый запуск сам устанавливает голосовой runtime.** [runtime-python.lock.json](runtime-python.lock.json) закрепляет имя, размер и SHA-256 каждой части и адреса. Основной источник — GitHub Release, запасной — `siaplc.ru/kits`. `Services/VoiceRuntimeStore.cs` скачивает части в `.voice-runtime.partial`, пишет ход в журнал, докачивает неоконченную часть по `Range`, сверяет размер и SHA-256 каждой части, склеивает архив, безопасно распаковывает и только после этого атомарно устанавливает папку `python` рядом с EXE. Повреждённая часть удаляется и скачивается заново. Затем `Services/SileroModelStore.cs` так же по manifest загружает модель голоса в `voice\Models`. Готовая установка переиспользуется при следующих запусках.

## Скрипты баланса

- `scripts\balance.py` — запрос баланса DeepSeek и курса ЦБ; ключ берётся из `--key`, файла `deepseek.key` в `_private` рядом с программой, рядом со скриптом/EXE или из переменной `DEEPSEEK_API_KEY`.
- `scripts\balance_polza.py` — баланс Polza.ai; ключ берётся из `--key`, файла `polza.key` рядом со скриптом/EXE или из переменной `POLZA_API_KEY`.
- `scripts\ru_num.py` — русские числа словами, чтобы Silero правильно произносила суммы.

Ключи, `_private`, журналы и локальные настройки **никогда не коммитятся**. Подробности — в [scripts/README-BALANCE-DEEPSEEK.md](scripts/README-BALANCE-DEEPSEEK.md).

## Состав репозитория

```text
SiaTaskRun.csproj          основной проект и параметры публикации
App.axaml, Program.cs      запуск приложения, темы и глобальные ресурсы
Controls, Views, ViewModels, Models, Services
                           интерфейс, планировщик, API, IPC, загрузчики runtime и модели
scripts/                   balance.py, balance_polza.py, ru_num.py
Kits/SiaSileroKit/         исходники голосового кита и встроенного web-движка Silero
Kits/SiaSettingsKit/       общий кит настроек, нужный SiaSileroKit для сборки
lang/, themes/             RU/EN/ZH и темы оформления
showcase/                  паспорта витрины RU/EN/ZH, превью и скриншот
runtime-python.lock.json   закреплённые адреса, размеры и SHA-256 голосового runtime
```

`Kits/` — снимок общих библиотек, чтобы отдельный клон собирался без соседних внутренних папок. В рабочем контуре SiaGlobe проект по-прежнему использует актуальные `SiaKitsLab\Kits`; условие выбора прописано в [SiaTaskRun.csproj](SiaTaskRun.csproj). Ключи, `config.json`, `tasks.json`, журналы, скачанные runtime/модели, собранные EXE/DLL и внутренние документы в публичный репозиторий не входят.

## Сборка из исходников

Нужны Windows x64 и .NET 10 SDK:

```powershell
dotnet build .\SiaTaskRun.csproj -c Debug -r win-x64
```

Release-сборка выполняется обычной командой .NET:

```powershell
dotnet publish .\SiaTaskRun.csproj -c Release -r win-x64 --self-contained false `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=false `
  -p:DebugType=None -o publish
```

Внутри контура SiaGlobe официальные выпуски идут только через SiaPublish; GitHub Release содержит готовый ZIP и контрольные суммы.

## Лицензия и автор

MIT. Автор — **Elena Me**, SiaGlobe / SiaPLC, 2026. См. [LICENSE](LICENSE).
Программы экосистемы: [github.com/SiaGlobe-dev](https://github.com/SiaGlobe-dev) · [siaplc.ru](https://siaplc.ru).
