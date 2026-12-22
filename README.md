# AppleMusicRpc

Discord Rich Presence for Apple Music and iTunes on Windows. 

### [Für deutsche Übersetzung hier klicken!](README.de.md)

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
> [!NOTE]
> Please search the icon online, rename it to `icon.ico` and save it in the same folder as the repo.

## Disclaimer

Unofficial project, not affiliated with or endorsed by Apple or Discord. Apple Music and iTunes are trademarks of Apple Inc.
