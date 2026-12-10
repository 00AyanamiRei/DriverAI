# DriverAI (v0.3)

[English](README.md) | **Українська**

**DriverAI** — це сучасний десктопний застосунок для Windows на базі **.NET 10** та **Avalonia UI**. Він забезпечує безпечне сканування драйверів, експорт інвентаризації, очищення DriverStore, автоматичне резервне копіювання/відновлення та локальну AI-діагностику, з ізольованою архітектурою розділення привілеїв.

## Зміст

- [Основні можливості](#основні-можливості)
- [Архітектура та модель безпеки](#архітектура-та-модель-безпеки)
- [Системні вимоги](#системні-вимоги)
- [Структура проєкту](#структура-проєкту)
- [Збірка та запуск](#збірка-та-запуск)
- [Налаштування AI (Ollama та LLamaSharp)](#налаштування-ai-ollama-та-llamasharp)
- [Тестування та покриття коду](#тестування-та-покриття-коду)
- [Інсталятор та розгортання (Inno Setup)](#інсталятор-та-розгортання-inno-setup)
- [Вирішення проблем](#вирішення-проблем)
- [Застереження](#застереження)
- [Ліцензія](#ліцензія)

<!-- Додайте сюди скріншоти / demo GIF -->

## Основні можливості

- **Сканування та інвентаризація драйверів**
  - Сканування всіх встановлених PnP-драйверів через WMI (`WmiDriverScanner`) та перевірка залежностей принтерів (`WmiPrinterDependencyChecker`).
  - Експорт повної інвентаризації у JSON/CSV (`InventoryExportService`).
  - Оцінка застарілих драйверів за віком та наявністю оновлень (`DriverUpdateEvaluator`).
- **Керування DriverStore**
  - Аналіз та керування сховищем драйверів Windows через `pnputil.exe` (`DriverStoreService`, `PnpUtilService`).
  - Виявлення дублікатів і застарілих OEM-пакетів та їх безпечне видалення.
- **Конвеєр безпечного видалення (`DriverRemovalPipeline`)**
  - **Dry-Run аналіз:** блокує видалення критичних системних (inbox) драйверів Windows і показує залежні пристрої/принтери до початку операції.
  - **Pre-Removal Backup:** автоматично експортує OEM-драйвер перед видаленням.
  - **Точка відновлення (System Restore Point):** створює точку відновлення Windows перед змінами (з гнучкою політикою, якщо спрацював ліміт частоти або захист вимкнено).
  - **Відкат (Rollback):** відновлення драйвера з бекапу в один клік із веденням історії (`JsonHistoryService`).
- **Резервне копіювання, цілісність та цифрові підписи**
  - Експорт OEM-пакетів із підрахунком SHA-256 хешів для кожного файлу (`BackupService`).
  - Перевірка цифрових підписів `.cat` нативно через `WinVerifyTrust` (`CatSignatureVerifier`).
  - Аудит хешів драйверів на наявність у базі вразливих драйверів (`DriverHashAuditor`).
- **Локальна AI-діагностика**
  - Формування структурованих діагностичних промптів (`DriverDiagnosticPromptBuilder`) для пояснення призначення драйвера та розшифровки кодів помилок Windows (`WindowsErrorCodeTable`).
  - Підтримка **Ollama** (локальний HTTP API) та **LLamaSharp** (вбудований GGUF-інференс на CPU, CUDA або Vulkan).
- **Безпека та аудит**
  - Кореляція проблем драйверів із журналом подій Windows (`WindowsEventLogService`: Kernel-PnP, Service Control Manager, BugCheck, WHEA-Logger).
  - Перевірка шляхів на path traversal та reparse points (`PathSecurityValidator`, `WindowsFileSecurityReader`).
  - Планування щотижневої перевірки оновлень через Планувальник завдань Windows (`WindowsTaskSchedulerService`).

## Архітектура та модель безпеки

DriverAI чітко розділяє інтерфейс користувача та адміністративні привілеї:

1. **`DriverAI.App` (звичайний користувач):** UI на Avalonia, налаштування, AI-чат та сканування лише для читання.
2. **`DriverAI.Elevated` (адміністратор / UAC):** фоновий процес, який запускається на вимогу через `ElevatedIpcClient`.
3. **Named Pipes IPC:** обмін даними відбувається через унікальний іменований канал (`DriverAI_Pipe_<Guid>`) із перевіркою версії протоколу (`IpcProtocol.CurrentVersion`) та типізованою JSON-серіалізацією (`IpcJsonContext`).

```mermaid
flowchart TB
    subgraph UserSpace["User Space (Standard User)"]
        UI["DriverAI.App<br/>(Avalonia UI)"]
        Core["DriverAI.Core<br/>(Business Logic, Security, AI)"]
        UI --> Core
    end

    subgraph AI["Local AI Backends"]
        Ollama["Ollama<br/>(HTTP API)"]
        LLama["LLamaSharp<br/>(GGUF: CPU / CUDA / Vulkan)"]
    end

    subgraph AdminSpace["Elevated Space (Administrator / UAC)"]
        Elevated["DriverAI.Elevated<br/>(Worker Process)"]
        PnpUtil["pnputil.exe &<br/>System Restore"]
        Elevated --> PnpUtil
    end

    subgraph WindowsOS["Windows OS & Storage"]
        WMI["WMI / EventLog /<br/>Task Scheduler / WinVerifyTrust"]
        ProgramData["%ProgramData%\DriverAI\<br/>(Backups & Logs — Strict ACL)"]
    end

    Core -- "Read-only / Diagnostics" --> WMI
    Core -- "AI Prompts" --> Ollama
    Core -- "In-process Inference" --> LLama
    Core <-- "Named Pipes IPC<br/>(DriverAI_Pipe_Guid + JSON)" --> Elevated
    PnpUtil -- "DriverStore / Export / Rollback" --> ProgramData
```

## Системні вимоги

- **ОС:** Windows 11 (22H2+, x64)
- **Runtime / SDK (для збірки):** [.NET 10 SDK](https://dotnet.microsoft.com/download)
- **Права:** звичайний користувач для перегляду/сканування; права адміністратора (UAC) для видалення, експорту та встановлення драйверів.
- **AI (опціонально):**
  - **Ollama:** запущений локально (за замовчуванням `http://localhost:11434`), або
  - **LLamaSharp:** локальний файл моделі `.gguf` (наприклад, Llama 3, Mistral, Qwen) з достатнім обсягом RAM/VRAM.

## Структура проєкту

```text
├── DriverAI.Core/               # Бізнес-логіка, моделі, IPC-клієнт, безпека та AI
│   ├── Interfaces/              # Абстракції сервісів (IBackupService, IFileSecurityReader тощо)
│   ├── Ipc/                     # Named Pipes клієнт, протокол та JSON-контекст
│   ├── Models/                  # Моделі даних (DriverInfo, DriverBackupInfo, AppSettings тощо)
│   ├── Security/                # WinVerifyTrust (.cat), ACL-рідер, PathSecurityValidator
│   └── Services/                # Pipeline, Backup, DriverStore, AI, EventLog, TaskScheduler
├── DriverAI.Elevated/           # Ізольований elevated-процес (Named Pipes сервер)
├── DriverAI.Cli/                # Консольний інтерфейс
├── DriverAI/                    # Десктопний застосунок на Avalonia UI (DriverAI.App)
└── DriverAI.Tests/              # Набір модульних тестів на xUnit (124+ тестів)
```

## Збірка та запуск

1. Клонуйте репозиторій:

   ```powershell
   git clone <URL_репозиторію>
   cd <папка_проєкту>
   ```

2. Відновіть залежності та зберіть рішення:

   ```powershell
   dotnet restore
   dotnet build -c Release
   ```

3. Запустіть застосунок:

   ```powershell
   dotnet run --project DriverAI/DriverAI.App.csproj
   ```

## Налаштування AI (Ollama та LLamaSharp)

**Використання Ollama**

1. Встановіть та запустіть [Ollama](https://ollama.com/).
2. Завантажте модель, наприклад `ollama pull llama3.2`.
3. У налаштуваннях DriverAI оберіть **Ollama**, вкажіть назву моделі та URL сервера.

**Використання LLamaSharp**

1. Завантажте квантовану модель у форматі `.gguf`.
2. У налаштуваннях DriverAI оберіть **LLamaSharp**, вкажіть шлях до `.gguf` файлу та виберіть бекенд (`Cpu`, `Cuda` або `Vulkan`).

## Тестування та покриття коду

Проєкт використовує xUnit із покриттям рядків 70.8%+ для `DriverAI.Core` (124 тести).

Запуск усіх модульних тестів:

```powershell
dotnet test DriverAI.Tests
```

Генерація повного HTML та текстового звіту покриття через [ReportGenerator](https://github.com/danielpalme/ReportGenerator):

```powershell
dotnet tool install -g dotnet-reportgenerator-globaltool   # один раз

Remove-Item -Recurse -Force ./TestResults -ErrorAction SilentlyContinue
dotnet test DriverAI.Tests --collect:"XPlat Code Coverage" --results-directory ./TestResults
reportgenerator `
  -reports:"./TestResults/**/coverage.cobertura.xml" `
  -targetdir:"./TestResults/ReportCore" `
  -reporttypes:"Html;TextSummary" `
  -assemblyfilters:"+DriverAI.Core" `
  -classfilters:"-*JsonContext*;-*RegexGenerator*;-*LibraryImports*"
cat ./TestResults/ReportCore/Summary.txt
```

## Інсталятор та розгортання (Inno Setup)

Для створення Release-дистрибутива та пакування через Inno Setup:

1. Виконайте `dotnet publish` для `DriverAI.App` та `DriverAI.Elevated` у конфігурації Release (`win-x64`).
2. Скомпілюйте `.iss` скрипт в Inno Setup.

Інсталятор налаштовує:

- per-machine встановлення в `Program Files\DriverAI`;
- суворі ACL-дозволи на `ProgramData\DriverAI` (бекапи, логи, налаштування);
- реєстрацію `AppUserModelID` для коректної інтеграції з оболонкою Windows.

## Вирішення проблем

- **"Elevated executable not found":** переконайтеся, що `DriverAI.Elevated.exe` зібраний і лежить в одній папці з `DriverAI.App.exe`.
- **Точку відновлення пропущено:** Windows за замовчуванням обмежує створення точок відновлення одним разом на 24 години, або захист системи (System Protection) вимкнено на системному диску.
- **AI-модель не завантажується:** перевірте шлях до `.gguf` файлу та наявність сумісних драйверів GPU для обраного бекенду (CUDA/Vulkan); за потреби перемкніться на `Cpu`.

## Застереження

Встановлення або видалення драйверів може зробити систему непрацездатною. Використовуйте DriverAI на власний ризик, робіть власні резервні копії та спершу перевіряйте ризиковані операції у віртуальній машині.

## Ліцензія

Буде визначено пізніше.
