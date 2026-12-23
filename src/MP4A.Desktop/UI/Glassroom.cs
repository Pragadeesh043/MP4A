using System.Text.Json;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.Web.WebView2.Core;
using NAudio.Wave;

namespace Soundroom;

public sealed partial class MainWindow
{
    private const string GlassroomUrl = "https://mp4a.glassroom.test/index.html";
    private const int RuntimeFileNotFound = unchecked((int)0x80070002);
    private const int RuntimePathNotFound = unchecked((int)0x80070003);
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);
    private readonly DispatcherTimer glassroomTimer = new() { Interval = TimeSpan.FromMilliseconds(125) };
    private Task libraryInitialization = Task.CompletedTask;
    private WebView2? glassroom;
    private bool glassroomConnected;
    private WebStatus? publishedWebStatus;
    private int webCatalogRevision;
    private int lastGlassroomRequestId;

    private sealed record WebSignalPath(string Mode, bool Dsp, int? PcmRate);
    private sealed record WebStatus(string? Key, bool Playing, bool Pausing, double Volume, bool VolumeEnabled, string Status,
        int CatalogRevision, int QueueRevision, string Output, bool Shuffled, bool RepeatOne, bool Fullscreen, bool CustomCaption,
        WebSignalPath? SignalPath, bool MediaToolsAvailable, bool CanResumeSource, bool? CanGoNext);
    private sealed record WebTrack(string Id, string Title, string Artist, string AlbumId, string Album,
        string? Artwork, double Duration, int Number, string Codec, int Rate, int SourceRate, int Bits, int Channels, long BitRate, string? ArtworkPreview);

    private async void InitializeGlassroom()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "Glassroom");
        if (!File.Exists(Path.Combine(folder, "index.html")))
        {
            GlassroomFailed(new FileNotFoundException("Glassroom assets are missing. Rebuild or reinstall MP4A."));
            return;
        }

        var view = new WebView2
        {
            DefaultBackgroundColor = Colors.Transparent,
            Opacity = 0,
            IsHitTestVisible = false,
            IsTabStop = false
        };
        glassroom = view;
        Exception? initializationError = null;
        void RecordInitialization(WebView2 sender, CoreWebView2InitializedEventArgs args) => initializationError = args.Exception;
        view.CoreWebView2Initialized += RecordInitialization;
        try
        {
            Grid.SetRow(view, 1);
            WindowSurface.Children.Add(view);
            CoreWebView2Environment environment;
            try
            {
                environment = await CoreWebView2Environment.CreateWithOptionsAsync(
                    null, Path.Combine(Diagnostics.DataDirectory, "WebView2"), null);
            }
            catch (Exception error) when (error.HResult is RuntimeFileNotFound or RuntimePathNotFound)
            {
                if (ready && glassroom == view)
                    GlassroomFailed(new InvalidOperationException(
                        "Install the Microsoft Edge WebView2 Runtime, then select Reload Glassroom.", error),
                        needsRuntime: true);
                return;
            }
            if (!ready || glassroom != view)
                return;
            await view.EnsureCoreWebView2Async(environment);
            if (!ready || glassroom != view)
                return;

            var core = view.CoreWebView2 ?? throw new InvalidOperationException(
                "WebView2 could not create its browser controller.", initializationError);
            core.SetVirtualHostNameToFolderMapping("mp4a.glassroom.test", folder, CoreWebView2HostResourceAccessKind.Deny);
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.IsPinchZoomEnabled = false;
            core.Settings.IsSwipeNavigationEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.NavigationStarting += (_, args) =>
            {
                args.Cancel = args.Uri != GlassroomUrl;
                if (!args.Cancel && glassroom == view)
                    lastGlassroomRequestId = 0;
            };
            core.NewWindowRequested += (_, args) => args.Handled = true;
            core.NavigationCompleted += (_, args) =>
            {
                if (glassroom == view && !args.IsSuccess)
                    GlassroomFailed(new InvalidOperationException($"Navigation failed ({args.WebErrorStatus})."));
            };
            core.ProcessFailed += (_, args) =>
            {
                if (glassroom == view)
                    GlassroomFailed(new InvalidOperationException($"WebView2 stopped ({args.ProcessFailedKind})."));
            };
            core.WebMessageReceived += (_, message) => ReceiveGlassroomMessage(view, core, message);
            ConfigureWebArtwork(core);
            core.Navigate(GlassroomUrl);
        }
        catch (Exception error)
        {
            if (ready && glassroom == view)
                GlassroomFailed(error);
        }
        finally
        {
            view.CoreWebView2Initialized -= RecordInitialization;
        }
    }

    private void GlassroomFailed(Exception error, bool needsRuntime = false)
    {
        Diagnostics.RecordHealth(Diagnostics.HealthEvent.GlassroomFailed);
        glassroomConnected = false;
        glassroomTimer.Stop();
        if (glassroom is { } view)
        {
            view.Opacity = 0;
            view.IsHitTestVisible = false;
            view.IsTabStop = false;
            view.Visibility = Visibility.Collapsed;
        }
        StartupPanel.Visibility = Visibility.Visible;
        StartupStatus.Text = Diagnostics.Report("Opening Glassroom", error);
        GetWebViewRuntime.Visibility = needsRuntime ? Visibility.Visible : Visibility.Collapsed;
        RestartGlassroom.Visibility = Visibility.Visible;
        SetGlassroomRecoveryKeyboard(true);
        Activated -= FocusGlassroomRecoveryOnActivation;
        Activated += FocusGlassroomRecoveryOnActivation;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (ready && RestartGlassroom.Visibility == Visibility.Visible)
                RestartGlassroom.Focus(FocusState.Keyboard);
        });
    }

    private void FocusGlassroomRecoveryOnActivation(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState != WindowActivationState.Deactivated && ready &&
            RestartGlassroom.Visibility == Visibility.Visible)
            RestartGlassroom.Focus(FocusState.Keyboard);
    }

    private void InvokeReloadGlassroomShortcut(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (!ready || RestartGlassroom.Visibility != Visibility.Visible)
            return;
        args.Handled = true;
        ReloadGlassroom(sender, new RoutedEventArgs());
    }

    private void SetGlassroomRecoveryKeyboard(bool recovering)
    {
        ReloadGlassroomShortcut.IsEnabled = recovering;
        CaptionMinimize.IsTabStop = !recovering;
        CaptionMaximize.IsTabStop = !recovering;
        CaptionClose.IsTabStop = !recovering;
    }

    private void ReloadGlassroom(object sender, RoutedEventArgs args)
    {
        Activated -= FocusGlassroomRecoveryOnActivation;
        SetGlassroomRecoveryKeyboard(false);
        RestartGlassroom.Visibility = Visibility.Collapsed;
        GetWebViewRuntime.Visibility = Visibility.Collapsed;
        StartupStatus.Text = "Opening Glassroom…";
        if (glassroom is { } view)
        {
            glassroom = null;
            view.Close();
            WindowSurface.Children.Remove(view);
        }
        InitializeGlassroom();
    }

    private void DisplayGlassroom()
    {
        if (glassroom is null || !glassroomConnected)
            return;
        StartupPanel.Visibility = Visibility.Collapsed;
        Activated -= FocusGlassroomRecoveryOnActivation;
        SetGlassroomRecoveryKeyboard(false);
        Diagnostics.RecordHealth(Diagnostics.HealthEvent.GlassroomReady);
        glassroom.Visibility = Visibility.Visible;
        glassroom.Opacity = 1;
        glassroom.IsHitTestVisible = true;
        glassroom.IsTabStop = true;
        glassroom.Focus(FocusState.Programmatic);
    }

    private async void ReceiveGlassroomMessage(
        WebView2 view, CoreWebView2 core, CoreWebView2WebMessageReceivedEventArgs message)
    {
        if (!ready || glassroom != view ||
            message.Source != GlassroomUrl || message.WebMessageAsJson.Length > 32_768)
            return;
        int id = 0;
        try
        {
            using var document = JsonDocument.Parse(message.WebMessageAsJson);
            var request = document.RootElement;
            if (request.ValueKind == JsonValueKind.Object &&
                request.TryGetProperty("event", out var startupEvent) &&
                startupEvent.ValueKind == JsonValueKind.String &&
                startupEvent.GetString() == "startupFailed" &&
                request.TryGetProperty("v", out var version) &&
                version.ValueKind == JsonValueKind.Number && version.TryGetInt32(out int protocol) && protocol == 1)
            {
                GlassroomFailed(new InvalidOperationException("Glassroom could not start. Select Reload Glassroom to try again."));
                return;
            }
            if (request.ValueKind != JsonValueKind.Object ||
                !request.TryGetProperty("id", out var requestId) || requestId.ValueKind != JsonValueKind.Number ||
                !requestId.TryGetInt32(out id) || id <= 0 ||
                !request.TryGetProperty("v", out var requestVersion) || requestVersion.ValueKind != JsonValueKind.Number ||
                !requestVersion.TryGetInt32(out int requestProtocol) || requestProtocol != 1)
                return;
            var args = request.GetProperty("args");
            string method = request.GetProperty("method").GetString() ?? "";
            // The page sends strictly increasing IDs. Ignore replays before dispatch so a
            // duplicate message cannot repeat a mutation or settle the original promise early.
            if (id <= lastGlassroomRequestId)
                return;
            lastGlassroomRequestId = id;
            object? data = await HandleGlassroomRequest(method, args);
            if (!ready || glassroom != view)
                return;
            if (method is "play" or "pause" or "seek" or "next" or "previous" or "volume" or "enqueue" or "remove" or "jump" or "jumpShuffle" or "selectOutput" or "saveOutput" or "createPlaylist" or "editPlaylist" or "deletePlaylist")
                PublishWebState(force: true);
            PostGlassroom(new { v = 1, id, ok = true, result = data }, core);
        }
        catch (Exception error)
        {
            if (!ready || id <= 0 || glassroom != view)
                return;
            if (error is FFmpegFailure)
                Diagnostics.Write("Handling the player command", error);
            string detail = error is InvalidOperationException or IOException
                ? error.Message : Diagnostics.Report("Handling the player command", error);
            PostGlassroom(new { v = 1, id, ok = false, error = detail }, core);
        }
    }

    private async Task<object?> HandleGlassroomRequest(string method, JsonElement args)
    {
        if (resettingLibrary && method != "state")
            throw new InvalidOperationException("The library is being reset.");
        switch (method)
        {
            case "appInfo":
                return new { version = typeof(MainWindow).Assembly.GetName().Version?.ToString(3),
                    cavernAvailable = CavernSource.Available };
            case "openRepository":
                string destination = WebText(args, "page") switch
                {
                    "repository" => "https://github.com/Pragadeesh043/MP4A",
                    "releases" => "https://github.com/Pragadeesh043/MP4A/releases",
                    "issues" => "https://github.com/Pragadeesh043/MP4A/issues",
                    "cavern" => "https://github.com/VoidXH/Cavern",
                    "cavernLicense" => "https://github.com/VoidXH/Cavern/blob/master/LICENSE.md",
                    "opra" => "https://github.com/opra-project/OPRA",
                    "opraLicense" => "https://github.com/opra-project/OPRA/blob/0b88ecd4e2bef7cf69fd5d50f1d06fb586c10865/LICENSE.md",
                    "opraNotices" => "https://github.com/opra-project/OPRA/blob/0b88ecd4e2bef7cf69fd5d50f1d06fb586c10865/THIRD_PARTY_LICENSES.md",
                    _ => throw new InvalidOperationException("Unknown repository page.")
                };
                if (!await Windows.System.Launcher.LaunchUriAsync(new Uri(destination)))
                    throw new InvalidOperationException("Windows could not open the browser.");
                break;
            case "state":
                if (!glassroomConnected)
                {
                    glassroomConnected = true;
                    DisplayGlassroom();
                    glassroomTimer.Start();
                }
                return WebPlayback(ReadWebStatus());
            case "createPlaylist":
                await libraryInitialization;
                return CreatePlaylistFromWeb(args);
            case "editPlaylist":
                await libraryInitialization;
                return EditPlaylist(args);
            case "deletePlaylist":
                await libraryInitialization;
                DeletePlaylist(WebText(args, "id"));
                break;
            case "shufflePreview":
                await libraryInitialization;
                return await ReadShufflePreview();
            case "jumpShuffle":
                await JumpToShuffleAsync(WebText(args, "id"), WebText(args, "anchorId"),
                    args.GetProperty("revision").GetInt32(), args.GetProperty("catalogRevision").GetInt32());
                break;
            case "resetLibrary":
                await ResetLibraryAsync();
                break;
            case "taskbarWidget":
                return taskbarWidget is not null;
            case "toggleTaskbarWidget":
                return await ToggleTaskbarWidgetAsync();
            case "importPlaylist":
                await libraryInitialization;
                return await ImportPlaylistAsync();
            case "exportPlaylist":
                await libraryInitialization;
                await ExportPlaylistAsync(WebText(args, "id"));
                break;
            case "library":
                await libraryInitialization;
                return await ReadWebLibraryAsync(args);
            case "featuredAlbums":
                await libraryInitialization;
                return await ReadFeaturedAlbumsAsync();
            case "lyrics":
                return await ReadWebLyricsAsync(WebText(args, "id"));
            case "play":
                await PlayFromGlassroom(args);
                break;
            case "pause":
                // Acknowledge the transport request so Play can reverse a fade while it is running.
                _ = RunUiAction("Pausing playback", PausePlaybackAsync);
                break;
            case "seek":
                await SeekAsync(WebText(args, "id"), args.GetProperty("position").GetDouble());
                break;
            case "volume":
                UpdateOutputVolume(Math.Clamp(args.GetProperty("value").GetDouble(), 0, 1) * 100);
                break;
            case "next":
            case "previous":
                await MoveAsync(method == "next" ? 1 : -1);
                break;
            case "enqueue":
            case "remove":
            case "jump":
                await EditGlassroomQueue(method, args);
                break;
            case "theme":
                ApplyGlassroomTheme(args.GetProperty("dark").GetBoolean());
                break;
            case "outputSettings":
                return await ReadOutput();
            case "probeOutput":
                return await ProbeOutput(WebText(args, "id"));
            case "selectOutput":
                await SelectOutput(WebText(args, "id"));
                break;
            case "saveOutput":
                await SaveOutput(WebText(args, "id"), args.GetProperty("profile").Deserialize<OutputProfile>(WebJson)
                    ?? throw new InvalidOperationException("Invalid output profile."));
                break;
            case "librarySettings":
                return await ReadLibrarySettings();
            case "saveLibrary":
                SaveLibrarySettings(args);
                break;
            case "importResults":
                return await ReadImportResults();
            case "retryImport":
                await RetryImport(WebText(args, "id"));
                break;
            case "resumeSource":
                await ResumeSource();
                break;
            case "metadataPeers":
                return await ReadMetadataPeers(WebText(args, "id"));
            case "saveLibraryMetadata":
                await SaveLibraryMetadata(args);
                break;
            case "setLibraryArtwork":
                return await SetLibraryArtwork(WebText(args, "id"), args.GetProperty("clear").GetBoolean());
            case "playbackHealth":
                return playbackHealth.Reverse().ToArray();
            case "trackDetails":
                return await ReadTrackDetails(WebText(args, "id"));
            case "rateTrack":
                await RateTrack(WebText(args, "id"), args.GetProperty("rating").GetInt32());
                break;
            case "analyzeTrack":
                await AnalyzeTrack(WebText(args, "id"), args.GetProperty("edition").GetBoolean());
                break;
            case "sourceQuality":
                return await ScanSourceQuality(WebText(args, "id"), WebText(args, "request"));
            case "cancelSourceQuality":
                if (sourceQualityRequest == WebText(args, "request"))
                    sourceQualityScan?.Cancel();
                break;
            case "booklet":
                return await ReadBooklet(WebText(args, "id"));
            case "bookletPage":
                return await ReadBookletPage(args);
            case "dsp":
                return ReadDsp();
            case "editDsp":
                return await EditDsp(args);
            case "listeningProfiles":
                return ReadListeningProfiles();
            case "saveListeningProfile":
                return SaveListeningProfile(args);
            case "deleteListeningProfile":
                return DeleteListeningProfile(args);
            case "applyListeningProfile":
                return await ApplyListeningProfile(args);
            case "undoListeningProfile":
                return await UndoListeningProfile();
            case "listenSignal":
                return ListenSignal(args.GetProperty("enabled").GetBoolean());
            case "inspectChannel":
                channel = Math.Clamp(args.GetProperty("channel").GetInt32(), 0, Math.Max(0, (playback?.SourceChannels.Length ?? 1) - 1));
                playback?.Inspect(channel);
                break;
            case "signalReport":
                return await ReadSignalReport();
            case "hardwareMute":
                SetHardwareMute(args.GetProperty("muted").GetBoolean());
                break;
            case "desktop":
                OpenDesktopAction(WebText(args, "action"));
                break;
            default:
                throw new InvalidOperationException("Unknown player command.");
        }
        return null;
    }

    private void OpenDesktopAction(string action)
    {
        switch (action)
        {
            case "addFiles": AddFiles(this, new RoutedEventArgs()); break;
            case "watchFolder": AddFolder(this, new RoutedEventArgs()); break;
            case "reindex": ReindexLibrary(this, new RoutedEventArgs()); break;
            case "setupFFmpeg":
                _ = RunUiAction("Setting up FFmpeg", async () => { await EnsureFFmpegAsync(); });
                break;
            case "fullscreen": SwitchFullscreen(); break;
            case "shuffle":
                ToggleShuffle();
                PublishWebState(force: true);
                break;
            case "repeatOne":
                ToggleRepeatOne();
                PublishWebState(force: true);
                break;
            default: throw new InvalidOperationException("Unknown desktop action.");
        }
    }

    private void ApplyGlassroomTheme(bool dark)
    {
        WindowSurface.RequestedTheme = dark ? ElementTheme.Dark : ElementTheme.Light;
        SystemBackdrop ??= Environment.GetCommandLineArgs().Contains("--acrylic")
            ? new DesktopAcrylicBackdrop() : new MicaBackdrop();
        AppWindow.TitleBar.BackgroundColor = dark ? ColorHelper.FromArgb(255, 8, 8, 8) : ColorHelper.FromArgb(255, 242, 242, 242);
        AppWindow.TitleBar.ButtonBackgroundColor = AppWindow.TitleBar.BackgroundColor;
        AppWindow.TitleBar.ForegroundColor = dark ? Colors.White : Colors.Black;
        AppWindow.TitleBar.ButtonForegroundColor = AppWindow.TitleBar.ForegroundColor;
    }

    private void TickGlassroom()
    {
        if (!ready || !glassroomConnected)
            return;
        PublishWebState(force: false);
        if (presentationVisible && playback?.State == PlaybackState.Playing && track is { } current)
            PostGlassroom(new { v = 1, @event = "progress", data = new { id = current.Key, position = playback.Position } });
    }

    private WebStatus ReadWebStatus() =>
        new(track?.Key, playback?.State == PlaybackState.Playing, playback?.State == PlaybackState.Playing && !playbackRequested,
            outputVolume / 100, volumeEnabled, status,
            webCatalogRevision, Volatile.Read(ref queueRevision), outputDevice?.Name ?? "", shuffleEnabled, repeatOne, AppWindow.Presenter.Kind == AppWindowPresenterKind.FullScreen,
            CaptionBand.Visibility == Visibility.Visible, ReadWebSignalPath(), mediaToolsAvailable, CanResumeSource, NextAvailability());

    private double WebPosition() => playback?.Position ?? resumePosition;

    private object WebPlayback(WebStatus state)
    {
        var current = track;
        var items = current is null ? webQueued : new[] { current }.Concat(webQueued);
        var covers = thumbnails.ReadCovers(items.Select(item => item.Key));
        WebTrack[] queue = items.Select(item => ToWebTrack(item, covers.GetValueOrDefault(item.Key))).ToArray();
        return new
        {
            track = current is null ? null : queue[0],
            state.Playing,
            state.Pausing,
            position = WebPosition(),
            state.Volume,
            queue,
            queueIndex = current is null ? -1 : 0,
            desktop = new { state.Status, state.VolumeEnabled, state.CatalogRevision, state.QueueRevision, state.Output, state.Shuffled, state.RepeatOne, state.Fullscreen,
                state.CustomCaption, state.SignalPath, state.MediaToolsAvailable, state.CanResumeSource, state.CanGoNext }
        };
    }

    private void PublishWebState(bool force)
    {
        UpdateMediaControls(force);
        if (!glassroomConnected)
            return;
        var state = ReadWebStatus();
        if (!force && state == publishedWebStatus)
            return;
        publishedWebStatus = state;
        PostGlassroom(new { v = 1, @event = "state", data = WebPlayback(state) });
    }

    private void PostGlassroom(object value, CoreWebView2? target = null)
    {
        try
        {
            (target ?? glassroom?.CoreWebView2)?.PostWebMessageAsJson(
                JsonSerializer.Serialize(value, WebJson));
        }
        catch (Exception error) { Diagnostics.Write("Sending a Glassroom message", error); }
    }

    private static string WebText(JsonElement args, string name) =>
        args.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
}
