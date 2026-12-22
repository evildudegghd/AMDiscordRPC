# AppleMusicRpc

Discord Rich Presence for Apple Music and iTunes on Windows. · [Deutsch](#deutsch)

## Features

- Title, artist, album, cover and progress bar
- Clickable title and artist, buttons for song and album
- Paused state
- Tray menu: playback controls, volume, copy links, show status, autostart
- English and German, following the Windows display language

## Requirements

- Windows 10 (2004) or newer
- Discord desktop app
- Apple Music app or iTunes
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) to build, .NET 10 Desktop Runtime to run

## Setup

1. Create an application named `Apple Music` in the [Discord Developer Portal](https://discord.com/developers/applications).
2. Put its Application ID into `ClientId` in `Program.cs`.
3. Under **Rich Presence → Art Assets**, upload two images named `applemusic` and `itunes`.
4. Build:

```
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
```

The EXE is in `bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\`. An optional `icon.ico` next to the project file is used as the app icon.

## Notes

- Discord may hide your own buttons from you. Others can see them.
- Playlists and the next track are not shown.
- Titles and artists are sent to the iTunes Search API to find links and covers.

## Deutsch

Discord Rich Presence für Apple Music und iTunes unter Windows.

**Funktionen:** Titel, Künstler, Album, Cover, Fortschritt, anklickbare Links, Buttons, Pausiert-Status, Tray-Menü (Steuerung, Lautstärke, Links kopieren, Status anzeigen, Autostart).

**Einrichtung:** Anwendung im Discord Developer Portal anlegen, Application ID bei `ClientId` eintragen, die Art Assets `applemusic` und `itunes` hochladen und mit dem obigen Befehl bauen.

**Hinweise:** Eigene Buttons sind für dich eventuell unsichtbar. Titel und Künstler werden für Links und Cover an die iTunes Search API gesendet.

## Disclaimer

Unofficial project, not affiliated with or endorsed by Apple or Discord. Apple Music and iTunes are trademarks of Apple Inc.
