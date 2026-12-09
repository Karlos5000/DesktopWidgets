# Desktop Widgets

[English](README.md) · **Deutsch**

Sparsame Desktop-Widgets für Windows 11 (C#, WPF): Uhr, Wetterstation, Kalender, Aufgaben, Notizen, Musik, Schnellstarter und System-Monitor.

![Alle Widgets (englische Oberfläche)](docs/widgets.png)

![Horizontale Wetterstation und Schnellstarter-Leiste](docs/horizontal.png)

## Installieren

`DesktopWidgets-win-Setup.exe` aus dem [neuesten Release](https://github.com/Karlos5000/DesktopWidgets/releases/latest) laden und starten.
Die Setup-Datei ist nicht signiert, daher kann Windows SmartScreen warnen ("Weitere Informationen" → "Trotzdem ausführen").
Fehlt die .NET 10 Desktop Runtime, installiert das Setup sie mit.

## Funktionen

- **Uhr:** horizontal oder vertikal, Sekunden, Weltzeit, Countdown (Weihnachten/Silvester), Stoppuhr, Timer, Wecker, Kalenderwoche und österreichische Feiertage
- **Wetter:** 1–14 Tage, horizontal oder vertikal, Messwerte von Wetterstationen, Sonne/UV, Mondphase, Luft/Pollen, amtliche Warnungen (Österreich, Deutschland)
- **Kalender:** Monatsansicht (Sonn- und österreichische Feiertage markiert), Termine anlegen und löschen (Google Kalender, Outlook.com oder nur auf diesem PC) mit Erinnerung, Geburtstage; jeder Block ausblendbar, horizontal oder vertikal
- **Aufgaben:** mehrere Listen (Google Tasks, Microsoft To Do, Nextcloud oder nur auf diesem PC), abhaken, Fälligkeit, Erinnerung am Fälligkeitstag
- **Notizen:** die Titel aus der Nextcloud-App "Notizen" nach Kategorie; öffnen, ändern, kopieren, neu anlegen, löschen (mit Rückfrage)
- **Musik:** zeigt und steuert, was in Spotify, Browser oder anderen Playern läuft; Radiosender suchen (radio-browser.info) oder eigene Stream-Adresse, als Favorit abspielen, mit Anzeige des laufenden Titels (wenn der Sender ihn mitschickt)
- **Radiowecker:** jeder Wecker der Uhr kann statt des Wecktons einen Radio-Favoriten spielen, langsam lauter; ist der Sender nicht erreichbar, klingelt der normale Weckton. Für den Standby stellen Wecker einen Aktivierungszeitgeber (Windows muss ihn erlauben)
- **Schnellstarter:** Symbole für Programme, Ordner, Dateien und Webseiten; Gruppen, Anzahl nebeneinander einstellbar, Hineinziehen ins Widget
- **System-Monitor:** CPU, RAM, Grafikkarten, Netzwerk, Laufwerke, die Programme mit der meisten Last, Laufzeit, Papierkorb (Klick: öffnen oder leeren) und GPU-Temperatur; Balken oder Verlaufskurve
- Kalender, Aufgaben, Notizen, Musik und Schnellstarter behalten eine einstellbare Höhe (Inhalt scrollt), damit sich Widgets bündig anreihen lassen
- Looks "Modern", "LCD" und "Glas", eine Grundfarbe für alle Widgets (Hex oder Farbwähler), einstellbarer Live-Blur, Größe je Widget 50–150 %, Positionen fixierbar
- Tray-Menü: Widgets ein/aus, Autostart, Updates
- Oberfläche auf Deutsch oder Englisch (Einstellungen → Allgemein)

Einstellungen und Positionen liegen in `%APPDATA%\DesktopWidgets`.

## Konten (freiwillig)

Für Google oder Outlook braucht die App eine eigene App-Registrierung (kostenlos), die unter Einstellungen → Konten eingetragen wird:

- **Google:** in der [Cloud Console](https://console.cloud.google.com) ein Projekt anlegen, "Google Calendar API" und "Google Tasks API" aktivieren, OAuth-Client vom Typ "Desktop-App" erstellen. Client-ID und Client-Schlüssel eintragen.
- **Outlook (privates Microsoft-Konto):** im [Azure-Portal](https://portal.azure.com) eine App für persönliche Konten registrieren, Plattform "Mobil- und Desktopanwendungen" mit `http://localhost`. Nur die Anwendungs-ID eintragen.
- **Nextcloud (Aufgaben und Notizen):** unter Nextcloud → Einstellungen → Sicherheit ein App-Passwort erzeugen und mit Server-Adresse und Benutzername eintragen. Keine App-Registrierung nötig. Boards der Deck-App erscheinen als Aufgabenliste; neue Karten kommen in die erste Spalte.

Welche Kalender eines Kontos angezeigt werden, ist dort abwählbar. Angemeldet wird im Browser. Die Anmeldung wird für den Windows-Benutzer verschlüsselt gespeichert.

## Bauen

```powershell
dotnet build DesktopWidgets -c Release
```

Installer bauen und als GitHub-Release veröffentlichen:

```powershell
.\release.ps1 -Version 1.0.1 -Publish
```

## Datenquellen

[Open-Meteo](https://open-meteo.com) (CC BY 4.0), [GeoSphere Austria](https://data.hub.geosphere.at) (CC BY 4.0),
Deutscher Wetterdienst via [Bright Sky](https://brightsky.dev), Warnungen: GeoSphere Austria und DWD, METAR von [aviationweather.gov](https://aviationweather.gov).

## Lizenz

[MIT](LICENSE)
