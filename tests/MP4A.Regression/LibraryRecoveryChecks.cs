using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Soundroom;

internal static class LibraryRecoveryChecks
{
    public static void Run(string root)
    {
        string profile = Path.Combine(root, "synthetic-profile");
        var library = new Library(profile, "fixture-v1");
        // Keep a WAL connection alive so a copy of just library.db cannot capture every committed write.
        using var wal = SoundroomSqlite.Open(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(profile, "library.db"), Pooling = false
        }.ToString());
        library.Put("user-playlists", new[] { "Synthetic playlist" });
        library.Put("music-sources", new[] { "Synthetic source" });
        library.Put("output-mode", "Synthetic output");
        library.SavePreset("Synthetic EQ", DspSettings.Flat());
        string resetBackup = library.BackupBeforeReset();
        library.ResetMusicLibrary();
        Require(library.Get<string[]>("user-playlists") is null, "reset removed playlist fixture");
        library.Put("output-mode", "Changed after reset");

        string backupDirectory = Path.Combine(profile, "LibraryBackups");
        string invalidPath = Path.Combine(backupDirectory, "invalid.db");
        File.WriteAllText(invalidPath, "Not a SQLite database");
        try
        {
            LibraryRecovery.Restore(profile, "invalid.db");
            throw new InvalidOperationException("Invalid backup was accepted");
        }
        catch (SqliteException) { }
        Require(library.Get<string>("output-mode") == "Changed after reset", "invalid backup left live data intact");
        wal.Close();
        SqliteConnection.ClearAllPools();
        LibraryRecovery.Restore(profile, Path.GetFileName(resetBackup));
        Require(library.Get<string[]>("user-playlists")?.Single() == "Synthetic playlist", "reset backup restored playlist");
        Require(library.Get<string[]>("music-sources")?.Single() == "Synthetic source", "reset backup restored source setting");
        Require(library.Get<string>("output-mode") == "Synthetic output", "reset backup restored output setting");
        Require(library.Presets().ContainsKey("Synthetic EQ"), "reset backup restored EQ preset");
        Require(Directory.GetFiles(backupDirectory, "*before-restore*.db").Length == 1, "restore preserved overwritten data");

        library = new Library(profile, "fixture-v2");
        string upgrade = Directory.GetFiles(backupDirectory, "*before-upgrade*.db").Single();
        _ = new Library(profile, "fixture-v2");
        Require(Directory.GetFiles(backupDirectory, "*before-upgrade*.db").Length == 1, "same version did not create another backup");
        library.Put("user-playlists", new[] { "Changed after upgrade" });
        SqliteConnection.ClearAllPools();
        LibraryRecovery.Restore(profile, Path.GetFileName(upgrade));
        Require(library.Get<string[]>("user-playlists")?.Single() == "Synthetic playlist", "upgrade backup restored playlist");
        Require(library.Get<string>("output-mode") == "Synthetic output", "upgrade backup restored output setting");
        SqliteConnection.ClearAllPools();
        string database = Path.Combine(profile, "library.db");
        const string damaged = "Synthetic corrupt destination";
        File.WriteAllText(database, damaged);
        LibraryRecovery.Restore(profile, Path.GetFileName(upgrade));
        Require(library.Get<string[]>("user-playlists")?.Single() == "Synthetic playlist", "valid backup replaced corrupt destination");
        Require(Directory.EnumerateFiles(backupDirectory, "library.db", SearchOption.AllDirectories)
            .Any(file => File.ReadAllText(file) == damaged), "corrupt destination was quarantined intact");
        SqliteConnection.ClearAllPools();
        string interrupted = Path.Combine(backupDirectory, "quarantine-interrupted-fixture");
        Directory.CreateDirectory(interrupted);
        File.Move(database, Path.Combine(interrupted, "library.db"));
        File.WriteAllText(database + "-wal", "Synthetic orphaned WAL");
        File.WriteAllText(Path.Combine(profile, "library.restore-pending"), "1");
        try
        {
            _ = new Library(profile, "fixture-v2");
            throw new Exception("Interrupted restore allowed normal startup");
        }
        catch (InvalidOperationException) { }
        LibraryRecovery.Restore(profile, Path.GetFileName(upgrade));
        Require(!LibraryRecovery.RestorePending(profile) && File.Exists(Path.Combine(interrupted, "library.db")),
            "retry completed without changing the previous quarantine");
        Require(Directory.EnumerateFiles(backupDirectory, "library.db-wal", SearchOption.AllDirectories)
            .Any(file => File.ReadAllText(file) == "Synthetic orphaned WAL"), "orphaned WAL was preserved");
        Require(new Library(profile, "fixture-v2").Get<string>("output-mode") == "Synthetic output",
            "normal startup succeeded after retry");
        VerifyBackupFailure(root);
        Console.WriteLine("Library recovery passed: pre-reset WAL snapshot, version-change snapshot, invalid backup rejection, and playlist/settings restoration.");
    }

    private static void VerifyBackupFailure(string root)
    {
        string profile = Path.Combine(root, "backup-unavailable");
        var library = new Library(profile, "fixture-v1");
        library.Put("user-playlists", new[] { "Preserved after backup failure" });
        // A file occupying the backup directory makes the failure deterministic on Windows.
        string obstacle = Path.Combine(profile, "LibraryBackups");
        File.WriteAllText(obstacle, "Synthetic backup directory failure");
        try
        {
            _ = new Library(profile, "fixture-v2");
            throw new Exception("Upgrade continued without a backup");
        }
        catch (IOException) { }
        Require(library.Get<string[]>("user-playlists")?.Single() == "Preserved after backup failure",
            "failed upgrade backup left the playlist unchanged");
        File.Delete(obstacle);
        _ = new Library(profile, "fixture-v2");
        Require(Directory.GetFiles(obstacle, "*before-upgrade*.db").Length == 1,
            "retry still required and created the upgrade backup");
    }

    private static void Require(bool condition, string check)
    {
        if (!condition)
            throw new InvalidOperationException("Library recovery: " + check);
    }

    public static async Task RunDesktopAsync(string root, string executable)
    {
        string profile = Path.Combine(root, "desktop-profile");
        var library = new Library(profile, "fixture-installed-previous-version");
        library.Put("user-playlists", new[] { "Synthetic desktop playlist" });
        library.Put("output-mode", "Synthetic desktop output");
        string backup = library.BackupBeforeReset();
        library.Put("output-mode", "Different snapshot while the player is open");
        string alternate = library.BackupBeforeReset();
        SqliteConnection.ClearAllPools();
        File.WriteAllText(Path.Combine(profile, "library.db"), "Damaged desktop fixture");

        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        start.Environment["MP4A_DATA_DIRECTORY"] = profile;
        start.ArgumentList.Add("--restore-library-backup");
        start.ArgumentList.Add(Path.GetFileName(backup));
        using var player = Process.Start(start) ?? throw new InvalidOperationException("Could not start the isolated player.");
        try
        {
            string log = Path.Combine(profile, "Logs", "Soundroom.log");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            while (true)
            {
                Require(!player.HasExited, "desktop recovery app exited before startup");
                if (File.Exists(log) && (await File.ReadAllTextAsync(log, timeout.Token)).Contains("event=GlassroomReady", StringComparison.Ordinal))
                    break;
                await Task.Delay(250, timeout.Token);
            }
            Require(library.Get<string[]>("user-playlists")?.Single() == "Synthetic desktop playlist",
                "desktop launch argument restored the synthetic playlist");
            Require(library.Get<string>("output-mode") == "Synthetic desktop output",
                "desktop launch argument restored synthetic settings");
            Require(Directory.GetFiles(Path.Combine(profile, "LibraryBackups"), "*before-upgrade*.db").Length == 1,
                "desktop startup recorded the old library version before schema initialization");
            start.ArgumentList[1] = Path.GetFileName(alternate);
            using var blocked = Process.Start(start) ?? throw new InvalidOperationException("Could not start the second isolated player.");
            try
            {
                using var refusalTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                while (!(await File.ReadAllTextAsync(log, refusalTimeout.Token))
                    .Contains("Close MP4A for this profile before restoring a library backup.", StringComparison.Ordinal))
                {
                    Require(!blocked.HasExited, "second player exited without recording a restore refusal");
                    await Task.Delay(250, refusalTimeout.Token);
                }
                Require(library.Get<string>("output-mode") == "Synthetic desktop output",
                    "a second app instance could not overwrite the active profile");
            }
            finally { await CloseFixtureAsync(blocked); }
            Console.WriteLine("Desktop recovery passed: launch argument, damaged-profile recovery, version snapshot, WebView startup, and active-profile refusal.");
        }
        finally { await CloseFixtureAsync(player); }
    }

    private static async Task CloseFixtureAsync(Process player)
    {
        if (!player.HasExited)
        {
            player.CloseMainWindow();
            if (!player.WaitForExit(5000))
                player.Kill(entireProcessTree: true);
            await player.WaitForExitAsync();
        }
    }
}
