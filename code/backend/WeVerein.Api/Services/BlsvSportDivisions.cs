using System.Text.RegularExpressions;

namespace WeVerein.Api.Services;

/// <summary>Schlägt zu einem Gruppennamen die Nummer des Sportfachverbands aus der BLSV-Zuordnungsliste vor.</summary>
public static class BlsvSportDivisions
{
    // Auswahl gängiger Sportarten aus der BLSV-Zuordnungsliste, Stand Dezember 2024.
    private static readonly (string Number, string[] Sports)[] Divisions =
    [
        ("01", ["Badminton"]),
        ("02", ["Minigolf"]),
        ("03", ["Basketball", "Streetball"]),
        ("04", ["Billard", "Snooker"]),
        ("05", ["Bob", "Rodeln", "Skeleton"]),
        ("06", ["Boxen"]),
        ("07", ["Eissport", "Eishockey", "Eiskunstlauf", "Eisstocksport", "Eisstock", "Curling"]),
        ("08", ["Fechten"]),
        ("09", ["Fußball", "Fussball", "Futsal", "Beach Soccer"]),
        ("10", ["Gewichtheben", "Kraftsport", "Bodybuilding", "Kraftdreikampf"]),
        ("11", ["Golf"]),
        ("12", ["Handball", "Beachhandball"]),
        ("13", ["Hockey", "Lacrosse"]),
        ("14", ["Judo", "Kendo", "Bogenschießen"]),
        ("15", ["Kanu", "Drachenboot", "Rafting"]),
        ("16", ["Kegeln", "Bowling", "Boule", "Boccia", "Petanque"]),
        ("17", ["Leichtathletik", "Walking", "Crosslauf"]),
        ("18", ["Moderner Fünfkampf"]),
        ("19", ["Motorsport", "Kart"]),
        ("20", ["Radsport", "Mountainbike", "BMX", "Kunstradfahren", "Radball", "Indoorcycling"]),
        ("21", ["Rasenkraftsport", "Tauziehen", "Rugby"]),
        ("22", ["Reiten", "Voltigieren", "Dressur"]),
        ("23", ["Ringen"]),
        ("24", ["Rollsport", "Inlinehockey", "Skaterhockey", "Skateboard", "Rollkunstlauf"]),
        ("25", ["Rudern"]),
        ("26", ["Karate", "Kung-Fu", "Tai Chi", "Capoeira", "Thai-Boxen"]),
        ("27", ["Schwimmen", "Wasserball", "Aquafitness", "Aquajogging", "Wasserspringen"]),
        ("28", ["Segeln", "Windsurfen"]),
        ("29", ["Skibob"]),
        ("30", ["Ski", "Skisport", "Snowboard", "Biathlon", "Nordic Walking"]),
        ("31", ["Tanzsport", "Ballett", "Hip-Hop", "Gardetanz", "Line Dance"]),
        ("32", ["Tennis", "Padel-Tennis"]),
        ("33", ["Tischtennis"]),
        ("34", ["Turnen", "Kinderturnen", "Gerätturnen", "Gymnastik", "Aerobic", "Pilates", "Yoga", "Trampolin", "Wandern", "Parkour"]),
        ("35", ["Turnspiele", "Faustball", "Prellball", "Indiaca", "Korbball"]),
        ("36", ["Volleyball", "Beachvolleyball"]),
        ("37", ["Behindertensport", "Rehasport", "Rehabilitationssport", "Koronarsport"]),
        ("39", ["Schach"]),
        ("40", ["Luftsport", "Segelflug", "Fallschirmspringen", "Modellflug"]),
        ("41", ["Tauchen"]),
        ("42", ["Squash"]),
        ("43", ["Taekwondo"]),
        ("44", ["Gehörlose"]),
        ("45", ["American Football", "Flagfootball"]),
        ("46", ["Triathlon", "Duathlon"]),
        ("47", ["Baseball", "Softball"]),
        ("48", ["Ju-Jutsu", "Jiu-Jitsu"]),
        ("49", ["Motorwassersport", "Wasserski"]),
        ("51", ["Aikido"]),
        ("52", ["Dart", "Blasrohrsport"]),
        ("53", ["Bergsport", "Klettern", "Bouldern", "Skibergsteigen"]),
        ("54", ["Einrad"]),
        ("55", ["Kickboxen"]),
        ("56", ["Cheerleading", "Cheerdance"]),
        ("57", ["Floorball"]),
        ("58", ["Cricket"]),
        ("59", ["Frisbee"])
    ];

    private static readonly (string Number, Regex Pattern)[] Patterns = Divisions
        .SelectMany(division => division.Sports.Select(sport => (division.Number, Sport: sport)))
        .OrderByDescending(item => item.Sport.Length)
        .Select(item => (item.Number, new Regex(
            $@"(?<!\w){Regex.Escape(item.Sport)}(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)))
        .ToArray();

    /// <summary>Sucht die längste im Gruppennamen als eigenes Wort enthaltene Sportart; ohne Treffer entsteht kein Vorschlag.</summary>
    public static string? Suggest(string groupName) =>
        Patterns.FirstOrDefault(item => item.Pattern.IsMatch(groupName)).Number;
}
