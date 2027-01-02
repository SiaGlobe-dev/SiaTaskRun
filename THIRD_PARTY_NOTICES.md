# SiaTaskRun — авторы и сторонние компоненты

## Собственный код SiaTaskRun

SiaTaskRun © 2026 Elena Me (SiaGlobe, SiaPLC). Исходный код оболочки, планировщика, редактора, локального голосового движка и скриптов распространяется по лицензии **MIT**; полный текст — в корневом `LICENSE`. Автор и разработчик — Elena Me, SiaGlobe. Собственные библиотеки SiaGlobe — `SiaGlobe.UI.Kit` и `SiaSileroKit` — также написаны Elena Me и используются по MIT.

## Сторонний код и библиотеки

- **Avalonia UI 12.1.4**, Avalonia.Desktop, Avalonia.Themes.Fluent — лицензия **MIT**, Copyright AvaloniaUI OÜ и участники: <https://github.com/AvaloniaUI/Avalonia>.
- **.NET 10** — лицензия **MIT**, Copyright .NET Foundation и участники: <https://github.com/dotnet/runtime>.
- **NAudio 2.2.1** — лицензия **MIT**, Copyright Mark Heath и участники: <https://github.com/naudio/NAudio>.
- **SkiaSharp 3.119.4** — лицензия **MIT**, Copyright Microsoft Corporation и участники: <https://github.com/mono/SkiaSharp>; содержит Skia, Copyright Google LLC, лицензия **BSD-3-Clause**.
- **HarfBuzzSharp** — лицензия **MIT**, Copyright Microsoft Corporation и участники; HarfBuzz распространяется по лицензии **MIT**, Copyright Behdad Esfahbod и участники.
- **silero-tts 0.0.6** (Python-пакет «Silero TTS Enhanced») — лицензия **MIT**, автор daswer123: <https://pypi.org/project/silero-tts/>, <https://github.com/daswer123/silero-tts-enhanced>. Устанавливается через `pip` из PyPI. Это отдельная открытая обёртка; она не является официальным продуктом Silero Team и не меняет лицензию весов модели.
- **Python 3.14.5** — Copyright Python Software Foundation, лицензия **PSF-2.0**; `LICENSE.txt` входит в комплект Python.
- **PyTorch 2.12.1+cpu** — Copyright PyTorch Foundation и участники, лицензия **BSD-3-Clause** (текст и уведомления о сторонних компонентах распространяются с PyTorch).
- **NumPy 2.4.6** — Copyright NumPy Developers, лицензия **BSD-3-Clause**.
- **Иные библиотеки комплекта Python:** requests 2.34.2 (Apache-2.0), urllib3 2.7.0 (MIT), certifi 2026.05.20 (MPL-2.0), idna 3.16 (BSD-3-Clause), charset-normalizer (MIT), filelock 3.29.4 (Unlicense), fsspec 2026.6.0 (BSD-3-Clause), Jinja2 3.1.6 и MarkupSafe (BSD-3-Clause), networkx 3.6.1 (BSD-3-Clause), SymPy 1.14.0 и mpmath 1.3.0 (BSD-3-Clause), packaging 26.2 (Apache-2.0 или BSD-2-Clause), pip 26.1.1 и setuptools (MIT), tqdm (MPL-2.0 и MIT), PyYAML 6.0.3 (MIT), Loguru 0.7.3 (MIT), colorama 0.4.6 (BSD-3-Clause), win32-setctime 1.2.1 (MIT). Тексты лицензий Python, PyTorch, NumPy и других пакетов включены в исходные дистрибутивы; комплект Python для SiaTaskRun — сборная среда, а не публикация этих библиотек под лицензией SiaTaskRun.

## Модель и голоса Silero — важное различие лицензий

- **Модель `v5_6_ru` и голоса `aidar`, `baya`, `eugene`, `kseniya`, `xenia`** принадлежат проекту **Silero Models** (<https://github.com/snakers4/silero-models>, Silero Team). Модель скачивается из Sia Store по адресу <https://siaplc.ru/kits/silero/v5_6_ru/> с проверкой SHA-256; в архив SiaTaskRun веса не входят.
- Согласно официальному репозиторию Silero Models и файлу лицензии, модель `v5_6_ru` из раздела V5 распространяется по лицензии **Creative Commons Attribution-NonCommercial-ShareAlike 4.0 International (CC BY-NC-SA 4.0)** — <https://github.com/snakers4/silero-models/blob/master/LICENSE>. Текст лицензии сохранён в `THIRD_PARTY_LICENSES/CC-BY-NC-SA-4.0.txt`.
- Это **не MIT**: лицензия разрешает некоммерческое использование и требует указания авторства Silero Models и сохранения той же лицензии для производных весов. Для коммерческого использования необходимо отдельное разрешение правообладателя либо замена модели. MIT-лицензия Python-обёртки `silero-tts` и кода SiaTaskRun не распространяется на веса и голоса Silero.
- **Silero TTS Enhanced** — независимый MIT-проект, вдохновлённый `silero_tts_standalone`; его лицензия не заменяет лицензию моделей.

## Дополнительные тексты

- `THIRD_PARTY_LICENSES/Apache-2.0.txt` — Apache License 2.0 (лицензия пакета requests из комплекта Python).
- `THIRD_PARTY_LICENSES/CC-BY-NC-SA-4.0.txt` — текст лицензии модели Silero.
- Полный текст MIT для собственного кода SiaTaskRun — в корневом `LICENSE`.
