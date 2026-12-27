namespace StarXelem.Tests.Planet;

/// <summary>Tests qui lisent Nyx I dans le p4k : ils partagent une seule lecture de la planète et passent l'un après l'autre.</summary>
[CollectionDefinition(Name)]
public sealed class Nyx1Collection : ICollectionFixture<Nyx1Fixture>
{
    public const string Name = "Nyx I";
}
