using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;
using StarXelem.Services;
using StarXelem.ViewModels.Popup;
using FluentAvalonia.UI.Controls;

namespace StarXelem.ViewModels;

/// <summary>
/// ViewModel pour la page de paramètres de l'application.
/// </summary>
public partial class SettingsTabViewModel : PageViewModelBase
{
    private const string ApiKeySettingName = "ApiKey";
    private readonly ISettingsService _settingsService;
    private readonly IGrpcDataCache _dataCache;
    private readonly ILogger<SettingsTabViewModel> _logger;

    [ObservableProperty]
    private string _apiKey = string.Empty;

    /// <summary>Résultat du dernier vidage du cache, affiché sous le bouton ; <c>null</c> avant tout vidage.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasCacheStatus))]
    private string? _cacheStatus;

    public bool HasCacheStatus => CacheStatus != null;

    /// <summary>Résultat de la dernière demande de reconstruction, affiché sous le bouton ; <c>null</c> avant toute demande.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasRebuildStatus))]
    private string? _rebuildStatus;

    public bool HasRebuildStatus => RebuildStatus != null;

    [ObservableProperty]
    private bool _saved = false;

    public override string Name => "Paramètres";
    protected override string NavIconData => "M12.22 2h-.44a2 2 0 0 0-2 2v.18a2 2 0 0 1-1 1.73l-.43.25a2 2 0 0 1-2 0l-.15-.08a2 2 0 0 0-2.73.73l-.22.38a2 2 0 0 0 .73 2.73l.15.1a2 2 0 0 1 1 1.72v.51a2 2 0 0 1-1 1.74l-.15.09a2 2 0 0 0-.73 2.73l.22.38a2 2 0 0 0 2.73.73l.15-.08a2 2 0 0 1 2 0l.43.25a2 2 0 0 1 1 1.73V20a2 2 0 0 0 2 2h.44a2 2 0 0 0 2-2v-.18a2 2 0 0 1 1-1.73l.43-.25a2 2 0 0 1 2 0l.15.08a2 2 0 0 0 2.73-.73l.22-.39a2 2 0 0 0-.73-2.73l-.15-.08a2 2 0 0 1-1-1.74v-.5a2 2 0 0 1 1-1.74l.15-.09a2 2 0 0 0 .73-2.73l-.22-.38a2 2 0 0 0-2.73-.73l-.15.08a2 2 0 0 1-2 0l-.43-.25a2 2 0 0 1-1-1.73V4a2 2 0 0 0-2-2zM12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6z";
    public override IVisualSourceViewModel Icon => new FluentIconVisualViewModel(FluentIcons.Common.Symbol.Settings);

    public SettingsTabViewModel(ISettingsService settingsService, IGrpcDataCache dataCache, ILogger<SettingsTabViewModel> logger)
    {
        _settingsService = settingsService;
        _dataCache = dataCache;
        _logger = logger;
    }

    protected override async Task OnShowAsync()
    {
        try
        {
            var savedKey = await _settingsService.GetAsync(ApiKeySettingName);
            ApiKey = savedKey ?? string.Empty;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Impossible de charger la clé API depuis le service de paramètres");
        }
    }

    [RelayCommand]
    private async Task SaveApiKeyAsync()
    {
        try
        {
            await _settingsService.SetAsync(ApiKeySettingName, ApiKey);
            Saved = true;
            await Task.Delay(2000);
            Saved = false;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Impossible de sauvegarder la clé API");
            WeakReferenceMessenger.Default.Send(new ShowPopupMessage(
                showCloseButton: true,
                viewModel: new MessagePopupContentViewModel
                {
                    Title = "Erreur de sauvegarde",
                    Message = "La clé API n'a pas pu être sauvegardée."
                }
            ));
        }
    }

    /// <summary>Supprime toutes les données du jeu enregistrées (objets, vaisseaux, loadouts, réputations, blueprints obtenus).</summary>
    [RelayCommand]
    private async Task ClearCacheAsync()
    {
        CacheStatus = null;
        if (await _dataCache.ClearAsync())
        {
            CacheStatus = $"Cache vidé à {DateTime.Now:HH:mm}";
            return;
        }

        ShowError("Cache non vidé",
            "Le cache n'a pas pu être vidé. Il est peut-être utilisé par une autre fenêtre de StarXelem : fermez-la, puis réessayez.");
    }

    /// <summary>Reconstruit la base locale à partir du Data.p4k, même si elle semble à jour.</summary>
    [RelayCommand]
    private async Task RebuildDatabaseAsync()
    {
        RebuildStatus = null;
        try
        {
            var isRebuilt = await WeakReferenceMessenger.Default.Send(new RebuildDatabaseMessage());
            RebuildStatus = isRebuilt
                ? $"Base de données reconstruite à {DateTime.Now:HH:mm}"
                : "Aucun fichier Data.p4k chargé : la base sera reconstruite à son prochain chargement";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Reconstruction de la base de données impossible");
            ShowError("Reconstruction impossible",
                $"La base de données n'a pas pu être reconstruite : {ex.Message}\nElle sera de nouveau reconstruite au prochain lancement de StarXelem.");
        }
    }

    private static void ShowError(string title, string message)
    {
        WeakReferenceMessenger.Default.Send(new ShowPopupMessage(
            showCloseButton: true,
            viewModel: new MessagePopupContentViewModel { Title = title, Message = message }));
    }
}
