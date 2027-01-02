using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using StarXelem.Services.Planet;
using StarXelem.Services.Planet.Map;
using StarXelem.Services.Planet.Overlay;
using StarXelem.Services.Planet.Points;
using StarXelem.Services.Position;
using StarXelem.ViewModels;

namespace StarXelem.Tests.Planet;

/// <summary>Points de l'utilisateur sur la carte de Nyx I : fichier, texte partagé, serveur et saisie.</summary>
public sealed class PlanetUserPointTests : IDisposable
{
    private const string Europe130 = "pub_euw1b_13459838_130";
    private const string Europe020 = "pub_euw1b_13459838_020";
    private const string Europe130Later = "pub_euw1b_13512077_130";
    private const double Radius = 1_000_000;

    private readonly string _folder = Directory.CreateTempSubdirectory("starxelem-points-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string FilePath => Path.Combine(_folder, "map-points.json");

    private PlanetUserPointStore Store() => new(NullLogger<PlanetUserPointStore>.Instance, FilePath);

    private static PlanetUserPoint Point(string name = "Polaris caché", string? server = Europe130, string note = "Derrière la crête.\nArriver par le nord.") =>
        new(Guid.NewGuid(), name, "ship", "green", note, server, 842_710.34, -62_252.91, 535_292.7, new DateTime(2027, 1, 1, 10, 0, 0, DateTimeKind.Utc));

    // ------------------------------------------------------------------ fichier

    [Fact]
    public async Task Les_points_sont_relus_apres_un_redemarrage()
    {
        var (a, b) = (Point("A"), Point("B", server: null, note: ""));
        Assert.Empty(await Store().LoadAsync());
        await Store().SaveAsync(a);
        await Store().SaveAsync(b);
        Assert.Equal([a, b], await Store().LoadAsync());

        var renamed = a with { Name = "Renommé" };
        Assert.Equal([renamed, b], await Store().SaveAsync(renamed));
        Assert.Equal([b], await Store().DeleteAsync(a.Id));
        Assert.Equal([b], await Store().LoadAsync());
        Assert.Equal(["map-points.json"], Directory.GetFiles(_folder).Select(Path.GetFileName));
    }

    /// <summary>Un fichier abîmé ne doit jamais être écrasé : il est mis de côté.</summary>
    [Theory]
    [InlineData("pas du JSON")]
    [InlineData("""{"Version":1,"Points":[{"Name":null}]}""")]
    [InlineData("""{"Version":1}""")]
    [InlineData("")]
    public async Task Un_fichier_illisible_est_mis_de_cote(string content)
    {
        File.WriteAllText(FilePath, content);
        var store = Store();
        Assert.Empty(await store.LoadAsync());
        Assert.NotNull(store.SetAsideFile);
        Assert.Equal(content, File.ReadAllText(Path.Combine(_folder, store.SetAsideFile)));

        await store.SaveAsync(Point());
        Assert.Single(await Store().LoadAsync());
        Assert.Equal(2, Directory.GetFiles(_folder).Length);
    }

    /// <summary>Retour à une ancienne version de StarXelem : elle ne touche pas au fichier de la nouvelle.</summary>
    [Fact]
    public async Task Un_fichier_plus_recent_est_refuse_et_garde()
    {
        const string content = """{"Version":2,"Points":[]}""";
        File.WriteAllText(FilePath, content);
        await Assert.ThrowsAsync<InvalidDataException>(() => Store().LoadAsync());
        await Assert.ThrowsAsync<InvalidDataException>(() => Store().SaveAsync(Point()));
        Assert.Equal(content, File.ReadAllText(FilePath));
    }

    // ------------------------------------------------------------------ texte partagé

    [Fact]
    public void Le_texte_partage_redonne_le_point_sous_un_nouvel_identifiant()
    {
        var point = Point("Épave « Étoile » 🚀");
        var text = PlanetUserPointCodec.Encode(point);
        Assert.Matches("^SXP1\\.[A-Za-z0-9_-]+$", text);
        Assert.True(PlanetUserPointCodec.TryDecode(text, out var read, out _));
        Assert.NotEqual(point.Id, read.Id);
        Assert.Equal((point.Name, point.Icon, point.Color, point.Note, point.Server), (read.Name, read.Icon, read.Color, read.Note, read.Server));
        Assert.InRange(PlanetMath.Distance(point.X, point.Y, point.Z, read.X, read.Y, read.Z), 0, 0.1);
    }

    /// <summary>Copie depuis une discussion : phrase autour, code Discord, lignes coupées.</summary>
    [Fact]
    public void Le_texte_partage_est_retrouve_dans_un_message()
    {
        var text = PlanetUserPointCodec.Encode(Point());
        foreach (var message in new[] { $"  {text}\r\n", $"Mon vaisseau : {text} à ce soir", $"`{text}`", $"{text[..60]}\n{text[60..120]}\r\n{text[120..]}" })
        {
            Assert.True(PlanetUserPointCodec.TryDecode(message, out var read, out var error), $"{message} : {error}");
            Assert.Equal("Polaris caché", read.Name);
        }
    }

    [Fact]
    public void Un_texte_abime_ou_etranger_est_refuse_avec_la_raison()
    {
        var text = PlanetUserPointCodec.Encode(Point());
        Assert.Equal("", Refused("  "));
        Assert.Equal("Ce texte n'est pas un point StarXelem.", Refused("bonjour"));
        Assert.Equal("Ce texte n'est pas un point StarXelem.", Refused(new string('a', 100_000)));
        Assert.Equal("Ce point vient d'une version plus récente de StarXelem.", Refused("SXP2." + text[5..]));
        for (var length = 5; length < text.Length; length++)
        {
            Assert.Equal("Texte incomplet ou abîmé : recopiez-le en entier.", Refused(text[..length]));
        }
        Assert.Equal("Texte incomplet ou abîmé : recopiez-le en entier.", Refused(Raw("{}")));
        Assert.Equal("Texte incomplet ou abîmé : recopiez-le en entier.", Refused(Raw("""["a","ship","green","x",0,0,"",null]""")));
    }

    /// <summary>Le texte vient d'un inconnu : rien d'inattendu ne doit entrer dans la carte.</summary>
    [Theory]
    [InlineData("0,0,0")]
    [InlineData("1e300,0,0")]
    [InlineData("1e400,0,0")]
    [InlineData("2000000,0,0")]
    public void Une_position_hors_de_la_planete_est_refusee(string position) => Assert.NotEqual("", Refused(Raw($"""["a","ship","green",{position},"",null]""")));

    [Fact]
    public void Les_valeurs_recues_sont_nettoyees()
    {
        var json = $"""["{new string('n', 39)}🚀suite\n","inconnue","#123456",1000000,0,0,"{new string('x', 600)}","pub <script>"]""";
        Assert.True(PlanetUserPointCodec.TryDecode(Raw(json), out var read, out _));
        Assert.Equal(new string('n', 39), read.Name);
        Assert.Equal(("pin", "white"), (read.Icon, read.Color));
        Assert.Equal(PlanetUserPoint.MaxNoteLength, read.Note.Length);
        Assert.Null(read.Server);

        Assert.True(PlanetUserPointCodec.TryDecode(Raw("""["  ","ship","green",1000000,0,0,"",null]"""), out read, out _));
        Assert.Equal("Point partagé", read.Name);
    }

    /// <summary>Promesse de la maquette : le plus long des points tient dans un message Discord (2 000 caractères).</summary>
    [Fact]
    public void Le_plus_long_des_points_tient_dans_un_message()
    {
        var phrase = string.Concat(Enumerable.Repeat("Posé derrière la crête, à côté du hub. ", 20));
        Assert.InRange(PlanetUserPointCodec.Encode(Point(phrase[..40], note: phrase[..500])).Length, 800, 2000);
    }

    private static string Raw(string json) => "SXP1." + Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).Replace('+', '-').Replace('/', '_').TrimEnd('=');

    private static string Refused(string text)
    {
        Assert.False(PlanetUserPointCodec.TryDecode(text, out var point, out var error));
        Assert.Null(point);
        return error;
    }

    // ------------------------------------------------------------------ serveur

    [Theory]
    [InlineData(null, Europe130, PlanetServerMatch.Free)]
    [InlineData(Europe130, null, PlanetServerMatch.NotInGame)]
    [InlineData(Europe130, Europe130, PlanetServerMatch.Same)]
    [InlineData(Europe130, Europe020, PlanetServerMatch.Other)]
    [InlineData(Europe130, Europe130Later, PlanetServerMatch.Renumbered)]
    [InlineData(Europe130, "pub_use1b_13459838_130", PlanetServerMatch.Other)]
    [InlineData("autre format", Europe130, PlanetServerMatch.Other)]
    public void Serveur_du_point_compare_a_celui_du_joueur(string? point, string? current, PlanetServerMatch expected) =>
        Assert.Equal(expected, PlanetServer.Compare(point, current));

    [Theory]
    [InlineData(Europe130, "Europe · 130")]
    [InlineData("pub_use1b_13459838_070", "USA · 070")]
    [InlineData("pub_apse2a_13459838_010", "Australie · 010")]
    [InlineData("pub_ape1a_13459838_010", "Asie · 010")]
    [InlineData("pub_sae1a_13459838_010", "sae1a · 010")]
    [InlineData("inattendu", "inattendu")]
    public void Nom_court_du_serveur(string id, string expected) => Assert.Equal(expected, PlanetServer.Parse(id).Name);

    [Fact]
    public void L_overlay_avertit_sur_un_autre_serveur_et_guide_quand_meme()
    {
        var point = Point();
        var target = new PlanetMapTarget(point.Name, point.X, point.Y, point.Z, null, null, point);
        var now = DateTime.UtcNow;
        var player = new PlayerPosition(0, 0, 0, now, true, Radius, 0, 0, Radius);
        PlanetOverlayState Build(PlanetMapTarget t, string? server) => PlanetOverlayState.Build(t, player, 90, now, true, currentServer: server);

        var other = Build(target, Europe020);
        Assert.Equal("Autre serveur : point sur Europe · 130, vous sur Europe · 020", other.ServerWarning);
        Assert.Equal(PlanetOverlayKind.Guiding, other.Kind);
        Assert.NotEqual("", Build(target, Europe130Later).ServerWarning);
        Assert.Equal("", Build(target, Europe130).ServerWarning);
        Assert.Equal("", Build(target, null).ServerWarning);
        Assert.Equal("", Build(target with { UserPoint = point with { Server = null } }, Europe020).ServerWarning);
        Assert.Equal("", Build(target with { UserPoint = null }, Europe020).ServerWarning);
        Assert.NotEqual("", PlanetOverlayState.Build(target, null, null, now, true, currentServer: Europe020).ServerWarning);
    }

    // ------------------------------------------------------------------ saisie

    private sealed class FakeServer : ICurrentServerService
    {
        public string? Current { get; set; }

#pragma warning disable CS0067
        public event EventHandler? Changed;
#pragma warning restore CS0067
    }

    private sealed class NoNetworkTime : INetworkTimeService
    {
        public TimeSpan? Offset { get; init; }

        public string? Server => null;

        public TimeSpan? RoundTrip => null;

#pragma warning disable CS0067
        public event EventHandler? StatusChanged;
#pragma warning restore CS0067

        public void Start()
        {
        }

        public Task<bool> SyncAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);

        public void Dispose()
        {
        }
    }

    /// <summary>Écran des points, sans fenêtre.</summary>
    private sealed class Screen
    {
        public Screen(IPlanetUserPointStore? store = null, TimeSpan? offset = null)
        {
            var time = new NoNetworkTime { Offset = offset };
            Player = new DesignPlayerPositionService(time);
            Session = new PlanetMapSession(null!, null!, NullLogger.Instance);
            Points = new PlanetMapPointsViewModel(store ?? new DesignPlanetUserPointStore(), Server, Session, Player, time, NullLogger.Instance) { CanAddOnMap = true };
            Selection = new PlanetMapSelectionViewModel(Session, new PlanetMapFiltersViewModel(), Points, new PlanetMapRocksViewModel(NullLogger.Instance), Player, Target);
            Points.PointSaved += (_, p) => Selection.OnPointSaved(p);
            Points.PointDeleted += (_, p) => Selection.OnPointDeleted(p);
            Points.PointChosen += (_, p) => Selection.Select(null, null, p);
        }

        public FakeServer Server { get; } = new();

        public DesignPlayerPositionService Player { get; }

        public PlanetMapSession Session { get; }

        public PlanetTargetService Target { get; } = new();

        public PlanetMapPointsViewModel Points { get; }

        public PlanetMapSelectionViewModel Selection { get; }

        public void PlayerAt(double x, double y, double ageSeconds = 1)
        {
            Player.Publish(x, y, 0, DateTime.UtcNow.AddSeconds(-ageSeconds));
            Points.OnPlayerMoved();
        }
    }

    [Fact]
    public async Task Creer_a_ma_position_sans_rien_saisir()
    {
        var screen = new Screen();
        Assert.False(screen.Points.CanAddAtPlayer);
        Assert.Contains("Lecture écran", screen.Points.AddAtPlayerText);

        screen.Server.Current = Europe130;
        screen.PlayerAt(1_000_287, 0);
        Assert.True(screen.Points.CanAddAtPlayer);
        screen.Points.AddAtPlayerCommand.Execute(null);
        var form = screen.Points.Form!;
        Assert.Equal("Point 1", form.Name);
        Assert.Contains("lue à l'écran il y a 1 s", form.PositionText);
        Assert.Contains("287 m", form.PositionText);
        Assert.False(form.HasPositionWarning);
        Assert.False(form.UseServer);

        // le joueur s'éloigne pendant qu'il écrit : le point reste où il a été demandé
        screen.PlayerAt(1_000_287, 5_000);
        await screen.Points.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(screen.Session.Points);
        Assert.Equal(("Point 1", 1_000_287d, 0d, null), (saved.Name, saved.X, saved.Y, saved.Server));
        Assert.True(screen.Points.IsShown);
        Assert.False(screen.Points.IsEditing);
        Assert.Equal(saved, screen.Selection.SelectedPoint);
        Assert.Equal([saved], screen.Points.ShownPoints);

        screen.Points.AddAtPlayerCommand.Execute(null);
        Assert.Equal("Point 2", screen.Points.Form!.Name);
        screen.Points.CancelCommand.Execute(null);
        Assert.Single(screen.Session.Points);
    }

    [Fact]
    public void Une_vieille_position_avertit_et_un_nouveau_releve_la_remplace()
    {
        var screen = new Screen();
        screen.PlayerAt(Radius, 0, ageSeconds: 245);
        screen.Points.AddAtPlayerCommand.Execute(null);
        var form = screen.Points.Form!;
        Assert.Contains("il y a 4 min", form.PositionWarning);
        Assert.Contains("refaites un relevé", form.PositionWarning);

        screen.PlayerAt(Radius, 900);
        Assert.False(form.HasPositionWarning);
        Assert.Equal(900, form.Draft.Y);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(0.4, false)]
    public void Sans_heure_reseau_un_showlocation_avertit(double? offset, bool warns)
    {
        var screen = new Screen(offset: offset is { } s ? TimeSpan.FromSeconds(s) : null);
        screen.Player.Frame = new PlanetFrame(0, 0, 0, 0, 0, 1, 2.48, 0, DateTime.UtcNow);
        Assert.NotNull(screen.Player.Process("Coordinates: x:1000000.0 y:0.0 z:0.0", DateTime.UtcNow));
        screen.Points.OnPlayerMoved();
        screen.Points.AddAtPlayerCommand.Execute(null);
        Assert.Equal(warns, screen.Points.Form!.PositionWarning.Contains("Heure réseau indisponible"));
    }

    [Fact]
    public async Task Placer_sur_la_carte_puis_deplacer_d_un_clic()
    {
        var screen = new Screen();
        screen.Points.PlaceOnMap(new UnitVector(1, 0, 0), 10, 1);
        Assert.Null(screen.Points.Form);

        screen.Points.AddOnMapCommand.Execute(null);
        Assert.True(screen.Points.IsPickingPosition);
        screen.Points.PlaceOnMap(new UnitVector(1, 0, 0), 512, 43);
        Assert.False(screen.Points.IsPlacing);
        Assert.Contains("± 43 m", screen.Points.Form!.PositionText);
        screen.Points.Form.Name = "Cache";
        Assert.True(screen.Points.IsPickingPosition);
        screen.Points.PlaceOnMap(new UnitVector(0, 1, 0), 300, 0.2);
        Assert.Contains("± 1 m", screen.Points.Form.PositionText);
        await screen.Points.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(screen.Session.Points);
        Assert.Equal(("Cache", 0d, Radius + 300), (saved.Name, saved.X, saved.Y));
        Assert.False(screen.Points.IsPickingPosition);
    }

    [Fact]
    public async Task Modifier_garde_la_cible_et_annuler_ne_change_rien()
    {
        var store = new DesignPlanetUserPointStore();
        var point = Point();
        await store.SaveAsync(point);
        var screen = new Screen(store) { Server = { Current = Europe020 } };
        await screen.Points.LoadAsync();
        Assert.Empty(screen.Points.ShownPoints);
        screen.Points.IsShown = true;
        screen.Selection.Select(null, null, point);
        screen.Selection.ToggleTargetCommand.Execute(null);
        Assert.Equal("Ne plus cibler", screen.Selection.TargetLabel);
        Assert.True(screen.Selection.PointCard!.IsServerWarning);

        screen.Points.EditCommand.Execute(point);
        var form = screen.Points.Form!;
        Assert.Empty(screen.Points.ShownPoints);
        Assert.Equal(point, form.Draft);
        Assert.True(form.CanReplaceServer);
        form.ReplaceServerCommand.Execute(null);
        form.Name = "  ";
        screen.Points.CancelCommand.Execute(null);
        Assert.Equal([point], screen.Session.Points);

        screen.PlayerAt(Radius, 0);
        screen.Points.EditCommand.Execute(point);
        form = screen.Points.Form!;
        form.Name = "Polaris déplacé";
        form.ReplaceServerCommand.Execute(null);
        form.Icons.Single(i => i.Key == "star").SelectCommand.Execute(null);
        screen.Points.MoveToPlayerCommand.Execute(null);
        Assert.StartsWith("Déplacé à votre position, à ", form.PositionText);
        await screen.Points.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(screen.Session.Points);
        Assert.Equal(point with { Name = "Polaris déplacé", Icon = "star", Server = Europe020, X = Radius, Y = 0, Z = 0 }, saved);
        Assert.Equal(("Polaris déplacé", Radius, saved), (screen.Target.Target!.Name, screen.Target.Target.X, screen.Target.Target.UserPoint));
        Assert.Equal("Ne plus cibler", screen.Selection.TargetLabel);
        Assert.True(screen.Selection.PointCard!.IsSameServer);
    }

    [Fact]
    public void Serveur_coche_puis_deconnexion_le_garde()
    {
        var form = PlanetMapPointFormViewModel.ForNew("Point 1", null, Radius);
        Assert.False(form.CanUseServer);
        Assert.Equal("Vous n'êtes pas en jeu.", form.ServerName);
        form.SetCurrentServer(Europe130);
        Assert.True(form.CanUseServer);
        Assert.Null(form.Draft.Server);
        form.UseServer = true;
        form.SetCurrentServer(null);
        Assert.Equal(Europe130, form.Draft.Server);

        var edit = PlanetMapPointFormViewModel.ForEdit(Point(), null, Radius);
        edit.UseServer = false;
        Assert.Equal("Aucun serveur", edit.ServerName);
        Assert.Null(edit.Draft.Server);
        edit.UseServer = true;
        Assert.Equal(Europe130, edit.Draft.Server);
    }

    /// <summary>La carte entoure l'élément de la fiche, et « Centrer la carte ici » le vise, qu'il soit ciblé ou non.</summary>
    [Fact]
    public void L_element_de_la_fiche_est_signale_a_la_carte()
    {
        var screen = new Screen();
        var centered = new List<PlanetMapTarget>();
        screen.Selection.CenterRequested += (_, item) => centered.Add(item);
        screen.Selection.CenterCommand.Execute(null);
        Assert.Null(screen.Selection.Selected);

        PlanetMapCluster Cluster(int cx) => new("savrilium", 0, cx, 0, Radius, cx, 0, 0, 0, 0, 3, 3, 0, 0, PlanetRockConfidence.Strong, [], [], 0, 0);
        var (point, place) = (Point(), new PlanetMapPlace("Hub", "Hub", true, 0, Radius, 0));
        screen.Selection.Select(Cluster(1), null);
        var cluster = screen.Selection.Selected!;
        Assert.Equal(1, cluster.Y);
        screen.Selection.ToggleTargetCommand.Execute(null);
        Assert.True(screen.Selection.IsSelectionTarget);

        // le même amas relu dans la base reste la cible, son voisin non
        screen.Selection.Select(Cluster(1), null);
        Assert.True(screen.Selection.IsSelectionTarget);
        screen.Selection.Select(Cluster(2), null);
        Assert.False(screen.Selection.IsSelectionTarget);
        Assert.Equal("Cibler", screen.Selection.TargetLabel);
        screen.Selection.CenterCommand.Execute(null);

        screen.Selection.Select(null, place);
        Assert.Equal(place, screen.Selection.Selected?.Place);
        screen.Selection.CenterCommand.Execute(null);
        screen.Selection.Select(null, null, point);
        Assert.Equal(point, screen.Selection.Selected?.UserPoint);
        screen.Selection.CenterCommand.Execute(null);
        Assert.Equal([2, Radius, point.Y], centered.Select(c => c.Y));

        screen.Selection.Select(null, null);
        Assert.Null(screen.Selection.Selected);
        Assert.Equal(cluster, screen.Target.Target);
    }

    [Fact]
    public async Task Supprimer_demande_confirmation_et_retire_la_cible()
    {
        var store = new DesignPlanetUserPointStore();
        var point = Point();
        await store.SaveAsync(point);
        var screen = new Screen(store);
        await screen.Points.LoadAsync();
        screen.Selection.Select(null, null, point);
        screen.Selection.ToggleTargetCommand.Execute(null);

        screen.Selection.AskDeleteCommand.Execute(null);
        Assert.Contains("« Polaris caché »", screen.Selection.DeleteQuestion);
        screen.Selection.CancelDeleteCommand.Execute(null);
        Assert.Single(screen.Session.Points);

        screen.Selection.AskDeleteCommand.Execute(null);
        await screen.Selection.DeletePointCommand.ExecuteAsync(null);
        Assert.Empty(screen.Session.Points);
        Assert.True(screen.Selection.HasNothingSelected);
        Assert.Null(screen.Target.Target);
    }

    [Fact]
    public async Task Coller_deux_fois_le_meme_texte_cree_deux_points()
    {
        var screen = new Screen();
        var text = PlanetUserPointCodec.Encode(Point());
        for (var i = 1; i <= 2; i++)
        {
            screen.Points.AddFromTextCommand.Execute(null);
            var import = screen.Points.Import!;
            import.Text = text[..50];
            Assert.True(import.HasError);
            Assert.False(import.HasPreview);
            import.Text = text;
            Assert.False(import.HasError);
            Assert.Contains("Serveur Europe · 130", import.PreviewDetail);
            await screen.Points.AddImportedCommand.ExecuteAsync(null);
            Assert.Equal(i, screen.Session.Points.Count);
            Assert.Equal(screen.Session.Points[^1], screen.Selection.SelectedPoint);
        }
    }

    /// <summary>Disque plein ou fichier verrouillé : la saisie n'est pas perdue.</summary>
    [Fact]
    public async Task Un_echec_d_enregistrement_garde_le_formulaire()
    {
        File.WriteAllText(FilePath, """{"Version":2,"Points":[]}""");
        var screen = new Screen(Store());
        await screen.Points.LoadAsync();
        Assert.True(screen.Points.HasNotice);
        screen.PlayerAt(Radius, 0);
        screen.Points.AddAtPlayerCommand.Execute(null);
        screen.Points.Form!.Name = "Important";
        await screen.Points.SaveCommand.ExecuteAsync(null);
        Assert.Equal("Important", screen.Points.Form?.Name);
        Assert.StartsWith("Enregistrement impossible", screen.Points.Form!.Error);
    }

    [Fact]
    public void La_recherche_propose_les_points_avant_les_lieux()
    {
        var session = new PlanetMapSession(null!, null!, NullLogger.Instance)
        {
            Places = Enumerable.Range(0, 20).Select(i => new PlanetMapPlace($"Polaris {i}", "", false, 0, 0, Radius)).ToList(),
            Points = [Point(), Point("Autre")],
        };
        var search = new PlanetMapSearchViewModel(session) { SearchText = "polaris" };
        Assert.Equal(10, search.SearchResults.Count);
        Assert.Equal("Polaris caché", Assert.IsType<PlanetPointItem>(search.SearchResults[0]).Name);
        Assert.All(search.SearchResults.Skip(1), r => Assert.IsType<PlanetMapPlace>(r));
    }
}
