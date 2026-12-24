using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using StarXelem.Models;
using StarXelem.Services;
using StarXelem.Services.Mining;
using StarXelem.Services.Planet.Map;
using StarXelem.ViewModels.Popup;
using CommunityToolkit.Mvvm.Messaging;

namespace StarXelem.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    private readonly ILogger<MainWindowViewModel> _logger;
    private readonly IP4kService _p4kService;
    private readonly IGrpcClientService _grpcClientService;
    private readonly ISettingsService _settingsService;
    private readonly ILocalDatabaseService _localDatabaseService;
    private readonly IMiningLoadoutProvider _miningLoadoutProvider;
    private const string P4kFolderSettingName = "P4KFolder";
    private const string SelectedP4kSettingName = "SelectedP4KPath";
    private const string NavExpandedSettingName = "NavExpanded";

    [ObservableProperty]
    private Task<IList<P4kFileModel>> _installedEnvs;
    [ObservableProperty]
    private P4kFileModel? selectedP4kFile;
    
    [ObservableProperty]private string _p4kStatus = "";


    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GrpcStatusDisplay))]
    [NotifyPropertyChangedFor(nameof(IsDisconnected))]
    [NotifyPropertyChangedFor(nameof(IsConnecting))]
    [NotifyPropertyChangedFor(nameof(IsConnected))]
    [NotifyPropertyChangedFor(nameof(IsInGame))]
    [NotifyPropertyChangedFor(nameof(IsError))]
    private GrpcConnectionStatus _grpcStatus = GrpcConnectionStatus.Disconnected;
    [ObservableProperty] private string? _grpcErrorMessage;
    [ObservableProperty] private string? _currentShardName;
    
    public bool IsDisconnected => GrpcStatus == GrpcConnectionStatus.Disconnected;
    public bool IsConnecting => GrpcStatus == GrpcConnectionStatus.Connecting;
    public bool IsConnected => GrpcStatus == GrpcConnectionStatus.Connected;
    public bool IsInGame => GrpcStatus == GrpcConnectionStatus.InGame;
    public bool IsError => GrpcStatus == GrpcConnectionStatus.Error;

    public string? GrpcStatusDisplay
    {
        get
        {
            var statusText = GrpcStatus switch
            {
                GrpcConnectionStatus.Disconnected => "Jeu non détecté",
                GrpcConnectionStatus.Connecting => "Connexion en cours…",
                GrpcConnectionStatus.Connected => "Connecté",
                GrpcConnectionStatus.InGame => "En jeu",
                GrpcConnectionStatus.Error => "Erreur",
                _ => null,
            };

            return statusText;
        }
    }

    public string WindowTitle { get; } = BuildWindowTitle();

    private static string BuildWindowTitle()
    {
        var version = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        return string.IsNullOrEmpty(version) ? "StarXelem" : $"StarXelem v{version}";
    }

    private void OnGrpcConnectionStatusChanged(object? sender, GrpcConnectionStatus status)
    {
        GrpcStatus = status;
        GrpcErrorMessage = status == GrpcConnectionStatus.Error ? _grpcClientService.ErrorMessage : null;
        CurrentShardName = status == GrpcConnectionStatus.InGame ? _grpcClientService.CurrentShard : null;
    }
    [ObservableProperty]
    private PopupViewModel _popupViewModel;

    public IAsyncRelayCommand OpenDataP4kCommand { get; }

    [RelayCommand]
    private void SwitchTheme()
    {
        var app = Application.Current!;
        app.RequestedThemeVariant = app.RequestedThemeVariant == ThemeVariant.Light
            ? ThemeVariant.Dark
            : ThemeVariant.Light;
        
        WeakReferenceMessenger.Default.Send(new ThemeChangedMessage());
    }

    /// <summary>
    /// Indique si le menu latéral affiche le nom des écrans à côté de leur icône (sinon icône seule).
    /// </summary>
    [ObservableProperty]
    private bool _isNavExpanded;

    [RelayCommand]
    private void ToggleNav()
    {
        IsNavExpanded = !IsNavExpanded;
    }

    partial void OnIsNavExpandedChanged(bool value)
    {
        _ = _settingsService.SetAsync(NavExpandedSettingName, value.ToString());
    }

    // Restaure le mode d'affichage du menu latéral enregistré lors de la dernière fermeture
    private async Task LoadNavExpandedAsync()
    {
        var savedValue = await _settingsService.GetAsync(NavExpandedSettingName);
        if (bool.TryParse(savedValue, out var isExpanded))
        {
            IsNavExpanded = isExpanded;
        }
    }

    public MainWindowViewModel(ILogger<MainWindowViewModel> logger, IP4kService p4kService, IGrpcClientService grpcClientService, ISettingsService settingsService, PopupViewModel popupViewModel, ILocalDatabaseService localDatabaseService,
        IMiningLoadoutProvider miningLoadoutProvider)
    {
        _logger = logger;
        _p4kService = p4kService;
        _grpcClientService = grpcClientService;
        _settingsService = settingsService;
        _localDatabaseService = localDatabaseService;
        _miningLoadoutProvider = miningLoadoutProvider;
        PopupViewModel = popupViewModel;
        _ = LoadNavExpandedAsync();
        _installedEnvs = p4kService.FindInstalledFiles();
        InstalledEnvs.ContinueWith(async x =>
        {
            if (x.IsFaulted)
            {
                // On rethrow si le chargement a échoué
                throw x.Exception;
            }

            // On récupère la liste initiale
            var list = await x;

            // Charge le chemin depuis le registre au démarrage
            // TODO Modifier la méthode pour retourner l'élément, comme ça on le retourne dans la liste
            var localElement = await LoadP4kFromRegistryAsync();

            if (localElement != null)
            {
                var existing = list.FirstOrDefault(x => string.Equals(Path.GetFullPath(x.Path), Path.GetFullPath(localElement.Path), StringComparison.OrdinalIgnoreCase));
                if (existing == null)
                {
                    list.Insert(0, localElement);
                }
            }

            return list;
        })
        .Unwrap()
        .ContinueWith(async x =>
        {
            var list = await x;
            
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                OnPropertyChanged(nameof(InstalledEnvs));
                var savedPath = _settingsService.GetAsync(SelectedP4kSettingName).Result;
                if (!string.IsNullOrWhiteSpace(savedPath))
                {
                    var saved = list?.FirstOrDefault(e => string.Equals(Path.GetFullPath(e.Path), Path.GetFullPath(savedPath), StringComparison.OrdinalIgnoreCase));
                    SelectedP4kFile = saved ?? list?.FirstOrDefault();
                }
                else
                {
                    SelectedP4kFile = list?.FirstOrDefault();
                }
            });
        });
        Pages =
        [
            App.Current.Services.GetRequiredService<ItemsTabViewModel>(),
            App.Current.Services.GetRequiredService<ShipTabViewModel>(),
            App.Current.Services.GetRequiredService<BlueprintListTabViewModel>(),
            App.Current.Services.GetRequiredService<FriendListTabViewModel>(),
            App.Current.Services.GetRequiredService<P4kShipTabViewModel>(),
            App.Current.Services.GetRequiredService<FpsWeaponsTabViewModel>(),
            App.Current.Services.GetRequiredService<MissionsTabViewModel>(),
            App.Current.Services.GetRequiredService<ExtractionTabViewModel>(),
            App.Current.Services.GetRequiredService<ReputationTabViewModel>(),
            App.Current.Services.GetRequiredService<MiningTabViewModel>(),
            App.Current.Services.GetRequiredService<PlanetMapTabViewModel>(),
            App.Current.Services.GetRequiredService<SettingsTabViewModel>()
        ];
        
        CurrentPage = _pages.First();

        OpenDataP4kCommand = new AsyncRelayCommand<object?>(OpenDataP4kAsync);
        if (null != _p4kService.SelectedP4KFile)
        {
            OnSelectedP4KFileChanged(null, _p4kService.SelectedP4KFile);
        }

        _p4kService.SelectedP4KFileChanged += OnSelectedP4KFileChanged;

        // Propage les changements d'état de chargement vers la VM pour les bindings (ex: couleur d'icône)
        _p4kService.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IP4kService.FileLoadState))
            {
                OnPropertyChanged(nameof(FileLoadState));
                OnPropertyChanged(nameof(P4kStatusTooltip));
            }
        };

        // Abonnement au statut de connexion gRPC
        _grpcClientService.OnStatusChanged += OnGrpcConnectionStatusChanged;

        // Lien vers un blueprint depuis un autre écran (ex : blueprints possibles d'une mission)
        WeakReferenceMessenger.Default.Register<MainWindowViewModel, OpenBlueprintMessage>(this, (recipient, message) =>
        {
            var blueprintsPage = recipient._pages.OfType<BlueprintListTabViewModel>().First();
            recipient.CurrentPage = blueprintsPage;
            blueprintsPage.ShowBlueprint(message.BlueprintId);
        });

        // Lien vers l'écran Minage depuis une ressource d'un blueprint
        WeakReferenceMessenger.Default.Register<MainWindowViewModel, OpenMiningMessage>(this, (recipient, message) =>
        {
            var miningPage = recipient._pages.OfType<MiningTabViewModel>().First();
            recipient.CurrentPage = miningPage;
            miningPage.ShowResource(message.ResourceRef);
        });

        // « Voir sur la carte » depuis une ressource de l'écran Minage
        WeakReferenceMessenger.Default.Register<MainWindowViewModel, OpenPlanetMapMessage>(this, (recipient, message) =>
        {
            var mapPage = recipient._pages.OfType<PlanetMapTabViewModel>().First();
            recipient.CurrentPage = mapPage;
            mapPage.ShowMineral(message.MineralKey);
        });

        // Chargement des objets demandé depuis l'écran Blueprints, pour confronter les matériaux possédés aux blueprints
        WeakReferenceMessenger.Default.Register<MainWindowViewModel, OpenItemsMessage>(this, (recipient, message) =>
        {
            var itemsPage = recipient._pages.OfType<ItemsTabViewModel>().First();
            recipient.CurrentPage = itemsPage;
            if (message.LoadItems && itemsPage.LoadItemListCommand.CanExecute(null))
            {
                itemsPage.LoadItemListCommand.Execute(null);
            }
        });

        // Reconstruction de la base demandée depuis les paramètres
        WeakReferenceMessenger.Default.Register<MainWindowViewModel, RebuildDatabaseMessage>(this, (recipient, message) =>
            message.Reply(recipient.RebuildDatabaseOnRequestAsync()));

    }
    
    [ObservableProperty]
    private PageViewModelBase _currentPage;

    [ObservableProperty] 
    private ObservableCollection<PageViewModelBase> _pages;

    partial void OnCurrentPageChanged(PageViewModelBase value)
    {
        _ = value.LoadAsync();
    }

    partial void OnSelectedP4kFileChanged(P4kFileModel? value)
    {
        _p4kService.SelectedP4KFile = value;
        if (value != null)
        {
            SaveSelectedP4k(Path.GetFullPath(value.Path));
        }
    }

    private async Task OpenDataP4kAsync(object? parameter)
    {
        try
        {
            // Expect the Window (or TopLevel) as parameter to access StorageProvider
            TopLevel? topLevel = parameter switch
            {
                TopLevel tl => tl,
                Control ctl => TopLevel.GetTopLevel(ctl),
                _ => null
            };

            if (topLevel?.StorageProvider is null)
                return;

            var options = new FilePickerOpenOptions
            {
                Title = "Choisir le fichier Data.p4k",
                AllowMultiple = false,
                FileTypeFilter = new List<FilePickerFileType>
                {
                    new("P4K") { Patterns = new[] { "*.p4k" } }
                }
            };

            var files = await topLevel.StorageProvider.OpenFilePickerAsync(options).ConfigureAwait(false);
            var file = files?.FirstOrDefault();
            if (file == null)
                return;

            if (!string.Equals(file.Name, "Data.p4k", StringComparison.OrdinalIgnoreCase))
                return;

            var localPath = file.TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(localPath))
                return;
            
            var infos = await _p4kService.GetInstallationInfo(localPath).ConfigureAwait(false);

            if (infos == null)
                return;

            try
            {
                var list = await InstalledEnvs.ConfigureAwait(false);
                list ??= new List<P4kFileModel>();

                var existing = list.FirstOrDefault(x => string.Equals(Path.GetFullPath(x.Path), Path.GetFullPath(infos.Path), StringComparison.OrdinalIgnoreCase));
                if (existing == null)
                {
                    var newList = list.ToList();
                    newList.Add(infos);
                    InstalledEnvs = Task.FromResult<IList<P4kFileModel>>(newList);
                    SelectedP4kFile = infos;
                    // Sauvegarde du dossier dans le registre
                    SaveP4kFolderToRegistry(Path.GetFullPath(infos.Path));
                }
                else
                {
                    SelectedP4kFile = existing;
                }

            }
            catch
            {
                var list = await InstalledEnvs.ConfigureAwait(false);
                list ??= new List<P4kFileModel>();

                var newList = list.ToList();
                newList.Add(infos);
                InstalledEnvs = Task.FromResult<IList<P4kFileModel>>(newList);
                SelectedP4kFile = infos;
                // Sauvegarde du dossier dans le registre
                SaveP4kFolderToRegistry(Path.GetFullPath(infos.Path));
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erreur lors de la sélection du fichier Data.p4k");
        }
    }

    private CancellationTokenSource? _cts;
    private LoadingPopupContentViewModel? _rebuildPopupContent;
    // Terminée quand le premier chargement du P4K est fini, caches des écrans relus compris (ou en échec) : attendue par --screenshot.
    private readonly TaskCompletionSource _startupDataLoaded = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private async void OnSelectedP4KFileChanged(Object? sender, P4kFileModel? e)
    {
        if (null != _cts)
        {
            await _cts.CancelAsync();
        }

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        if (e is null || string.IsNullOrWhiteSpace(e.Path))
            return;

        try
        {
            // --offline : pas de connexion au jeu, pour vérifier l'affichage des données relues du cache.
            var initClientTask = AppConfig.Offline ? Task.CompletedTask : _grpcClientService.InitClient(e).WaitAsync(ct);
            UpdateP4kStatus("Chargement du fichier Data.p4k...");
            await _p4kService.OpenP4k(e.Path, new Progress<double>(), new Progress<double>()).WaitAsync(ct).ConfigureAwait(false);
            UpdateP4kStatus("Mise en cache des donnnées...");
            await _p4kService.FillDataCache().WaitAsync(ct).ConfigureAwait(false);
            UpdateP4kStatus("Chargement terminé");
            // On termine par attendre l'initialisation du client gRPC
            await RunRebuildWithPopupAsync().ConfigureAwait(false);
            // La base locale est prête : les données du dernier chargement peuvent être réaffichées sans attendre le jeu.
            // Un cache défaillant ne doit ni bloquer les autres écrans ni faire échouer le chargement du P4K.
            foreach (var page in Pages.OfType<ICachedDataPage>())
            {
                try
                {
                    await page.RestoreCachedDataAsync().ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "Réaffichage du cache impossible pour {Page}", page.GetType().Name);
                }
            }
            _startupDataLoaded.TrySetResult();
            await initClientTask;
        }
        catch (OperationCanceledException)
        {
            UpdateP4kStatus("Chargement annulé");
            _startupDataLoaded.TrySetResult();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erreur lors du chargement du P4K");
            UpdateP4kStatus("Erreur lors du chargement");
            _startupDataLoaded.TrySetResult();
            // Affiche un message d'erreur à l'utilisateur avec le détail technique (sans stacktrace)
            var fullMessage = BuildExceptionMessage(ex);
            try
            {
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    WeakReferenceMessenger.Default.Send(new ShowPopupMessage(
                        showCloseButton: true,
                        onClose: null,
                        viewModel: new MessagePopupContentViewModel
                        {
                            Title = "Une erreur est survenue lors du chargement du fichier P4k",
                            Message = fullMessage
                        }
                    ));
                });
            }
            catch
            {
                // En dernier recours si l'UI thread n'est pas disponible, ne rien faire de plus
            }
        }        
    }

    /// <summary>
    /// Reconstruit la base locale à la demande de l'utilisateur, même si sa version semble à jour (base vide ou partielle après un incident).
    /// Sans Data.p4k chargé, la base est seulement marquée à reconstruire : elle le sera au prochain chargement.
    /// </summary>
    /// <returns><c>true</c> si la base a été reconstruite tout de suite.</returns>
    private async Task<bool> RebuildDatabaseOnRequestAsync()
    {
        if (_rebuildPopupContent != null)
        {
            throw new InvalidOperationException("Une reconstruction de la base de données est déjà en cours.");
        }

        await _localDatabaseService.InvalidateDbAsync().ConfigureAwait(false);
        if (_p4kService.FileLoadState != P4kService.P4kFileLoadState.CacheLoaded)
        {
            return false;
        }

        await RunRebuildWithPopupAsync().ConfigureAwait(false);
        return true;
    }

    private async Task RunRebuildWithPopupAsync()
    {
        if (!await _localDatabaseService.NeedsRebuildCheckAsync().ConfigureAwait(false))
        {
            return;
        }

        _rebuildPopupContent = new LoadingPopupContentViewModel
        {
            PhaseLabel = "Préparation de la base de données…",
            ShowLoading = true
        };

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            WeakReferenceMessenger.Default.Send(new ShowPopupMessage(
                showCloseButton: false,
                onClose: null,
                viewModel: _rebuildPopupContent
            ));
        });

        try
        {
            var rebuildProgress = new Progress<RebuildProgress>(p =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (_rebuildPopupContent != null)
                    {
                        _rebuildPopupContent.PhaseLabel = p.PhaseName;
                        _rebuildPopupContent.Progress = (double)p.CurrentPhase / p.TotalPhases * 100;
                        _rebuildPopupContent.Message = $"Phase {p.CurrentPhase}/{p.TotalPhases}";
                    }
                });
            });

            await _localDatabaseService.EnsureDbAsync(rebuildProgress).ConfigureAwait(false);
            // La base reconstruite peut porter d'autres données de minage : l'écran Minage relira le catalogue.
            _miningLoadoutProvider.InvalidateCatalog();

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (_rebuildPopupContent != null)
                {
                    _rebuildPopupContent.PhaseLabel = "Terminé !";
                    _rebuildPopupContent.Progress = 100;
                    _rebuildPopupContent.Message = "";
                }
            });

            await Task.Delay(300).ConfigureAwait(false);
        }
        finally
        {
            _rebuildPopupContent = null;
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                WeakReferenceMessenger.Default.Send(new ClosePopupMessage());
            });
        }
    }

    private static string BuildExceptionMessage(Exception ex)
    {
        // Concatène les messages de toutes les InnerException sans stacktrace
        var parts = new List<string>();
        for (var cur = ex; cur != null; cur = cur.InnerException)
        {
            if (!string.IsNullOrWhiteSpace(cur.Message))
            {
                parts.Add(cur.Message.Trim());
            }
        }

        return string.Join("\n → ", parts.Distinct());
    }
    
    private void OnSelectedP4KFileChangedDoNotUse(Object? sender, P4kFileModel? e)
    {
        // Le fichier a été modifié, reconnexion
        _ = _grpcClientService.InitClient(e);
        // Ensuite on relance le chargement du fichier au global
        UpdateP4kStatus("Chargement du fichier Data.p4k...");
        _p4kService.OpenP4k(e.Path, new Progress<double>(), new Progress<double>())
            .ContinueWith((t) =>
            {
                if (!t.IsCompletedSuccessfully)
                {
                    return t;
                }
                
                UpdateP4kStatus("Mise en cache des donnnées...");
                // lancer le chargement des données de cache
                return _p4kService.FillDataCache();
            })
            .Unwrap()
            .ContinueWith((t) =>
            {
                if (!t.IsCompletedSuccessfully)
                {
                    _logger.LogError(t.Exception, "Erreur lors du chargement du fichier Data.p4k");
                    UpdateP4kStatus("Chargement en erreur");
                }
                else
                {
                    UpdateP4kStatus("Chargement terminé");
                }
            });
    }

    private void SaveP4kFolderToRegistry(string folderPath)
    {
        try
        {
            _ = _settingsService.SetAsync(P4kFolderSettingName, folderPath);
        }
        catch (Exception ex)
        {
            // Ignorer les erreurs d'accès au registre pour ne pas bloquer l'utilisateur
            _logger.LogWarning(ex, "Impossible de sauvegarder le dossier P4K dans les paramètres");
        }
    }

    private void SaveSelectedP4k(string p4kPath)
    {
        try
        {
            _ = _settingsService.SetAsync(SelectedP4kSettingName, p4kPath);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Impossible de sauvegarder le P4K sélectionné");
        }
    }

    private async Task<P4kFileModel?> LoadP4kFromRegistryAsync()
    {
        try
        {
            var dataP4kPath = await _settingsService.GetAsync(P4kFolderSettingName).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(dataP4kPath))
                return null;

            var infos = await _p4kService.GetInstallationInfo(dataP4kPath).ConfigureAwait(false);
            if (infos?.Manifest is not null)
            {
                return infos;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Impossible de charger le dossier P4K depuis le registre");
        }

        return null;
    }
    
    private void UpdateP4kStatus(string status)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            P4kStatus = status;
        }
        else
        {
            Dispatcher.UIThread.Post(() => UpdateP4kStatus(status));
        }
    }

    // Texte affiché dans l'infobulle au survol de l'icône d'état
    public string P4kStatusTooltip
    {
        get
        {
            var state = _p4kService.FileLoadState;
            return state switch
            {
                P4kService.P4kFileLoadState.NotLoaded => "P4K: Non chargé",
                P4kService.P4kFileLoadState.Loading => "P4K: En cours de chargement...",
                P4kService.P4kFileLoadState.Loaded => "P4K: Chargé",
                P4kService.P4kFileLoadState.CacheLoading => "P4K: Cache en cours de chargement...",
                P4kService.P4kFileLoadState.CacheLoaded => "P4K: Cache chargé",
                P4kService.P4kFileLoadState.Cancelled => "P4K: Chargement annulé",
                P4kService.P4kFileLoadState.Error =>
                    string.IsNullOrWhiteSpace(_p4kService.GetLastErrorMessage())
                        ? "P4K: En erreur"
                        : $"P4K: En erreur\n{_p4kService.GetLastErrorMessage()}",
                _ => "P4K: Inconnu"
            };
        }
    }

    // Expose l'état du service pour les bindings UI (ex: couleur de l'icône dans MainWindow)
    public P4kService.P4kFileLoadState FileLoadState => _p4kService.FileLoadState;

    /// <summary>
    /// Gère les arguments CLI : --screen, --screenshot, --close
    /// </summary>
    public async Task HandleLaunchConfigAsync()
    {
        var hasScreen = !string.IsNullOrWhiteSpace(AppConfig.ScreenName);
        var hasScreenshot = !string.IsNullOrWhiteSpace(AppConfig.ScreenshotPath);
        var hasClose = AppConfig.AutoClose;

        if (!hasScreen && !hasScreenshot && !hasClose && !AppConfig.LoadItems && !AppConfig.LoadShips && !AppConfig.LoadFriends && !AppConfig.LoadReputations
            && AppConfig.SelectItem == null && AppConfig.OpenLoadoutShip == null && !AppConfig.ClearCache && !AppConfig.RebuildDatabase)
            return;

        // 1. Navigation vers l'onglet demandé
        if (hasScreen)
        {
            var targetPage = FindPageByScreenName(AppConfig.ScreenName!);
            if (targetPage != null)
            {
                // Petit délai pour que l'UI soit prête
                await Task.Delay(200).ConfigureAwait(false);
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    CurrentPage = targetPage;
                });
                
                // Si on a le ViewModel mission, on va simuler le rafraîchissement et la sélection d'une mission particulière
                if (targetPage is MissionsTabViewModel missionsTabViewModel)
                {
                    // On charge les missions
                    await Dispatcher.UIThread.InvokeAsync(async () =>
                    {
                        await missionsTabViewModel.RefreshCommand.ExecuteAsync(null).ConfigureAwait(false);
                    });

                    do
                    {
                        await Task.Delay(200).ConfigureAwait(false);
                    } while (missionsTabViewModel.IsLoading);

                    var cat = missionsTabViewModel.CategoryList.FirstOrDefault(c => c.Name.Contains("battaglia", StringComparison.InvariantCultureIgnoreCase));

                    if (cat is { })
                    {
                        var mis = cat.MissionList.FirstOrDefault(m => m.DebugName?.Contains("Battaglia_ScanRocks_Easy", StringComparison.CurrentCultureIgnoreCase) ?? false);
                        
                        await Dispatcher.UIThread.InvokeAsync(() =>
                        {
                            missionsTabViewModel.SelectedCategory = cat;
                            missionsTabViewModel.SelectedMission = mis;
                        });
                        
                    }
                }

                // Carte : la capture attend la lecture du p4k et le fond de la planète entière
                if (targetPage is PlanetMapTabViewModel planetMap)
                {
                    await WaitForP4kReadyAsync();
                    var limit = DateTime.UtcNow.AddSeconds(120);
                    while (!planetMap.IsReadyForScreenshot && DateTime.UtcNow < limit)
                    {
                        await Task.Delay(250).ConfigureAwait(false);
                    }
                    var parts = AppConfig.MapView?.Split(',');
                    if (parts is { Length: 3 }
                        && double.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lat)
                        && double.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lon)
                        && double.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var km))
                    {
                        await Dispatcher.UIThread.InvokeAsync(() => planetMap.CenterRequest = new PlanetMapCenterRequest(lat, lon, km * 1000));
                        // les tuiles se calculent en arrière-plan (ou se relisent dans le cache)
                        await Task.Delay(15000).ConfigureAwait(false);
                    }
                    if (AppConfig.MapLayers is { Length: > 0 } layers)
                    {
                        await Dispatcher.UIThread.InvokeAsync(() => planetMap.CheckLayers(layers.Split(',', StringSplitOptions.TrimEntries)));
                        await Task.Delay(3000).ConfigureAwait(false);
                    }
                    if (AppConfig.MapSelect)
                    {
                        await Dispatcher.UIThread.InvokeAsync(planetMap.SelectClusterNearCenter);
                        await Task.Delay(1000).ConfigureAwait(false);
                    }
                    if (AppConfig.MapPlayer is { } player)
                    {
                        await Dispatcher.UIThread.InvokeAsync(() => planetMap.SimulatePlayer(player));
                    }
                    if (AppConfig.MapOverlay)
                    {
                        await Dispatcher.UIThread.InvokeAsync(() =>
                        {
                            planetMap.ToggleTargetCommand.Execute(null);
                            planetMap.ToggleOverlayCommand.Execute(null);
                        });
                    }
                    await Task.Delay(500).ConfigureAwait(false);
                }
            }
            else
            {
                _logger.LogWarning("Onglet CLI inconnu : {ScreenName}", AppConfig.ScreenName);
            }
        }

        // Chargement réel de l'écran Objets, avant la capture pour qu'elle montre les données
        if (AppConfig.LoadItems)
        {
            try
            {
                await WaitForP4kReadyAsync();
                await WaitForDbReadyAsync();

                var itemsPage = _pages.OfType<ItemsTabViewModel>().First();
                await Dispatcher.UIThread.InvokeAsync(() => itemsPage.RunAutomatedLoadAsync(AppConfig.ItemsReportPath));
                if (AppConfig.SelectItem is { } selectItem)
                {
                    await Dispatcher.UIThread.InvokeAsync(() => itemsPage.RunAutomatedSelectItemAsync(selectItem));
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors du chargement automatique des objets");
            }
        }

        // Chargement réel de Mon hangar, avant la capture pour qu'elle montre les données
        if (AppConfig.LoadShips)
        {
            try
            {
                await WaitForP4kReadyAsync();
                await WaitForDbReadyAsync();

                var shipsPage = _pages.OfType<ShipTabViewModel>().First();
                var isLoaded = await Dispatcher.UIThread.InvokeAsync(() => shipsPage.RunAutomatedLoadAsync(AppConfig.ShipsReportPath));
                _logger.LogInformation("Chargement automatique de la flotte : {Result}", isLoaded ? "terminé" : "abandonné, pas de connexion au jeu");

                if (isLoaded && AppConfig.OpenLoadoutShip is { } shipName)
                {
                    var isOpened = await Dispatcher.UIThread.InvokeAsync(() => shipsPage.RunAutomatedOpenLoadoutAsync(shipName));
                    _logger.LogInformation("Ouverture automatique du loadout « {Ship} » : {Result}", shipName, isOpened ? "faite" : "aucun vaisseau ne correspond");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors du chargement automatique de la flotte");
            }
        }

        // Boutons de la section Débogage des paramètres, exécutés comme par un clic
        if (AppConfig.ClearCache || AppConfig.RebuildDatabase)
        {
            try
            {
                await WaitForCachedDataAsync();
                var settingsPage = _pages.OfType<SettingsTabViewModel>().First();
                if (AppConfig.ClearCache)
                {
                    await Dispatcher.UIThread.InvokeAsync(() => settingsPage.ClearCacheCommand.ExecuteAsync(null));
                    _logger.LogInformation("Vidage automatique du cache : {Status}", settingsPage.CacheStatus ?? "échec");
                }

                if (AppConfig.RebuildDatabase)
                {
                    await Dispatcher.UIThread.InvokeAsync(() => settingsPage.RebuildDatabaseCommand.ExecuteAsync(null));
                    _logger.LogInformation("Reconstruction automatique de la base : {Status}", settingsPage.RebuildStatus ?? "échec");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors de l'exécution automatique des actions de débogage");
            }
        }

        // Sans chargement demandé, sélection et fiche loadout portent sur les données relues du cache au démarrage
        if (!AppConfig.LoadItems && AppConfig.SelectItem is { } cachedItem)
        {
            try
            {
                await WaitForCachedDataAsync();
                var itemsPage = _pages.OfType<ItemsTabViewModel>().First();
                await Dispatcher.UIThread.InvokeAsync(() => itemsPage.RunAutomatedSelectItemAsync(cachedItem));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors de la sélection automatique d'un objet relu du cache");
            }
        }

        if (!AppConfig.LoadShips && AppConfig.OpenLoadoutShip is { } cachedShip)
        {
            try
            {
                await WaitForCachedDataAsync();
                var shipsPage = _pages.OfType<ShipTabViewModel>().First();
                var isOpened = await Dispatcher.UIThread.InvokeAsync(() => shipsPage.RunAutomatedOpenLoadoutAsync(cachedShip));
                _logger.LogInformation("Ouverture automatique du loadout « {Ship} » relu du cache : {Result}", cachedShip,
                    isOpened ? "faite" : "aucun vaisseau ne correspond");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors de l'ouverture automatique d'un loadout relu du cache");
            }
        }

        // Chargement réel de la liste d'amis, avant la capture pour qu'elle montre les données
        if (AppConfig.LoadFriends)
        {
            try
            {
                var friendsPage = _pages.OfType<FriendListTabViewModel>().First();
                var isLoaded = await Dispatcher.UIThread.InvokeAsync(friendsPage.RunAutomatedLoadAsync);
                _logger.LogInformation("Chargement automatique des amis : {Result}", isLoaded ? "terminé" : "abandonné, pas de connexion au jeu");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors du chargement automatique des amis");
            }
        }

        // Rechargement des réputations : celui de la première ouverture de l'onglet peut précéder le chargement du P4K
        if (AppConfig.LoadReputations)
        {
            try
            {
                await WaitForP4kReadyAsync();
                await WaitForDbReadyAsync();

                var reputationsPage = _pages.OfType<ReputationTabViewModel>().First();
                await Dispatcher.UIThread.InvokeAsync(() => reputationsPage.LoadDataCommand.ExecuteAsync(null));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors du chargement automatique des réputations");
            }
        }

        // 2. Capture d'écran
        if (hasScreenshot)
        {
            try
            {
                // Attendre que le P4K soit chargé (CacheLoaded)
                await WaitForP4kReadyAsync();

                // Attendre que la DB soit prête
                await WaitForDbReadyAsync();

                // Attendre la relecture des données enregistrées des écrans, sinon la capture montre des écrans vides
                await WaitForStartupDataAsync();

                // Délai pour que la navigation soit rendue dans l'UI
                await Task.Delay(500).ConfigureAwait(false);

                // Capture de la fenêtre
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    var desktop = Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
                    var window = desktop?.MainWindow;
                    if (window == null)
                    {
                        _logger.LogWarning("Impossible de capturer : MainWindow est null");
                        return;
                    }

                    var pixelSize = new PixelSize(
                        (int)window.Bounds.Width,
                        (int)window.Bounds.Height);

                    var rtb = new RenderTargetBitmap(pixelSize);
                    rtb.Render(window);

                    rtb.Save(AppConfig.ScreenshotPath!);
                    _logger.LogInformation("Capture enregistrée : {Path}", AppConfig.ScreenshotPath);
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors de la capture d'écran");
            }
        }

        // 3. Fermeture automatique
        if (hasClose)
        {
            // Si screenshot, on attend un peu après la capture ; sinon délai standard
            var delayMs = hasScreenshot ? 500 : 1000;
            await Task.Delay(delayMs).ConfigureAwait(false);

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                var desktop = Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
                desktop?.Shutdown();
            });
        }
    }

    /// <summary>
    /// Trouve la page correspondant au nom d'onglet CLI.
    /// </summary>
    private PageViewModelBase? FindPageByScreenName(string screenName)
    {
        return screenName switch
        {
            "ship" => _pages.FirstOrDefault(p => p is ShipTabViewModel),
            "p4kship" => _pages.FirstOrDefault(p => p is P4kShipTabViewModel),
            "fpsweapons" => _pages.FirstOrDefault(p => p is FpsWeaponsTabViewModel),
            "items" => _pages.FirstOrDefault(p => p is ItemsTabViewModel),
            "blueprints" => _pages.FirstOrDefault(p => p is BlueprintListTabViewModel),
            "friends" => _pages.FirstOrDefault(p => p is FriendListTabViewModel),
            "missions" => _pages.FirstOrDefault(p => p is MissionsTabViewModel),
            "extractions" => _pages.FirstOrDefault(p => p is ExtractionTabViewModel),
            "reputations" => _pages.FirstOrDefault(p => p is ReputationTabViewModel),
            "minage" => _pages.FirstOrDefault(p => p is MiningTabViewModel),
            "carte" => _pages.FirstOrDefault(p => p is PlanetMapTabViewModel),
            "settings" => _pages.FirstOrDefault(p => p is SettingsTabViewModel),
            _ => null
        };
    }

    /// <summary>
    /// Attend que le P4K atteigne l'état CacheLoaded (timeout 5s).
    /// </summary>
    private async Task WaitForP4kReadyAsync()
    {
        // Guard : vérifier l'état actuel AVANT de s'abonner (race condition)
        if (_p4kService.FileLoadState == P4kService.P4kFileLoadState.CacheLoaded)
            return;

        var tcs = new TaskCompletionSource<bool>();
        void OnStateChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(IP4kService.FileLoadState))
            {
                if (_p4kService.FileLoadState == P4kService.P4kFileLoadState.CacheLoaded)
                    tcs.TrySetResult(true);
                // Si erreur ou annulé, on libère aussi
                if (_p4kService.FileLoadState is P4kService.P4kFileLoadState.Error
                    or P4kService.P4kFileLoadState.Cancelled)
                    tcs.TrySetResult(false);
            }
        }

        try
        {
            _p4kService.PropertyChanged += OnStateChanged;
            await Task.WhenAny(tcs.Task, Task.Delay(TimeSpan.FromSeconds(5))).ConfigureAwait(false);
        }
        finally
        {
            _p4kService.PropertyChanged -= OnStateChanged;
        }
    }

    // La relecture du cache suit le chargement du P4K et de la base : attendus d'abord, sinon l'attente ci-dessous rend la main trop tôt.
    private async Task WaitForCachedDataAsync()
    {
        await WaitForP4kReadyAsync();
        await WaitForDbReadyAsync();
        await WaitForStartupDataAsync();
    }

    /// <summary>
    /// Attend que la DB soit prête (NeedsRebuildCheckAsync == false), timeout 5s.
    /// </summary>
    private async Task WaitForStartupDataAsync()
    {
        // Sans P4K (aucun fichier trouvé, erreur, annulation), aucune relecture ne viendra : inutile d'attendre. Un P4K encore en
        // chargement, lui, est attendu : la relecture du cache le suit.
        var state = _p4kService.FileLoadState;
        if (state is P4kService.P4kFileLoadState.Error or P4kService.P4kFileLoadState.Cancelled
            || (state == P4kService.P4kFileLoadState.NotLoaded && _p4kService.SelectedP4KFile == null))
        {
            return;
        }

        // Le chargement du P4K et la reconstruction éventuelle de la base précèdent la relecture du cache : délai large.
        var completed = await Task.WhenAny(_startupDataLoaded.Task, Task.Delay(TimeSpan.FromSeconds(60))).ConfigureAwait(false);
        if (completed != _startupDataLoaded.Task)
        {
            _logger.LogWarning("Capture faite sans attendre la fin du chargement des données enregistrées (délai dépassé)");
        }
    }

    private async Task WaitForDbReadyAsync()
    {
        try
        {
            var readyTask = _localDatabaseService.NeedsRebuildCheckAsync();
            var result = await Task.WhenAny(readyTask, Task.Delay(TimeSpan.FromSeconds(5))).ConfigureAwait(false);

            // Si c'est le timeout qui a gagné, on continue quand même
            if (result == readyTask)
            {
                // DB est prête (needsRebuild == false) ou non, on continue
                _ = await readyTask.ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Timeout ou erreur en attendant la DB");
        }
    }
}