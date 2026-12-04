namespace StarXelem.Services.Scan;

/// <summary>
/// Position probable d'un badge de signature radar, trouvée par <see cref="BadgeDetector"/>. Les coordonnées sont en
/// pixels de la capture d'origine.
/// </summary>
/// <param name="CenterX">Centre horizontal de l'icône d'épingle.</param>
/// <param name="CenterY">Centre vertical de l'icône d'épingle.</param>
/// <param name="PinHeight">Hauteur de l'icône d'épingle (échelle du badge).</param>
/// <param name="Score">Score final de tri : corrélation avec l'épingle + bonus de texte.</param>
/// <param name="MatchScore">Corrélation normalisée avec le gabarit de l'épingle (−1 à 1).</param>
/// <param name="TextBonus">Bonus (ou malus) donné par la présence de chiffres à droite de l'épingle.</param>
public sealed record BadgeCandidate(double CenterX, double CenterY, double PinHeight, double Score, double MatchScore, double TextBonus);
