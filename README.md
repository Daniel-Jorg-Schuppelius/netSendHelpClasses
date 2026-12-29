# netSendHelpClasses

Was [SendHelp](https://github.com/Daniel-Jorg-Schuppelius/SendHelp) (Betreuer) und [GetHelp](https://github.com/Daniel-Jorg-Schuppelius/GetHelp) (Kunde) gemeinsam haben.

| Projekt | Inhalt |
|---|---|
| `src/SendHelp.Vertrag` | Datenklassen der Schnittstelle `/api/v1` |
| `src/SendHelp.Oberflaeche` | Chat, Computerangaben und Programmsymbol |
| `tests` | Prüfung der Anzeigen |

Allgemeine Fenster und Eingabefelder kommen aus [netDesktopClasses](https://github.com/DSchuppelius/netDesktopClasses). Der Dienst in
[SendHelpWeb](https://github.com/Daniel-Jorg-Schuppelius/SendHelpWeb) hat eine eigene Fassung der Datenklassen: Neue Felder gehören in beide, und ältere
Programme müssen weiter passen.

## Benutzen

Beide Bibliotheken liegen als Submodule nebeneinander in `bibliotheken`. netSendHelpClasses findet netDesktopClasses im Ordner daneben.

## Bauen

```powershell
git clone https://github.com/DSchuppelius/netDesktopClasses ../netDesktopClasses
dotnet test
```

## Lizenz

[Apache 2.0](LICENSE)
