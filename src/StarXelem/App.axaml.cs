using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using StarXelem.Extensions;
using StarXelem.ViewModels;
using StarXelem.Views;

namespace StarXelem;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        if (Design.IsDesignMode)
        {
            RequestedThemeVariant = ThemeVariant.Dark;
        }
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var collection = new ServiceCollection();

        collection.RegisterServices(Design.IsDesignMode);
        ViewLocator.RegisterViews();

        Services = collection.BuildServiceProvider();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Depuis Avalonia 12, la validation DataAnnotations d'Avalonia est désactivée par défaut :
            // plus de doublon avec celle du CommunityToolkit, inutile de retirer le plugin.
            var mainWindowVm = Services.GetRequiredService<MainWindowViewModel>();
            desktop.MainWindow = new MainWindow
            {
                DataContext = mainWindowVm,
            };

            // Gérer la configuration CLI (--screen, --screenshot, --close)
            _ = mainWindowVm.HandleLaunchConfigAsync();

            // Démarre le raccourci global de scan de signature (fonctionne même si StarXelem n'a pas le focus)
            _ = Services.GetRequiredService<Services.Scan.IScanSignatureOrchestrator>().StartAsync();
            desktop.ShutdownRequested += (_, _) => Services.GetRequiredService<Services.Scan.IScanSignatureOrchestrator>().StopTriggers();

            // Overlay de la carte de Nyx I : son raccourci marche aussi pendant le jeu. L'overlay se ferme avec la fenêtre principale, sinon il
            // garderait l'application ouverte.
            var mapOverlay = Services.GetRequiredService<Services.Planet.Overlay.IPlanetOverlayService>();
            _ = mapOverlay.StartAsync();
            desktop.MainWindow.Closed += (_, _) => mapOverlay.Shutdown();

            // Heure réseau (SNTP) prise au démarrage puis toutes les 30 min : elle date les copies /showlocation de la carte de Nyx I
            Services.GetRequiredService<Services.Position.INetworkTimeService>().Start();
            desktop.ShutdownRequested += (_, _) => Services.GetRequiredService<Services.Position.IPlayerPositionService>().StopListening();

            // Lecture de la position à l'écran : reprend si elle était active à la dernière fermeture
            var screenPosition = Services.GetRequiredService<Services.Position.Screen.IScreenPositionService>();
            _ = screenPosition.StartAsync();
            desktop.ShutdownRequested += (_, _) => screenPosition.Dispose();
        }

        if (Design.IsDesignMode)
        {
            // On trigger les données de design
            Console.WriteLine("NB blueprint au lancement {0}", DesignData.BlueprintListTabViewModel.BlueprintList?.Count);
        }

        base.OnFrameworkInitializationCompleted();
    }

    public new static App Current => Application.Current as App ?? throw new InvalidOperationException("App.Current is null");

    public static IStorageProvider StorageProvider => (Current.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow?.StorageProvider ??
                                                      throw new InvalidOperationException("StorageProvider is null");

    /// <summary>
    /// Gets the <see cref="IServiceProvider"/> instance to resolve application services.
    /// </summary>
    public IServiceProvider Services { get; private set; } = null!;

}