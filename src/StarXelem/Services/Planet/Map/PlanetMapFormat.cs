using System.Globalization;

namespace StarXelem.Services.Planet.Map;

/// <summary>Mise en forme des distances, caps, angles et durées de la carte et de l'overlay de guidage.</summary>
public static class PlanetMapFormat
{
    /// <summary>Distance et son unité : mètres sous 1 km, deux décimales sous 100 km (une si elle est estimée), puis kilomètres entiers.</summary>
    public static (string Value, string Unit) DistanceParts(double meters, bool isEstimated = false) =>
        meters >= 1000 ? (Kilometers(meters, isEstimated ? 1 : 2), "km") : (Integer(meters), "m");

    /// <summary>Distance avec son unité (<see cref="DistanceParts"/>).</summary>
    public static string Distance(double meters, bool isEstimated = false)
    {
        var (value, unit) = DistanceParts(meters, isEstimated);
        return $"{value} {unit}";
    }

    /// <summary>Largeur de vue : une décimale sous 10 km, puis kilomètres entiers.</summary>
    public static string ViewWidth(double meters) =>
        meters >= 10_000 ? $"{Integer(meters / 1000)} km"
        : meters >= 1000 ? $"{Kilometers(meters, 1)} km"
        : $"{Integer(meters)} m";

    /// <summary>Nombre de kilomètres, sans décimale à partir de 100 km.</summary>
    public static string Kilometers(double meters, int decimals) => (meters / 1000).ToString(meters >= 100_000 ? "N0" : $"N{decimals}", CultureInfo.CurrentCulture);

    /// <summary>Cap, de 0 à 359°.</summary>
    public static string Heading(double degrees) => $"{Math.Round(degrees) % 360:0}°";

    /// <summary>Dénivelé, avec son signe.</summary>
    public static string AltitudeGap(double meters)
    {
        var rounded = Math.Round(meters);
        return $"{(rounded >= 0 ? "+" : "−")}{Integer(Math.Abs(rounded))} m";
    }

    /// <summary>Latitude et longitude.</summary>
    public static string LatLon(double latitude, double longitude) => $"{Signed(latitude, "0.00")}° / {Signed(longitude, "0.00")}°";

    /// <summary>Position dans le repère de la planète, en kilomètres.</summary>
    public static string Position(double x, double y, double z) => string.Join(" / ", new[] { x, y, z }.Select(v => Signed(v / 1000, "0.0000")));

    /// <summary>Âge d'une position ou d'un relevé, arrondi vers le bas à partir d'une minute.</summary>
    public static string Age(TimeSpan age) => age.TotalSeconds < 60 ? $"{Math.Max(0, age.TotalSeconds):0} s"
        : age.TotalMinutes < 60 ? $"{Math.Floor(age.TotalMinutes):0} min"
        : $"{Math.Floor(age.TotalHours):0} h {age.Minutes:00}";

    /// <summary>« 1 rocher prévu », « 3 rochers prévus ».</summary>
    public static string PlannedRocks(int count) => count == 1 ? "1 rocher prévu" : $"{count} rochers prévus";

    /// <summary>SCU calculés d'un rocher : deux décimales sous 10, comme le scan du jeu, pour distinguer deux rochers du même modèle.</summary>
    public static string ExactScu(double value) => value.ToString(value < 10 ? "0.00" : "0.0", CultureInfo.CurrentCulture);

    /// <summary>SCU ; deux décimales sous 0,1 : un cristal à miner à pied n'en donne que quelques centièmes.</summary>
    public static string Scu(double value) => value.ToString(value < 0.1 ? "0.00" : value < 10 ? "0.0" : "0", CultureInfo.CurrentCulture);

    /// <summary>Nombre sans décimale, avec les séparateurs de milliers.</summary>
    public static string Integer(double value) => value.ToString("N0", CultureInfo.CurrentCulture);

    /// <summary>Nombre avec un vrai signe moins.</summary>
    private static string Signed(double value, string format) => value.ToString(format, CultureInfo.CurrentCulture).Replace('-', '−');
}
