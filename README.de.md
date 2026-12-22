# AppleMusicRpc

Discord Rich Presence für Apple Music und iTunes unter Windows. · [English](README.md)

## Funktionen

- Titel, Künstler, Album, Cover und Fortschrittsbalken
- Anklickbarer Titel und Künstler, Buttons für Song und Album
- Pausiert-Status
- Tray-Menü: Wiedergabesteuerung, Lautstärke, Links kopieren, Status anzeigen, Autostart
- Deutsch und Englisch, je nach Windows-Anzeigesprache

## Voraussetzungen

- Windows 10 (2004) oder neuer
- Discord-Desktop-App
- Apple-Music-App oder iTunes
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) zum Bauen, .NET 10 Desktop Runtime zum Ausführen

## Einrichtung

1. Im [Discord Developer Portal](https://discord.com/developers/applications) eine Anwendung namens `Apple Music` anlegen.
2. Deren Application ID bei `ClientId` in `Program.cs` eintragen.
3. Unter **Rich Presence → Art Assets** zwei Bilder mit den Namen `applemusic` und `itunes` hochladen.
4. Bauen:

```
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
```

Die EXE liegt in `bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\`. Eine optionale `icon.ico` neben der Projektdatei wird als App-Icon verwendet.

## Hinweise

- Discord blendet deine eigenen Buttons bei dir möglicherweise aus. Andere sehen sie.
- Playlists und der nächste Titel werden nicht angezeigt.
- Titel und Künstler werden an die iTunes Search API gesendet, um Links und Cover zu finden.

> [!NOTE]
> Icon bitte selbst im Internet suchen und als `icon.ico` im selben Ordner wie das Repository speichern.

## Haftungsausschluss

Inoffizielles Projekt, nicht mit Apple oder Discord verbunden oder von ihnen unterstützt. Apple Music und iTunes sind Marken von Apple Inc.
