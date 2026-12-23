namespace StarXelem.Services.Planet;

/// <summary>
/// Rend à Windows la mémoire des objets temporaires (lecture du p4k, calcul des rochers). Sans cela, le ramasse-miettes les laisse s'accumuler tant que la
/// machine a de la mémoire libre, alors que StarXelem tourne à côté du jeu.
/// </summary>
internal static class PlanetMemory
{
    private const long ReleaseThreshold = 512L << 20;

    private static long _lastAllocated;

    /// <summary>
    /// Nettoie et rend la mémoire à Windows. Fige l'application environ 0,3 s : à réserver à la fin d'une étape lourde.
    /// </summary>
    public static void Release()
    {
        GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        Interlocked.Exchange(ref _lastAllocated, GC.GetTotalAllocatedBytes());
    }

    /// <summary>
    /// Pendant un calcul : nettoyage en tâche de fond, sans figer l'application, tous les 512 Mo alloués. La mémoire libérée est réutilisée par le calcul,
    /// elle n'est pas rendue à Windows.
    /// </summary>
    public static void ReclaimIfNeeded()
    {
        if (GC.GetTotalAllocatedBytes() - Interlocked.Read(ref _lastAllocated) > ReleaseThreshold)
        {
            Interlocked.Exchange(ref _lastAllocated, GC.GetTotalAllocatedBytes());
            GC.Collect(2, GCCollectionMode.Forced, blocking: false);
        }
    }
}
