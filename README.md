# DriverAI

**A safe Windows 11 driver manager with a private, local AI assistant.**

DriverAI gives you full control over the drivers installed on your system: inventory, backup, rollback, safe removal, updates and a vulnerable-driver audit. An optional local LLM explains errors and unknown hardware, and your data never leaves your machine.

> **Status: design phase.** The technical specification (v2.4) is complete and implementation is starting with release v0.1. Everything below describes the planned scope; see the [Roadmap](#roadmap) for what is built so far.

<!-- Add screenshots / demo GIF here once the UI is available -->

## Why DriverAI

Typical driver updaters are aggressive, opaque and rarely let you undo a change. DriverAI is built around two principles:

- **Safety First.** Every destructive operation is previewed, backed up, covered by a restore point and written to a history log you can roll back from.
- **Private AI.** Diagnostics run on a local model (embedded or via Ollama). The AI only advises and explains; it never executes system commands.

## Planned features

### Scanner
- Inventory of PnP drivers via WMI (`Win32_PnPSignedDriver`, `ConfigManagerErrorCode`): name, version, date, vendor, Hardware ID, INF name, signature state, error code.
- Printer drivers (`Win32_PrinterDriver` / `Get-PrinterDriver`) and disconnected ("phantom") devices (`pnputil /enum-devices /disconnected`).
- Search by name or Hardware ID; filters for errors, unsigned, outdated, disconnected devices and categories (video, network, audio, printers and peripherals).
- Background scanning with caching; target: 300+ devices in under 5 seconds without blocking the UI.
- Report export to HTML, JSON and CSV.

### Backup, restore and DriverStore
- Back up a single driver or all third-party drivers (`pnputil /export-driver`), with a `manifest.json` (version, Hardware IDs, SHA-256 hashes).
- Signature verification of driver packages through their catalog (`.cat`) before installation; unsigned packages are blocked unless the user explicitly confirms.
- DriverStore cleanup: find duplicates and old package versions and remove them safely.
- Locale-independent parsing via `pnputil /enum-drivers /format xml`.

### Safe removal and history
Every change goes through the same pipeline:

```
Dry-run ("what will change") -> Pre-backup -> Restore Point -> Execute -> History
```

- PnP drivers are removed with `pnputil /delete-driver` (optional `/force`); printer drivers with `Remove-PrinterDriver`, including a check for dependent printers.
- Printer drivers that cannot be exported are never deleted without a backup.
- System Restore Points via WMI / `Checkpoint-Computer`; the Windows 24-hour limit and disabled System Protection are surfaced to the user, and the registry is never changed silently.
- Operation journal (SQLite or JSON) with one-click rollback of the last change.

### Updater
- **WUA flow (primary):** Windows Update Agent API (`IsInstalled=0 AND Type='Driver'`); download and verification are performed by Windows itself.
- **Catalog flow (fallback):** Microsoft Update Catalog with SHA-256 and `.cat` verification, `.cab` extraction and `pnputil /add-driver`.
- Ignore list for specific devices or driver versions.
- Vendor utilities (HP Smart, Epson Scan, Logitech G Hub, ...) are not distributed through WUA; the AI assistant points to the vendor's site instead.

### Security and audit
- Check installed drivers against the [LOLDrivers](https://www.loldrivers.io/) database and the Microsoft Vulnerable Driver Blocklist.
- Correlate problems with the Event Log (`Kernel-PnP`, Service Control Manager, BugCheck 1001); `WHEA-Logger` events are used only as a general hardware-health indicator.

### Private AI assistant
- Abstraction over `IChatClient` (`Microsoft.Extensions.AI`) with two backends: OllamaSharp (external server) or LLamaSharp (embedded).
- **Deterministic context first:** Hardware IDs are resolved offline from `pci.ids` / `usb.ids`; Windows error codes (Code 1-57) and Event Log data are passed to the model as context. The LLM only explains the result.
- System prompts are in English for small models (3B-7B); answers are generated in the UI language.
- The application is fully functional without a configured model.

## Architecture

```mermaid
flowchart LR
    App[DriverAI.App<br/>Avalonia UI, unelevated] -->|typed commands| Pipe((Named pipe))
    Cli[DriverAI.Cli<br/>unelevated] -->|typed commands| Pipe
    Pipe --> Elevated[DriverAI.Elevated<br/>privileged helper]
    App --> Core[DriverAI.Core]
    Cli --> Core
    Elevated --> Core
```

| Project | Role |
|---|---|
| `DriverAI.Core` | Business logic and OS access, no UI dependencies |
| `DriverAI.App` | Desktop client (Avalonia UI, MVVM) |
| `DriverAI.Elevated` | Background helper (`WinExe`, no console window) for privileged operations |
| `DriverAI.Cli` | Command line (`driverai scan --json`, `driverai backup --all`) |
| `DriverAI.Tests` | Unit and integration tests (target: Core coverage > 70 %) |

All system calls are hidden behind interfaces (`IDriverScanner`, `IPnpUtilService`, `IRestorePointService`, `IBackupService`, `IUpdateService`, `IChatClient`) and wired up with `Microsoft.Extensions.DependencyInjection`, so the logic can be unit-tested with mocks.

### Security model

The UI and scanning run **without** administrator rights. Only operations that change the system run in `DriverAI.Elevated`, started through UAC for the duration of the operation (one prompt per batch).

**Threat model:** protect against a local, non-admin process trying to use the elevated helper as a stepping stone.

- The helper creates the named pipe; its ACL allows only the launching user's SID, SYSTEM and Administrators.
- The client verifies that the pipe server is the genuine `DriverAI.Elevated.exe` (`GetNamedPipeServerProcessId`, path and signature) to prevent pipe squatting.
- The helper accepts only whitelisted clients (`DriverAI.App.exe`, `DriverAI.Cli.exe`) located in its own directory; release builds additionally require that directory to be under `Program Files`.
- Client signature checking is controlled by an MSBuild property (`RequireSignedClient`), not by `#if DEBUG`.
- The protocol accepts only typed commands from a whitelist (`ExportDriver`, `DeleteDriver`, `CreateRestorePoint`, ...), with no free-form strings; paths and published names (`oemNN.inf`) are validated.
- The helper exits right after the operation or after an idle timeout. A one-time token on the command line is used as an extra layer only, since command-line arguments are visible to processes of the same user.

## Tech stack

- C# on .NET 10 (LTS), Avalonia UI (MVVM)
- WMI (`System.Management`), Windows Update Agent API (COM), `pnputil.exe`
- `Microsoft.Extensions.AI` with OllamaSharp / LLamaSharp
- Serilog, GitHub Actions (build and test on `windows-latest`), Inno Setup installer

**Platform:** Windows 11 (22H2+, x64).

## Settings

Interface language (Ukrainian / English, switchable without restart), theme (dark / light / system), tray and weekly background check, backup and download-cache folders, restore-point and auto-backup toggles, AI mode (embedded / Ollama), model and paths, and hardware acceleration (CPU / GPU via CUDA or Vulkan; changing the backend requires restarting the AI engine).

## Roadmap

Driver operations are tested exclusively in a virtual machine with snapshots.

### v0.1 - MVP: safe driver manager
- [ ] **Stage 0 - Foundation:** solution layout, interfaces, DI, Serilog, CI, protected named pipe, `.resx` localization from day one
- [ ] **Stage 1 - Scanner:** WMI scanner, printer and disconnected devices, table, search, filters, cache
- [ ] **Stage 2 - Backup / Restore:** backup of one/all drivers, `manifest.json`, `.cat` verification, Backups tab
- [ ] **Stage 3 - Safe removal:** restore points, Dry-run pipeline, history and rollback
- [ ] Release: Inno Setup installer, GitHub Release

### v0.2 - Updater, DriverStore and automation
- [ ] **Stage 4 - Updater:** WUA flow and Catalog flow, full "outdated" criterion, batch restore point, ignore list
- [ ] **Stage 5 - Settings and background:** DriverStore cleanup, settings, live language switch, tray, autostart without UAC, background check, toasts

### v0.3 - Private AI, security and CLI
- [ ] **Stage 6 - Local AI:** `IChatClient` backends, `pci.ids` / `usb.ids`, error-code RAG, chat and advisor
- [ ] **Stage 7 - Security, export and CLI:** LOLDrivers / blocklist audit, Event Log correlation, `DriverAI.Cli`, HTML/JSON/CSV reports

## Building from source

Prerequisites: Windows 11 (22H2+), [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet build
dotnet test
```

Run driver-changing operations only inside a virtual machine.

## Disclaimer

Installing or removing drivers can make a system unbootable. DriverAI is an early-stage project; use it at your own risk and keep your own backups.

## License

To be decided.
