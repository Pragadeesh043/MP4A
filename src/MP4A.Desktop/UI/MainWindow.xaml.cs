using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using NAudio.Wave;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Soundroom;

public sealed partial class MainWindow : Window
{
    private readonly Library library = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(45) };
    private readonly DispatcherTimer visibilityTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private Track? track;
    private Playback? playback;
    private CancellationTokenSource? preparingPlayback;
    // The dispatcher owns the chain. A timed-out native call retains its session until it returns.
    private Task pcmLifecycle = Task.CompletedTask;
    private bool playbackRequested;
    private int channel;
    private double resumePosition;
    private string status = "";
    private bool ready, importing, choosingMusic, presentationVisible = true;
    private bool mediaToolsAvailable, choosingFFmpeg;
    private DspSettings dsp = DspSettings.Flat();
#if MP4A_DEV
    private bool activationReported;
#endif
    private Task fileActivation = Task.CompletedTask;

    internal void OpenActivatedFiles(IEnumerable<string> arguments)
    {
        if (resettingLibrary)
            return;
        var paths = arguments.Where(path => File.Exists(path) &&
            Media.Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
            .Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (paths.Length != 0)
            fileActivation = PlayActivatedFilesAsync(fileActivation, paths);
    }

    private async Task PlayActivatedFilesAsync(Task previous, string[] paths)
    {
        await previous;
        await RunUiAction("Opening audio from Windows", async () =>
        {
            await libraryInitialization;
            if (!ready || !await EnsureFFmpegAsync())
                return;
            var selected = new List<Track>();
            foreach (string path in paths)
            {
                var existing = library.FindTrack(path);
                if (existing is { Missing: false })
                {
                    selected.Add(ResolvePlaybackTrack(existing));
                    continue;
                }
                Track[] items = Path.GetExtension(path).ToLowerInvariant() switch
                {
                    ".cue" => await CueSheet.ReadAsync(path),
                    ".iso" => await SacdImage.ImportAsync(path),
                    _ => [await Media.ProbeAsync(path)]
                };
                if (!ready)
                    return;
                foreach (var item in items)
                    SaveTrack(item);
                selected.AddRange(items);
            }
            if (selected.Count == 0)
                return;
            RefreshLibrary();
            webQueued = selected.Skip(1).ToArray();
            webQueueScope = MakeWebQuery("", "", "");
            webPlaylistScope = null;
            ResetPlaybackOrder(keepCurrent: false);
            DisplayTrack(selected[0]);
            await StartAsync(0);
        });
    }

    public MainWindow()
    {
        thumbnails = new(Path.Combine(Diagnostics.DataDirectory, "ArtworkThumbnails"), lifetime: libraryLifetime.Token);
        InitializeComponent();
        Media.FFmpegFolder = library.Get<string>("ffmpeg-folder");
        mediaToolsAvailable = Media.HasFFmpeg;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Logo V2.ico"));
        InitializeCaption();
        ApplyGlassroomTheme(true);
        var work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        double scale = WindowPresentation.DpiScale(WindowNative.GetWindowHandle(this));
        int Pixels(int units) => (int)Math.Round(units * scale);
        int width = Math.Clamp(work.Width - Pixels(32), Pixels(320), Pixels(1440));
        int height = Math.Clamp(work.Height - Pixels(32), Pixels(250), Pixels(960));
        AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(
            work.X + (work.Width - width) / 2, work.Y + (work.Height - height) / 2, width, height));
        Closed += (_, _) =>
        {
            ready = false;
            CloseTaskbarWidget();
            CloseMediaControls();
            deviceTimer.Stop();
            glassroomTimer.Stop();
            glassroom?.Close();
            visibilityTimer.Stop();
            generation++;
            preparingPlayback?.Cancel();
            libraryLifetime.Cancel();
            Stop();
        };

        ready = true;
        timer.Tick += (_, _) =>
        {
            if (playback is not { } session)
                return;
            SyncTrack(session);
            InspectPlaybackHealth(session);
#if MP4A_DEV
            session.LogBufferEvents();
            if (!activationReported && session.Position >= 1 && session.State == PlaybackState.Playing &&
                Environment.GetEnvironmentVariable("MP4A_VERIFY_ACTIVATION") == "1")
            {
                activationReported = true;
                Diagnostics.Write("Activation check", "Playback advanced past one second.");
            }
#endif
            if (session.Underruns > 0 && status.Length == 0)
                status = "Audio buffer ran low during playback.";
            PublishLiveSignal(session);
        };
        visibilityTimer.Tick += (_, _) => RefreshPresentation();
        InitializeOutput();
        libraryInitialization = InitializeLibraryAsync();
        glassroomTimer.Tick += (_, _) => TickGlassroom();
        WindowSurface.Loaded += OpenGlassroomOnLoad;
    }

    private void OpenGlassroomOnLoad(object sender, RoutedEventArgs args)
    {
        WindowSurface.Loaded -= OpenGlassroomOnLoad;
        if (ready)
        {
            InitializeMediaControls();
            InitializeGlassroom();
        }
    }

    private void RefreshPresentation()
    {
        if (!ready)
            return;
        presentationVisible = WindowPresentation.IsExposed(WindowNative.GetWindowHandle(this));
        playback?.SetAnalysisEnabled(presentationVisible && liveSignal);
        timer.Interval = TimeSpan.FromMilliseconds(presentationVisible ? 45 : 450);
        if (playback is not null)
        {
            if (!timer.IsEnabled) timer.Start();
            if (!visibilityTimer.IsEnabled) visibilityTimer.Start();
        }
    }

    private void ShowError(string operation, Exception error)
    {
        string message = Diagnostics.Report(operation, error);
        if (ready)
            status = message;
    }

    private void ShowPlaybackError(Track selected, Exception error)
    {
        if (error is FFmpegFailure { Track: { } failed })
        {
            if (track?.Key != failed.Key)
                DisplayTrack(failed);
            Diagnostics.Write("Decoding playback audio", error);
            if (ready)
                status = $"Could not play “{failed.Title}”. {error.Message}";
            return;
        }
        ShowError($"Playing {selected.Title}", error);
    }

    private async Task RunUiAction(string operation, Func<Task> action)
    {
        try { await action(); }
        catch (Exception error) { ShowError(operation, error); }
    }

    private async Task<bool> EnsureFFmpegAsync()
    {
        mediaToolsAvailable = Media.HasFFmpeg;
        if (mediaToolsAvailable || !ready || choosingFFmpeg || WindowSurface.XamlRoot is null)
            return mediaToolsAvailable;

        choosingFFmpeg = true;
        try
        {
            var prompt = new ContentDialog
            {
                XamlRoot = WindowSurface.XamlRoot,
                Title = "Set up FFmpeg",
                Content = "Choose an existing FFmpeg bin folder containing ffmpeg.exe and ffprobe.exe. " +
                    "You can also install both tools in " + Media.UserFFmpegFolder + ".",
                PrimaryButtonText = "Choose folder",
                CloseButtonText = "Cancel"
            };
            if (await prompt.ShowAsync() != ContentDialogResult.Primary)
                return false;

            var picker = new FolderPicker();
            picker.FileTypeFilter.Add("*");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            if (await picker.PickSingleFolderAsync() is not { } folder || !ready)
                return false;
            if (!File.Exists(Path.Combine(folder.Path, "ffmpeg.exe")) || !File.Exists(Path.Combine(folder.Path, "ffprobe.exe")))
            {
                status = "The selected folder must contain both ffmpeg.exe and ffprobe.exe. Choose the FFmpeg bin folder.";
                return false;
            }

            library.Put("ffmpeg-folder", folder.Path);
            Media.FFmpegFolder = folder.Path;
            mediaToolsAvailable = true;
            status = "";
            _ = RunUiAction("Preparing stored artwork", () => WarmLibraryArtworkAsync());
            return true;
        }
        finally { choosingFFmpeg = false; }
    }

    private void SwitchFullscreen() => AppWindow.SetPresenter(AppWindow.Presenter.Kind == AppWindowPresenterKind.FullScreen
        ? AppWindowPresenterKind.Default : AppWindowPresenterKind.FullScreen);

    private void DisplayTrack(Track selected)
    {
        ConsumeQueuedTrack(selected.Key);
        disconnectedTrackId = null;
        track = selected;
        resumePosition = 0;
        channel = 0;
    }

    private async Task<bool> RestartPlaybackAsync() => track is null ||
        await StartAsync(WebPosition(), playbackRequested);

    private async Task SeekAsync(string key, double seconds)
    {
        if (playback is { } session)
            SyncTrack(session);
        if (track is not { } current || current.Key != key)
            return;
        if (!double.IsFinite(seconds))
            throw new InvalidOperationException("The seek position is invalid.");
        await StartAsync(Math.Clamp(seconds, 0, current.Duration), playbackRequested, countPlay: false);
    }

    private Task PausePlaybackAsync()
    {
        playbackRequested = false;
        var pause = playback?.PauseAsync() ?? Task.CompletedTask;
        UpdateMediaControls(force: false);
        return pause;
    }

    private async Task ResumePlaybackAsync()
    {
        if (track is not { } selected || playbackRequested)
            return;
        if (preparingPlayback is not null)
        {
            playbackRequested = true;
            return;
        }
        if (playback is not { } session)
        {
            await StartAsync(resumePosition >= selected.Duration ? 0 : resumePosition);
            return;
        }
        playbackRequested = true;
        try
        {
            if (session.State != PlaybackState.Playing)
                await session.WaitUntilBufferedAsync(libraryLifetime.Token);
            if (!ready || !playbackRequested || !ReferenceEquals(playback, session))
                return;
            await session.ResumeAsync();
            if (ready && playbackRequested && ReferenceEquals(playback, session) && session.State == PlaybackState.Playing)
                RememberPlayed(session.CurrentTrack.Key);
        }
        catch (Exception error)
        {
            if (ready && ReferenceEquals(session, playback))
            {
                Stop();
                ShowPlaybackError(selected, error);
            }
        }
    }

    private async void AddFiles(object sender, RoutedEventArgs args)
    {
        if (resettingLibrary || importing || reindexing || choosingMusic)
            return;
        choosingMusic = true;
        try
        {
            if (!await EnsureFFmpegAsync())
                return;
            var picker = new FileOpenPicker();
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            foreach (string extension in Media.Extensions)
                picker.FileTypeFilter.Add(extension);
            var result = await picker.PickMultipleFilesAsync();
            await Import(result.Select(file => file.Path));
        }
        catch (Exception error) { ShowError("Opening music files", error); }
        finally { choosingMusic = false; }
    }

    private async void AddFolder(object sender, RoutedEventArgs args)
    {
        if (!catalogReady)
        {
            status = "The library index is still opening.";
            return;
        }
        if (resettingLibrary || importing || reindexing || choosingMusic)
            return;
        choosingMusic = true;
        try
        {
            if (!await EnsureFFmpegAsync())
                return;
            var picker = new FolderPicker();
            picker.FileTypeFilter.Add("*");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            StorageFolder? folder = await picker.PickSingleFolderAsync();
            if (folder is not null)
                await RegisterMusicFolder(folder.Path);
        }
        catch (Exception error) { ShowError("Opening the music folder", error); }
        finally { choosingMusic = false; }
    }

    private async Task Import(IEnumerable<string> paths)
    {
        if (resettingLibrary || importing || reindexing)
            return;
        importing = true;
        int imported = 0, skipped = 0;
        var failures = new List<ImportFailure>();
        try
        {
            var cueSources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in paths.OrderBy(path => !System.IO.Path.GetExtension(path).Equals(".cue", StringComparison.OrdinalIgnoreCase)))
            {
                if (cueSources.Contains(path))
                {
                    skipped++;
                    continue;
                }
                status = $"Reading {System.IO.Path.GetFileName(path)}";
                try
                {
                    Track[] items = System.IO.Path.GetExtension(path).ToLowerInvariant() switch
                    {
                        ".cue" => await CueSheet.ReadAsync(path),
                        ".iso" => await SacdImage.ImportAsync(path),
                        _ => [await Media.ProbeAsync(path)]
                    };
                    foreach (var item in items)
                    {
                        if (item.CueIndex > 0)
                            cueSources.Add(item.Path);
                        var prior = library.FindTrack(item.Key);
                        SaveTrack(prior is null ? item : item.KeepLibraryEdits(prior));
                        await WarmCoverAsync(item, refresh: true);
                        imported++;
                    }
                }
                catch (Exception error) { failures.Add(ReadImportFailure(path, error)); }
            }
            RefreshLibrary();
            SaveImportResult("", new ImportResult(DateTimeOffset.Now, imported, skipped, failures.ToArray()));
            status = failures.Count == 0 ? $"Added {imported} tracks." :
                $"Added {imported} tracks · {failures.Count} failed. See import results in Settings.";
        }
        finally { importing = false; }
    }

    private async Task<bool> StartAsync(double seconds, bool? play = null, bool countPlay = true, int? expectedGeneration = null)
    {
        if (resettingLibrary)
            return false;
        int request;
        if (expectedGeneration is { } expected)
        {
            if (expected != generation)
                return false;
            request = expected;
        }
        else
            request = ++generation;
        // Capture the latest user intent before preparation starts. Pause or resume
        // commands received while the replacement session is being prepared update
        // this value and must survive the handoff below.
        if (play.HasValue)
            playbackRequested = play.Value;
        else if (expectedGeneration is null)
            playbackRequested = true;
        preparingPlayback?.Cancel();
        resumePosition = seconds;
        if (track is not { } selected)
        {
            Stop();
            return false;
        }
        if (outputDevice is not { } device)
        {
            Stop();
            status = "Select a Windows audio output.";
            return false;
        }
        using var preparation = new CancellationTokenSource();
        preparingPlayback = preparation;
        try
        {
            selected = ResolvePlaybackTrack(selected);
            var route = SelectedRoute;
            if (route == Route.Dop && !outputProfile.DopConfirmed)
                throw new InvalidOperationException("Confirm DoP support for this DAC in Output settings.");
            var settings = dsp;
            float volume = DigitalVolume();
            var queue = CaptureQueue(selected);
            int revision = Volatile.Read(ref queueRevision);
            var options = new PlaybackOptions(outputProfile.Memory, outputProfile.TargetRate, outputProfile.OutputBits,
                outputProfile.Sharper, ImpulsePath: settings.ImpulsePath, MinimumPhase: outputProfile.MinimumPhase,
                AsioDriver: outputProfile.AsioDriver, Preparation: preparation.Token, NextTrack: repeatOne ? null : current => queue(current, false),
                MemoryLimitMiB: outputProfile.MemoryLimitMiB, CanAdvance: () => Volatile.Read(ref queueRevision) == revision,
                PauseFadeMilliseconds: outputProfile.PauseFadeMilliseconds, CavernAtmos: outputProfile.CavernAtmos,
                StrictPcm: outputProfile.StrictPcm, MatrixHeadroom: outputProfile.MatrixHeadroom);
            status = options.Memory ? "Decoding track to RAM…" : "Opening audio stream…";
            // Decode and prepare the next rate while the previous output is still playing.
            // Exclusive endpoints are closed before opening the replacement session.
            var session = await Task.Run(() => new Playback(selected, device, route, seconds, settings, volume, options));
            if (request != generation || !ready)
            {
                await Task.Run(session.Dispose);
                return false;
            }
            bool capturedIntent = playbackRequested;
            Stop();
            playbackRequested = PlaybackRequestGuard.PreserveIntent(capturedIntent, playbackRequested);
            try { await pcmLifecycle.WaitAsync(TimeSpan.FromSeconds(10), preparation.Token); }
            catch { await Task.Run(session.Dispose); throw; }
            if (request != generation || !ready)
            {
                await Task.Run(session.Dispose);
                return false;
            }
            session.Stopped += (_, args) => DispatcherQueue.TryEnqueue(() =>
            {
                if (!PlaybackRequestGuard.IsCurrent(request, generation, session, playback))
                    return;
                _ = ContinueAfterPlaybackStoppedAsync(session, args, request);
            });
            session.SetAnalysisEnabled(presentationVisible && liveSignal);
            var window = WindowNative.GetWindowHandle(this);
            if (route is Route.NativeDsd or Route.Dop or Route.AsioPcm)
            {
                playback = session;
                session.Open(device, window);
            }
            else
            {
                var opening = Task.Run(() => session.Open(device, window));
                var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                pcmLifecycle = released.Task;
                try
                {
                    await opening.WaitAsync(TimeSpan.FromSeconds(10), preparation.Token);
                    if (request != generation || !ready)
                        return false;
                    playback = session;
                }
                finally
                {
                    if (!ReferenceEquals(playback, session))
                        _ = ReleaseFailedOpenAsync(opening, session, released);
                    else
                        released.TrySetResult();
                }
            }
            disconnectedTrackId = null;
            RecordPlaybackRoute(session);
            session.Update(dsp, DigitalVolume());
            session.Inspect(channel);
            RefreshPresentation();
            status = "";
            RefreshVolumeMode();
            if (playbackRequested)
            {
                status = session.IsCavernLive ? "Buffering Cavern audio…" : "Buffering audio…";
                await session.WaitUntilBufferedAsync(preparation.Token);
                if (request != generation || !ready)
                    return false;
                status = session.CavernFallback ?? "";
                if (!playbackRequested)
                    return false;
                await session.ResumeAsync().WaitAsync(TimeSpan.FromSeconds(10), preparation.Token);
                if (request != generation || !ready || !ReferenceEquals(playback, session) || !playbackRequested)
                    return false;
                RememberPlayed(selected.Key);
                if (countPlay && seconds == 0)
                    CountPlay(selected);
            }
            return true;
        }
        catch (Exception error)
        {
            if (request != generation || !ready)
                return false;
            Stop();
            ShowPlaybackError(selected, error);
            return false;
        }
        finally
        {
            if (ReferenceEquals(preparingPlayback, preparation))
                preparingPlayback = null;
        }
    }

    private async Task ContinueAfterPlaybackStoppedAsync(Playback session, StoppedEventArgs args, int request)
    {
        try
        {
            if (!PlaybackRequestGuard.IsCurrent(request, generation, session, playback))
                return;
            SyncTrack(session);
            if (session.CurrentTrack.SourceId is { } sourceId && !File.Exists(session.CurrentTrack.Path))
            {
                StopForSource(sourceId, session.Position);
                return;
            }
            resumePosition = session.Position;
            StopForCompletion(request);
            PublishWebState(force: true);
            if (args.Exception is { } error)
            {
                playbackRequested = false;
                RecordPlaybackHealth("Playback interrupted", session.Device.Name, session.Position);
                if (error is FFmpegFailure)
                    ShowPlaybackError(session.CurrentTrack, error);
                else
                    ShowError("Playback stopped", error);
                return;
            }
            if (repeatOne)
                await StartAsync(0, play: true);
            else
                await AdvanceAfterCompletionAsync(request);
            PublishWebState(force: true);
        }
        catch (Exception error)
        {
            if (request == generation)
            {
                Stop();
                ShowError("Could not continue playback", error);
                PublishWebState(force: true);
            }
        }
    }

    private async Task AdvanceAfterCompletionAsync(int request)
    {
        while (ready && request == generation && playback is null && preparingPlayback is null)
        {
            if (track is not { } current)
                return;
            var resolve = CaptureQueue(current);
            int revision = Volatile.Read(ref queueRevision);
            Track? selected = await Task.Run(() => resolve(current, false));
            if (!ready || request != generation || playback is not null || preparingPlayback is not null)
                return;
            if (revision != Volatile.Read(ref queueRevision))
                continue;
            if (selected is null)
            {
                playbackRequested = false;
                status = shuffleEnabled ? "Shuffle finished. Select a track to start a new shuffle." : "";
                return;
            }
            DisplayTrack(selected);
            await StartAsync(0, expectedGeneration: request);
            return;
        }
    }

    private void StopForCompletion(int request)
    {
        if (request != generation)
            return;
        playbackRequested = true;
        var session = playback;
        playback = null;
        lastSignal = null;
        timer.Stop();
        RefreshPresentation();
        if (session is not null)
        {
            InspectPlaybackHealth(session);
            healthSession = null;
            if (session.OutputRoute is Route.NativeDsd or Route.Dop or Route.AsioPcm)
                session.Dispose();
            else
                pcmLifecycle = ClosePcmAsync(Task.CompletedTask, session);
        }
    }

    private void Stop()
    {
        playbackRequested = false;
        var session = playback;
        playback = null;
        lastSignal = null;
        timer.Stop();
        visibilityTimer.Stop();
        if (session is not null)
        {
            InspectPlaybackHealth(session);
            healthSession = null;
            if (session.OutputRoute is Route.NativeDsd or Route.Dop or Route.AsioPcm)
                session.Dispose();
            else
                pcmLifecycle = ClosePcmAsync(Task.CompletedTask, session);
        }
    }

    private static async Task ReleaseFailedOpenAsync(Task opening, Playback session, TaskCompletionSource released)
    {
        try { await ClosePcmAsync(opening, session).ConfigureAwait(false); }
        finally { released.TrySetResult(); }
    }

    private static async Task ClosePcmAsync(Task opening, Playback session)
    {
        try { await opening.ConfigureAwait(false); }
        catch (Exception error) { Diagnostics.Write("Opening PCM output", error); }
        await Task.Run(() => Diagnostics.Cleanup("Closing PCM session", session.Dispose)).ConfigureAwait(false);
    }

    private async Task MoveAsync(int direction, Func<bool>? stillCurrent = null)
    {
        if (playback is { } session)
            SyncTrack(session);
        if (track is not { } current)
        {
            if (direction > 0)
            {
                if (webQueued.FirstOrDefault() is { } pending)
                {
                    DisplayTrack(ResolvePlaybackTrack(pending));
                    await StartAsync(0);
                }
            }
            return;
        }
        int request = ++moveRevision;
        int currentGeneration = generation;
        var resolve = CaptureQueue(current);
        int revision = Volatile.Read(ref queueRevision);
        await RunUiAction("Finding the next track", async () =>
        {
            var selected = await Task.Run(() => resolve(current, direction < 0));
            if (!ready || request != moveRevision || currentGeneration != generation || stillCurrent?.Invoke() == false)
                return;
            if (revision != Volatile.Read(ref queueRevision))
            {
                await MoveAsync(direction, stillCurrent);
                return;
            }
            if (selected is not null)
            {
                DisplayTrack(selected);
                await StartAsync(0);
            }
            else if (direction > 0)
                status = shuffleEnabled && playback is null
                    ? "Shuffle finished. Select a track to start a new shuffle."
                    : "No playable track follows this one.";
        });
    }

}
