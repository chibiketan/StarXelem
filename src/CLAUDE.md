# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Comportements




## Architecture

**StarXelem** is a Windows desktop application (Avalonia 12 + FluentAvalonia 3) for browsing Star Citizen game data. It reads game archives (`.p4k` files) and communicates with the game's gRPC backend.

Automated tests live in `StarXelem.Tests` (xUnit v3 on Microsoft.Testing.Platform, enabled in `global.json`): run `dotnet test --project StarXelem.Tests\StarXelem.Tests.csproj` from `src`. Tests that need the game data open the `Data.p4k` given by `STARXELEM_P4K` (or the installed one) and are skipped when none is found.

### Technology Stack

- **UI:** Avalonia 12 with Fluent theme (FluentAvaloniaUI 3) — XAML-based cross-platform UI. FluentAvaloniaUI 3 types are `FA`-prefixed (`ui:FAProgressRing`, not `ui:ProgressRing`); use `PlaceholderText` instead of the obsolete `Watermark` on `TextBox`
- **Pattern:** MVVM via `CommunityToolkit.Mvvm` (`[ObservableProperty]`, `[RelayCommand]` source generators)
- **DI:** `Microsoft.Extensions.DependencyInjection`
- **Game data:** `StarBreaker.*` DLLs in `libs/` — P4K archive parsing, DataCore (DCB files), gRPC definitions
- **Backend:** gRPC/Protobuf communication with the Star Citizen game client

### Project Layout

```
StarXelem/
├── App.axaml(.cs)         # App root; DI registration, view locator setup
├── Program.cs             # Entry point (STAThread → Avalonia startup)
├── ViewLocator.cs         # Convention-based ViewModel→View mapping
├── ViewModels/            # MVVM ViewModels (extend ViewModelBase or PageViewModelBase)
├── Views/                 # Avalonia XAML views
├── Services/              # Business logic: P4kService, GrpcClientService, LocationService
├── Models/                # Data models (SpaceshipModel, ItemViewModel, P4kFileModel…)
├── Components/            # Custom Avalonia controls
├── Converters/            # XAML value converters
├── Style/                 # XAML resource dictionaries / styling
└── datafiles/             # Extracted game data bundled with the app
```

### Key Abstractions

**Services (interfaces in `Services/`):**
- `IP4kService` — opens and indexes the `Data.p4k` archive; exposes game entity definitions and locale strings
- `IGrpcClientService` — wraps all gRPC calls to the Star Citizen game backend (ships, inventory, blueprints, friends, missions)
- `ILocationService` — resolves raw container IDs to human-readable location names
- `Services/Mining/IMineralSignatureExtractor` — extracts per-mineral base radar signatures from `MineableRock_*` p4k entities; `MineralSignatureGenerator` expands each into a cluster-size (1-10) signature table (`Data.MineralSignatureEntity`, populated in `LocalDatabaseService` rebuild phase 11)
- `Services/Scan/*` — screen-scan pipeline for the signature-recognition overlay: `IScreenCaptureService` (GDI capture of the game window), `ISignatureReaderService` (implemented by `BadgeSignatureReaderService`: HUD pin detector whose template SVG is read from the p4k once it is loaded, then an ONNX reader trained on the game fonts; the former Windows OCR only lives in the CLI, `StarXelem.cli.testdb/WindowsOcr/`, for bench comparison — which is why the CLI targets `net10.0-windows10.0.19041.0` while the app targets `net10.0`), `IScanTriggerService` implemented by `IGlobalHotkeyService` (Win32 `RegisterHotKey` on a dedicated thread) and `IJoystickTriggerService` (DirectInput polling via Vortice.DirectInput; only one is active per `ScanTriggerSettings.Kind`), `IOverlayNotificationService` (borderless, non-activating result window), orchestrated by `IScanSignatureOrchestrator`. See `Documents/Plans/2026-09-07-scan-signature-overlay.md` and `Documents/Datafiles/MineralSignatures.md`.

Each service has a `Design*` implementation (e.g. `DesignP4kService`) registered when `Design.IsDesignMode` is true, enabling Avalonia design-time previews.

**View resolution:** `ViewLocator` maps `StarXelem.ViewModels.XyzViewModel` → `StarXelem.Views.XyzView` by name convention. Views are registered once at startup via reflection.

**Popup system:** Decoupled via `WeakReferenceMessenger`. Any code can send `ShowPopupMessage` / `ClosePopupMessage`; `PopupViewModel` listens and manages the overlay.

**Tab pages:** Each tab extends `PageViewModelBase` which adds `OnFirstShowAsync()` / `OnShowAsync()` lifecycle hooks. Tabs are lazy-loaded on first activation.

### Application Startup Flow

1. `Program.Main` → `BuildAvaloniaApp().StartWithClassicDesktopLifetime()`
2. `App.OnFrameworkInitializationCompleted()` → registers all DI services → builds `ServiceProvider` → creates `MainWindow`
3. `MainWindowViewModel` loads known P4K installation paths (from Windows Registry), user selects one
4. On selection: P4K opens → data cache fills → gRPC client initializes
5. Tabs query services independently as the user navigates

### Conventions

- Use `[ObservableProperty]` for bindable properties and `[RelayCommand]` / `[AsyncRelayCommand]` for commands — let the source generator emit the boilerplate
- Add new services to `ServiceCollectionExtensions.RegisterServices()` and provide a `Design*` counterpart
- New tab pages: create `XyzTabViewModel : PageViewModelBase` + `XyzTabView.axaml`, then register the view in `ViewLocator` and add the tab to `MainWindowViewModel`
- Line length limit: 200 characters (see `.editorconfig`)


