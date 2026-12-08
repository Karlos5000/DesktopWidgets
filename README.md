# Desktop Widgets

Sparsame Desktop-Widgets für Windows 11 (C#, WPF): Uhr und Wetterstation.

## Installieren

`DesktopWidgets-win-Setup.exe` aus dem [neuesten Release](https://github.com/Karlos5000/DesktopWidgets/releases/latest) laden und starten.
Die Setup-Datei ist nicht signiert, daher kann Windows SmartScreen warnen ("Weitere Informationen" → "Trotzdem ausführen").
Fehlt die .NET 10 Desktop Runtime, installiert das Setup sie mit.

## Funktionen

- **Uhr:** horizontal oder vertikal, Sekunden, Weltzeit, Countdown (Weihnachten/Silvester), Stoppuhr, Timer, Wecker, Kalenderwoche und österreichische Feiertage
- **Wetter:** 1–14 Tage, horizontal oder vertikal, Messwerte von Wetterstationen, Sonne/UV, Mondphase, Luft/Pollen
- Looks "Modern" und "LCD", einstellbarer Live-Blur, Größe je Widget 50–150 %, Positionen fixierbar
- Tray-Menü: Widgets ein/aus, Autostart, Updates

Einstellungen und Positionen liegen in `%APPDATA%\DesktopWidgets`.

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
Deutscher Wetterdienst via [Bright Sky](https://brightsky.dev), METAR von [aviationweather.gov](https://aviationweather.gov).

## Lizenz

[MIT](LICENSE)
