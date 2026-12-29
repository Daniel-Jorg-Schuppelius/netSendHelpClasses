using System.Drawing;
using DesktopClasses.Oberflaeche;
using SendHelp.Vertrag;

namespace SendHelp.Oberflaeche.Tests;

public sealed class AnzeigeTests {
    [Fact]
    public void ComputerangabenWerdenZerlegtUndUnbekanntesBleibtStehen() {
        static Systemzeile Zeile(string gruppe, string name, string wert) => Assert.Single(Systemzeile.Deuten(new DiagnoseGruppe(gruppe, "", [new(name, wert)])));

        var voll = Zeile(DiagnoseSchluessel.Leistung, "Laufwerk C", "9,4 von 237,9 GB frei (4%)");
        Assert.Equal(("4 % frei", "9,4 von 237,9 GB frei", 96, Systemstand.Fehler), (voll.Wert, voll.Zusatz, voll.Belegt, voll.Stand));
        Assert.Equal((55, Systemstand.Normal), (Zeile(DiagnoseSchluessel.Leistung, "Laufwerk D", "4,5 von 10,0 GB frei (45%)").Belegt!.Value, Zeile(DiagnoseSchluessel.Leistung, "Laufwerk D", "1,0 von 10,0 GB frei (10%)").Stand));
        var fern = Zeile(DiagnoseSchluessel.Fernwartung, "AnyDesk", "1 234 567 890 (Dienst läuft nicht)");
        Assert.Equal(("1 234 567 890", "1234567890", "Dienst läuft nicht", Systemstand.Warnung), (fern.Wert, fern.Kopie, fern.Zusatz, fern.Stand));
        var netz = Zeile(DiagnoseSchluessel.Netzwerk, "Ethernet", "10.0.0.17, 10.0.0.18, Gateway keins, DNS 10.0.0.2, 1000 MBit/s");
        Assert.Equal(("10.0.0.17, 10.0.0.18", "Gateway keins, DNS 10.0.0.2, 1000 MBit/s"), (netz.Wert, netz.Zusatz));
        Assert.Equal(Systemstand.Warnung, Zeile(DiagnoseSchluessel.Windows, "Neustart ausstehend", "ja").Stand);
        Assert.Equal("Papierstau", Systemzeile.Deuten(new DiagnoseGruppe(DiagnoseSchluessel.Drucker, "", [new("PDF", "kein Fehler gemeldet, Standarddrucker"), new("Flur", "Papierstau")]))[0].Zusatz);

        var lang = Zeile(DiagnoseSchluessel.Netzwerk, "LAN", "10.0.0.17, Gateway 10.0.0.1, DNS 10.0.0.2, fd66:19::111, 10.0.0.3, fe80::1%4, 1000 MBit/s");
        Assert.Equal(("Gateway 10.0.0.1, DNS 10.0.0.2, 10.0.0.3, 1000 MBit/s", true), (lang.Zusatz, lang.Kopie.Contains("fd66", StringComparison.Ordinal)));
        Assert.Equal("Gateway keins, DNS keins, 10000 MBit/s", Zeile(DiagnoseSchluessel.Netzwerk, "vEthernet", "172.24.0.1, Gateway keins, DNS fec0:0:0:ffff::1, fec0:0:0:ffff::2, fec0:0:0:ffff::3, 10000 MBit/s").Zusatz);
        Assert.Equal("Gateway keins, DNS fd66::1, 100 MBit/s", Zeile(DiagnoseSchluessel.Netzwerk, "nur 6", "172.24.0.1, Gateway keins, DNS fd66::1, 100 MBit/s").Zusatz);
        Assert.Equal(["Modell: M1", "Grafik: RX", "Nicht ermittelt: Hersteller, Seriennummer"], Systemzeile.Deuten(new DiagnoseGruppe(DiagnoseSchluessel.Geraet, "",
            [new("Hersteller", "nicht ermittelt"), new("Modell", "M1"), new("Seriennummer", "nicht ermittelt"), new("Grafik", "RX"), new("Grafik", "RX")])).Select(z => $"{z.Name}: {z.Wert}"));

        // Was der Kunde schickt, kann alles sein: Nichts davon darf verschwinden oder stören.
        foreach (var (gruppe, wert) in new[] { (DiagnoseSchluessel.Leistung, "9 GB frei (999%)"), (DiagnoseSchluessel.Leistung, "300 %"), (DiagnoseSchluessel.Fernwartung, "nicht gefunden"), (DiagnoseSchluessel.Netzwerk, "fe80::1"), ("neu", "Wert"), (DiagnoseSchluessel.Leistung, "nicht ermittelt") }) {
            var z = Zeile(gruppe, "Name", wert);
            Assert.Equal(("Name", wert, wert, (int?)null), (z.Name, z.Wert, z.Kopie, z.Belegt));
        }
    }

    [Fact]
    public void ComputerblattZeigtJedeAngabeUndKlapptLangeListenAuf() => Oberflaeche(() => {
        using var blatt = new Computerblatt { Size = new Size(620, 700) };
        _ = blatt.Handle;
        blatt.Zeigen([
            new(DiagnoseSchluessel.Fernwartung, "Fernwartung", [new("AnyDesk", "123 456 789")]),
            new(DiagnoseSchluessel.Fehler, "Fehler", [.. Enumerable.Range(1, 9).Select(i => new DiagnoseWert($"Quelle {i}", "2-mal, zuletzt 01.02. 10:00 (System)"))]),
        ], hinweise: ["Neustart steht aus"]);
        var liste = blatt.AccessibilityObject;
        Assert.Equal((1 + 5 + 1, "Fernwartung, AnyDesk: 123 456 789"), (liste.GetChildCount(), liste.GetChild(0)!.Name));
        Assert.Equal("Fehler, Alle 9 zeigen", liste.GetChild(6)!.Name);
        using var bild = new Bitmap(620, 700);
        blatt.DrawToBitmap(bild, new Rectangle(Point.Empty, bild.Size));
        Assert.All(Enumerable.Range(0, 7), i => Assert.True(Bunt(bild, blatt.RectangleToClient(liste.GetChild(i)!.Bounds)) > 60, $"Angabe {i} ist leer."));
        liste.GetChild(6)!.DoDefaultAction();
        Assert.Equal((1 + 9 + 1, "Fehler, Weniger zeigen"), (liste.GetChildCount(), liste.GetChild(10)!.Name));
        Assert.Contains("Quelle 9: 2-mal", blatt.AlsText(), StringComparison.Ordinal);
    });

    [Fact]
    public void UeberblickZeigtNummerNameUndZustandUndBehauptetNichtsZuFrueh() => Oberflaeche(() => {
        using var blatt = new Computerblatt(mitUeberblick: true) { Size = new Size(760, 480) };
        _ = blatt.Handle;
        var liste = blatt.AccessibilityObject;
        string[] Kacheln(string windows, string laufwerk) {
            DiagnoseGruppe[] gruppen = [
                new(DiagnoseSchluessel.Fernwartung, "Fernwartung", [new("AnyDesk (alt)", "111 222 333 (Dienst läuft nicht)"), new("AnyDesk", "123 456 789")]),
                new(DiagnoseSchluessel.Geraet, "Gerät", [new("Rechnername", "PC-07")]),
                new(DiagnoseSchluessel.Windows, "Windows", [windows.Length > 0 ? new("Neustart ausstehend", windows) : new(Computerblatt.Liest, "")]),
                new(DiagnoseSchluessel.Leistung, "Leistung", [new("Laufwerk C", laufwerk), new("Datenträger", "SSD A, meldet OK"), new("Datenträger", "SSD B, meldet OK"), new("Datenträger", "SSD C, meldet Pred Fail")]),
            ];
            blatt.Zeigen(gruppen, hinweise: Systemzeile.Auffaelliges(gruppen));
            return [.. Enumerable.Range(0, 3).Select(i => liste.GetChild(i)!.Name!)];
        }
        const string platz = "100,0 von 200,0 GB frei (50%)", voll = "1,0 von 200,0 GB frei (1%)";
        Assert.Equal(["AnyDesk-Nummer, 123 456 789", "Computername, PC-07", "Zustand, wird geprüft …"], Kacheln("", platz));
        Assert.Equal("Zustand, Nichts auffällig", Kacheln("nein", platz)[2]);
        Assert.Equal("Zustand, Nicht alles prüfbar", Kacheln("nein", "nicht ermittelt")[2]);
        Assert.Equal("Zustand, Neustart steht aus", Kacheln("ja", platz)[2]);
        Assert.Equal("Zustand, Laufwerk C: nur 1 % frei", Kacheln("nein", voll)[2]);
        Assert.Equal("Zustand, 2 Auffälligkeiten", Kacheln("ja", voll)[2]);

        var angaben = Enumerable.Range(0, liste.GetChildCount()).Select(i => liste.GetChild(i)!.Name).ToList();
        Assert.Contains("Leistung, Datenträger: 2 melden OK: SSD A, SSD B", angaben);
        Assert.Contains("Leistung, Datenträger: SSD C, meldet Pred Fail", angaben);
        Assert.Contains("SSD A, meldet OK", blatt.AlsText(), StringComparison.Ordinal);
    });

    [Theory]
    [InlineData("123 456 789", "AnyDesk-Nummer, 123 456 789")]
    [InlineData("123 456 789 (Dienst läuft nicht)", "TeamViewer-ID, 987 654 321")]
    public void UeberblickNimmtTeamViewerWennAnyDeskNichtLaeuft(string anydesk, string kachel) => Oberflaeche(() => {
        using var blatt = new Computerblatt(mitUeberblick: true) { Size = new Size(760, 480) };
        _ = blatt.Handle;
        blatt.Zeigen([new(DiagnoseSchluessel.Fernwartung, "Fernwartung", [new("AnyDesk", anydesk), new("TeamViewer", "987 654 321")])]);
        Assert.Equal(kachel, blatt.AccessibilityObject.GetChild(0)!.Name);
    });

    [Fact]
    public void BlasenStehenJeAufIhrerSeiteUndZeigenIhrenText() => Oberflaeche(() => {
        using var blasen = new Sprechblasen { Size = new Size(500, 300) };
        _ = blasen.Handle;
        blasen.Zeigen([new(false, "Muster, 09:00", "Der Drucker druckt nicht."), new(true, "Du, 09:05", "Welcher?")]);
        using var bild = new Bitmap(500, 300);
        blasen.DrawToBitmap(bild, new Rectangle(Point.Empty, bild.Size));
        var liste = blasen.AccessibilityObject;
        Assert.Equal((2, "Du, 09:05: Welcher?"), (liste.GetChildCount(), liste.GetChild(1)!.Name));
        var lage = Enumerable.Range(0, 2).Select(i => blasen.RectangleToClient(liste.GetChild(i)!.Bounds)).ToArray();
        Assert.Equal((0, 500), (lage[0].Left, lage[1].Right));
        Assert.All(lage, l => Assert.True(Bunt(bild, Rectangle.Inflate(l, -10, -6)) > 100));
    });

    [Fact]
    public void DasNeuesteStehtGanzImBildAuchWennDasFensterKleinerWird() => Oberflaeche(() => {
        using var fenster = new Form { ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.Manual, Location = new Point(-5000, 0), ClientSize = new Size(763, 292) };
        var seite = new Panel { Dock = DockStyle.Fill };
        var blasen = new Sprechblasen { Size = new Size(763, 292), Anchor = Ui.AnchorAll };
        seite.Size = blasen.Size;
        seite.Controls.Add(blasen);
        fenster.Controls.Add(seite);
        fenster.Show();
        // Die letzte Nachricht passt erst in eine Zeile und braucht im schmaleren Fenster zwei.
        blasen.Zeigen([new(true, "a", "Eins"), new(false, "b", "Zwei"), new(true, "c", "Drei"),
            new(false, "d", "Danke. Hast du den Toner schon einmal herausgenommen und wieder eingesetzt?")]);
        seite.Visible = false;
        fenster.ClientSize = new Size(500, 197);
        seite.Visible = true;
        Application.DoEvents();
        Assert.Equal(blasen.Height, blasen.RectangleToClient(blasen.AccessibilityObject.GetChild(3)!.Bounds).Bottom);
    });

    /// <summary>So viele Bildpunkte unterscheiden sich vom Grund.</summary>
    private static int Bunt(Bitmap bild, Rectangle flaeche) {
        var grund = bild.GetPixel(flaeche.Left, flaeche.Top);
        return Enumerable.Range(flaeche.Top, flaeche.Height).Sum(y => Enumerable.Range(flaeche.Left, flaeche.Width).Count(x => bild.GetPixel(x, y) != grund));
    }

    private static void Oberflaeche(Action test) {
        Exception? fehler = null;
        var faden = new Thread(() => {
            try {
                test();
            } catch (Exception e) {
                fehler = e;
            }
        });
        faden.SetApartmentState(ApartmentState.STA);
        faden.Start();
        faden.Join();
        if (fehler is not null) {
            throw new InvalidOperationException(fehler.Message, fehler);
        }
    }
}
