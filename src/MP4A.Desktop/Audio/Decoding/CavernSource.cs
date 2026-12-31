using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
#if CAVERN
using Cavern;
using Cavern.Format.Decoders;
using Cavern.Format.Renderers;
using Cavern.Format.Utilities;
using Cavern.Virtualizer;
#endif

namespace Soundroom;

internal static class CavernSource
{
    internal static bool WaitForPacketProcessExit(Func<int, bool> waitForExit, Action cancel)
    {
        if (waitForExit(5000))
            return true;
        cancel();
        return false;
    }

#if CAVERN
    public const bool Available = true;
#else
    public const bool Available = false;
#endif

    public static bool Supports(Track track) => Available && track.Rate == 48000 && track.CueIndex == 0 &&
        track.Codec.Equals("eac3", StringComparison.OrdinalIgnoreCase);

    public static IDecodedSource? TryOpen(Track track, double offset, CancellationToken preparation)
    {
#if CAVERN
        if (Supports(track))
        {
            Initialization result = Initialization.NoPackets;
            // An arbitrary seek packet can start between object metadata updates.
            foreach (double preroll in offset > .5 ? new[] { .5, 1.0, 2.5, 5.0, 8.0 } : [.5])
            {
                preparation.ThrowIfCancellationRequested();
                var source = new LiveSource(track, offset, preroll);
                try
                {
                    using var stop = preparation.Register(source.Cancel);
                    result = source.Initialize();
                    preparation.ThrowIfCancellationRequested();
                    if (result == Initialization.Ready)
                        return source;
                }
                catch (Cavern.Format.Exceptions.UnsupportedFeatureException)
                {
                    // A valid channel mix can use coding features the object renderer lacks.
                    source.Dispose();
                    preparation.ThrowIfCancellationRequested();
                    return null;
                }
                catch
                {
                    source.Dispose();
                    preparation.ThrowIfCancellationRequested();
                    throw;
                }
                source.Dispose();
            }
#if MP4A_DEV
            string reason = result == Initialization.NoPackets
                ? "FFprobe supplied no audio packets."
                : "Cavern found no object metadata in its initial decoded frame.";
            Diagnostics.Write("Cavern initialization fallback",
                new InvalidDataException(FormattableString.Invariant($"{reason} Playback offset: {offset:F3} s.")));
#endif
        }
#endif
        return null;
    }

#if CAVERN
    private enum Initialization { Ready, NoPackets, NoObjects }

    private sealed class LiveSource : IDecodedSource
    {
        private const int Rate = 48000;
        private const int UpdateFrames = 64;
        private const int UpdatesPerBatch = 32;
        // Raise the original 0.25 render gain by 6 dB. The output DSP guards true peaks.
        private const float HeadphoneGain = 0.49881558f;
        private static readonly object LayoutLock = new();
        private readonly Process packets;
        private readonly Task<string> errors;
        private readonly Track track;
        private readonly long target;
        private readonly double[] stereo = new double[UpdateFrames * UpdatesPerBatch * 2];
        private EnhancedAC3Renderer? renderer;
        private Listener? listener;
        private long skip, remaining;
        private int cursor, length, canceled;
        private bool firstBatch = true;
        private char[] packetText = new char[16384];
        private readonly char[] packetBuffer = new char[8192];
        private int begin, end;
        private double? lastPts;
        private long parseTicks, waitTicks, renderTicks, packetCount, discontinuities;

        private ReadOnlySpan<char> PacketLine()
        {
            int length = 0;
            while (true)
            {
                if (begin == end)
                {
                    begin = 0;
                    end = packets.StandardOutput.Read(packetBuffer, 0, packetBuffer.Length);
                    if (end == 0)
                        return packetText.AsSpan(0, length);
                }
                int newline = Array.IndexOf(packetBuffer, (char)10, begin, end - begin);
                int stop = newline < 0 ? end : newline;
                int required = length + stop - begin;
                if (required > 512 * 1024)
                    throw new InvalidDataException("Compressed audio packet exceeds the input limit.");
                if (required > packetText.Length)
                    Array.Resize(ref packetText, packetText.Length * 2);
                packetBuffer.AsSpan(begin, stop - begin).CopyTo(packetText.AsSpan(length));
                length = required;
                begin = stop;
                if (newline >= 0)
                {
                    begin++;
                    return packetText.AsSpan(0, length);
                }
            }
        }

        public LiveSource(Track track, double offset, double prerollSeconds)
        {
            this.track = track;
            target = (long)Math.Round(offset * Rate);
            remaining = (long)Math.Round(Math.Max(0, track.Duration - offset) * Rate);
            string preroll = Math.Max(0, offset - prerollSeconds).ToString("F6", CultureInfo.InvariantCulture);
            packets = Media.Start("ffprobe", "-v", "error", "-protocol_whitelist", "file,pipe",
                "-read_intervals", preroll + "%", "-select_streams", "a:0", "-show_packets",
                "-show_data", "-show_entries", "packet=pts_time,size,data", "-of", "compact", "-i", track.Path);
            errors = MediaLimits.CaptureAsync(packets.StandardError);
        }

        public Initialization Initialize()
        {
            byte[]? first = ReadPacket(out double pts);
            if (first is null)
                return Initialization.NoPackets;
            skip = Math.Max(0, target - (long)Math.Round(pts * Rate));
            var decoder = new EnhancedAC3Decoder(new BlockBuffer<byte>(() => ReadPacket(out _), null, first));
            var candidate = new EnhancedAC3Renderer(decoder);
            // This Cavern build creates a disposable JOC applier only for object streams.
            // Dispose unconditionally dereferences it. Channel-only candidates own managed
            // arrays only, so release the packet process without calling that override.
            if (!candidate.HasObjects)
                return Initialization.NoObjects;
            renderer = candidate;
            if (VirtualizerFilter.FilterSampleRate != Rate)
                throw new InvalidOperationException("Cavern's headphone filters do not support this sample rate.");
            lock (LayoutLock)
            {
                Listener.HeadphoneVirtualizer = true;
                listener = new Listener(false) { UpdateRate = UpdateFrames, SampleRate = Rate,
                    AudioQuality = QualityModes.Perfect, Volume = HeadphoneGain };
                listener.AttachSources(renderer.Objects);
            }
            return Initialization.Ready;
        }

        private byte[]? ReadPacket(out double pts)
        {
            pts = 0;
            if (Volatile.Read(ref canceled) != 0)
                return null;
            var fields = PacketLine();
            long started = Stopwatch.GetTimestamp();
            if (fields.IsEmpty)
            {
                if (!WaitForPacketProcessExit(packets.WaitForExit, Cancel))
                {
                    try { packets.WaitForExit(1000); }
                    catch (InvalidOperationException) { }
                    throw new IOException("The spatial packet decoder did not exit after audio ended.");
                }
                if (packets.ExitCode != 0 && Volatile.Read(ref canceled) == 0)
                    throw new FFmpegFailure(packets.StartInfo.FileName, packets.ExitCode, errors.GetAwaiter().GetResult(), track);
                return null;
            }
            // FFprobe compact output escapes each hexdump row as a literal backslash followed by n.
            const string prefix = "packet|pts_time=";

            int sizeField = fields.IndexOf("|size=", StringComparison.Ordinal);
            int dataField = fields.IndexOf("|data=", StringComparison.Ordinal);
            if (!fields.StartsWith(prefix, StringComparison.Ordinal) || sizeField <= prefix.Length || dataField <= sizeField + 6 ||
                !double.TryParse(fields[prefix.Length..sizeField], NumberStyles.Float, CultureInfo.InvariantCulture, out pts) ||
                !double.IsFinite(pts) || !int.TryParse(fields[(sizeField + 6)..dataField], out int size) ||
                size is < 1 or > 65536)
                throw new InvalidDataException("Cavern could not read the compressed audio packet.");
            var data = new byte[size];
            int row = dataField + 6;
            // Reuse the address marker across every hexdump row.
            Span<char> marker = stackalloc char[11];
            marker[0] = '\\';
            marker[1] = 'n';
            marker[10] = ':';
            for (int written = 0; written < size;)
            {
                if (row + 12 >= fields.Length || !fields[row..].StartsWith("\\n", StringComparison.Ordinal) ||
                    !int.TryParse(fields.Slice(row + 2, 8), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int address) ||
                    address != written ||
                    fields[row + 10] != ':')
                    throw new InvalidDataException("Cavern received an invalid packet dump.");
                int hex = row + 12;
                int count = Math.Min(16, size - written);
                for (int b = 0; b < count; b++)
                {
                    int index = hex + b * 2 + b / 2;
                    if (index + 2 > fields.Length || !byte.TryParse(fields.Slice(index, 2), NumberStyles.HexNumber,
                        CultureInfo.InvariantCulture, out data[written++]))
                        throw new InvalidDataException("Cavern received a truncated packet dump.");
                }
                if (written < size)
                {
                    written.TryFormat(marker[2..10], out _, "x8", CultureInfo.InvariantCulture);
                    int next = fields[Math.Min(hex + 40, fields.Length)..].IndexOf(marker, StringComparison.Ordinal);
                    if (next < 0)
                        throw new InvalidDataException("Cavern received a truncated packet dump.");
                    row = hex + 40 + next;
                }
            }
            if (lastPts is double previous && (pts < previous || pts - previous > .033))
                discontinuities++;
            lastPts = pts;
            packetCount++;
            parseTicks += Stopwatch.GetTimestamp() - started;
            return data;
        }

        public int Read(Span<byte> buffer)
        {
            while (cursor == length && remaining > 0 && Volatile.Read(ref canceled) == 0)
            {
                int updates = firstBatch ? 1 : UpdatesPerBatch;
                int frames = updates * UpdateFrames;
                float[] samples;
                int channels;
                long waiting = Stopwatch.GetTimestamp();
                lock (LayoutLock)
                {
                    waitTicks += Stopwatch.GetTimestamp() - waiting;
                    long rendering = Stopwatch.GetTimestamp();
                    samples = listener!.Render(updates);
                    renderTicks += Stopwatch.GetTimestamp() - rendering;
                    channels = Listener.Channels.Length;
                }
                firstBatch = false;
                int start = (int)Math.Min(skip, frames);
                skip -= start;
                int count = (int)Math.Min(remaining, frames - start);
                remaining -= count;
                for (int i = 0; i < count; i++)
                {
                    stereo[i * 2] = samples[(start + i) * channels];
                    stereo[i * 2 + 1] = samples[(start + i) * channels + 1];
                }
                cursor = 0;
                length = count * 2 * sizeof(double);
            }
            int bytes = Math.Min(buffer.Length, length - cursor);
            MemoryMarshal.AsBytes(stereo.AsSpan()).Slice(cursor, bytes).CopyTo(buffer);
            cursor += bytes;
            return bytes;
        }

        public void Cancel()
        {
            if (Interlocked.Exchange(ref canceled, 1) != 0)
                return;
            try { if (!packets.HasExited) packets.Kill(); }
            catch (InvalidOperationException) { }
        }

        public void Dispose()
        {
            Cancel();
            try { renderer?.Dispose(); }
            finally { packets.Dispose(); }
            if (discontinuities > 0 || Environment.GetEnvironmentVariable("MP4A_TRACE_CAVERN") == "1")
                Diagnostics.Write("Spatial playback", $"Packets {packetCount}, timestamp anomalies {discontinuities}, parser ms {parseTicks * 1000d / Stopwatch.Frequency:F2}, lock wait ms {waitTicks * 1000d / Stopwatch.Frequency:F2}, render ms {renderTicks * 1000d / Stopwatch.Frequency:F2}.");
        }
    }
#endif
}
