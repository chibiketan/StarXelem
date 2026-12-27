namespace StarXelem.Services.Planet;

/// <summary>Résultat de l'énumération des cellules gagnantes d'une planète.</summary>
public sealed class PlanetCellWinnersResult
{
    /// <summary>Cellules retenues, triées par face puis par clé de cellule.</summary>
    public required PlanetWinningCell[] Cells { get; init; }

    /// <summary>Par distribution : cellules sous le seuil (une face), puis gagnantes sur les six faces avant zone, puis dans la zone.</summary>
    public required IReadOnlyDictionary<int, (long Candidates, long Winners, long InZone)> Stats { get; init; }
}
