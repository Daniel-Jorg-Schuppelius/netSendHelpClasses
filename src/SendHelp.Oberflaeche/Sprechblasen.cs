namespace SendHelp.Oberflaeche;

/// <param name="Selbst">Vom Benutzer dieses Programms. Steht rechts.</param>
/// <param name="Kopf">Wer und wann.</param>
public sealed record Blase(bool Selbst, string Kopf, string Text, bool Neu = false);

/// <summary>Ein Gespräch als Sprechblasen. In GetHelp und SendHelp gleich, nur stehen die eigenen Nachrichten je auf der anderen Seite.</summary>
public sealed class Sprechblasen : ScrollHostPanel {
    private const TextFormatFlags Einzeilig = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
    private const TextFormatFlags Mehrzeilig = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl;
    private static readonly Font Schrift = Dpi.Font("Segoe UI", 10F);
    private static readonly int Innen = Dpi.S(12), Abstand = Dpi.S(8), Kopfhoehe = Dpi.S(18);
    private readonly ContextMenuStrip _menue = new() { Renderer = new ThemedMenuRenderer() };
    private IReadOnlyList<Blase> _blasen = [];
    private Rectangle[] _lage = [];
    private Blase? _gemeint;

    public Sprechblasen() {
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        (AutoScroll, TabStop, AccessibleName) = (true, true, "Verlauf des Gesprächs");
        _menue.Items.Add("Nachricht kopieren", null, (_, _) => Zwischenablage.Kopieren(_gemeint!.Text));
        _menue.Items.Add("Ganzes Gespräch kopieren", null, (_, _) => Zwischenablage.Kopieren(AlsText()));
    }

    public IReadOnlyList<Blase> Blasen => _blasen;

    /// <summary>Kommt etwas dazu, rückt es ins Bild. Ändert sich nur der Stand einer Nachricht, bleibt die Stelle.</summary>
    public void Zeigen(IReadOnlyList<Blase> blasen) {
        if (blasen.SequenceEqual(_blasen)) {
            return;
        }
        var stelle = blasen.Count == _blasen.Count && blasen.Zip(_blasen).All(p => p.First.Text == p.Second.Text) ? -AutoScrollPosition.Y : (int?)null;
        _blasen = blasen;
        Rechnen();
        if (stelle is { } y) {
            AutoScrollPosition = new Point(0, y);
        } else {
            AnsEnde();
        }
    }

    /// <summary>Zum Anfang der letzten Nachricht. Passt sie ganz hinein, ist das zugleich das Ende.</summary>
    public void AnsEnde() {
        if (_lage is [.., var letzte]) {
            PerformLayout(); // Wer mitten im Vergrößern umbricht, scrollt sonst nur bis zur alten Höhe.
            AutoScrollPosition = new Point(0, letzte.Top);
        }
    }

    public string AlsText() => string.Join(Environment.NewLine + Environment.NewLine, _blasen.Select(b => $"{b.Kopf}{Environment.NewLine}{b.Text}"));

    private void Rechnen() {
        // Platz für die Bildlaufleiste nur, wenn sie erscheint. Sonst endeten die Blasen vor dem rechten Rand.
        var hoehe = Rechnen(Width);
        if (hoehe > Height) {
            hoehe = Rechnen(Width - SystemInformation.VerticalScrollBarWidth - Dpi.S(6));
        }
        AutoScrollMinSize = new Size(0, hoehe);
        Invalidate();
    }

    private int Rechnen(int breite) {
        var hoechstens = Math.Max(Dpi.S(120), Math.Min(breite * 4 / 5, Dpi.S(560)));
        var y = 0;
        _lage = new Rectangle[_blasen.Count];
        for (var i = 0; i < _lage.Length; i++) {
            var b = _blasen[i];
            var text = TextRenderer.MeasureText(b.Text, Schrift, new Size(hoechstens - 2 * Innen, int.MaxValue), Mehrzeilig);
            var kopf = TextRenderer.MeasureText(b.Kopf, Ui.BaseFont, Size.Empty, Einzeilig).Width;
            var blase = Math.Min(hoechstens, Math.Max(text.Width, kopf) + 2 * Innen + 2);
            _lage[i] = new Rectangle(b.Selbst ? breite - blase : 0, y, blase, Kopfhoehe + text.Height + 2 * Abstand);
            y = _lage[i].Bottom + Abstand;
        }
        return Math.Max(0, y - Abstand);
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        for (var i = 0; i < _lage.Length; i++) {
            var (b, flaeche) = (_blasen[i], _lage[i]);
            flaeche.Offset(AutoScrollPosition);
            if (!flaeche.IntersectsWith(e.ClipRectangle)) {
                continue;
            }
            var grund = b.Selbst ? AppTheme.NavSelected : AppTheme.SurfaceAlt;
            using (var form = AppTheme.RoundedPath(new Rectangle(flaeche.X, flaeche.Y, flaeche.Width - 1, flaeche.Height - 1), Dpi.S(8)))
            using (var fuellung = new SolidBrush(grund))
            using (var rand = new Pen(b.Neu ? AppTheme.Accent : b.Selbst ? grund : AppTheme.Separator)) {
                g.FillPath(fuellung, form);
                g.DrawPath(rand, form);
            }
            var innen = Rectangle.Inflate(flaeche, -Innen, -Abstand);
            TextRenderer.DrawText(g, b.Kopf, Ui.BaseFont, innen with { Height = Kopfhoehe }, AppTheme.Blend(AppTheme.Text, grund, 0.7f), Einzeilig | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, b.Text, Schrift, new Rectangle(innen.X, innen.Y + Kopfhoehe, innen.Width, innen.Height - Kopfhoehe), AppTheme.Text, Mehrzeilig);
        }
        if (Focused && ShowFocusCues) {
            ControlPaint.DrawFocusRectangle(g, ClientRectangle);
        }
    }

    protected override void OnSizeChanged(EventArgs e) {
        base.OnSizeChanged(e);
        if (Width > 0 && Height > 0) {
            Rechnen();
            AnsEnde();
        }
    }

    protected override void OnVisibleChanged(EventArgs e) {
        base.OnVisibleChanged(e);
        if (Visible) {
            AnsEnde(); // Solange es verborgen war, ließ es sich nicht verschieben.
        }
    }

    protected override void OnMouseDown(MouseEventArgs e) {
        base.OnMouseDown(e);
        Focus();
        var stelle = new Point(e.X, e.Y - AutoScrollPosition.Y);
        if (e.Button == MouseButtons.Right && Array.FindIndex(_lage, l => l.Contains(stelle)) is >= 0 and var i) {
            _gemeint = _blasen[i];
            _menue.ForeColor = AppTheme.Text;
            _menue.Show(this, e.Location);
        }
    }

    protected override void OnGotFocus(EventArgs e) {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e) {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e) {
        base.OnKeyDown(e);
        if (e is { Control: true, KeyCode: Keys.C }) {
            Zwischenablage.Kopieren(AlsText());
            return;
        }
        var oben = -AutoScrollPosition.Y;
        int? ziel = e.KeyCode switch {
            Keys.Up => oben - Dpi.S(40),
            Keys.Down => oben + Dpi.S(40),
            Keys.PageUp => oben - Height,
            Keys.PageDown => oben + Height,
            Keys.Home => 0,
            Keys.End => AutoScrollMinSize.Height,
            _ => null,
        };
        if (ziel is { } y) {
            AutoScrollPosition = new Point(0, Math.Max(0, y));
        }
    }

    protected override void Dispose(bool disposing) {
        if (disposing) {
            _menue.Dispose();
        }
        base.Dispose(disposing);
    }

    // Gezeichneter Text wäre für die Sprachausgabe sonst nicht da.
    protected override AccessibleObject CreateAccessibilityInstance() => new Zugang(this);

    private sealed class Zugang(Sprechblasen feld) : ControlAccessibleObject(feld) {
        public override AccessibleRole Role => AccessibleRole.List;
        public override int GetChildCount() => feld._blasen.Count;
        public override AccessibleObject? GetChild(int index) => index >= 0 && index < feld._blasen.Count ? new Zeile(feld, this, index) : null;
    }

    private sealed class Zeile(Sprechblasen feld, AccessibleObject liste, int index) : AccessibleObject {
        public override string? Name => index < feld._blasen.Count ? $"{feld._blasen[index].Kopf}: {feld._blasen[index].Text}" : null;
        public override AccessibleRole Role => AccessibleRole.ListItem;
        public override AccessibleObject Parent => liste;
        public override Rectangle Bounds {
            get {
                if (index >= feld._lage.Length) {
                    return Rectangle.Empty;
                }
                var lage = feld._lage[index];
                lage.Offset(feld.AutoScrollPosition);
                return feld.RectangleToScreen(lage);
            }
        }
    }
}
