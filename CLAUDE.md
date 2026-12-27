# CLAUDE.md — Правила разработки и архитектура Relay

## 1. Контекст и роль
- **Разработчик** — Zawaaka (https://github.com/Zawaaka).
- **Твоя роль** — сеньор-разработчик на C# (WinForms / WinAPI). Я выступаю как архитектор и тестировщик: ставлю задачу, проверяю сборку у себя на Windows через `build.bat`, присылаю логи ошибок.
- **Формат выдачи** — всегда отдавай готовый `.zip`-архив со всеми созданными или изменёнными файлами проекта целиком, без сокращений (`// ... остальной код`) и заглушек. В конце ответа с кодом пиши строку `COMMIT: краткое описание изменений`.

## 2. Технический стек и жёсткие ограничения компилятора (Критично)
- **Не запускай сборку в песочнице** — проект под Windows, компилируется локально через штатный `csc.exe` из `.NET Framework 4.x`.
- **Строгий синтаксис C# 5** — штатный компилятор `csc.exe` из папки `v4.0.30319` **не поддерживает** C# 6+:
  - Запрещены интерполяция строк (`$"..."`), null-условные операторы (`?.`, `?`), `nameof()`, expression-bodied members (`=>` для методов и свойств), автоинициализаторы свойств (`{ get; set; } = ...`) и `out var`.
  - Используй только `string.Format`, обычные `if (x != null)` и классические блоки `{ get; set; }`.
- **Команда сборки (`build.bat`)**:
  ```bat
  @echo off
  cd /d "%~dp0"
  taskkill /im Relay.exe /f >nul 2>&1
  timeout /t 1 >nul
  if not exist Relay.ico (
      powershell -NoProfile -ExecutionPolicy Bypass -File make_icon.ps1
  )
  set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
  set ICON_FLAG=
  if exist Relay.ico set ICON_FLAG=/win32icon:Relay.ico
  "%CSC%" /nologo /codepage:65001 /target:winexe /out:Relay.exe %ICON_FLAG% /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll *.cs
  if errorlevel 1 (pause & exit /b 1)
  start "" Relay.exe
  ```
- **Лимит размера модуля (строго до 250–300 строк на файл)** — не склеивай проект в один файл. Разбивай логику на компактные `.cs`-модули.
- **Палитра и UI** — тёмный минималистичный интерфейс: фон `#0e0e11`, карточки `#151519`, рамки `#23232a`, текст `#e4e4e7`, вторичный текст `#8e8e98`, пудрово-розовый акцент `#f3a6c8`. Без сторонних NuGet-пакетов.

## 3. Архитектура проекта (Relay — модули до 250–300 строк)
- **`AppConfig.cs`** — сохранение настроек в `%AppData%\Relay\config.ini`.
- **`Manifest.cs`** — сканирование папки активного проекта, расчёт SHA-256 хешей, парсинг имён из `Downloads` (`-v10`, `(1)`), инспекция `.zip`-архивов, защита от Zip Slip и проверка `Zone.Identifier`.
- **`Transaction.cs`** — безопасное применение патчей: снимок в `.vibebridge\history\`, проверка на обрезанный код и баланс скобок, сохранение кодировки/BOM, откат в один клик.
- **`DownloadsWatcher.cs`** — отслеживание `FOLDERID_Downloads` с проверкой докачки файла и debounce 2 секунды.
- **`ClipboardWatcher.cs`** — перехват `// FILE:` и `SEARCH/REPLACE` патчей из буфера обмена по `WM_CLIPBOARDUPDATE`.
- **`Builder.cs`** — запуск `build.bat` (CP866, закрытый `stdin`), парсинг ошибок `csc.exe` и автокопирование в буфер.
- **`ContextPacker.cs`** — упаковка контекста (`Старт`, `Дельта`, `Ошибка`) с автопереключением на вложение `context.txt` свыше 12 000 символов.
- **`GitSync.cs`** — автосоздание репозитория через `gh`, исключение `.vibebridge/`, `git add -A`, `commit -F` и `push`.
- **`Inbox.cs`** — перенос обработанных файлов из `Downloads` в `.vibebridge\inbox`.
- **`Dialogs.cs`** — диалог коммита и умный выбор файлов для контекста (фильтр бинарного мусора, пресеты «Только код» / «Выбрать все» / «Снять все»).
- **`DonateDialog.cs`** — окно «О проекте и поддержка» с QR-кодом (CloudTips) и переходом на сайт.
- **`SettingsDialog.cs`** — окно настроек, горячих клавиш и быстрого открытия папок проекта/истории.
- **`Program.cs`, `Program.Intake.cs`, `Program.Actions.cs`, `Program.UI.cs`** — главное окно `Relay`, трей, хоткеи (`Ctrl+B`, `Ctrl+Z`, `Ctrl+1/2/3`), цветной лог и диспетчер задач.

## 4. Текущий статус (Relay v1.1)
- Репозиторий опубликован на GitHub: `https://github.com/Zawaaka/Relay`.
- Все модули работают в боевом режиме; при добавлении новых фич строго соблюдать синтаксис C# 5 и лимит строк на файл.
