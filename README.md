<p align="center"><img src="docs/icon.png" width="128" alt="TouchTypePro icon"></p>

# TouchTypePro

A minimalist touch-typing trainer for **macOS** and **Windows** — in the spirit of Monkeytype + Keybr.
Built to help people **retrain from two-finger typing to proper ten-finger touch typing**. Free, offline, no accounts, no tracking.

Минималистичный тренажёр слепой печати для **macOS** и **Windows** (в духе Monkeytype + Keybr). Бесплатный, работает офлайн, без аккаунтов и сбора данных. Сделан, чтобы переучиться с двух пальцев на десятипальцевый метод.

## Features / Возможности

- **3 languages / 3 языка:** English (QWERTY), Русский (ЙЦУКЕН), Українська (ЙЦУКЕН: ґ, є, і, ї). Auto-detects your current OS keyboard layout. / Автоопределение текущей раскладки ОС.
- **Keybr-style levels / Уровни:**
  1. home row only / только домашний ряд (`ФЫВА ОЛДЖ` / `ASDF JKL;`)
  2. home + top row / домашний + верхний ряд
  3. all letters / все буквы
  4. real words (~400 most common per language) + optional punctuation and capital letters (practise the opposite Shift) / реальные слова + пунктуация и заглавные
- **Weak-key algorithm / «Слабые клавиши»:** per-letter latency and error tracking; the keys you struggle with show up more often until speed and accuracy even out.
- **Strict mode / Строгий режим:** the cursor does not move on a mistake, which breaks old muscle memory.
- **On-screen keyboard / Экранная клавиатура:** colour-coded by finger, highlights the next key (and the *opposite* Shift for capitals), flashes green/red on your key presses.
- **Live stats / Метрики:** CPM, WPM, accuracy; round summary with your top-3 weak keys. 30/60 s or 25/50 words rounds.
- **Local progress / Прогресс локально:** JSON file, nothing leaves your computer.
  - macOS: `~/Library/Application Support/TouchTypePro/progress.json`
  - Windows: `%APPDATA%\TouchTypePro\progress.json`

Keys are recognised by **physical position**, so the trainer works with any OS keyboard layout: pick the training language in the app.
Клавиши распознаются по физическому положению — тренажёр работает при любой раскладке ОС, язык тренировки выбирается в приложении.

Controls: `Tab` new text · `Esc` restart · `Backspace` correct a mistake (not in strict mode).

## Download / Скачать

Grab the latest build from the [**Releases**](../../releases) page (or from the *Actions → build* artifacts).

- **Windows 10/11 x64:** unzip, run `TouchTypePro.exe`. The file is not code-signed, so Windows SmartScreen may warn you: *More info → Run anyway*.
- **macOS 14+ (Apple Silicon & Intel):** unzip, move `TouchTypePro.app` to Applications. It is ad-hoc signed only: first launch via right-click → *Open*.

## Build from source / Сборка из исходников

### macOS
Needs only the Xcode Command Line Tools (`xcode-select --install`), no Xcode project.

```bash
./macos/build_and_install.sh        # build universal .app, sign ad-hoc, install to /Applications, launch
ARCHS=arm64 ./macos/build_and_install.sh   # faster, current arch only
```

### Windows
Needs the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
dotnet publish windows/TouchTypePro.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o out
.\out\TouchTypePro.exe
```

Both apps have a built-in check: `TouchTypePro --selftest` (validates dictionaries/layouts and simulates typing; uses a temporary data folder).

## Project layout

```
macos/     Swift + SwiftUI (Swift Package Manager, no external dependencies)
windows/   C# + WPF (.NET 8, no external dependencies)
```

The two apps share the same design and training algorithm; the dictionaries are identical.

## License / Лицензия

[PolyForm Noncommercial License 1.0.0](LICENSE). You may use, copy, modify and share TouchTypePro for **any non-commercial purpose** (personal use, learning, teaching, charities, research…). **Commercial use is not permitted** — you may not sell it, bundle it into a paid product or service, or use it to make money.

Свободно использовать, копировать, изменять и распространять можно для **любых некоммерческих целей**. **Коммерческое использование запрещено** (нельзя продавать, включать в платные продукты и сервисы).

Note: this is a *source-available* licence, not an OSI-approved "open source" one — that is exactly what makes the non-commercial restriction possible.

## Contributing

Issues and pull requests are welcome — new languages/layouts, better word lists and bug fixes especially. By contributing you agree your contribution is licensed under the same terms.
