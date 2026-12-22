using System.Text.Json;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Soundroom;

public sealed partial class MainWindow
{
    private const string PlaylistsSetting = "user-playlists";
    private sealed record UserPlaylist(string Id, string Title, string[] Tracks);

    private UserPlaylist[] ReadPlaylists() => library.Get<UserPlaylist[]>(PlaylistsSetting) ?? [];

    private UserPlaylist GetPlaylist(string id) => ReadPlaylists().FirstOrDefault(item => item.Id == id)
        ?? throw new InvalidOperationException("This playlist is unavailable.");

    private WebPlaylist CreatePlaylist(string name, string[]? tracks = null)
    {
        string title = name.Trim();
        if (title.Length is < 1 or > 120)
            throw new InvalidOperationException("Enter a playlist name with 1 to 120 characters.");
        var item = new UserPlaylist(Guid.NewGuid().ToString("N"), title, tracks ?? []);
        library.Put(PlaylistsSetting, ReadPlaylists().Append(item).ToArray());
        RefreshLibrary();
        return new(item.Id, item.Title, "");
    }

    private WebPlaylist CreatePlaylistFromWeb(JsonElement args)
    {
        string trackId = WebText(args, "trackId");
        if (trackId.Length == 0)
            return CreatePlaylist(WebText(args, "title"));
        var item = library.FindTrack(trackId);
        if (item is null || item.Missing)
            throw new InvalidOperationException("This track is unavailable.");
        return CreatePlaylist(WebText(args, "title"), [item.Key]);
    }

    private void DeletePlaylist(string id)
    {
        var items = ReadPlaylists();
        if (!items.Any(item => item.Id == id))
            throw new InvalidOperationException("This playlist is unavailable.");
        library.Put(PlaylistsSetting, items.Where(item => item.Id != id).ToArray());
        if (webPlaylistScope == id)
        {
            webPlaylistScope = null;
            webQueueScope = null;
            ResetPlaybackOrder();
        }
        RefreshLibrary();
    }

    private bool EditPlaylist(JsonElement args)
    {
        string id = WebText(args, "playlistId");
        string trackId = WebText(args, "trackId");
        var items = ReadPlaylists();
        int index = Array.FindIndex(items, item => item.Id == id);
        if (index < 0)
            throw new InvalidOperationException("This playlist is unavailable.");
        var item = items[index];
        string[] tracks = WebText(args, "action") switch
        {
            "add" when library.FindTrack(trackId) is { Missing: false } =>
                item.Tracks.Append(trackId).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            "add" => throw new InvalidOperationException("This track is unavailable."),
            "remove" => item.Tracks.Where(key => !key.Equals(trackId, StringComparison.OrdinalIgnoreCase)).ToArray(),
            _ => throw new InvalidOperationException("Unknown playlist action.")
        };
        if (tracks.SequenceEqual(item.Tracks, StringComparer.OrdinalIgnoreCase))
            return false;
        items[index] = item with { Tracks = tracks };
        library.Put(PlaylistsSetting, items);
        if (webPlaylistScope == id)
            ResetPlaybackOrder();
        RefreshLibrary();
        return true;
    }

    private async Task<object?> ImportPlaylistAsync()
    {
        int revision = artworkRevision;
        var picker = new FileOpenPicker();
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
        picker.FileTypeFilter.Add(".m3u");
        picker.FileTypeFilter.Add(".m3u8");
        var file = await picker.PickSingleFileAsync();
        if (file is null || revision != artworkRevision || resettingLibrary || !await EnsureFFmpegAsync())
            return null;
        string[] entries = await PlaylistFiles.ReadEntriesAsync(file.Path, libraryLifetime.Token);
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var tracks = new List<string>();
        int skipped = 0, remote = 0;
        bool? allowNetwork = null;
        var token = libraryLifetime.Token;
        foreach (string entry in entries)
        {
            if (revision != artworkRevision || resettingLibrary)
                return null;
            try
            {
                string path = PlaylistFiles.ResolveEntry(file.Path, entry);
                token.ThrowIfCancellationRequested();
                if (path.StartsWith(@"\\", StringComparison.Ordinal))
                {
                    if (allowNetwork is null)
                    {
                        var prompt = new ContentDialog
                        {
                            XamlRoot = WindowSurface.XamlRoot,
                            Title = "Allow network tracks?",
                            Content = "This playlist refers to network shares. Only connect if you trust this playlist.",
                            PrimaryButtonText = "Allow for this playlist",
                            CloseButtonText = "Skip network tracks",
                            DefaultButton = ContentDialogButton.Close
                        };
                        allowNetwork = await prompt.ShowAsync() == ContentDialogResult.Primary;
                        if (!ready || revision != artworkRevision || resettingLibrary) return null;
                    }
                    if (!allowNetwork.Value)
                    {
                        remote++;
                        skipped++;
                        continue;
                    }
                }
                string extension = Path.GetExtension(path);
                if (!await Task.Run(() => File.Exists(path), token).WaitAsync(token) || !Media.Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase) ||
                    extension.Equals(".iso", StringComparison.OrdinalIgnoreCase) || extension.Equals(".cue", StringComparison.OrdinalIgnoreCase))
                {
                    skipped++;
                    continue;
                }
                if (!ready || revision != artworkRevision || resettingLibrary) return null;
                var track = library.FindTrack(path) ?? library.LegacyTrack(path, 0);
                if (track is null || track.Missing)
                {
                    track = await Media.ProbeAsync(path, token);
                    if (revision != artworkRevision || resettingLibrary)
                        return null;
                    SaveTrack(track);
                }
                if (keys.Add(track.Key))
                    tracks.Add(track.Key);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                skipped++;
                Diagnostics.Write("Reading a playlist entry", error);
            }
        }
        if (!ready || revision != artworkRevision || resettingLibrary) return null;
        var playlist = CreatePlaylist(Path.GetFileNameWithoutExtension(file.Name), tracks.ToArray());
        return new { playlist, skipped, remote };
    }

    private async Task ExportPlaylistAsync(string id)
    {
        var playlist = GetPlaylist(id);
        var picker = new FileSavePicker();
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
        picker.SuggestedFileName = string.Concat(playlist.Title.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        picker.FileTypeChoices.Add("M3U8 playlist", [".m3u8"]);
        picker.FileTypeChoices.Add("M3U playlist", [".m3u"]);
        var file = await picker.PickSaveFileAsync();
        if (file is null)
            return;
        var paths = playlist.Tracks.Select(library.FindTrack).OfType<Track>().Select(WithMountedPath)
            .Where(track => track.CueIndex == 0 && !track.Missing && File.Exists(track.Path)).Select(track => track.Path).ToArray();
        await PlaylistFiles.WriteAsync(file.Path, paths, libraryLifetime.Token);
        if (paths.Length < playlist.Tracks.Length)
            status = $"Exported {paths.Length} entries. Skipped {playlist.Tracks.Length - paths.Length} unavailable files or cue segments.";
    }
}
