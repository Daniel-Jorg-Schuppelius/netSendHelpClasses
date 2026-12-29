using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace SendHelp.Vertrag;

// Datenklassen der Schnittstelle /api/v1. GetHelp und SendHelp benutzen dieselben, der Dienst hat eine eigene
// Fassung in SendHelpWeb. Neue Felder gehören in beide.
// Alle Zeiten sind UTC.

[JsonConverter(typeof(KleinbuchstabenConverter<Dringlichkeit>))]
public enum Dringlichkeit { Arbeitsunfaehig, Stoert, Frage }

[JsonConverter(typeof(KleinbuchstabenConverter<MeldungsStatus>))]
public enum MeldungsStatus { Angekommen, Gesehen, Rueckruf, Erledigt }

/// <summary>Wo der Betreuer reagiert hat. Am Telefon hat er die Meldung nur gehört, nicht gelesen.</summary>
[JsonConverter(typeof(KleinbuchstabenConverter<Weg>))]
public enum Weg { Pc, Telefon }

/// <summary>Schreibt Aufzählungen als Text ("stoert") und lehnt Zahlen ab.</summary>
public sealed class KleinbuchstabenConverter<T>()
    : JsonStringEnumConverter<T>(JsonNamingPolicy.CamelCase, allowIntegerValues: false) where T : struct, Enum;

public static class Grenzen {
    public const int Text = 2000;
    public const int Rueckrufnummer = 50;
    public const int Mail = 254;
    public const int Hinweis = 300;
    public const int Nachricht = 1000;
    public const int Name = 256;
    public const int DiagnoseZeichen = 64 * 1024;
    public const int ScreenshotBytes = 10 * 1024 * 1024;

    /// <summary>Reicht für drei 4K-Bildschirme nebeneinander.</summary>
    public const int ScreenshotBildpunkte = 50_000_000;
}

/// <summary>
/// Inhalt von <see cref="NeueMeldung.Diagnose"/>. Bewusst nur Name und Wert als Text: Der Kunde sieht vor
/// dem Senden genau das, was übertragen wird, und die Webübersicht muss keine einzelnen Felder kennen.
/// </summary>
public sealed record Diagnose(IReadOnlyList<DiagnoseGruppe> Gruppen);

/// <param name="Schluessel">Fester Name zum Wiederfinden, siehe <see cref="DiagnoseSchluessel"/>.</param>
public sealed record DiagnoseGruppe(string Schluessel, string Titel, IReadOnlyList<DiagnoseWert> Werte);

public sealed record DiagnoseWert(string Name, string Wert);

public static class DiagnoseSchluessel {
    public const string Fernwartung = "fernwartung";
    public const string Geraet = "geraet";
    public const string Windows = "windows";
    public const string Leistung = "leistung";
    public const string Netzwerk = "netzwerk";
    public const string Drucker = "drucker";
    public const string Fehler = "fehler";
}

public sealed record Registrierung(string? Kundencode, string? Rechner, string? Benutzer) {
    /// <summary>Der Zugang des PCs. Mit ihm braucht es keinen Kundencode mehr.</summary>
    public string? Geraet { get; init; }
}

/// <summary>Schickt der Installer: Kundencode gegen den dauerhaften Zugang des PCs.</summary>
public sealed record GeraetAnmeldung(string? Kundencode, string? Rechner);

public sealed record RegistrierungAntwort(string Schluessel, string Kunde);

/// <param name="Von">Beginn in Ortszeit des Betreuers.</param>
/// <param name="WiederBesetztUm">Nächster Beginn, wenn gerade niemand da ist.</param>
public sealed record Info(
    IReadOnlyList<DayOfWeek> Tage, TimeOnly Von, TimeOnly Bis,
    bool Besetzt, DateTime? WiederBesetztUm, string? Hinweis);

/// <param name="Id">Vom Client erzeugt. Dieselbe Id noch einmal zu senden, legt nichts Neues an.</param>
/// <param name="Rueckruf">Telefonnummer, unter der der Kunde erreichbar ist.</param>
public sealed record NeueMeldung(
    Guid Id, DateTimeOffset? GeschriebenUm, Dringlichkeit? Dringlichkeit,
    string? Text, string? Rueckruf, JsonElement? Diagnose) {
    /// <summary>Adresse, an die der Kunde eine Antwort per E-Mail möchte.</summary>
    public string? Mail { get; init; }
}

/// <summary>Was der Kunde über seine Meldung erfährt.</summary>
public sealed record MeldungAuskunft(
    Guid Id, MeldungsStatus Status, DateTime StatusUm, Weg? BestaetigtPer,
    string Abgleichnummer, DateTime? RueckrufUm, string? Hinweis) {
    /// <summary>Rückfragen und Antworten in ihrer Reihenfolge. Null, solange niemand nachgefragt hat.</summary>
    public IReadOnlyList<Nachricht>? Nachrichten { get; init; }
}

/// <param name="Nr">Zählt je Meldung ab 1.</param>
public sealed record Nachricht(int Nr, DateTime Um, bool VomKunden, string Text);

/// <summary>Eine Nachricht, wie der Betreuer sie sieht.</summary>
/// <param name="AngekommenUm">Bei einer Frage, wann der Client sie gespeichert hatte. Bei einer Antwort, wann der Betreuer sie gelesen hat.</param>
public sealed record Gespraechszeile(Nachricht Nachricht, DateTime? AngekommenUm);

/// <param name="Id">Vom Absender erzeugt. Dieselbe Id noch einmal zu senden, legt nichts Neues an.</param>
public sealed record NeueNachricht(Guid Id, string? Text);

/// <param name="Id">Nur Ziffern.</param>
/// <param name="Hinweis">Etwa "Dienst läuft nicht".</param>
public sealed record Fernziel(string Name, string Id, string? Hinweis) {
    public bool IstTeamViewer() => Name.StartsWith("TeamViewer", StringComparison.OrdinalIgnoreCase);

    public string Programm() => IstTeamViewer() ? "TeamViewer" : "AnyDesk";

    /// <summary>Öffnet das passende Programm mit dieser ID. Null, wenn die Id etwas anderes als Ziffern enthält.</summary>
    public string? Adresse() => Id.Length is >= 7 and <= 12 && Id.All(char.IsAsciiDigit) ? (IstTeamViewer() ? "teamviewer10://control?device=" : "anydesk:") + Id : null;

    public string LesbareId() => Lesbar(Id);

    /// <summary>In Dreiergruppen von rechts, wie AnyDesk und TeamViewer sie selbst anzeigen: 1 234 567 890.</summary>
    public static string Lesbar(string id) {
        var teile = new List<string>();
        for (var ende = id.Length; ende > 0; ende -= 3) {
            teile.Insert(0, id[Math.Max(0, ende - 3)..ende]);
        }
        return string.Join(' ', teile);
    }
}

public static partial class Mailadresse {
    /// <summary>Bewusst eng: Nur eine Adresse, ohne Namen und ohne Zeichen, die in einem mailto-Link etwas bedeuten.</summary>
    public static bool Gueltig(string? adresse) => adresse is { Length: <= Grenzen.Mail } && Muster().IsMatch(adresse);

    /// <summary>Öffnet eine neue E-Mail im Mailprogramm. Null, wenn die Adresse nicht stimmen kann.</summary>
    public static string? Link(string? adresse, string abgleichnummer) => !Gueltig(adresse) ? null
        : $"mailto:{Uri.EscapeDataString(adresse!).Replace("%40", "@", StringComparison.Ordinal)}?subject={Uri.EscapeDataString($"Deine Meldung {abgleichnummer}".TrimEnd())}";

    [GeneratedRegex(@"\A[\p{L}\p{Nd}.!#$'*+/=^_`{|}~-]+@[\p{L}\p{Nd}-]+(\.[\p{L}\p{Nd}-]+)+\z")]
    private static partial Regex Muster();
}

public static class Serveradresse {
    /// <summary>Ohne HTTPS könnte jeder im Netz mitlesen. Nur zum Ausprobieren auf demselben PC geht es ohne.</summary>
    public static bool Erlaubt(string? adresse) => Uri.TryCreate(adresse, UriKind.Absolute, out var a) &&
        (a.Scheme == Uri.UriSchemeHttps || (a.Scheme == Uri.UriSchemeHttp && a.IsLoopback));
}

/// <summary>Was der Empfänger beim Betreuer erfährt. Von der Diagnose gehören nur die IDs für die Fernwartung dazu.</summary>
public sealed record BetreuerMeldung(
    Guid Id, string Kunde, Dringlichkeit Dringlichkeit, string Text, string? Rueckruf, string Abgleichnummer,
    DateTime GeschriebenUm, DateTime EingegangenUm, bool HatScreenshot,
    MeldungsStatus Status, DateTime StatusUm, Weg? BestaetigtPer, DateTime? RueckrufUm, string? Hinweis,
    IReadOnlyList<Fernziel> AnyDesk) {
    /// <summary>Getrennt von AnyDesk: Ein älteres SendHelp hielte die ID sonst für eine von AnyDesk.</summary>
    public IReadOnlyList<Fernziel> TeamViewer { get; init; } = [];
    public IReadOnlyList<Fernziel> Zugaenge() => [.. AnyDesk, .. TeamViewer];
    /// <summary>Was der Kunde auf Rückfragen geantwortet und der Betreuer noch nicht gelesen hat.</summary>
    public string? Antwort { get; init; }
    /// <summary>Der Kunde möchte eine Antwort an diese Adresse.</summary>
    public string? Mail { get; init; }
    public DateTime? AntwortUm { get; init; }
    /// <summary>Name des Computers. Null bei selbst notierten Meldungen ohne Computer.</summary>
    public string? Rechner { get; init; }
    /// <summary>Alle Nachrichten in ihrer Reihenfolge. Null, wenn der Kunde nichts davon sähe: Die Meldung ist erledigt oder selbst notiert.</summary>
    public IReadOnlyList<Gespraechszeile>? Gespraech { get; init; }
}

/// <summary>Was der Betreuer über den Computer zu einer Meldung weiß. Kommt erst auf Nachfrage, die Liste bleibt klein.</summary>
/// <param name="Stand">Von wann die Angaben sind. Fehlen sie in dieser Meldung, stammen sie aus der letzten früheren. Null, wenn es keine gibt.</param>
/// <param name="Auffaellig">Etwa "Neustart steht aus".</param>
public sealed record Computerangaben(
    string Rechner, string Benutzer, DateTime? Stand, IReadOnlyList<string> Auffaellig, IReadOnlyList<DiagnoseGruppe> Gruppen);

/// <param name="Stand">Beim nächsten Aufruf als "seit" mitgeben.</param>
/// <param name="Weitere">Es gibt mehr Änderungen, als in eine Antwort passen: gleich noch einmal fragen.</param>
public sealed record BetreuerListe(long Stand, bool Weitere, IReadOnlyList<BetreuerMeldung> Meldungen);

public sealed record StatusAenderung(MeldungsStatus? Status, DateTimeOffset? RueckrufUm, string? Hinweis);

public sealed record FehlerAntwort(string Fehler);
