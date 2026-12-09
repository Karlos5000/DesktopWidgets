# Desktop Widgets

**English** · [Deutsch](README.de.md)

Lightweight desktop widgets for Windows 11 (C#, WPF): clock, weather station, calendar, tasks, notes, music, launcher and system monitor.
The interface is available in English and German.

![All widgets](docs/widgets.png)

![Horizontal weather station and launcher bar](docs/horizontal.png)

## Install

Download `DesktopWidgets-win-Setup.exe` from the [latest release](https://github.com/Karlos5000/DesktopWidgets/releases/latest) and run it.
The setup is not signed, so Windows SmartScreen may warn you ("More info" → "Run anyway").
If the .NET 10 Desktop Runtime is missing, the setup installs it too.

All widgets live in one tray icon. Right-click it to switch widgets on and off, right-click a widget for its settings.

## Features

- **Clock:** horizontal or vertical, seconds, world time, countdown (Christmas, New Year), stopwatch, timer, alarms, week number and Austrian public holidays
- **Weather:** 1–14 days, horizontal or vertical, measurements from weather stations, sun and UV, moon phase, air and pollen, official warnings (Austria, Germany)
- **Calendar:** month view (Sundays and Austrian holidays marked), create and delete events (Google Calendar, Outlook.com or only on this PC) with reminders, birthdays; every block can be hidden
- **Tasks:** several lists (Google Tasks, Microsoft To Do, Nextcloud or only on this PC), tick off, due dates, reminder on the due day
- **Notes:** the titles from the Nextcloud "Notes" app by category; open, change, copy, create and delete (with confirmation)
- **Music:** shows and controls what plays in Spotify, the browser or other players; search internet radio stations (radio-browser.info) or add your own stream address, with the current song title if the station sends it
- **Radio alarm:** every alarm can play a favourite station instead of the alarm sound, slowly getting louder; if the station is not reachable, the normal sound rings. Alarms set a wake timer for standby (Windows has to allow it)
- **Launcher:** icons for programs, folders, files and web pages; groups, adjustable size, drag and drop onto the widget; can be used as a thin bar
- **System monitor:** CPU, RAM, graphics cards with video memory, network, drives, programs with the most load, uptime, recycle bin (click to open or empty) and GPU temperature; bars or curves
- Looks "Modern", "LCD" and "Glass", one base colour for all widgets (hex or colour picker), adjustable live blur, size of each widget 50–150 %, positions can be locked
- Calendar, tasks, notes, music and launcher keep an adjustable height (the content scrolls), so widgets line up neatly
- Language: English or German, switch under Settings → General (the first start follows the Windows language)

![Settings](docs/settings.png)

Settings and positions are stored in `%APPDATA%\DesktopWidgets`.

## Accounts (optional)

For Google or Outlook the app needs your own app registration (free), entered under Settings → Accounts:

- **Google:** create a project in the [Cloud Console](https://console.cloud.google.com), enable "Google Calendar API" and "Google Tasks API", create an OAuth client of type "Desktop app". Enter client ID and client secret.
- **Outlook (personal Microsoft account):** register an app for personal accounts in the [Azure portal](https://portal.azure.com), platform "Mobile and desktop applications" with `http://localhost`. Enter only the application ID.
- **Nextcloud (tasks and notes):** create an app password under Nextcloud → Settings → Security and enter it with server address and user name. No app registration needed. Boards of the Deck app appear as task lists; new cards go into the first column.

You can choose which calendars of an account are shown. Sign-in happens in the browser. The sign-in is stored encrypted for your Windows user.

## Build

```powershell
dotnet build DesktopWidgets -c Release
```

Build the installer and publish it as a GitHub release:

```powershell
.\release.ps1 -Version 1.0.1 -Publish
```

## Data sources

[Open-Meteo](https://open-meteo.com) (CC BY 4.0), [GeoSphere Austria](https://data.hub.geosphere.at) (CC BY 4.0),
German Weather Service via [Bright Sky](https://brightsky.dev), warnings: GeoSphere Austria and DWD, METAR from [aviationweather.gov](https://aviationweather.gov).

## License

[MIT](LICENSE)
