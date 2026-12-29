using SendHelp.Vertrag;

namespace SendHelp.Oberflaeche;

/// <summary>Technische Angaben: Gruppen mit Überschrift, darunter Name und Wert in zwei Spalten.</summary>
public sealed class Datenblatt : Lesefeld {
    private IReadOnlyList<DiagnoseGruppe> _gruppen = [];
    private string _leer = "";

    /// <summary>Breite der Spalte mit den Namen.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int Spalte { get; init; } = 200;

    public Datenblatt() => AccessibleName = "Technische Angaben";

    public bool Gefuellt => _gruppen.Count > 0;

    /// <param name="leer">Steht dort, wenn es keine Gruppen gibt.</param>
    public void Zeigen(IReadOnlyList<DiagnoseGruppe> gruppen, string leer = "") {
        (_gruppen, _leer) = (gruppen, leer);
        Aendern(gruppen.Count == 0 ? leer : AlsText());
    }

    public string AlsText() => string.Join(Environment.NewLine + Environment.NewLine, _gruppen.Select(g => string.Join(Environment.NewLine,
        [.. g.Titel.Length > 0 ? new[] { g.Titel } : [], .. g.Werte.Select(w => $"{w.Name}: {w.Wert}".TrimEnd(' ', ':'))])));

    protected override void Schreiben() {
        if (_gruppen.Count == 0) {
            Absatz(_leer, Schrift, AppTheme.SubtleText, 0, 0);
        }
        foreach (var g in _gruppen) {
            if (g.Titel.Length > 0) {
                Absatz(g.Titel, Ui.HeaderFont, AppTheme.Text, 0, 0);
            }
            foreach (var w in g.Werte) {
                Absatz(Einzeilig(w.Name), $"\t{Einzeilig(w.Wert)}", Schrift, Dpi.S(Spalte));
            }
            Absatz("", Ui.BaseFont, AppTheme.Text, 0, 0);
        }
    }

    // Sonst verlöre die zweite Zeile ihre Spalte.
    private static string Einzeilig(string text) => text.ReplaceLineEndings(" ").Replace('\t', ' ');
}
