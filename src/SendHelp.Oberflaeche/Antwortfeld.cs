using SendHelp.Vertrag;

namespace SendHelp.Oberflaeche;

/// <summary>Was in einem Antwortfeld steht, samt dem Versuch, dessen Bestätigung vielleicht nur nicht ankam.</summary>
public sealed record Entwurf(string Text, NeueNachricht? LetzterVersuch);

/// <summary>Feld, Knopf und Fehlerzeile für eine Nachricht zu einer Meldung. Benutzen GetHelp und der Chat in SendHelp.</summary>
public sealed class Antwortfeld {
    private readonly ThemedTextBox _feld;
    private readonly ThemedButton _senden;
    private readonly Label _fehler;
    private readonly Func<Guid, NeueNachricht, Task<string?>> _antworten;
    private NeueNachricht? _letzterVersuch;

    public bool Sendet { get; private set; }

    public bool Angefangen => !string.IsNullOrWhiteSpace(_feld.Text);

    /// <param name="antworten">Liefert den Grund, wenn es nicht geklappt hat.</param>
    public Antwortfeld(ThemedTextBox feld, ThemedButton senden, Label fehler, Func<Guid, NeueNachricht, Task<string?>> antworten, string name = "Deine Antwort") {
        (_feld, _senden, _fehler, _antworten) = (feld, senden, fehler, antworten);
        _feld.WordWrap = true;
        _feld.MaxLength = Grenzen.Nachricht;
        _feld.AccessibleName = name;
        _feld.TextChanged += (_, _) => Erlauben();
        Erlauben();
    }

    public Entwurf Entwurf {
        get => new(_feld.Text, _letzterVersuch);
        set {
            (_feld.Text, _letzterVersuch, _fehler.Text) = (value.Text, value.LetzterVersuch, "");
            _feld.Select(_feld.TextLength, 0); // Sonst wäre beim ersten Betreten alles markiert, und der nächste Buchstabe löschte es.
        }
    }

    /// <returns>Ob die Antwort beim Server ist.</returns>
    public async Task<bool> SendenAsync(Guid meldung) {
        if (Sendet || !Angefangen) {
            return false; // Bedienhilfen lösen auch gesperrte Knöpfe aus.
        }
        var text = _feld.Text.Trim();
        // Kam nur die Bestätigung nicht an, erkennt der Server denselben Versuch an der Id.
        if (_letzterVersuch?.Text != text) {
            _letzterVersuch = new NeueNachricht(Guid.NewGuid(), text);
        }
        (Sendet, _feld.ReadOnly, _fehler.Text) = (true, true, "");
        Erlauben();
        var fehler = await _antworten(meldung, _letzterVersuch);
        if (_feld.IsDisposed) {
            return false;
        }
        (Sendet, _feld.ReadOnly) = (false, false);
        if (fehler is null) {
            Entwurf = new Entwurf("", null);
        } else {
            _fehler.ForeColor = AppTheme.Error;
            _fehler.Text = fehler;
        }
        Erlauben();
        return fehler is null;
    }

    private void Erlauben() => _senden.Enabled = !Sendet && Angefangen;
}
