using System.Collections.Concurrent;
using Microsoft.UI.Xaml;

namespace Soundroom;

public sealed partial class MainWindow
{
    private List<MusicSource> musicSources = [];
    private readonly Dictionary<string, string> mountedSources = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, FileSystemWatcher> watchers = new();
    private readonly ConcurrentDictionary<string, long> dirtySources = new();
    private readonly DispatcherTimer sourceTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool checkingMounts, reindexing;
    private Task? sourceScan;
    private CancellationTokenSource? sourceScanCancellation;
    private string? scanningSourceId;

    private async void ReindexLibrary(object sender, RoutedEventArgs args)
    {
        if (!catalogReady || reindexing || importing)
            return;
        reindexing = true;
        var cancellation = libraryLifetime.Token;
        try
        {
            if (!await EnsureFFmpegAsync())
                return;
            status = "Reindexing the library…";
            if (sourceScan is { } activeScan)
                await activeScan;
            while (checkingMounts)
                await Task.Delay(25, cancellation);
            cancellation.ThrowIfCancellationRequested();
            await CheckMusicFolders();
            foreach (var source in musicSources.ToArray())
            {
                cancellation.ThrowIfCancellationRequested();
                if (!mountedSources.TryGetValue(source.Id, out var root))
                    continue;
                dirtySources.TryRemove(source.Id, out _);
                await RunSourceScan(source, root);
            }

            var mounts = new Dictionary<string, string>(mountedSources, StringComparer.OrdinalIgnoreCase);
            int hidden = await Task.Run(() => library.HideMissingFiles(mounts, cancellation), cancellation);
            await WarmLibraryArtworkAsync(refresh: true);
            cancellation.ThrowIfCancellationRequested();
            ResetPlaybackOrder();
            RefreshLibrary();
            status = hidden == 0 ? "Library reindex complete." : $"Library reindex complete. Hid {hidden:N0} missing {(hidden == 1 ? "track" : "tracks")}.";
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception error) { ShowError("Reindexing the library", error); }
        finally
        {
            reindexing = false;
        }
    }

    private void StartSourceMonitoring()
    {
        musicSources = library.Get<List<MusicSource>>("music-sources") ?? [];
        sourceTimer.Tick += async (_, _) => await RunUiAction("Checking music folders", CheckMusicFolders);
        Closed += (_, _) =>
        {
            sourceTimer.Stop();
            foreach (var watcher in watchers.Values)
                watcher.Dispose();
            watchers.Clear();
        };
        sourceTimer.Start();
        _ = RunUiAction("Checking music folders", CheckMusicFolders);
    }

    private async Task RegisterMusicFolder(string folder)
    {
        var source = await Task.Run(() => MusicSource.Register(folder));
        if (!ready)
            return;
        if (musicSources.FirstOrDefault(item => string.Equals(item.Volume, source.Volume, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(item.Folder, source.Folder, StringComparison.OrdinalIgnoreCase)) is { } existing)
            source = existing;
        else
        {
            var updated = musicSources.Append(source).ToList();
            library.Put("music-sources", updated);
            musicSources = updated;
        }
        dirtySources[source.Id] = 0;
        await CheckMusicFolders();
    }

    private Track WithMountedPath(Track item) =>
        item is { SourceId: { } id, RelativePath: { } path } && mountedSources.TryGetValue(id, out var folder)
            ? item with { Path = Path.Combine(folder, path) } : item;

    private Track ResolvePlaybackTrack(Track item)
    {
        if (item.SourceId is not { } id)
            return item;
        if (!mountedSources.TryGetValue(id, out var folder) || !Directory.Exists(folder))
            throw new IOException(OfflineMessage(id));
        if (item.RelativePath is not { } relative || !File.Exists(Path.Combine(folder, relative)))
            throw new FileNotFoundException($"The track is missing from {SourceName(id)}.");
        return item with { Path = Path.Combine(folder, relative) };
    }

    private string SourceName(string id) => musicSources.FirstOrDefault(source => source.Id == id)?.Name ?? "the music drive";
    private string OfflineMessage(string id) => $"Music source is offline. Reconnect {SourceName(id)} to play.";

    private void StopForSource(string id, double position)
    {
        generation++;
        preparingPlayback?.Cancel();
        Stop();
        resumePosition = Math.Clamp(position, 0, track?.Duration ?? 0);
        status = OfflineMessage(id);
    }

    private async Task CheckMusicFolders()
    {
        if (!ready || resettingLibrary || checkingMounts || musicSources.Count == 0)
            return;
        checkingMounts = true;
        try
        {
            var volumes = await Task.Run(MusicSource.MountedVolumes);
            if (!ready || resettingLibrary)
                return;
            bool pathsChanged = false;
            foreach (var source in musicSources.ToArray())
            {
                string? root = source.Resolve(volumes);
                mountedSources.TryGetValue(source.Id, out var previous);
                if (!string.Equals(root, previous, StringComparison.OrdinalIgnoreCase))
                {
                    if (scanningSourceId == source.Id)
                        sourceScanCancellation?.Cancel();
                    pathsChanged = true;
                    if (watchers.Remove(source.Id, out var old))
                        old.Dispose();
                    if (root is null)
                    {
                        mountedSources.Remove(source.Id);
                        if (track?.SourceId == source.Id && (playback is not null || preparingPlayback is not null))
                            StopForSource(source.Id, WebPosition());
                        continue;
                    }
                    mountedSources[source.Id] = root;
                    dirtySources[source.Id] = 0;
                    if (track?.SourceId == source.Id)
                        track = WithMountedPath(track);
                    try { watchers[source.Id] = Watch(source.Id, root); }
                    catch (Exception error) { ShowError($"Watching {source.Name}", error); }
                }
            }
            if (pathsChanged)
            {
                Interlocked.Increment(ref queueRevision);
                    RefreshLibrary();
            }
            if (!mediaToolsAvailable || reindexing || sourceScan is { IsCompleted: false })
                return;
            foreach (var source in musicSources.ToArray())
            {
                if (!ready)
                    break;
                if (!mountedSources.TryGetValue(source.Id, out string? root) ||
                    !dirtySources.TryGetValue(source.Id, out long changed) ||
                    Environment.TickCount64 - changed < 900 ||
                    !dirtySources.TryRemove(new KeyValuePair<string, long>(source.Id, changed)))
                    continue;
                sourceScan = RunSourceScan(source, root);
                break;
            }
        }
        finally { checkingMounts = false; }
    }

    private async Task RunSourceScan(MusicSource source, string root)
    {
        using var scanCancellation = CancellationTokenSource.CreateLinkedTokenSource(libraryLifetime.Token);
        sourceScanCancellation = scanCancellation;
        scanningSourceId = source.Id;
        var cancellation = scanCancellation.Token;
        try
        {
            if (resettingLibrary)
                return;
            if (!string.Equals(library.Get<string>("mount:" + source.Id), root, StringComparison.OrdinalIgnoreCase))
            {
                await Task.Run(() => library.RebaseSource(source.Id, root, cancellation), cancellation);
                if (!ScanStillMounted(source, root))
                    return;
                library.Put("mount:" + source.Id, root);
                RefreshLibrary();
            }
            await ScanMusicFolder(source, root, cancellation);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception) when (!ScanStillMounted(source, root)) { }
        catch (Exception error) { ShowError($"Scanning {source.Name}", error); }
        finally
        {
            sourceScanCancellation = null;
            scanningSourceId = null;
        }
    }

    private FileSystemWatcher Watch(string id, string root)
    {
        var watcher = new FileSystemWatcher(root)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size
        };
        void Change(object sender, FileSystemEventArgs args) => dirtySources[id] = Environment.TickCount64;
        watcher.Changed += Change;
        watcher.Created += Change;
        watcher.Deleted += Change;
        watcher.Renamed += Change;
        watcher.Error += (_, _) => dirtySources[id] = 0;
        try { watcher.EnableRaisingEvents = true; return watcher; }
        catch { watcher.Dispose(); throw; }
    }

    private async Task ScanMusicFolder(MusicSource source, string root, CancellationToken cancellation)
    {
        var old = new Dictionary<string, FileStamp>(
            library.Get<Dictionary<string, FileStamp>>("scan:" + source.Id) ?? [], StringComparer.OrdinalIgnoreCase);
        bool NeedsPlaybackBuffer() => Volatile.Read(ref playback)?.NeedsScanBackpressure == true;
        Task WaitForPlayback() => SourceScanner.WaitForPlaybackAsync(NeedsPlaybackBuffer, cancellation);
        var inaccessible = new List<string>();
        var snapshot = await Task.Run(() => SourceScanner.Snapshot(root, inaccessible,
            () => WaitForPlayback().GetAwaiter().GetResult(), includeArtwork: true), cancellation);
        if (!ScanStillMounted(source, root))
            return;
        var changed = snapshot.Where(file => !old.TryGetValue(file.Key, out var stamp) || stamp != file.Value).ToArray();
        var deleted = old.Keys.Where(file => !snapshot.ContainsKey(file) &&
            !inaccessible.Any(folder => file.StartsWith(folder, StringComparison.OrdinalIgnoreCase))).ToArray();
        if (changed.Length == 0 && deleted.Length == 0)
            return;
        var audioFiles = changed.Where(file => !SourceScanner.IsArtwork(file.Key))
            .OrderBy(file => !file.Key.EndsWith(".cue", StringComparison.OrdinalIgnoreCase)).ToArray();
        int processed = 0, failures = 0;
        void ReportProgress()
        {
            status = $"Indexing {source.Name}: {processed:N0} / {audioFiles.Length:N0} files";
            PublishWebState(force: true);
        }

        ReportProgress();
        var coverFolders = changed.Select(file => file.Key).Concat(deleted).Where(SourceScanner.IsArtwork)
            .Select(file => Path.GetDirectoryName(Path.Combine(root, file))!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var refreshCovers = new Dictionary<string, Track>(StringComparer.OrdinalIgnoreCase);
        var updates = new List<Track>();
        void PublishBatch()
        {
            if (updates.Count == 0)
                return;
            library.SaveBatch(updates);
            if (track is { } selected && updates.LastOrDefault(item => item.Key == selected.Key) is { } updated)
                track = updated;
            updates.Clear();
            RefreshLibrary();
        }

        foreach (var file in audioFiles)
        {
            await WaitForPlayback();
            if (!ScanStillMounted(source, root))
                return;
            string path = Path.Combine(root, file.Key);
            Track[]? items = null;
            try
            {
                items = path.EndsWith(".cue", StringComparison.OrdinalIgnoreCase)
                    ? await CueSheet.ReadAsync(path, cancellation) : [await Media.ProbeAsync(path, cancellation)];
            }
            catch (Exception error) when (!cancellation.IsCancellationRequested)
            {
                failures++;
                Diagnostics.Write("Reading track metadata during folder indexing", error);
            }
            cancellation.ThrowIfCancellationRequested();
            if (!ScanStillMounted(source, root))
                return;
            if (items is not null)
            {
                var current = items.Select(item => item with
                {
                    SourceId = source.Id, IndexFile = file.Key, RelativePath = Path.GetRelativePath(root, item.Path)
                }).ToArray();
                var indexed = library.IndexedFile(source.Id, file.Key);
                foreach (var item in current)
                {
                    var prior = indexed.FirstOrDefault(t => t.Key == item.Key) ??
                        library.LegacyTrack(item.Path, item.CueIndex);
                    updates.Add(prior is null ? item : item with { Rating = prior.Rating, PlayCount = prior.PlayCount });
                    if (prior is not null)
                        refreshCovers[item.Key] = item;
                }
                updates.AddRange(indexed.Where(item => !current.Any(now => now.Key == item.Key))
                    .Select(item => item with { Missing = true }));
                old[file.Key] = file.Value;
            }
            processed++;
            if (processed == 1 || processed % 32 == 0)
            {
                PublishBatch();
                ReportProgress();
            }
        }
        PublishBatch();
        ReportProgress();
        if (!ScanStillMounted(source, root) || source.Resolve(MusicSource.MountedVolumes()) != root)
            return;
        foreach (string file in deleted.Where(file => !SourceScanner.IsArtwork(file)))
        {
            await WaitForPlayback();
            if (!ScanStillMounted(source, root))
                return;
            updates.AddRange(library.IndexedFile(source.Id, file).Select(item => item with { Missing = true }));
            if (updates.Count >= 32)
                PublishBatch();
            old.Remove(file);
        }
        PublishBatch();
        if (coverFolders.Count > 0)
        {
            var tracks = await Task.Run(() => library.Tracks().Where(item => item.SourceId == source.Id &&
                !item.Missing && coverFolders.Contains(item.Folder)).ToArray(), cancellation);
            // New covers are fetched by visible UI elements. Only refresh previously cached covers.
            var cached = thumbnails.ReadCovers(tracks.Select(item => item.Key));
            foreach (var item in tracks.Where(item => cached.ContainsKey(item.Key)))
                refreshCovers[item.Key] = item;
        }
        foreach (var file in changed.Where(file => SourceScanner.IsArtwork(file.Key)))
            old[file.Key] = file.Value;
        foreach (var file in deleted.Where(SourceScanner.IsArtwork))
            old.Remove(file);
        if (!ScanStillMounted(source, root))
            return;
        library.Put("scan:" + source.Id, old);
        status = failures == 0 ? $"{source.Name} is up to date." : $"{source.Name}: {failures} files could not be indexed. See the Soundroom log.";
        PublishWebState(force: true);
        foreach (var item in refreshCovers.Values)
        {
            await WaitForPlayback();
            if (!ScanStillMounted(source, root))
                return;
            await WarmCoverAsync(item, refresh: true);
        }
        if (refreshCovers.Count > 0)
            RefreshLibrary();
    }

    private bool ScanStillMounted(MusicSource source, string root) => ready && !resettingLibrary &&
        mountedSources.TryGetValue(source.Id, out string? current) &&
        string.Equals(current, root, StringComparison.OrdinalIgnoreCase) && Directory.Exists(root);
}
