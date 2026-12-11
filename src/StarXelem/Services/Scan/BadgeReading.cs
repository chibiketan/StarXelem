namespace StarXelem.Services.Scan;

/// <summary>
/// Lecture d'un candidat de badge par <see cref="BadgeReader"/>.
/// </summary>
/// <param name="Candidate">Le candidat lu (position de l'épingle).</param>
/// <param name="Text">Texte lu, tel qu'affiché (« 16,960 »), éventuellement vide.</param>
/// <param name="Value">Valeur numérique si le texte est une valeur bien formée, sinon <c>null</c>.</param>
/// <param name="Confidence">Probabilité minimale des caractères lus (0 si rien n'est lu).</param>
public sealed record BadgeReading(BadgeCandidate Candidate, string Text, int? Value, double Confidence);
