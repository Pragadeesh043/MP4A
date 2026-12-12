namespace Soundroom;

public sealed partial class MainWindow
{
    private sealed record ImportFailure(string File, string Reason);
    private sealed record ImportResult(DateTimeOffset CompletedAt, int Imported, int Skipped, ImportFailure[] Failures);

    private readonly Dictionary<string, ImportResult?> importResults = new(StringComparer.Ordinal);

    private ImportResult? LastImport(string id)
    {
        if (!importResults.TryGetValue(id, out var result))
            importResults[id] = result = library.Get<ImportResult>("import:" + id);
        return result;
    }

    private void SaveImportResult(string id, ImportResult result)
    {
        library.Put("import:" + id, result);
        importResults[id] = result;
    }

    private async Task<object> ReadImportResults()
    {
        await libraryInitialization;
        var sources = musicSources.Select(source => new
        {
            source.Id, source.Name, online = mountedSources.ContainsKey(source.Id), result = LastImport(source.Id)
        }).ToList();
        if (LastImport("") is { } files)
            sources.Insert(0, new { Id = "", Name = "Added files", online = true, result = (ImportResult?)files });
        return new { scanningSourceId, importing, sources };
    }

    private async Task RetryImport(string id)
    {
        await libraryInitialization;
        if (resettingLibrary || importing || reindexing || choosingMusic || sourceScan is { IsCompleted: false })
            throw new InvalidOperationException("Wait for the active library operation to finish.");
        if (LastImport(id) is not { Failures.Length: > 0 } report || !await EnsureFFmpegAsync())
            return;
        if (resettingLibrary || importing || reindexing || sourceScan is { IsCompleted: false })
            throw new InvalidOperationException("Wait for the active library operation to finish.");
        if (id.Length == 0)
        {
            await Import(report.Failures.Select(failure => failure.File));
            return;
        }
        if (musicSources.FirstOrDefault(source => source.Id == id) is not { } source ||
            !mountedSources.TryGetValue(id, out string? root) || !Directory.Exists(root))
            throw new IOException("Reconnect the music source before retrying.");
        sourceScan = RunSourceScan(source, root, report.Failures);
        await sourceScan;
    }

    private static ImportFailure ReadImportFailure(string path, Exception error)
    {
        Diagnostics.Write("Reading track metadata during import", error);
        string reason = error switch
        {
            FileNotFoundException or DirectoryNotFoundException => "The file could not be found.",
            UnauthorizedAccessException => "Windows denied access to the file.",
            FFmpegFailure => error.Message,
            IOException when error.Message.StartsWith("This file has no audio stream", StringComparison.Ordinal) ||
                error.Message.StartsWith("The file reports an unsupported", StringComparison.Ordinal) => error.Message,
            _ => "MP4A could not read the file. See the diagnostics log for details."
        };
        return new(path, reason);
    }
}
