# Existing architecture

App.OnLaunched obtains activation arguments, hashes the data directory for single-instance registration, redirects secondary launches and creates MainWindow. Failed construction gets a diagnostic window (App.xaml.cs:31–89). File activation and launch arguments converge on OpenActivatedFiles, serialized through fileActivation (UI/MainWindow.xaml.cs:26–79).

MainWindow partial classes own UI state, playback reference, output settings, device timers, track selection and cancellation scopes. InitializeGlassroom maps local assets to a virtual HTTPS host, disables unwanted navigation and wires messages (UI/Glassroom.cs:32–124). WebStatus and WebTrack are projections, not the playback clock. The 125 ms bridge timer and 45 ms desktop timer sample state independently (UI/Glassroom.cs:20–30, UI/MainWindow.xaml.cs:14,111–120).

RunSourceScan → ScanMusicFolder snapshots the mount, compares changes, checks reserves, awaits one probe at a time, saves batches and reconciles deletions after mount checks (UI/MusicSources.cs:198–414). SQLite transactions start in Library/Library.cs:325,359. Artwork has separate storage and scheduling. Playback, prefetch and analysis may still run external processes alongside that one scan worker.

Closing the window disables dispatch, closes widget/media controls and WebView, cancels preparation and library work, and calls Stop (UI/MainWindow.xaml.cs:96–109,486–499). Playback owns output and decoder lifetimes. Cancellation does not prove every asynchronous job has returned by window close. See R2 and R7.
