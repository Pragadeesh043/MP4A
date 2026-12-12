using System.Text.Json;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Soundroom;

public sealed partial class MainWindow
{
    private int metadataRevision;

    private void CommitLibraryMetadata(Track[] items)
    {
        library.SaveBatch(items);
        var updated = items.ToDictionary(item => item.Key, StringComparer.OrdinalIgnoreCase);
        if (track is { } playing && updated.TryGetValue(playing.Key, out var current))
            track = WithMountedPath(current);
        webQueued = webQueued.Select(item => updated.TryGetValue(item.Key, out var replacement)
            ? WithMountedPath(replacement) : item).ToArray();
        metadataRevision++;
        RefreshLibrary();
        Interlocked.Increment(ref queueRevision);
        PublishWebState(force: true);
    }

    private async Task<object> ReadMetadataPeers(string id)
    {
        var selected = await FindWebTrackAsync(id);
        return await Task.Run(() => library.Tracks()
            .Where(item => !item.Missing && item.Key != selected.Key &&
                item.Folder.Equals(selected.Folder, StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase)
            .Select(item => new { Id = item.Key, item.Title, item.Album }).ToArray(), libraryLifetime.Token);
    }

    private async Task SaveLibraryMetadata(JsonElement args)
    {
        if (resettingLibrary)
            throw new InvalidOperationException("Wait for the library reset to finish.");
        var selected = await FindWebTrackAsync(WebText(args, "id"));
        if (resettingLibrary)
            throw new InvalidOperationException("Wait for the library reset to finish.");
        var edits = args.GetProperty("edits").Deserialize<TrackMetadataEdits>(WebJson);
        if (edits is null)
        {
            CommitLibraryMetadata([selected.WithMetadataEdits(null)]);
        }
        else
        {
            if (new[] { edits.Title, edits.Artist, edits.Album, edits.AlbumArtist }.Any(value => value?.Length > 300))
                throw new InvalidOperationException("Use up to 300 characters per field.");
            var peers = args.TryGetProperty("peers", out var peerIds) ?
                peerIds.Deserialize<HashSet<string>>(WebJson) ?? [] : [];
            var shared = args.TryGetProperty("shared", out var sharedFields) ?
                sharedFields.Deserialize<TrackMetadataEdits>(WebJson) : null;
            if (shared?.Album?.Length > 300 || shared?.AlbumArtist?.Length > 300)
                throw new InvalidOperationException("Use up to 300 characters per field.");
            var updated = selected.WithMetadataEdits(edits);
            if (peers.Count == 0 || shared is null)
            {
                CommitLibraryMetadata([updated]);
            }
            else
            {
                var items = library.Tracks().Where(item => !item.Missing && peers.Contains(item.Key) &&
                        item.Key != selected.Key && item.Folder.Equals(selected.Folder, StringComparison.OrdinalIgnoreCase))
                    .Select(item =>
                    {
                        var prior = item.MetadataEdits ?? new();
                        return item.WithMetadataEdits(prior with
                        {
                            Album = shared.Album ?? prior.Album, AlbumArtist = shared.AlbumArtist ?? prior.AlbumArtist
                        });
                    }).Append(updated).ToArray();
                CommitLibraryMetadata(items);
            }
        }
    }

    private async Task<bool> SetLibraryArtwork(string id, bool clear)
    {
        if (resettingLibrary || choosingMusic)
            return false;
        var selected = await FindWebTrackAsync(id);
        if (resettingLibrary || choosingMusic)
            return false;
        if (clear)
        {
            CommitLibraryMetadata([selected with { LibraryCover = null }]);
            return true;
        }

        choosingMusic = true;
        try
        {
            var picker = new FileOpenPicker();
            foreach (string extension in new[] { ".png", ".jpg", ".jpeg", ".webp", ".bmp" })
                picker.FileTypeFilter.Add(extension);
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            if (await picker.PickSingleFileAsync() is not { } file || !ready || resettingLibrary)
                return false;
            var cancellation = libraryLifetime.Token;
            var image = await thumbnails.GetAsync(file.Path, embedded: false, cancellation);
            if (image.Length == 0)
                throw new IOException("This image could not be read.");
            var cover = await thumbnails.StoreCoverAsync("library-edit:" + id, image,
                bytes => EncodeCoverPreviewAsync(bytes, file.Path, false, cancellation));
            if (cover.Asset is null)
                throw new IOException("MP4A could not save the library artwork.");
            var latest = await FindWebTrackAsync(id);
            if (!ready || resettingLibrary)
                return false;
            CommitLibraryMetadata([latest with { LibraryCover = cover }]);
            return true;
        }
        finally { choosingMusic = false; }
    }
}
