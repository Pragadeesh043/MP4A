using System.Diagnostics;
using System.Text;

namespace Soundroom;

internal static class MediaLimits
{
    // Continue draining both pipes even after reaching the limit to avoid blocking the child.
    public static async Task<string> CaptureAsync(TextReader reader, bool metadata = false)
    {
        int limit = metadata ? 4 * 1024 * 1024 : 32768;
        var text = new StringBuilder();
        char[] buffer = new char[4096];
        bool overflow = false;
        int n;
        while ((n = await reader.ReadAsync(buffer.AsMemory()).ConfigureAwait(false)) != 0)
        {
            if (metadata && overflow)
                continue;
            text.Append(buffer, 0, n);
            if (text.Length > limit)
            {
                overflow = true;
                text.Remove(0, text.Length - limit);
            }
        }
        if (metadata && overflow)
            throw new InvalidDataException("Media metadata exceeds the 4 million character limit.");
        return text.ToString();
    }

    public static async Task<string> ProbeAsync(Process process, CancellationToken cancellation = default)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(TimeSpan.FromSeconds(45));
        var output = CaptureAsync(process.StandardOutput, metadata: true);
        var error = CaptureAsync(process.StandardError);
        try
        {
            await process.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(); }
            catch (InvalidOperationException) { }
            await process.WaitForExitAsync().ConfigureAwait(false);
            try { await Task.WhenAll(output, error).ConfigureAwait(false); }
            catch (InvalidDataException) { }
            cancellation.ThrowIfCancellationRequested();
            throw new IOException("Reading media metadata timed out.");
        }
        await Task.WhenAll(output, error).ConfigureAwait(false);
        if (process.ExitCode != 0)
            throw new FFmpegFailure(process.StartInfo.FileName, process.ExitCode, await error);
        return await output;
    }

    public static async Task<string> ReadListAsync(string file, Encoding encoding, CancellationToken token)
    {
        await using var stream = File.OpenRead(file);
        if (stream.Length > 8 * 1024 * 1024)
            throw new InvalidDataException("Track list exceeds 8 MiB.");
        byte[] bytes = new byte[stream.Length];
        await stream.ReadExactlyAsync(bytes, token);
        if (encoding == Encoding.UTF8)
        {
            // CUE previously used File.ReadAllLinesAsync, including BOM detection.
            foreach (var candidate in new[] { Encoding.UTF32, new UTF32Encoding(true, true), Encoding.Unicode, Encoding.BigEndianUnicode })
                if (bytes.AsSpan().StartsWith(candidate.GetPreamble()))
                {
                    encoding = candidate;
                    break;
                }
        }
        string text = encoding.GetString(bytes).TrimStart('\uFEFF');
        int count = 0, length = 0;
        foreach (char c in text)
        {
            if (c is '\r' or '\n')
            {
                length = 0;
                if (++count > 200000)
                    throw new InvalidDataException("Too many lines in track list.");
            }
            else if (++length > 32768)
                throw new InvalidDataException("Track list line exceeds 32768 characters.");
        }
        return text;
    }
}
