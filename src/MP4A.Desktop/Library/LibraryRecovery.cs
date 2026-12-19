using Microsoft.Data.Sqlite;

namespace Soundroom;

internal static class LibraryRecovery
{
    private const int SqliteCorrupt = 11;
    private const int SqliteNotADatabase = 26;

    internal static bool RestorePending(string profile) => File.Exists(PendingPath(profile));

    private static string PendingPath(string profile) => Path.Combine(profile, "library.restore-pending");
    private static SqliteConnection Open(string path, SqliteOpenMode mode) =>
        SoundroomSqlite.Open(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = mode,
            Pooling = false
        }.ToString());

    public static string CreateBackup(SqliteConnection source, string profile, string reason)
    {
        string directory = Path.Combine(profile, "LibraryBackups");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{reason}-{Guid.NewGuid():N}.db");
        string temporary = path + ".partial";
        try
        {
            using (var copy = Open(temporary, SqliteOpenMode.ReadWriteCreate))
            {
                source.BackupDatabase(copy);
                Validate(copy);
                using var journal = copy.CreateCommand();
                journal.CommandText = "PRAGMA journal_mode=DELETE";
                if (!string.Equals(journal.ExecuteScalar() as string, "delete", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Could not finalize the standalone library backup.");
            }
            File.Move(temporary, path);
            return path;
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    // Called before the library or WebView starts, while this process owns the profile.
    public static void Restore(string profile, string backupName)
    {
        if (backupName != Path.GetFileName(backupName) || !backupName.EndsWith(".db", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Supply the name of a .db file in the active profile's LibraryBackups folder.");

        using var backup = Open(Path.Combine(profile, "LibraryBackups", backupName), SqliteOpenMode.ReadOnly);
        Validate(backup);
        string path = Path.Combine(profile, "library.db");
        bool existing = File.Exists(path);
        if (RestorePending(profile) || (existing && !CanSnapshot(path)))
        {
            ReplaceDamagedLibrary(profile, path, backup);
            return;
        }
        using var destination = Open(path, existing ? SqliteOpenMode.ReadWrite : SqliteOpenMode.ReadWriteCreate);
        if (existing)
            CreateBackup(destination, profile, "before-restore");
        backup.BackupDatabase(destination);
    }

    private static bool CanSnapshot(string path)
    {
        try
        {
            using var current = Open(path, SqliteOpenMode.ReadOnly);
            Validate(current);
            return true;
        }
        catch (InvalidDataException) { return false; }
        catch (SqliteException error) when (error.SqliteErrorCode is SqliteCorrupt or SqliteNotADatabase) { return false; }
    }

    private static void ReplaceDamagedLibrary(string profile, string path, SqliteConnection backup)
    {
        string replacement = CreateBackup(backup, profile, "restore-staged");
        string quarantine = Path.Combine(profile, "LibraryBackups", $"quarantine-{Guid.NewGuid():N}");
        Directory.CreateDirectory(quarantine);
        string marker = PendingPath(profile);
        // A failed or interrupted move leaves startup blocked and another explicit restore can resume.
        using (var pending = new FileStream(marker, FileMode.OpenOrCreate, FileAccess.Write))
        {
            pending.WriteByte(1);
            pending.Flush(flushToDisk: true);
        }
        foreach (string suffix in new[] { "", "-wal", "-shm", "-journal" })
        {
            string original = path + suffix;
            if (File.Exists(original))
                File.Move(original, Path.Combine(quarantine, Path.GetFileName(original)));
        }
        File.Move(replacement, path);
        File.Delete(marker);
    }

    private static void Validate(SqliteConnection database)
    {
        using var command = database.CreateCommand();
        command.CommandText = "PRAGMA quick_check";
        if (!string.Equals(command.ExecuteScalar() as string, "ok", StringComparison.Ordinal))
            throw new InvalidDataException("The library backup did not pass SQLite integrity checks.");
        command.CommandText = """
            SELECT COUNT(*) FROM sqlite_master
            WHERE type='table' AND name IN ('tracks', 'settings', 'presets')
            """;
        if (Convert.ToInt64(command.ExecuteScalar()) != 3)
            throw new InvalidDataException("The backup does not contain an MP4A library.");
    }
}
