using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using StarXelem.Constants;
using StarXelem.Data;
using StarXelem.Services;
using StarXelem.Services.LocationService;
using StarXelem.Services.Mining;
using StarXelem.Services.ShipLoadout;
using StarXelem.Services.Mining;
using StarXelem.Services.Scan;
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
        }

        // Les services indépendants du mode design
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