using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DiscordRPC;
using Microsoft.Win32;
using NAudio.CoreAudioApi;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using SessionManager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using PlaybackStatus = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;
using Timer = System.Windows.Forms.Timer;
using RpcButton = DiscordRPC.Button;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(true, "AppleMusicRpc", out bool isFirst);
        if (!isFirst) return;

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayContext());
    }
}

internal sealed record Links(string? Track, string? Album, string? Artist, string? Artwork);

internal sealed record NowPlaying(
    string Title, string Artist, string Album, bool Playing, TimeSpan Duration, DateTime Start);

internal sealed class TrayContext : ApplicationContext
{
    // Application ID (https://discord.com/developers/applications/)
    private const string ClientId = "DEVID_FROM_DISCORD";

    private readonly DiscordRpcClient _client = new(ClientId);
    private readonly NotifyIcon _icon;
    private readonly Timer _timer = new() { Interval = 500 };

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(5) };

    private SessionManager? _manager;
    private readonly ToolStripMenuItem _current = new(L("Kein Titel", "No track")) { Enabled = false };

    private Session? _session;
    private Links? _links;
    private string? _linksTrack;
    private string? _lastTrack;
    private DateTime _lastStart;
    private bool _busy;
    private Task _lookup = Task.CompletedTask;
    private long _lookupStarted;
    private bool _useITunes;
    private bool _playing;
    private bool _showStatus = true;
    private bool _linksUpdated;
    private readonly Dictionary<string, Links> _cache = new();

    public TrayContext()
    {
        var titleLink = new ToolStripMenuItem(L("Titellink", "Track link"), null, (_, _) => Copy(_links?.Track));
        var albumLink = new ToolStripMenuItem(L("Albumlink", "Album link"), null, (_, _) => Copy(_links?.Album));
        var artistLink = new ToolStripMenuItem(L("Künstlerlink", "Artist link"), null, (_, _) => Copy(_links?.Artist));
        var copyMenu = new ToolStripMenuItem(L("Link kopieren", "Copy link"));
        copyMenu.DropDownItems.AddRange([titleLink, albumLink, artistLink]);

        var autostart = new ToolStripMenuItem("Autostart") { Checked = IsAutostartEnabled() };
        autostart.Click += (_, _) =>
        {
            SetAutostart(!autostart.Checked);
            autostart.Checked = IsAutostartEnabled();
        };

        var pause = new ToolStripMenuItem(L("Pause", "Pause"), null, async (_, _) => await TogglePauseAsync());
        var mute = new ToolStripMenuItem(L("Stumm", "Mute"), null, (_, _) => ToggleMute());

        var status = new ToolStripMenuItem(L("Status anzeigen", "Show status")) { Checked = true, CheckOnClick = true };
        status.CheckedChanged += (_, _) =>
        {
            _showStatus = status.Checked;
            if (!_showStatus) Clear();
        };

        var menu = new ContextMenuStrip();
        menu.Items.AddRange(
        [
            _current,
            new ToolStripSeparator(),
            new ToolStripLabel(L("Steuerung", "Controls")) { Enabled = false },
            new ToolStripMenuItem(L("Zurück", "Previous"), null, async (_, _) => await SkipAsync(false)),
            pause,
            new ToolStripMenuItem(L("Skippen", "Skip"), null, async (_, _) => await SkipAsync(true)),
            new ToolStripSeparator(),
            new ToolStripLabel(L("Lautstärke", "Volume")) { Enabled = false },
            new ToolStripMenuItem(L("Lauter", "Volume up"), null, (_, _) => ChangeVolume(0.1f)),
            new ToolStripMenuItem(L("Leiser", "Volume down"), null, (_, _) => ChangeVolume(-0.1f)),
            mute,
            new ToolStripSeparator(),
            copyMenu,
            status,
            autostart,
            new ToolStripMenuItem(L("Beenden", "Exit"), null, (_, _) => ExitThread())
        ]);
        menu.Opening += (_, _) =>
        {
            pause.Text = _playing
                ? L("Pause", "Pause") : L("Wiedergabe", "Play");
            mute.Checked = IsMuted();
            titleLink.Enabled = _links?.Track is not null;
            albumLink.Enabled = _links?.Album is not null;
            artistLink.Enabled = _links?.Artist is not null;
        };

        _icon = new NotifyIcon
        {
            Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? SystemIcons.Application,
            Text = "Apple Music RPC",
            ContextMenuStrip = menu,
            Visible = true
        };

        _client.Initialize();
        _timer.Tick += async (_, _) => await UpdateAsync();
        _timer.Start();
    }

    private async Task UpdateAsync()
    {
        if (_busy) return;
        _busy = true;

        try
        {
            NowPlaying? now = await ReadAppleMusicAsync();
            _useITunes = false;

            // iTunes nur, wenn Apple Music nicht spielt
            if (now is not { Playing: true } && ReadITunes() is { } iTunes && (now is null || iTunes.Playing))
            {
                now = iTunes;
                _useITunes = true;
            }

            if (_client.IsDisposed) return;
            _playing = now?.Playing ?? false;

            if (now is null)
            {
                Reset();
                return;
            }

            string artist = now.Artist;
            string album = now.Album;
            string track = $"{now.Title}|{artist}|{album}";

            if (track != _linksTrack)
            {
                _links = null;
                string label = $"{now.Title} – {artist}";
                if (label.Length > 60) label = label[..59] + "…";
                _current.Text = label.Replace("&", "&&");

                _linksTrack = track;
                _lookupStarted = Environment.TickCount64;
                _lookup = LoadLinksAsync(track, now.Title, artist, album);
            }

            if (!_showStatus || !now.Playing)
            {
                Clear();
                return;
            }

            // Kurz auf die Links warten, damit nur ein Discord-Update nötig ist
            if (!_lookup.IsCompleted && Environment.TickCount64 - _lookupStarted < 1500) return;

            DateTime start = now.Start;
            bool hasTimeline = now.Duration > TimeSpan.Zero;
            string key = track;

            bool unchanged = !_linksUpdated && key == _lastTrack &&
                             (!hasTimeline || (start - _lastStart).Duration() < TimeSpan.FromSeconds(2));
            if (unchanged) return;

            string? cover = _links?.Artwork is { Length: <= 256 } artwork ? artwork : null;
            string state = cover is not null || string.IsNullOrWhiteSpace(album)
                ? artist
                : $"{artist} - {album}";

            _client.SetPresence(new RichPresence
            {
                Type = ActivityType.Listening,
                Details = Fit(now.Title),
                DetailsUrl = _links?.Track is { Length: <= 256 } titleUrl ? titleUrl : null,
                State = Fit(state),
                StateUrl = _links?.Artist is { Length: <= 256 } artistUrl ? artistUrl : null,
                Timestamps = hasTimeline ? new Timestamps(start, start + now.Duration) : null,
                Buttons = Buttons(_links),
                Assets = new Assets
                {
                    LargeImageKey = cover,
                    // Mit Cover steht das Album in der dritten Zeile
                    LargeImageText = cover is null
                        ? null
                        : Fit(string.IsNullOrWhiteSpace(album) ? now.Title : album),
                    // Art-Asset-Namen aus dem Developer Portal
                    SmallImageKey = _useITunes ? "itunes" : "applemusic",
                    SmallImageText = _useITunes ? "iTunes" : "Apple Music"
                }
            });

            _lastTrack = key;
            _linksUpdated = false;
            _lastStart = start;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            _manager = null;
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task<NowPlaying?> ReadAppleMusicAsync()
    {
        _manager ??= await SessionManager.RequestAsync();
        _session = _manager.GetSessions().FirstOrDefault(s =>
            s.SourceAppUserModelId.Contains("AppleMusic", StringComparison.OrdinalIgnoreCase));
        if (_session is null) return null;

        var media = await _session.TryGetMediaPropertiesAsync();
        if (string.IsNullOrWhiteSpace(media?.Title)) return null;

        var timeline = _session.GetTimelineProperties();

        // Apple Music liefert "Interpret — Album" im Feld Artist
        string[] parts = media.Artist.Split(" — ");

        return new NowPlaying(
            media.Title,
            parts[0],
            parts.Length > 1 ? parts[1] : media.AlbumTitle,
            _session.GetPlaybackInfo().PlaybackStatus == PlaybackStatus.Playing,
            timeline.EndTime,
            (timeline.LastUpdatedTime - timeline.Position).UtcDateTime);
    }

    // iTunes nutzt nicht die Windows-Mediensteuerung, daher die COM-Schnittstelle
    private static NowPlaying? ReadITunes()
    {
        NowPlaying? result = null;
        WithITunes(app =>
        {
            object? current = app.CurrentTrack;
            if (current is null) return;

            try
            {
                dynamic track = current;
                string title = track.Name ?? "";
                if (string.IsNullOrWhiteSpace(title)) return;

                string artist = track.Artist ?? "";
                string album = track.Album ?? "";
                int duration = track.Duration;
                int position = app.PlayerPosition;
                int state = (int)app.PlayerState;

                result = new NowPlaying(title, artist, album, state == 1,
                    TimeSpan.FromSeconds(duration), DateTime.UtcNow - TimeSpan.FromSeconds(position));
            }
            finally
            {
                Marshal.FinalReleaseComObject(current);
            }
        });
        return result;
    }

    private static void WithITunes(Action<dynamic> action)
    {
        // Ohne diese Prüfung würde COM iTunes starten
        Process[] processes = Process.GetProcessesByName("iTunes");
        foreach (var process in processes) process.Dispose();
        if (processes.Length == 0) return;

        object? app = null;
        try
        {
            var type = Type.GetTypeFromProgID("iTunes.Application");
            if (type is null) return;
            app = Activator.CreateInstance(type);
            if (app is not null) action(app);
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
        finally
        {
            // Sofort freigeben, sonst blockiert das Tool das Beenden von iTunes
            if (app is not null) Marshal.FinalReleaseComObject(app);
        }
    }

    private async Task LoadLinksAsync(string track, string title, string artist, string album)
    {
        if (!_cache.TryGetValue(track, out Links? links))
        {
            links = await FindLinksAsync(title, artist, album);

            if (links is not null) _cache[track] = links;
        }

        // Titel inzwischen gewechselt
        if (track != _linksTrack) return;
        _links = links;
        _linksUpdated = true;
    }

    // Deutsch bei deutscher Windows-Anzeigesprache, sonst Englisch
    private static string L(string german, string english) =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de" ? german : english;

    // Links über die iTunes Search API
    private async Task<Links?> FindLinksAsync(string title, string artist, string album)
    {
        try
        {
            string country = RegionInfo.CurrentRegion.TwoLetterISORegionName.ToLowerInvariant();
            Log($"Suche: Titel='{title}' Interpret='{artist}' Album='{album}' Land={country}");

            // Mehrere Suchbegriffe, weil die Songsuche nicht jeden Titel findet
            JsonElement? hit = null;
            foreach (string term in new[] { $"{artist} {title}", $"{artist} {album}", title })
            {
                var results = await QueryAsync(
                    $"search?term={Uri.EscapeDataString(term)}&country={country}&media=music&entity=song&limit=50");
                hit = Pick(results, title, artist, album);
                Log($"Songsuche '{term}': {results.Count} Ergebnisse, Treffer={hit is not null}");
                if (hit is not null) break;
            }

            // Umweg über das Album und dessen Titelliste
            JsonElement? albumHit = null;
            if (hit is null)
            {
                var albums = await QueryAsync(
                    $"search?term={Uri.EscapeDataString($"{artist} {album}")}&country={country}&media=music&entity=album&limit=25");

                albumHit = albums
                    .Where(r => SameAlbum(Read(r, "collectionName"), album) && SameArtist(Read(r, "artistName"), artist))
                    .Select(r => (JsonElement?)r).FirstOrDefault();
                Log($"Albumsuche: {albums.Count} Ergebnisse, Treffer={albumHit is not null}");

                // Diskografie des Interpreten, falls auch die Albumsuche nichts findet
                if (albumHit is null)
                {
                    var artists = await QueryAsync(
                        $"search?term={Uri.EscapeDataString(artist)}&country={country}&media=music&entity=musicArtist&limit=10");

                    foreach (var candidate in artists.Where(r => SameArtist(Read(r, "artistName"), artist)).Take(3))
                    {
                        if (!candidate.TryGetProperty("artistId", out var artistId)) continue;

                        var discography = await QueryAsync(
                            $"lookup?id={artistId.GetInt64()}&country={country}&entity=album&limit=200");
                        albumHit = discography
                            .Where(r => SameAlbum(Read(r, "collectionName"), album))
                            .Select(r => (JsonElement?)r).FirstOrDefault();
                        Log($"Diskografie: {discography.Count} Einträge, Treffer={albumHit is not null}");
                        if (albumHit is not null) break;
                    }
                }

                if (albumHit is { } found && found.TryGetProperty("collectionId", out var collectionId))
                {
                    var songs = await QueryAsync(
                        $"lookup?id={collectionId.GetInt64()}&country={country}&entity=song&limit=200");
                    hit = Pick(songs, title, artist, album);
                    Log($"Titelliste: Treffer={hit is not null}");
                }
            }

            if ((hit ?? albumHit) is not { } result) return null;

            return new Links(
                // Eigene Songseite statt Albumseite mit markiertem Titel
                result.TryGetProperty("trackId", out var id)
                    ? $"https://music.apple.com/{country}/song/{id.GetInt64()}"
                    : null,
                SameAlbum(Read(result, "collectionName"), album) ? Url(Read(result, "collectionViewUrl")) : null,
                Url(Read(result, "artistViewUrl")),
                Url(Read(result, "artworkUrl100").Replace("100x100bb", "512x512bb")));

            static string? Url(string url) => url.Length is > 0 and <= 512 ? url : null;
        }
        catch (Exception ex)
        {
            Log($"Fehler: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    private async Task<List<JsonElement>> QueryAsync(string query)
    {
        var json = await _http.GetFromJsonAsync<JsonElement>($"https://itunes.apple.com/{query}");
        return json.GetProperty("results").EnumerateArray().ToList();
    }

    private static JsonElement? Pick(List<JsonElement> results, string title, string artist, string album)
    {
        var matches = results
            .Where(r => Same(Clean(Read(r, "trackName")), Clean(title)))
            .ToList();

        return matches.Where(r => SameAlbum(Read(r, "collectionName"), album)
                    && SameArtist(Read(r, "artistName"), artist))
                .Select(r => (JsonElement?)r).FirstOrDefault()
            ?? matches.Where(r => SameArtist(Read(r, "artistName"), artist))
                .Select(r => (JsonElement?)r).FirstOrDefault();
    }

    // Einer der Interpreten muss übereinstimmen, z. B. bei "A & B"
    private static bool SameArtist(string found, string wanted) =>
        wanted.Split(["&", ",", " x ", " feat. "], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(name => found.Contains(name, StringComparison.OrdinalIgnoreCase));

    private static bool SameAlbum(string found, string wanted) =>
        Same(Trim(found), Trim(wanted));

    private static string Trim(string album) =>
        Regex.Replace(Clean(album), @"\s+-\s+(Single|EP)$", "", RegexOptions.IgnoreCase);

    private static RpcButton[]? Buttons(Links? links)
    {
        var buttons = new List<RpcButton>();
        if (links?.Album is { } album)
            buttons.Add(new RpcButton { Label = L("Zum Album", "View album"), Url = album });
        if (links?.Track is { } track)
            buttons.Add(new RpcButton { Label = L("Auf Apple Music anhören", "Listen on Apple Music"), Url = track });
        return buttons.Count > 0 ? buttons.ToArray() : null;
    }

    private async Task SkipAsync(bool next)
    {
        try
        {
            if (_useITunes)
            {
                WithITunes(app =>
                {
                    if (next) app.NextTrack();
                    else app.BackTrack();
                });
                return;
            }

            if (_session is null) return;
            if (next) await _session.TrySkipNextAsync();
            else await _session.TrySkipPreviousAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
    }

    private async Task TogglePauseAsync()
    {
        try
        {
            if (_useITunes) WithITunes(app => app.PlayPause());
            else if (_session is not null) await _session.TryTogglePlayPauseAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
    }

    // Ändert nur die Lautstärke des Players im Windows-Mixer
    private void ChangeVolume(float delta) =>
        ForEachAudio(audio => audio.Volume = Math.Clamp(audio.Volume + delta, 0f, 1f));

    private bool IsMuted()
    {
        bool muted = false;
        ForEachAudio(audio => muted |= audio.Mute);
        return muted;
    }

    private void ToggleMute()
    {
        bool mute = !IsMuted();
        ForEachAudio(audio => audio.Mute = mute);
    }

    private void ForEachAudio(Action<SimpleAudioVolume> action)
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                using (device)
                {
                    var sessions = device.AudioSessionManager.Sessions;
                    for (int i = 0; i < sessions.Count; i++)
                    {
                        using var audio = sessions[i];
                        if (IsPlayer((int)audio.GetProcessID)) action(audio.SimpleAudioVolume);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
    }

    private bool IsPlayer(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return _useITunes
                ? process.ProcessName is "iTunes"
                : process.ProcessName is "AppleMusic" or "AMPLibraryAgent";
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "AppleMusicRpc";

    private static bool IsAutostartEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return string.Equals(key?.GetValue(RunValue) as string,
            $"\"{Environment.ProcessPath}\"", StringComparison.OrdinalIgnoreCase);
    }

    private static void SetAutostart(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue(RunValue, $"\"{Environment.ProcessPath}\"");
        else key.DeleteValue(RunValue, throwOnMissingValue: false);
    }

    private static void Copy(string? url)
    {
        if (url is null) return;
        try
        {
            Clipboard.SetText(url);
        }
        catch (ExternalException ex)
        {
            Debug.WriteLine(ex);
        }
    }

    private static string Read(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value.GetString() ?? "" : "";

    private static void Log(string message)
    {
        try
        {
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "AppleMusicRpc.log"),
                $"{DateTime.Now:HH:mm:ss} {message}{Environment.NewLine}");
        }
        catch (IOException ex)
        {
            Debug.WriteLine(ex);
        }
    }

    // Entfernt Zusätze wie "(feat. …)" oder "[Remastered]"
    private static string Clean(string text) =>
        Regex.Replace(text, @"\s*[\(\[](feat|ft|with|mit|remaster)[^\)\]]*[\)\]]", "", RegexOptions.IgnoreCase);

    private static bool Same(string a, string b) =>
        string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    private void Reset()
    {
        Clear();
        _links = null;
        _linksTrack = null;
        _current.Text = L("Kein Titel", "No track");
    }

    private void Clear()
    {
        if (_lastTrack is null || _client.IsDisposed) return;
        _client.ClearPresence();
        _lastTrack = null;
    }

    // Discord: 2 bis 128 Bytes
    private static string? Fit(string text)
    {
        text = text.Trim();
        if (text.Length == 0) return null;

        var result = new StringBuilder();
        int bytes = 0;
        foreach (Rune rune in text.EnumerateRunes())
        {
            bytes += rune.Utf8SequenceLength;
            if (bytes > 128) break;
            result.Append(rune.ToString());
        }

        if (result.Length < 2) result.Append('\u200B');
        return result.ToString();
    }

    protected override void ExitThreadCore()
    {
        _timer.Dispose();
        _icon.Visible = false;
        _icon.Dispose();
        _client.Dispose();
        _http.Dispose();
        base.ExitThreadCore();
    }
}
