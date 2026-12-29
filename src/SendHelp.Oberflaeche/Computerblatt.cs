using System.Drawing.Drawing2D;
using SendHelp.Vertrag;

namespace SendHelp.Oberflaeche;

/// <summary>
/// Die Angaben zu einem Computer als Karten nach Themen. In GetHelp und SendHelp gleich. Ein Klick auf eine
/// Angabe kopiert sie; mit der Tastatur wählen die Pfeile, und die Eingabetaste kopiert.
/// </summary>
public sealed class Computerblatt : ScrollHostPanel {
    /// <summary>Drucker und Ereignisse können Dutzende sein. Mehr zeigt erst ein Klick.</summary>
    private const int Zuerst = 5;
    /// <summary>Steht als Angabe da, bis ein Abschnitt gelesen ist.</summary>
    public const string Liest = "wird gelesen …";
    private const TextFormatFlags Einzeilig = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
    private const TextFormatFlags Mehrzeilig = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl;
    private static readonly Font Schrift = Dpi.Font("Segoe UI", 9.75F), Fett = Dpi.Font("Segoe UI Semibold", 9.75F), Nummernschrift = Dpi.Font("Segoe UI Semibold", 15F);
    private static readonly int Rand = Dpi.S(16), Luecke = Dpi.S(12), Kopfhoehe = Dpi.S(42), Zeile = Dpi.S(18), Balken = Dpi.S(6), Kachelhoehe = Dpi.S(72);

    private sealed record Karte(string Schluessel, string Titel, IconKind Symbol, IReadOnlyList<Systemzeile> Zeilen, bool Kachel = false);

    /// <param name="Angabe">Fehlt bei "Alle zeigen".</param>
    private sealed record Platz(int Karte, Systemzeile? Angabe, Rectangle Lage, string Text);

    private readonly System.Windows.Forms.Timer _kopiert = new() { Interval = 1500 };
    private readonly HashSet<string> _offen = [];
    private readonly bool _mitUeberblick;
    private IReadOnlyList<DiagnoseGruppe> _gruppen = [];
    private IReadOnlyList<string> _hinweise = [];
    private Karte[] _karten = [];
    private Rectangle[] _flaechen = [], _marken = [];
    private Platz[] _plaetze = [];
    private string _leer = "";
    private int _unter = -1, _gewaehlt = -1, _fertig = -1;

    /// <param name="mitUeberblick">Oben stehen Nummer, Name und Zustand als Kacheln, damit niemand danach suchen muss. Der Empfänger hat dafür seinen Kopf.</param>
    public Computerblatt(bool mitUeberblick = false) {
        _mitUeberblick = mitUeberblick;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        (AutoScroll, TabStop, AccessibleName) = (true, true, "Technische Angaben");
        _kopiert.Tick += (_, _) => {
            _kopiert.Stop();
            _fertig = -1;
            Invalidate();
        };
    }

    public bool Gefuellt => _gruppen.Count > 0;

    /// <param name="leer">Steht dort, wenn es keine Angaben gibt.</param>
    /// <param name="hinweise">Was auffällt. Steht über allen Karten.</param>
    public void Zeigen(IReadOnlyList<DiagnoseGruppe> gruppen, string leer = "", IReadOnlyList<string>? hinweise = null) {
        hinweise ??= [];
        if (leer == _leer && hinweise.SequenceEqual(_hinweise) && Zusammen(gruppen) == AlsText()) {
            return; // Sonst spränge die Ansicht bei jeder Nachfrage nach oben.
        }
        (_gruppen, _leer, _hinweise, _unter, _gewaehlt, _fertig) = (gruppen, leer, hinweise, -1, -1, -1);
        _karten = [.. _mitUeberblick ? Ueberblick(gruppen, hinweise) : [], .. gruppen.Where(g => g.Werte.Count > 0).Select(g => new Karte(g.Schluessel, g.Titel, Symbol(g.Schluessel), Systemzeile.Deuten(g)))
            .Where(k => !(_mitUeberblick && k is { Schluessel: DiagnoseSchluessel.Fernwartung, Zeilen: [{ Gross: true, Stand: Systemstand.Normal }] }))]; // Steht schon oben.
        Rechnen();
    }

    private static IEnumerable<Karte> Ueberblick(IReadOnlyList<DiagnoseGruppe> gruppen, IReadOnlyList<string> hinweise) {
        IReadOnlyList<Systemzeile> Zeilen(string schluessel) => gruppen.FirstOrDefault(g => g.Schluessel == schluessel) is { } g ? Systemzeile.Deuten(g) : [];
        static Karte Kachel(string titel, Systemzeile zeile, IconKind symbol = IconKind.Copy) => new("überblick", titel, symbol, [zeile with { Name = titel, Gross = true }], Kachel: true);

        var liest = gruppen.Any(g => g.Werte is [{ Name: Liest }]);
        var nummern = Zeilen(DiagnoseSchluessel.Fernwartung);
        var nummer = nummern.FirstOrDefault(z => z is { Gross: true, Stand: Systemstand.Normal }) ?? nummern.FirstOrDefault(z => z.Gross);
        var name = Zeilen(DiagnoseSchluessel.Geraet).FirstOrDefault(z => z.Name == "Rechnername");
        if (nummer is not null || nummern.Count > 0) {
            yield return Kachel(nummer?.Name.StartsWith("TeamViewer", StringComparison.Ordinal) == true ? "TeamViewer-ID" : "AnyDesk-Nummer", nummer ?? new Systemzeile("", nummern[0].Name == Liest ? Liest : nummern[0].Wert, "", Systemstand.Leise, null, nummern[0].Wert));
        }
        yield return Kachel("Computername", name ?? new Systemzeile("", Environment.MachineName, "", Systemstand.Normal, null, Environment.MachineName));
        var zustand = hinweise.Count switch {
            0 => liest ? "wird geprüft …" : Ungeprueft(gruppen) ? "Nicht alles prüfbar" : "Nichts auffällig",
            1 => hinweise[0],
            var zahl => $"{zahl} Auffälligkeiten",
        };
        yield return Kachel("Zustand", new Systemzeile("", zustand, "", hinweise.Count > 0 ? Systemstand.Warnung : liest ? Systemstand.Leise : Systemstand.Normal, null, hinweise.Count > 0 ? string.Join(", ", hinweise) : zustand),
            hinweise.Count > 0 ? IconKind.Warning : liest ? IconKind.Info : IconKind.CheckCircle);
    }

    // Nur was in den Zustand eingeht. Eine fehlende Seriennummer ist kein Mangel.
    private static bool Ungeprueft(IReadOnlyList<DiagnoseGruppe> gruppen) => gruppen.Any(g => g.Schluessel is DiagnoseSchluessel.Windows or DiagnoseSchluessel.Leistung
        && g.Werte.Any(w => w.Wert == Systemzeile.NichtErmittelt && (w.Name == "Status" || w.Name.StartsWith("Laufwerk", StringComparison.Ordinal))));

    public string AlsText() => Zusammen(_gruppen);

    private static string Zusammen(IReadOnlyList<DiagnoseGruppe> gruppen) => string.Join(Environment.NewLine + Environment.NewLine, gruppen.Select(g => string.Join(Environment.NewLine,
        [.. g.Titel.Length > 0 ? new[] { g.Titel } : [], .. g.Werte.Select(w => $"{w.Name}: {w.Wert}".TrimEnd(' ', ':'))])));

    private static IconKind Symbol(string schluessel) => schluessel switch {
        DiagnoseSchluessel.Fernwartung => IconKind.Remote,
        DiagnoseSchluessel.Geraet => IconKind.Monitor,
        DiagnoseSchluessel.Windows => IconKind.Windows,
        DiagnoseSchluessel.Leistung => IconKind.Disk,
        DiagnoseSchluessel.Netzwerk => IconKind.Network,
        DiagnoseSchluessel.Drucker => IconKind.Printer,
        DiagnoseSchluessel.Fehler => IconKind.Warning,
        _ => IconKind.Info,
    };

    // Geschätzt statt gemessen: Sonst wechselten die Karten die Spalte, während GetHelp noch liest.
    private static int Gewicht(Karte karte) => karte.Schluessel switch {
        DiagnoseSchluessel.Fernwartung => 4,
        DiagnoseSchluessel.Geraet => 11,
        DiagnoseSchluessel.Windows => 7,
        DiagnoseSchluessel.Leistung => 9,
        DiagnoseSchluessel.Drucker => 9,
        DiagnoseSchluessel.Fehler => 9,
        DiagnoseSchluessel.Netzwerk => 5,
        _ => 2 + karte.Zeilen.Count,
    };

    // Das Wichtigste nach oben, gleich in welcher Reihenfolge es kam.
    private static int Rang(Karte karte) => Array.IndexOf([DiagnoseSchluessel.Fernwartung, DiagnoseSchluessel.Leistung, DiagnoseSchluessel.Windows,
        DiagnoseSchluessel.Netzwerk, DiagnoseSchluessel.Geraet, DiagnoseSchluessel.Drucker, DiagnoseSchluessel.Fehler], karte.Schluessel) is >= 0 and var i ? i : 99;

    private void Rechnen() {
        var hoehe = Rechnen(Width);
        if (hoehe > Height) {
            hoehe = Rechnen(Width - SystemInformation.VerticalScrollBarWidth - Dpi.S(6));
        }
        AutoScrollMinSize = new Size(0, hoehe);
        Invalidate();
    }

    private int Rechnen(int breite) {
        var y = 0;
        var x = 0;
        _marken = [.. _hinweise.Select(h => {
            var b = Math.Min(breite, TextRenderer.MeasureText(h, Fett, Size.Empty, Einzeilig & ~TextFormatFlags.EndEllipsis).Width + Dpi.S(22));
            if (x > 0 && x + b > breite) {
                (x, y) = (0, y + Dpi.S(32));
            }
            var lage = new Rectangle(x, y, b, Dpi.S(26));
            x += b + Dpi.S(8);
            return lage;
        })];
        var oben = _marken is [.., var letzte] ? letzte.Bottom + Luecke : 0;

        _flaechen = new Rectangle[_karten.Length];
        var plaetze = new List<Platz>();
        var kacheln = _karten.Count(k => k.Kachel);
        if (kacheln > 0) {
            var nebeneinander = Math.Clamp(breite / Dpi.S(200), 1, kacheln);
            var je = (breite - (nebeneinander - 1) * Luecke) / nebeneinander;
            for (var i = 0; i < kacheln; i++) {
                var platz = new Rectangle(i % nebeneinander * (je + Luecke), oben + i / nebeneinander * (Kachelhoehe + Luecke), je, Kachelhoehe);
                _flaechen[i] = platz;
                plaetze.Add(new Platz(i, _karten[i].Zeilen[0], Rectangle.Inflate(platz, -Dpi.S(8), -Dpi.S(8)), $"{_karten[i].Zeilen[0].Wert} {_karten[i].Zeilen[0].Zusatz}".Trim()));
            }
            oben = _flaechen[kacheln - 1].Bottom + Luecke;
        }

        var spalten = Math.Clamp(breite / Dpi.S(280), 1, 3);
        var spalte = (breite - (spalten - 1) * Luecke) / spalten;
        var (unten, gewicht) = (Enumerable.Repeat(oben, spalten).ToArray(), new int[spalten]);
        foreach (var i in Enumerable.Range(kacheln, _karten.Length - kacheln).OrderBy(i => Rang(_karten[i]))) {
            var s = Array.IndexOf(gewicht, gewicht.Min());
            gewicht[s] += Gewicht(_karten[i]);
            var flaeche = new Rectangle(s * (spalte + Luecke), unten[s], spalte, 0);
            flaeche.Height = Fuellen(i, flaeche, plaetze) - flaeche.Y;
            _flaechen[i] = flaeche;
            unten[s] = flaeche.Bottom + Luecke;
        }
        _plaetze = [.. plaetze];
        return _karten.Length == 0 ? 0 : unten.Max() - Luecke + 1;
    }

    private int Fuellen(int nr, Rectangle flaeche, List<Platz> plaetze) {
        var karte = _karten[nr];
        var y = flaeche.Y + Kopfhoehe;
        var breite = flaeche.Width - 2 * Rand;
        var kurz = karte.Zeilen.Count > Zuerst + 1 && (karte.Schluessel is DiagnoseSchluessel.Drucker or DiagnoseSchluessel.Fehler or DiagnoseSchluessel.Netzwerk);
        foreach (var z in kurz && !_offen.Contains(karte.Schluessel) ? karte.Zeilen.Take(Zuerst) : karte.Zeilen) {
            var h = z.Gross ? Dpi.S(48) + (z.Zusatz.Length > 0 ? Zeile : 0)
                : z.Belegt is not null ? Zeile + Dpi.S(6) + Balken + (z.Zusatz.Length > 0 && !Daneben(z, breite) ? Zeile + Dpi.S(2) : 0)
                : Math.Max(Zeile, Hoch(z.Wert, z.Stand == Systemstand.Warnung ? Fett : Schrift, breite - Namensspalte(z, breite))) + (z.Zusatz.Length > 0 ? Hoch(z.Zusatz, Ui.BaseFont, breite - Namensspalte(z, breite)) : 0);
            h += Dpi.S(z.Belegt is null ? 8 : 12);
            plaetze.Add(new Platz(nr, z, new Rectangle(flaeche.X + Dpi.S(8), y, flaeche.Width - Dpi.S(16), h), $"{z.Name}: {z.Wert} {z.Zusatz}".Trim(' ', ':')));
            y += h;
        }
        if (kurz) {
            var text = _offen.Contains(karte.Schluessel) ? "Weniger zeigen" : $"Alle {karte.Zeilen.Count} zeigen";
            plaetze.Add(new Platz(nr, null, new Rectangle(flaeche.X + Dpi.S(8), y, flaeche.Width - Dpi.S(16), Dpi.S(26)), text));
            y += Dpi.S(26);
        }
        return y + Dpi.S(8);
    }

    /// <summary>Passt die Menge noch zwischen Namen und Anteil, spart das je Laufwerk eine Zeile.</summary>
    private static bool Daneben(Systemzeile z, int breite) => Breit(z.Name, Schrift) + Breit(z.Zusatz, Ui.BaseFont) + Breit(z.Wert, Fett) + 2 * Luecke <= breite;

    private static int Breit(string text, Font schrift) => TextRenderer.MeasureText(text, schrift, Size.Empty, Einzeilig & ~TextFormatFlags.EndEllipsis).Width;

    private static int Hoch(string text, Font schrift, int breite) => TextRenderer.MeasureText(text, schrift, new Size(Math.Max(1, breite), int.MaxValue), Mehrzeilig).Height;

    private static int Namensspalte(Systemzeile z, int breite) => z.Name.Length == 0 ? 0 : Math.Min(Dpi.S(128), breite * 2 / 5);

    // Ein langer Computername soll in der Kachel ganz lesbar bleiben.
    private static Font Passend(string text, int breite) => Breit(text, Nummernschrift) <= breite ? Nummernschrift : Fett;

    private static Color Farbe(Systemstand stand) => stand switch {
        Systemstand.Warnung => AppTheme.Warning,
        Systemstand.Fehler => AppTheme.Error,
        Systemstand.Leise => AppTheme.SubtleText,
        _ => AppTheme.Text,
    };

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (_karten.Length == 0) {
            TextRenderer.DrawText(g, _leer, Schrift, new Rectangle(0, 0, Math.Min(Width, Dpi.S(560)), Height), AppTheme.SubtleText, Mehrzeilig);
        }
        for (var i = 0; i < _marken.Length; i++) {
            var lage = Verschoben(_marken[i]);
            var grund = AppTheme.Blend(AppTheme.Warning, AppTheme.Background, 0.16f);
            Flaeche(g, lage, Dpi.S(13), grund, grund);
            TextRenderer.DrawText(g, _hinweise[i], Fett, Rectangle.Inflate(lage, -Dpi.S(11), 0), AppTheme.Warning, Einzeilig | TextFormatFlags.VerticalCenter);
        }
        for (var i = 0; i < _karten.Length; i++) {
            var lage = Verschoben(_flaechen[i]);
            if (!lage.IntersectsWith(e.ClipRectangle)) {
                continue;
            }
            Flaeche(g, lage, Dpi.S(8), AppTheme.SurfaceAlt, AppTheme.CardBorder);
            if (_karten[i].Kachel) {
                continue;
            }
            Icons.Draw(g, _karten[i].Symbol, new RectangleF(lage.X + Rand, lage.Y + Dpi.S(12), Dpi.S(18), Dpi.S(18)), AppTheme.SubtleText);
            TextRenderer.DrawText(g, _karten[i].Titel, Ui.HeaderFont, new Rectangle(lage.X + Rand + Dpi.S(27), lage.Y, lage.Width - 2 * Rand - Dpi.S(27), Kopfhoehe), AppTheme.Text, Einzeilig | TextFormatFlags.VerticalCenter);
        }
        for (var i = 0; i < _plaetze.Length; i++) {
            var lage = Verschoben(_plaetze[i].Lage);
            if (lage.IntersectsWith(e.ClipRectangle)) {
                Zeichnen(g, i, lage);
            }
        }
    }

    private void Zeichnen(Graphics g, int nr, Rectangle lage) {
        var gewaehlt = nr == _gewaehlt && Focused;
        if (nr == _unter || gewaehlt) {
            Flaeche(g, lage, Dpi.S(5), AppTheme.NavHover, gewaehlt ? AppTheme.Accent : AppTheme.NavHover);
        }
        var innen = Rectangle.Inflate(lage, -Dpi.S(8), 0);
        if (_plaetze[nr].Angabe is not { } z) {
            TextRenderer.DrawText(g, _plaetze[nr].Text, Ui.BaseFont, innen, AppTheme.Link, Einzeilig | TextFormatFlags.VerticalCenter);
            return;
        }
        var y = innen.Y + Dpi.S(4);
        if (z.Gross) {
            TextRenderer.DrawText(g, z.Name, Ui.BaseFont, new Rectangle(innen.X, y, innen.Width, Zeile), AppTheme.SubtleText, Einzeilig);
            TextRenderer.DrawText(g, z.Wert, Passend(z.Wert, innen.Width - Dpi.S(28)), new Rectangle(innen.X, y + Zeile - Dpi.S(2), innen.Width - Dpi.S(28), Dpi.S(32)),
                _karten[_plaetze[nr].Karte].Kachel ? Farbe(z.Stand) : AppTheme.Text, Einzeilig | TextFormatFlags.VerticalCenter);
            if (z.Zusatz.Length > 0 && !_karten[_plaetze[nr].Karte].Kachel) {
                TextRenderer.DrawText(g, z.Zusatz, Fett, new Rectangle(innen.X, y + Dpi.S(48), innen.Width, Zeile), Farbe(z.Stand), Einzeilig);
            }
        } else if (z.Belegt is { } belegt) {
            var farbe = z.Stand == Systemstand.Normal ? AppTheme.Accent : Farbe(z.Stand);
            TextRenderer.DrawText(g, z.Name, Schrift, innen with { Y = y, Height = Zeile }, AppTheme.Text, Einzeilig);
            TextRenderer.DrawText(g, z.Wert, Fett, innen with { Y = y, Height = Zeile }, Farbe(z.Stand), Einzeilig | TextFormatFlags.Right);
            var spur = new Rectangle(innen.X, y + Zeile + Dpi.S(5), innen.Width, Balken);
            Flaeche(g, spur, Balken / 2, AppTheme.Track, AppTheme.Track);
            if (belegt > 0) {
                Flaeche(g, spur with { Width = Math.Max(Balken, spur.Width * belegt / 100) }, Balken / 2, farbe, farbe);
            }
            TextRenderer.DrawText(g, z.Zusatz, Ui.BaseFont, Daneben(z, innen.Width)
                ? new Rectangle(innen.X + Breit(z.Name, Schrift) + Luecke, y + Dpi.S(1), innen.Width, Zeile)
                : new Rectangle(innen.X, spur.Bottom + Dpi.S(3), innen.Width, Zeile), AppTheme.SubtleText, Einzeilig);
        } else {
            var links = Namensspalte(z, innen.Width);
            var schrift = z.Stand == Systemstand.Warnung ? Fett : Schrift;
            var breite = innen.Width - links;
            var hoch = Math.Max(Zeile, Hoch(z.Wert, schrift, breite));
            if (links > 0) {
                TextRenderer.DrawText(g, z.Name, Schrift, new Rectangle(innen.X, y, (z.Wert.Length == 0 ? innen.Width : links - Dpi.S(8)), Zeile), AppTheme.SubtleText, Einzeilig);
            }
            var zusatzWarnt = z is { Name: "", Stand: Systemstand.Warnung };
            TextRenderer.DrawText(g, z.Wert, zusatzWarnt ? Schrift : schrift, new Rectangle(innen.X + links, y, breite, hoch), zusatzWarnt ? AppTheme.Text : Farbe(z.Stand), Mehrzeilig);
            TextRenderer.DrawText(g, z.Zusatz, Ui.BaseFont, new Rectangle(innen.X + links, y + hoch, breite, lage.Height), zusatzWarnt ? AppTheme.Warning : AppTheme.SubtleText, Mehrzeilig);
        }
        if (nr == _fertig) {
            var breite = TextRenderer.MeasureText("Kopiert", Fett, Size.Empty, Einzeilig & ~TextFormatFlags.EndEllipsis).Width + Dpi.S(16);
            var schild = new Rectangle(lage.Right - breite - Dpi.S(4), lage.Y + (lage.Height - Dpi.S(22)) / 2, breite, Dpi.S(22));
            Flaeche(g, schild, Dpi.S(5), AppTheme.Success, AppTheme.Success);
            TextRenderer.DrawText(g, "Kopiert", Fett, schild, AppTheme.SurfaceAlt, Einzeilig | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        } else if (z.Gross) {
            var symbol = _karten[_plaetze[nr].Karte] is { Kachel: true } k ? k.Symbol : IconKind.Copy;
            Icons.Draw(g, symbol, new RectangleF(innen.Right - Dpi.S(20), y + Dpi.S(20), Dpi.S(18), Dpi.S(18)),
                symbol == IconKind.CheckCircle ? AppTheme.Success : symbol == IconKind.Warning ? AppTheme.Warning : nr == _unter ? AppTheme.Text : AppTheme.SubtleText);
        }
    }

    private static void Flaeche(Graphics g, Rectangle lage, int ecke, Color grund, Color rand) {
        using var form = AppTheme.RoundedPath(new Rectangle(lage.X, lage.Y, Math.Max(1, lage.Width - 1), Math.Max(1, lage.Height - 1)), ecke);
        using var fuellung = new SolidBrush(grund);
        using var stift = new Pen(rand);
        g.FillPath(fuellung, form);
        g.DrawPath(stift, form);
    }

    private Rectangle Verschoben(Rectangle lage) {
        lage.Offset(AutoScrollPosition);
        return lage;
    }

    private void Ausloesen(int nr) {
        if (nr < 0 || nr >= _plaetze.Length) {
            return;
        }
        if (_plaetze[nr].Angabe is { } z) {
            Zwischenablage.Kopieren(z.Kopie);
            _fertig = nr;
            _kopiert.Stop();
            _kopiert.Start();
            Invalidate();
            return;
        }
        var karte = _karten[_plaetze[nr].Karte].Schluessel;
        var stelle = -AutoScrollPosition.Y;
        if (!_offen.Remove(karte)) {
            _offen.Add(karte);
        }
        (_unter, _gewaehlt, _fertig) = (-1, -1, -1);
        Rechnen();
        AutoScrollPosition = new Point(0, stelle);
    }

    protected override void OnSizeChanged(EventArgs e) {
        base.OnSizeChanged(e);
        if (Width > 0 && Height > 0) {
            Rechnen();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e) {
        base.OnMouseMove(e);
        var unter = Array.FindIndex(_plaetze, p => Verschoben(p.Lage).Contains(e.Location));
        if (unter != _unter) {
            _unter = unter;
            Cursor = unter >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e) {
        base.OnMouseLeave(e);
        (_unter, Cursor) = (-1, Cursors.Default);
        Invalidate();
    }

    protected override void OnMouseClick(MouseEventArgs e) {
        base.OnMouseClick(e);
        Focus();
        if (e.Button == MouseButtons.Left) {
            Ausloesen(Array.FindIndex(_plaetze, p => Verschoben(p.Lage).Contains(e.Location)));
        }
    }

    protected override void OnGotFocus(EventArgs e) {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e) {
        base.OnLostFocus(e);
        _gewaehlt = -1;
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e) {
        base.OnKeyDown(e);
        switch (e.KeyCode) {
            case Keys.Up or Keys.Down when _plaetze.Length > 0:
                _gewaehlt = Math.Clamp(_gewaehlt + (e.KeyCode == Keys.Down ? 1 : -1), 0, _plaetze.Length - 1);
                var lage = _plaetze[_gewaehlt].Lage;
                var oben = -AutoScrollPosition.Y;
                if (lage.Top < oben || lage.Bottom > oben + Height) {
                    AutoScrollPosition = new Point(0, lage.Top < oben ? Math.Max(0, lage.Top - Kopfhoehe) : lage.Bottom - Height + Luecke);
                }
                Invalidate();
                break;
            case Keys.Enter or Keys.Space:
                Ausloesen(_gewaehlt);
                break;
            case Keys.C when e.Control:
                if (_gewaehlt >= 0) {
                    Ausloesen(_gewaehlt);
                } else {
                    Zwischenablage.Kopieren(AlsText());
                }
                break;
            case Keys.PageUp or Keys.PageDown:
                AutoScrollPosition = new Point(0, Math.Max(0, -AutoScrollPosition.Y + (e.KeyCode == Keys.PageDown ? Height : -Height)));
                break;
        }
    }

    protected override void Dispose(bool disposing) {
        if (disposing) {
            _kopiert.Dispose();
        }
        base.Dispose(disposing);
    }

    // Gezeichneter Text wäre für die Sprachausgabe sonst nicht da.
    protected override AccessibleObject CreateAccessibilityInstance() => new Zugang(this);

    private sealed class Zugang(Computerblatt blatt) : ControlAccessibleObject(blatt) {
        public override AccessibleRole Role => AccessibleRole.List;
        public override string? Description => string.Join(", ", blatt._hinweise);
        public override int GetChildCount() => blatt._plaetze.Length;
        public override AccessibleObject? GetChild(int index) => index >= 0 && index < blatt._plaetze.Length ? new Eintrag(blatt, this, index) : null;
    }

    private sealed class Eintrag(Computerblatt blatt, AccessibleObject liste, int index) : AccessibleObject {
        private Platz? Platz => index < blatt._plaetze.Length ? blatt._plaetze[index] : null;
        public override string? Name => Platz is { } p ? $"{blatt._karten[p.Karte].Titel}, {p.Text}" : null;
        public override AccessibleRole Role => AccessibleRole.ListItem;
        public override AccessibleObject Parent => liste;
        public override string DefaultAction => Platz?.Angabe is null ? "Umschalten" : "Kopieren";
        public override void DoDefaultAction() => blatt.Ausloesen(index);
        public override Rectangle Bounds => Platz is { } p ? blatt.RectangleToScreen(blatt.Verschoben(p.Lage)) : Rectangle.Empty;
    }
}
