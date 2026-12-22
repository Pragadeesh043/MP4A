using System.Text;

namespace Soundroom;

internal static class PlaylistFiles
{
    private static readonly UTF8Encoding Encoding = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static async Task<string[]> ReadEntriesAsync(string file, CancellationToken cancellation)
    {
        string text;
        try { text = await MediaLimits.ReadListAsync(file, Encoding, cancellation); }
        catch (DecoderFallbackException error)
        {
            throw new InvalidDataException("Save this playlist as UTF-8 and try again.", error);
        }
        using var lines = new StringReader(text);
        var entries = new List<string>();
        while (lines.ReadLine() is { } line)
        {
            string entry = line.Trim();
            if (entry.Length != 0 && !entry.StartsWith('#'))
                entries.Add(entry);
        }
        return entries.ToArray();
    }

    public static string ResolveEntry(string playlistFile, string entry)
    {
        if (Path.IsPathFullyQualified(entry))
            return Path.GetFullPath(entry);
        if (Uri.TryCreate(entry, UriKind.Absolute, out var uri))
            return uri.IsFile ? Path.GetFullPath(uri.LocalPath) : "";
        return Path.GetFullPath(entry, Path.GetDirectoryName(playlistFile)!);
    }

    public static Task WriteAsync(string file, IEnumerable<string> paths, CancellationToken cancellation) =>
        File.WriteAllLinesAsync(file, paths.Prepend("#EXTM3U"), Encoding, cancellation);
}
