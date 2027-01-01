using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using StarXelem.Constants;
using StarXelem.Data;
using StarXelem.Models;
using StarXelem.Services;
using StarXelem.Services.LocationService;
using StarXelem.Services.Mining;
using StarXelem.Services.Planet.Map;
using StarXelem.Services.Planet.Overlay;
using StarXelem.Services.Planet.Points;
using StarXelem.Services.ShipLoadout;
using StarXelem.Services.Mining;
using StarXelem.Services.Position;
using StarXelem.Services.Position.Screen;
using StarXelem.Services.Scan;
using StarXelem.Services.Telemetry;
using StarXelem.Services.Triggers;
using StarXelem.ViewModels;
using StarXelem.ViewModels.Popup;

namespace StarXelem.Extensions;

public static class ServiceCollectionExtensions
{
    public static void RegisterServices(this ServiceCollection services, bool isDesignMode)
    {
        services.AddLogging(b =>
        {
#if DEBUG
            b.SetMinimumLevel(LogLevel.Information);
            b.AddDebug();
#else
            b.SetMinimumLevel(LogLevel.Warning);
#endif
            b.AddConsole();
        });
        services.AddTransient<MainWindowViewModel>();
        services.AddTransient<ShipTabViewModel>();
        services.AddTransient<P4kShipTabViewModel>();
        services.AddTransient<FpsWeaponsTabViewModel>();
        services.AddTransient<ItemsTabViewModel>();
        services.AddTransient<ContainerTabViewModel>();
        services.AddTransient<FriendListTabViewModel>();
        services.AddTransient<ExtractionTabViewModel>();
        services.AddTransient<MissionsTabViewModel>();
        services.AddTransient<SettingsTabViewModel>();
        services.AddTransient<PopupViewModel>();
        services.AddTransient<LoadingPopupContentViewModel>();
        services.AddTransient<ItemComparisonPopupContentViewModel>();
        services.AddTransient<SendToOrbitalAlliancePopupContentViewModel>();
        services.AddTransient<FleetSyncPopupContentViewModel>();
        services.AddTransient<ItemsSyncPopupContentViewModel>();
        services.AddTransient<ReputationTabViewModel>();
        services.AddTransient<MiningTabViewModel>();
        services.AddTransient<PlanetMapTabViewModel>();
        services.AddTransient<PlanetMapScreenshotScenario>();

        if (isDesignMode)
        {
            services.AddSingleton<IP4kService, DesignP4kService>();
            services.AddSingleton<IGrpcClientService, DesignGrpcClientService>();
            services.AddSingleton<ILocationService, DesignLocationService>();
            services.AddSingleton<IEntityClassDefinitionService, EntityClassDefinitionService>();
            services.AddSingleton<BlueprintListTabViewModel>();
            services.AddSingleton<ILocalDatabaseService, DesignLocalDatabaseService>();
            services.AddSingleton<ISettingsService, DesignSettingsService>();
            services.AddSingleton<IShipLoadoutService, DesignShipLoadoutService>();
            services.AddSingleton<IGrpcDataCache, DesignGrpcDataCache>();
            services.AddSingleton<IScreenCaptureService, DesignScreenCaptureService>();
            services.AddSingleton<ISignatureReaderService, DesignSignatureReaderService>();
            services.AddSingleton<IOverlayNotificationService, DesignOverlayNotificationService>();
            services.AddSingleton<IGlobalHotkeyService, DesignGlobalHotkeyService>();
            services.AddSingleton<IJoystickTriggerService, DesignJoystickTriggerService>();
            services.AddSingleton<IScanSignatureOrchestrator, DesignScanSignatureOrchestrator>();
            services.AddSingleton<INetworkTimeService, DesignNetworkTimeService>();
            services.AddSingleton<IPlayerPositionService, DesignPlayerPositionService>();
            services.AddSingleton<IScreenPositionService, DesignScreenPositionService>();
            services.AddSingleton<IPlanetMapDataService, DesignPlanetMapDataService>();
            services.AddSingleton<IPlanetMapStore, DesignPlanetMapStore>();
            services.AddSingleton<IPlanetUserPointStore, DesignPlanetUserPointStore>();
            services.AddSingleton<IPlanetRockComputeService, DesignPlanetRockComputeService>();
            services.AddSingleton<IGameTelemetryProfileService, DesignGameTelemetryProfileService>();
            services.AddSingleton<ITelemetryStreamService, DesignTelemetryStreamService>();
            services.AddSingleton<IVehicleMotionService>(_ => new FixedVehicleMotionService(269));
            services.AddSingleton<IPlanetOverlayService, DesignPlanetOverlayService>();
        }
        else
        {
            services.AddSingleton<IP4kService, P4kService>();
            services.AddSingleton<IGrpcClientService, GrpcClientService>();
            services.AddSingleton<ILocationService, LocationService>();
            services.AddSingleton<IEntityClassDefinitionService, EntityClassDefinitionService>();
            services.AddTransient<BlueprintListTabViewModel>();
            services.AddSingleton<ILocalDatabaseService>(sp =>
                new LocalDatabaseService(
                    sp.GetRequiredService<IP4kService>(),
                    sp.GetRequiredService<ILogger<LocalDatabaseService>>(),
                    sp.GetRequiredService<ISettingsService>(),
                    sp.GetRequiredService<IDbContextFactory>(),
                    sp.GetRequiredService<IMineralSignatureExtractor>(),
                    autoRebuild: false));
            services.AddSingleton<ISettingsService, RegistrySettingsService>();
            services.AddSingleton<IShipLoadoutService, ShipLoadoutService>();
            services.AddSingleton<IGrpcDataCache, GrpcDataCache>();
            services.AddSingleton<IScreenCaptureService, GdiScreenCaptureService>();
            // Détecteur d'épingle + lecteur ONNX entraîné sur les polices du jeu (l'ancien OCR Windows n'est plus que dans le CLI).
            services.AddSingleton<ISignatureReaderService, BadgeSignatureReaderService>();
            services.AddSingleton<IOverlayNotificationService, OverlayNotificationService>();
            services.AddSingleton<IGlobalHotkeyService, Win32GlobalHotkeyService>();
            services.AddSingleton<IJoystickTriggerService, DirectInputJoystickService>();
            services.AddSingleton<IScanSignatureOrchestrator, ScanSignatureOrchestrator>();
            services.AddSingleton<INetworkTimeService, SntpNetworkTimeService>();
            services.AddSingleton<IPlayerPositionService, Win32ClipboardPositionService>();
            services.AddSingleton<IScreenPositionService, ScreenPositionService>();
            services.AddSingleton<IPlanetMapDataService, PlanetMapDataService>();
            services.AddSingleton<IPlanetMapStore>(sp => AppConfig.MapDatabasePath is { } mapDb
                ? new PlanetMapStore(sp.GetRequiredService<ILogger<PlanetMapStore>>(), mapDb)
                : new PlanetMapStore(sp.GetRequiredService<ILogger<PlanetMapStore>>()));
            services.AddSingleton<IPlanetUserPointStore>(sp => AppConfig.MapPointsPath is { } mapPoints
                ? new PlanetUserPointStore(sp.GetRequiredService<ILogger<PlanetUserPointStore>>(), mapPoints)
                : new PlanetUserPointStore(sp.GetRequiredService<ILogger<PlanetUserPointStore>>()));
            services.AddSingleton<IPlanetRockComputeService, PlanetRockComputeService>();
            // Overlay de la carte : le cap et la vitesse du vaisseau viennent de la télémétrie locale du jeu, quand le joueur l'a activée
            services.AddSingleton<IGameTelemetryProfileService, GameTelemetryProfileService>();
            services.AddSingleton<ITelemetryStreamService, TelemetryStreamService>();
            services.AddSingleton<IVehicleMotionService>(sp => AppConfig.MapHeading is { } heading
                ? new FixedVehicleMotionService(heading, AppConfig.MapSpeed)
                : new VehicleMotionService(sp.GetRequiredService<ITelemetryStreamService>(), sp.GetRequiredService<ILogger<VehicleMotionService>>()));
            services.AddSingleton<IPlanetOverlayService, PlanetOverlayService>();
        }

        // Les services indépendants du mode design
        services.AddSingleton<IPlanetTargetService, PlanetTargetService>();
        services.AddSingleton<ICurrentServerService, CurrentServerService>();
        services.AddSingleton(sp => new PlayerPositionEstimator(sp.GetRequiredService<IPlayerPositionService>(), sp.GetRequiredService<IVehicleMotionService>()));
        services.AddSingleton<IBlueprintMappingService, BlueprintMappingService>();
        services.AddSingleton<IMissionMappingService, MissionMappingService>();
        services.AddSingleton<IReputationService, ReputationService>();
        services.AddSingleton<IObtainedBlueprintService, ObtainedBlueprintService>();
        services.AddSingleton<IDbContextFactory, DbContextFactory>();
        services.AddSingleton<ILocationRepository, LocationRepository>();
        services.AddSingleton<IScItemRepository, ScItemRepository>();
        services.AddSingleton<IFpsWeaponRepository, FpsWeaponRepository>();
        services.AddSingleton<ILocaleEntryRepository, LocaleEntryRepository>();
        services.AddSingleton<IMiningRepository, MiningRepository>();
        // Matériaux possédés : chargés par l'écran Objets, comparés aux coûts par l'écran Blueprints
        services.AddSingleton<IOwnedMaterialService, OwnedMaterialService>();
        services.AddSingleton<IMineralSignatureExtractor, MineralSignatureExtractor>();
        services.AddSingleton<IMineralSignatureRepository, MineralSignatureRepository>();

        // Vaisseaux possédés : chargés par l'écran Mon hangar, utilisés par l'écran Minage
        services.AddSingleton<IOwnedShipService, OwnedShipService>();
        services.AddSingleton<IMiningLoadoutProvider, MiningLoadoutProvider>();

        // Service API externe pour la communication avec Alliance Orbital (profil utilisateur)
        services.AddSingleton<IAllianceOrbitalService, AllianceOrbitalService>();
    }
}