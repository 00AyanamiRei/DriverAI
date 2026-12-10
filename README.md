# DriverAI (v0.3)

**English** | [Українська](README.uk.md)

**DriverAI** is a modern Windows desktop application built with **.NET 10** and **Avalonia UI**. It provides safe driver scanning, inventory export, DriverStore cleanup, automated backup/restore, and local AI-powered diagnostics, all backed by an isolated privilege-separation architecture.

## Table of Contents

- [Key Features](#key-features)
- [Architecture & Security Model](#architecture--security-model)
- [System Requirements](#system-requirements)
- [Project Structure](#project-structure)
- [Build & Run](#build--run)
- [AI Configuration (Ollama & LLamaSharp)](#ai-configuration-ollama--llamasharp)
- [Testing & Code Coverage](#testing--code-coverage)
- [Installer & Deployment (Inno Setup)](#installer--deployment-inno-setup)
- [Troubleshooting](#troubleshooting)
- [Disclaimer](#disclaimer)
- [License](#license)

<!-- Add screenshots / demo GIF here -->

## Key Features

- **Driver Scanning & Inventory**
  - Scans all installed PnP drivers via WMI (`WmiDriverScanner`) and checks printer driver dependencies (`WmiPrinterDependencyChecker`).
  - Exports full driver inventories to JSON/CSV (`InventoryExportService`).
  - Evaluates outdated drivers based on age thresholds and available updates (`DriverUpdateEvaluator`).
- **DriverStore Management**
  - Parses and manages the Windows Driver Store via `pnputil.exe` (`DriverStoreService`, `PnpUtilService`).
  - Identifies duplicate and outdated OEM packages and cleans them safely.
- **Safe Removal Pipeline (`DriverRemovalPipeline`)**
  - **Dry-Run Analysis:** blocks removal of critical inbox Windows drivers and lists affected devices/printers before any action.
  - **Pre-Removal Backup:** automatically exports the target OEM driver before removal.
  - **System Restore Point:** creates a Windows System Restore Point prior to changes (with configurable policies when frequency limits or disabled protection are encountered).
  - **Rollback:** one-click restoration from backup with history tracking (`JsonHistoryService`).
- **Backup, Integrity & Signature Verification**
  - Exports OEM driver packages and computes SHA-256 hashes for every file (`BackupService`).
  - Verifies `.cat` catalog digital signatures natively via `WinVerifyTrust` (`CatSignatureVerifier`).
  - Audits driver hashes against known vulnerable driver lists (`DriverHashAuditor`).
- **Local AI Diagnostics**
  - Generates structured diagnostic prompts (`DriverDiagnosticPromptBuilder`) to explain what a driver does, why it might fail, and how to resolve Windows error codes (`WindowsErrorCodeTable`).
  - Supports **Ollama** (local HTTP API) and **LLamaSharp** (in-process GGUF inference on CPU, CUDA, or Vulkan).
- **Security & Auditing**
  - Correlates driver issues with Windows Event Log entries (`WindowsEventLogService`: Kernel-PnP, Service Control Manager, BugCheck, WHEA-Logger).
  - Validates paths against path traversal and reparse points (`PathSecurityValidator`, `WindowsFileSecurityReader`).
  - Supports scheduled weekly update checks via Windows Task Scheduler (`WindowsTaskSchedulerService`).

## Architecture & Security Model

DriverAI strictly separates the UI from administrative privileges:

1. **`DriverAI.App` (standard user):** runs the Avalonia UI, handles settings, AI chat, and read-only scanning.
2. **`DriverAI.Elevated` (administrator / UAC):** a headless worker process launched on demand via `ElevatedIpcClient`.
3. **Named Pipes IPC:** communication uses a uniquely named pipe (`DriverAI_Pipe_<Guid>`) with a protocol handshake (`IpcProtocol.CurrentVersion`) and strongly typed JSON messages (`IpcJsonContext`).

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

## System Requirements

- **OS:** Windows 11 (22H2+, x64)
- **Runtime / SDK (for building):** [.NET 10 SDK](https://dotnet.microsoft.com/download)
- **Privileges:** standard user for viewing/scanning; administrator (UAC prompt) for driver removal, backup export, and installation.
- **AI (optional):**
  - **Ollama:** running locally (default `http://localhost:11434`), or
  - **LLamaSharp:** a local `.gguf` model file (e.g., Llama 3, Mistral, Qwen) with sufficient RAM/VRAM.

## Project Structure

```text
├── DriverAI.Core/               # Core business logic, models, IPC client, security & AI
│   ├── Interfaces/              # Service abstractions (IBackupService, IFileSecurityReader, etc.)
│   ├── Ipc/                     # Named Pipes client, protocol, and JSON serialization context
│   ├── Models/                  # Data models (DriverInfo, DriverBackupInfo, AppSettings, etc.)
│   ├── Security/                # WinVerifyTrust (.cat), ACL reader, PathSecurityValidator
│   └── Services/                # Pipeline, Backup, DriverStore, AI, EventLog, TaskScheduler
├── DriverAI.Elevated/           # Isolated elevated worker process (Named Pipes server)
├── DriverAI.Cli/                # Command-line interface
├── DriverAI/                    # Avalonia UI desktop application (DriverAI.App)
└── DriverAI.Tests/              # xUnit test suite (124+ unit tests)
```

## Build & Run

1. Clone the repository:

   ```powershell
   git clone <repository_url>
   cd <project_folder>
   ```

2. Restore dependencies and build:

   ```powershell
   dotnet restore
   dotnet build -c Release
   ```

3. Run the application:

   ```powershell
   dotnet run --project DriverAI/DriverAI.App.csproj
   ```

## AI Configuration (Ollama & LLamaSharp)

**Using Ollama**

1. Install and start [Ollama](https://ollama.com/).
2. Pull a model, for example `ollama pull llama3.2`.
3. In DriverAI Settings, select **Ollama** and specify the model name and endpoint.

**Using LLamaSharp**

1. Download a quantized model file in `.gguf` format.
2. In DriverAI Settings, select **LLamaSharp**, browse to the `.gguf` file, and choose your backend (`Cpu`, `Cuda`, or `Vulkan`).

## Testing & Code Coverage

The solution uses xUnit with 70.8%+ line coverage on `DriverAI.Core` (124 tests).

Run all unit tests:

```powershell
dotnet test DriverAI.Tests
```

Generate a full HTML and text coverage report with [ReportGenerator](https://github.com/danielpalme/ReportGenerator):

```powershell
dotnet tool install -g dotnet-reportgenerator-globaltool   # once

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

## Installer & Deployment (Inno Setup)

To build a Release distribution and package it with Inno Setup:

1. Publish `DriverAI.App` and `DriverAI.Elevated` in the Release configuration (`win-x64`).
2. Compile the `.iss` script in Inno Setup.

The installer configures:

- per-machine installation in `Program Files\DriverAI`;
- strict ACL permissions on `ProgramData\DriverAI` (backups, logs, settings);
- `AppUserModelID` registration for Windows shell notifications and taskbar grouping.

## Troubleshooting

- **"Elevated executable not found":** make sure `DriverAI.Elevated.exe` is built and located in the same output directory as `DriverAI.App.exe`.
- **Restore Point skipped:** Windows limits System Restore Point creation to once every 24 hours by default, or System Protection may be disabled on the system drive.
- **AI model fails to load:** verify that the `.gguf` path exists and that your selected backend (CUDA/Vulkan) has compatible GPU drivers installed; otherwise switch to `Cpu`.

## Disclaimer

Installing or removing drivers can make a system unbootable. Use DriverAI at your own risk, keep your own backups, and test risky operations in a virtual machine first.

## License

To be decided.
