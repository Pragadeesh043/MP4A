using System.Diagnostics;
using System.Globalization;

namespace Soundroom;

internal sealed class PcmDecoder : IDecodedSource
{
    private readonly Process process;
    private readonly Task<string> stderr;
    private readonly Stream stream;
    private readonly Track track;
    private readonly Timer watchdog;
    private long readingSince;
    private int timedOut;
    private int partialBytes;
    private readonly int alignment;
    private int canceled;
    private int disposed;

    public PcmDecoder(Track track, double offset, int rate, string encoding, string? resampler = null, double inputGain = 1)
    {
        this.track = track;
        alignment = checked(track.Channels * (encoding switch
        {
            "s16le" => 2, "s24le" => 3, "s32le" or "f32le" => 4, "f64le" => 8,
            _ => throw new ArgumentException("Unsupported PCM encoding.", nameof(encoding))
        }));
        var args = new List<string> { "-hide_banner", "-v", "error", "-nostdin", "-protocol_whitelist", "file,pipe",
            "-ss", (track.Start + offset).ToString("F9", CultureInfo.InvariantCulture), "-i", track.Path,
            "-map", "0:a:0", "-vn", "-sn", "-dn" };
        if (track.CueIndex > 0)
            args.AddRange(["-t", Math.Max(0, track.Duration - offset).ToString("F9", CultureInfo.InvariantCulture)]);
        if (inputGain != 1)
        {
            // Scale in floating point at the input rate before running the rate-conversion filter.
            string gain = $"aresample=osf=dbl:tsf=dblp:rematrix_volume={inputGain.ToString("R", CultureInfo.InvariantCulture)}";
            resampler = resampler is null ? gain : $"{gain},{resampler}";
        }
        if (resampler is not null)
            args.AddRange(["-af", resampler]);
        args.AddRange(["-ar", rate.ToString(CultureInfo.InvariantCulture), "-c:a", $"pcm_{encoding}", "-f", encoding, "pipe:1"]);
        process = Media.Start("ffmpeg", args.ToArray());
        stderr = MediaLimits.CaptureAsync(process.StandardError);
        stream = process.StandardOutput.BaseStream;
        watchdog = new Timer(CheckRead, null, 5000, 5000);
    }

    private void CheckRead(object? unused)
    {
        long started = Interlocked.Read(ref readingSince);
        if (started == 0 || Stopwatch.GetElapsedTime(started).TotalSeconds < 45 ||
            Interlocked.CompareExchange(ref readingSince, -1, started) != started)
            return;
        Volatile.Write(ref timedOut, 1);
        Diagnostics.Cleanup("Stopping stalled audio decoder", Cancel);
    }

    public int Read(Span<byte> target)
    {
        if (target.IsEmpty) return 0;
        int read;
        Interlocked.Exchange(ref readingSince, Stopwatch.GetTimestamp());
        try { read = stream.Read(target); }
        finally { Interlocked.Exchange(ref readingSince, 0); }
        if (Volatile.Read(ref timedOut) != 0)
            throw new IOException("Audio decoder stopped responding.");
        partialBytes = (partialBytes + read) % alignment;
        if (read == 0 && Volatile.Read(ref canceled) == 0)
        {
            if (!process.WaitForExit(5000))
            {
                Cancel();
                throw new IOException("Decoder did not exit after end of audio.");
            }
            if (Volatile.Read(ref canceled) != 0) return 0;
            if (process.ExitCode == 0)
            {
                if (partialBytes != 0)
                    throw new InvalidDataException("Decoder ended with an incomplete PCM frame.");
                if (!string.IsNullOrWhiteSpace(stderr.GetAwaiter().GetResult()))
                    Diagnostics.Write("Audio decoder", "Decoder recovered from errors during playback.");
            }
            if (Volatile.Read(ref canceled) == 0 && process.ExitCode != 0)
                throw new FFmpegFailure(process.StartInfo.FileName, process.ExitCode, stderr.GetAwaiter().GetResult(), track);
        }
        return read;
    }

    public void Cancel()
    {
        if (Interlocked.Exchange(ref canceled, 1) != 0)
            return;
        try { if (!process.HasExited) process.Kill(); }
        catch (InvalidOperationException) { }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0)
            return;
        watchdog.Dispose();
        Diagnostics.Cleanup("Stopping decoder process", Cancel);
        Diagnostics.Cleanup("Closing decoder stream", stream.Dispose);
        // Kill is asynchronous. Wait for the file handle to be released on stop.
        Diagnostics.Cleanup("Waiting for decoder shutdown", () =>
        {
            if (!process.HasExited && !process.WaitForExit(1000))
                Diagnostics.Write("Audio decoder", "Process still running one second after cancellation.");
        });
        process.Dispose();
    }
}
