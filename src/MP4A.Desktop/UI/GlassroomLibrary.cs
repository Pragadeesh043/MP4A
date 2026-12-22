using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Web.WebView2.Core;
using Windows.Storage.Streams;

namespace Soundroom;

public sealed partial class MainWindow
{
    private const string MediaOrigin = "https://media.mp4a.glassroom.test/";
    private const string CoverOrigin = MediaOrigin + "cover/";
    private const string AlbumCoverOrigin = CoverOrigin + "album/";
    private const string BrowseCoverOrigin = CoverOrigin + "album256/";
    private LibraryQuery? webQueueScope;
    private string? webPlaylistScope;
    private Track[] webQueued = [];
    private Task<WebAlbum[]>? featuredAlbums;

    private sealed record WebAlbum(string Id, string Title, string Artist, int Year, string Genre, string Edition,
        string? Artwork, string FirstTrackId, string? ArtworkPreview);
    private sealed record WebPlaylist(string Id, string Title, string Description);
    private sealed record WebLyric(double At, string Text);

    private Task<WebAlbum[]> ReadFeaturedAlbumsAsync()
    {
        const int count = 5;
        const string setting = "featured-albums";
        if (!catalogReady)
            return Task.FromResult(Array.Empty<WebAlbum>());
        if (featuredAlbums is null || featuredAlbums.IsFaulted || featuredAlbums.IsCanceled ||
            (featuredAlbums.IsCompletedSuccessfully && featuredAlbums.Result.Length == 0))
        {
            featuredAlbums = Task.Run(() =>
            {
                var previous = library.Get<string[][]>(setting);
                var avoid = previous?.Length == count ? previous[Random.Shared.Next(count)] : null;
                var page = library.AlbumPage(new("", new SmartFilter()), 0, count, featured: true, previousAlbum: avoid);
                var covers = thumbnails.ReadCovers(page.Tracks.Select(item => item.Key));
                if (page.Tracks.Length > 0)
                    library.Put(setting, page.Tracks.Select(item => new[] { item.AlbumGroup, item.Edition }).ToArray());
                return page.Tracks.Select(item => ToWebAlbum(item, covers.GetValueOrDefault(item.Key))).ToArray();
            }, libraryLifetime.Token);
        }
        return featuredAlbums;
    }

    private Task<object> ReadWebLibraryAsync(JsonElement args)
    {
        if (!catalogReady)
            return Task.FromResult<object>(new { items = Array.Empty<object>(), total = 0 });
        string kind = WebText(args, "kind");
        int offset = Math.Max(0, args.GetProperty("offset").GetInt32());
        int limit = Math.Clamp(args.GetProperty("limit").GetInt32(), 1, 200);
        string search = WebText(args, "query").Trim();
        if (kind == "playlists")
        {
            var lists = ReadPlaylists().Where(item => item.Title.Contains(search, StringComparison.OrdinalIgnoreCase))
                .Select(item => new WebPlaylist(item.Id, item.Title, $"{item.Tracks.Length} {(item.Tracks.Length == 1 ? "track" : "tracks")}")).ToArray();
            return Task.FromResult<object>(new { items = lists.Skip(offset).Take(limit), total = lists.Length });
        }
        string playlistId = WebText(args, "playlistId");
        if (kind == "tracks" && playlistId.Length > 0)
        {
            var playlist = GetPlaylist(playlistId);
            return Task.Run<object>(() =>
            {
                var items = playlist.Tracks.Select(library.FindTrack).OfType<Track>()
                    .Where(item => $"{item.Title} {item.Artist} {item.Album}".Contains(search, StringComparison.OrdinalIgnoreCase)).ToArray();
                var page = items.Skip(offset).Take(limit).ToArray();
                var covers = thumbnails.ReadCovers(page.Select(item => item.Key));
                return new { items = page.Select(item => ToWebTrack(item, covers.GetValueOrDefault(item.Key))).ToArray(), total = items.Length };
            }, libraryLifetime.Token);
        }
        var query = MakeWebQuery(search, WebText(args, "albumId"), WebText(args, "folder"));
        bool discover = kind == "albums" && args.TryGetProperty("discoverAlbums", out var discoverAlbums) &&
            discoverAlbums.ValueKind == JsonValueKind.True;
        if (discover)
            query = new("", new SmartFilter());
        if (args.TryGetProperty("playlistCandidates", out var candidates) && candidates.ValueKind == JsonValueKind.True)
            query = new(search, new SmartFilter());
        return Task.Run<object>(() =>
        {
            if (kind == "albums")
            {
                bool titleOnly = args.TryGetProperty("albumTitleOnly", out var title) && title.ValueKind == JsonValueKind.True;
                var page = library.AlbumPage(query, offset, limit, titleOnly: titleOnly);
                bool browse = !discover;
                var covers = thumbnails.ReadCovers(page.Tracks.Select(item => CoverKey(item, browse)));
                return new { items = page.Tracks.Select(item => ToWebAlbum(item, covers.GetValueOrDefault(CoverKey(item, browse)), browse)).ToArray(), page.Total };
            }
            if (kind != "tracks")
                throw new InvalidOperationException("Unknown library view.");
            var tracks = library.Page(query, offset, limit);
            var trackCovers = thumbnails.ReadCovers(tracks.Tracks.Select(item => item.Key));
            return new { items = tracks.Tracks.Select(item => ToWebTrack(item, trackCovers.GetValueOrDefault(item.Key))).ToArray(), tracks.Total };
        }, libraryLifetime.Token);
    }

    private LibraryQuery MakeWebQuery(string search, string albumId, string folder)
    {
        if (albumId.Length == 0)
            return new(search, smartFilter, Folder: folder.Length == 0 ? null : folder, Order: libraryOrder);
        var album = JsonSerializer.Deserialize<string[]>(DecodeWebKey(albumId));
        if (album?.Length != 2)
            throw new InvalidOperationException("This album is unavailable.");
        return new(search, smartFilter, Album: album[0], Edition: album[1]);
    }

    private async Task PlayFromGlassroom(JsonElement args)
    {
        if (!await EnsureFFmpegAsync())
            return;
        string key = WebText(args, "id");
        if (key.Length == 0)
        {
            await ResumePlaybackAsync();
            return;
        }
        await libraryInitialization;
        var query = MakeWebQuery(WebText(args, "query"), WebText(args, "albumId"), WebText(args, "folder"));
        string playlist = WebText(args, "playlistId");
        if (playlist.Length > 0 && !GetPlaylist(playlist).Tracks.Contains(key, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("This track is no longer in the playlist.");
        var item = await FindWebTrackAsync(key);
        var available = ResolvePlaybackTrack(item);
        webQueued = [];
        webQueueScope = query;
        webPlaylistScope = playlist.Length == 0 ? null : playlist;
        ResetPlaybackOrder(keepCurrent: false);
        DisplayTrack(available);
        await StartAsync(0);
    }

    private async Task<Track> FindWebTrackAsync(string key)
    {
        var item = await Task.Run(() => library.FindTrack(key), libraryLifetime.Token);
        if (item is null || item.Missing)
            throw new InvalidOperationException("This track is unavailable.");
        return item;
    }

    private async Task EditGlassroomQueue(string method, JsonElement args)
    {
        string key = WebText(args, "id");
        if (method == "enqueue")
        {
            var item = ResolvePlaybackTrack(await FindWebTrackAsync(key));
            if (track?.Key == key || webQueued.Any(candidate => candidate.Key == key))
                throw new InvalidOperationException("This track is already in the queue.");
            if (webQueued.Length >= 100)
                throw new InvalidOperationException("The manual queue is full.");
            webQueued = [.. webQueued, item];
        }
        else
        {
            int index = args.GetProperty("index").GetInt32() - (track is null ? 0 : 1);
            if (index < 0 || index >= webQueued.Length || webQueued[index].Key != key)
                throw new InvalidOperationException("The queue has changed.");
            if (method == "jump")
            {
                DisplayTrack(ResolvePlaybackTrack(webQueued[index]));
                await StartAsync(0);
                return;
            }
            webQueued = webQueued.Where((_, position) => position != index).ToArray();
        }
        Interlocked.Increment(ref queueRevision);
    }

    private void ConsumeQueuedTrack(string key)
    {
        int index = Array.FindIndex(webQueued, item => item.Key == key);
        if (index >= 0)
            webQueued = webQueued[(index + 1)..];
    }

    private static string EncodeWebKey(string value) => Convert.ToBase64String(Encoding.UTF8.GetBytes(value))
        .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string DecodeWebKey(string value)
    {
        string base64 = value.Replace('-', '+').Replace('_', '/');
        return Encoding.UTF8.GetString(Convert.FromBase64String(base64.PadRight((base64.Length + 3) / 4 * 4, '=')));
    }

    private static string AlbumId(Track item) => EncodeWebKey(JsonSerializer.Serialize(new[] { item.AlbumGroup, item.Edition }));
    private static string WebArtwork(Track item) => CoverOrigin + EncodeWebKey(item.Key);
    private static string? WebArtwork(Track item, StoredCover? stored)
    {
        stored = item.LibraryCover ?? stored;
        return stored is null ? WebArtwork(item) : stored.Asset is { } asset ? CoverOrigin + "asset/" + asset
            : stored.Preview is not null ? WebArtwork(item) : null;
    }

    private static WebTrack ToWebTrack(Track item, StoredCover? cover) =>
        new(item.Key, item.Title, item.Artist, AlbumId(item), item.Album, WebArtwork(item, cover), item.Duration,
            int.TryParse(item.Tag("track", "tracknumber").Split('/')[0], out int number) ? number : 0,
            item.Codec, item.Rate, item.SourceRate, item.Bits, item.Channels, item.BitRate, (item.LibraryCover ?? cover)?.Preview);

    private static WebAlbum ToWebAlbum(Track item, StoredCover? cover, bool browse = false)
    {
        string artist = item.Tag("albumartist", "album_artist");
        var date = item.Tag("date", "year", "originaldate");
        return new(AlbumId(item), item.Album, artist.Length > 0 ? artist : item.Artist,
            date.Length >= 4 && int.TryParse(date.AsSpan(0, 4), out int year) ? year : 0,
            item.Tag("genre"), item.Edition,
            browse ? cover?.Asset is { } thumb ? CoverOrigin + "asset/" + thumb : BrowseCoverOrigin + EncodeWebKey(item.Key)
                : (item.LibraryCover ?? cover)?.Asset is not null ? WebArtwork(item, cover) : AlbumCoverOrigin + EncodeWebKey(item.Key),
            item.Key, cover?.Preview ?? item.LibraryCover?.Preview);
    }

    private void ConfigureWebArtwork(CoreWebView2 core)
    {
        core.AddWebResourceRequestedFilter(MediaOrigin + "*", CoreWebView2WebResourceContext.Image);
        // WebView2 classifies requests from fetch() under XmlHttpRequest.
        core.AddWebResourceRequestedFilter(CoverOrigin + "*", CoreWebView2WebResourceContext.XmlHttpRequest);
        core.WebResourceRequested += async (sender, args) =>
        {
            var uri = args.Request.Uri;
            if (!uri.StartsWith(MediaOrigin, StringComparison.Ordinal))
                return;
            var deferral = args.GetDeferral();
            const string cors = "Access-Control-Allow-Origin: https://mp4a.glassroom.test\r\n";
            bool coverRequest = uri.StartsWith(CoverOrigin, StringComparison.Ordinal);
            bool assetRequest = uri.StartsWith(CoverOrigin + "asset/", StringComparison.Ordinal);
            bool browseRequest = uri.StartsWith(BrowseCoverOrigin, StringComparison.Ordinal);
            bool albumRequest = browseRequest || uri.StartsWith(AlbumCoverOrigin, StringComparison.Ordinal);
            try
            {
                IRandomAccessStream? stream = null;
                string type = "image/png";
                string? preview = null;
                bool retry = coverRequest && !catalogReady;
                if (uri.Length <= 24_000 && args.Request.Method == "GET" && catalogReady)
                {
                    string path = uri[MediaOrigin.Length..];
                    if (path.StartsWith("booklet/", StringComparison.Ordinal))
                        (stream, type) = await ServeBooklet(path);
                    else
                    {
                        byte[] bytes = [];
                        if (assetRequest)
                        {
                            string asset = uri[(CoverOrigin.Length + "asset/".Length)..];
                            if (asset.Length == 64 && asset.All(Uri.IsHexDigit))
                                bytes = await Task.Run(() => thumbnails.ReadCoverAsset(asset), libraryLifetime.Token);
                        }
                        else
                        {
                            string key = DecodeWebKey(browseRequest ? uri[BrowseCoverOrigin.Length..] : albumRequest ? uri[AlbumCoverOrigin.Length..]
                                : coverRequest ? uri[CoverOrigin.Length..] : path);
                            var item = await Task.Run(() => library.FindTrack(key), libraryLifetime.Token);
                            if (item is { Missing: false })
                            {
                                (bytes, preview, retry) = await ReadWebCover(item, albumRequest, browseRequest);
                            }
                        }
                        type = ArtworkCache.IsWebP(bytes) ? "image/webp" : "image/png";
                        stream = await ImageStream(bytes);
                    }
                }
                string headers = cors +
                    (stream is null ? "Cache-Control: no-store" : $"Content-Type: {type}\r\nCache-Control: " +
                        (assetRequest ? "max-age=31536000, immutable" : "no-store"));
                if (WebArtworkHeaders.SafePreview(preview))
                    headers += $"\r\nAccess-Control-Expose-Headers: X-Artwork-Preview\r\nX-Artwork-Preview: {preview}";
                args.Response = stream is not null
                    ? sender.Environment.CreateWebResourceResponse(stream, 200, "OK", headers)
                    : retry ? sender.Environment.CreateWebResourceResponse(null, 503, "Artwork temporarily unavailable", headers)
                    : sender.Environment.CreateWebResourceResponse(null, coverRequest ? 204 : 404,
                        coverRequest ? "No Content" : "Not Found", headers);
            }
            catch (Exception error) when (error is IOException or OperationCanceledException or FormatException or InvalidOperationException)
            {
                if (ready)
                {
                    bool retry = coverRequest && error is IOException;
                    args.Response = sender.Environment.CreateWebResourceResponse(null, retry ? 503 : 404,
                        retry ? "Artwork temporarily unavailable" : "Not Found", cors + "Cache-Control: no-store");
                }
            }
            catch (Exception error) { Diagnostics.Write("Serving artwork", error); }
            finally { deferral.Complete(); }
        };
    }

    private async Task<WebLyric[]> ReadWebLyricsAsync(string key)
    {
        var item = WithMountedPath(await FindWebTrackAsync(key));
        return await Task.Run(async () =>
        {
            string lrc = item.Tag("syncedlyrics", "lyrics", "unsyncedlyrics");
            if (item.CueIndex == 0 && (lrc.Length == 0 || !ClipTime.IsMatch(lrc)))
            {
                var file = new FileInfo(Path.ChangeExtension(item.Path, ".lrc"));
                if (file.Exists && file.Length <= 256_000)
                    lrc = await File.ReadAllTextAsync(file.FullName, libraryLifetime.Token);
            }
            return ParseWebLyrics(lrc, item.Duration);
        }, libraryLifetime.Token);
    }

    private static readonly Regex ClipTime = new(@"\[(\d{1,3}):(\d{2}(?:\.\d{1,3})?)\]",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));
    private static readonly Regex ClipOffset = new(@"\[offset:([+-]?\d{1,8})\]",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));

    private static WebLyric[] ParseWebLyrics(string lrc, double duration)
    {
        if (lrc.Length > 256_000)
            return [];
        var offset = ClipOffset.Match(lrc);
        double shift = offset.Success ? int.Parse(offset.Groups[1].Value, CultureInfo.InvariantCulture) / 1000d : 0;
        var lines = new List<WebLyric>();
        foreach (string line in lrc.Split('\n'))
        {
            var tags = ClipTime.Matches(line);
            string text = ClipTime.Replace(line, "").Trim();
            if (text.Length == 0)
                continue;
            foreach (Match tag in tags)
            {
                double at = Math.Max(0, int.Parse(tag.Groups[1].Value, CultureInfo.InvariantCulture) * 60 +
                    double.Parse(tag.Groups[2].Value, CultureInfo.InvariantCulture) + shift);
                if (at <= duration)
                    lines.Add(new(at, text));
            }
        }
        return lines.OrderBy(line => line.At).ToArray();
    }
}
