using Microsoft.UI.Xaml.Controls;

namespace Soundroom;

public sealed partial class MainWindow
{
    private bool resettingLibrary;
    private bool confirmingLibraryReset;

    private async Task ResetLibraryAsync()
    {
        await libraryInitialization;
        if (!catalogReady || confirmingLibraryReset || choosingMusic || choosingFFmpeg)
            return;

        confirmingLibraryReset = true;
        try
        {
            var confirm = new ContentDialog
            {
                XamlRoot = WindowSurface.XamlRoot,
                Title = "Reset library?",
                Content = "MP4A saves a recovery backup before clearing imported tracks, cached artwork, listening history, the queue, playlists, and remembered music folders. Your audio files, audio preferences, and EQ presets are kept.",
                PrimaryButtonText = "Reset library",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close
            };
            if (await confirm.ShowAsync() != ContentDialogResult.Primary || !ready)
                return;

            lock (coverJobGate)
            {
                resettingLibrary = true;
                Interlocked.Increment(ref artworkRevision);
            }
            sourceScanCancellation?.Cancel();
            status = "Resetting the library…";
            StopFromMediaControls();
            moveRevision++;
            ResetPlaybackOrder(keepCurrent: false);
            PublishWebState(force: true);

            while (checkingMounts || scanning || importing || reindexing || choosingMusic)
                await Task.Delay(25, libraryLifetime.Token);
            if (sourceScan is { } scan)
                await scan;
            await fileActivation;
            await Task.Run(library.BackupBeforeReset, libraryLifetime.Token);
            StopFromMediaControls();
            await Task.WhenAll(coverJobs.Values.Select(job => job.Value));
            await thumbnails.ClearAsync();
            await Task.Run(library.ResetMusicLibrary, libraryLifetime.Token);

            foreach (var watcher in watchers.Values)
                watcher.Dispose();
            watchers.Clear();
            dirtySources.Clear();
            importResults.Clear();
            playbackHealth.Clear();
            lastHealthRoute = null;
            mountedSources.Clear();
            musicSources.Clear();
            track = null;
            disconnectedTrackId = null;
            bookletKey = null;
            bookletAssets = [];
            smartFilter = new();
            webQueued = [];
            webQueueScope = null;
            webPlaylistScope = null;
            ResetPlaybackOrder(keepCurrent: false);
            RefreshLibrary();
            status = "Library reset.";
            Diagnostics.RecordHealth(Diagnostics.HealthEvent.LibraryResetCompleted);
        }
        finally
        {
            lock (coverJobGate)
                resettingLibrary = false;
            confirmingLibraryReset = false;
            if (ready)
                PublishWebState(force: true);
        }
    }
}
