using System.Buffers.Binary;
using System.Numerics;

namespace Soundroom;

internal sealed record SourceQuality(string Summary, string Bandwidth, string Precision);

internal static class SourceQualityCheck
{
    private const int Size = 8192;
    private static readonly double[] Window = Enumerable.Range(0, Size)
        .Select(i => .5 - .5 * Math.Cos(2 * Math.PI * i / Size)).ToArray();

    internal static SourceQuality Scan(Track track, CancellationToken token)
    {
        bool integerPcm = track.Codec.StartsWith("pcm_s", StringComparison.Ordinal) ||
            track.Codec is "flac" or "alac";
        if (!integerPcm || track.Bits is not (16 or 24) || track.Rate is not (44100 or 48000 or 96000 or 192000))
            return new("This file format is outside the check’s supported range.", "This check supports 16-bit and 24-bit lossless PCM at 44.1, 48, 96 or 192 kHz.", "Not applicable.");
        int[] cutoffs = [16000, 20000, 22050, 24000, 32000, 44100, 48000];
        var edges = cutoffs.Where(hz => hz + 1000 < track.Rate / 2).ToArray();
        var votes = new int[edges.Length];
        var aboveCutoff = new int[edges.Length];
        var raw = new byte[Size * track.Channels * sizeof(int)];
        var fft = new Complex[Size];
        var power = new double[Size / 2];
        int active = 0;
        int sampleBits = 0;
        double lastStart = Math.Max(0, track.Duration - 0.5);
        foreach (double offset in new[] { 0, lastStart * .25, lastStart * .5, lastStart * .75, lastStart }.Distinct())
        {
            token.ThrowIfCancellationRequested();
            using var decoder = new PcmDecoder(track, offset, track.Rate, "s32le");
            using var registration = token.Register(decoder.Cancel);
            int blocks = Math.Max(1, track.Rate / (2 * Size));
            for (int block = 0; block < blocks; block++)
            {
                token.ThrowIfCancellationRequested();
                int total = 0;
                while (total < raw.Length)
                {
                    int read = decoder.Read(raw.AsSpan(total));
                    token.ThrowIfCancellationRequested();
                    if (read == 0) break;
                    total += read;
                }
                if (total != raw.Length) break;

                for (int channel = 0; channel < track.Channels; channel++)
                {
                    double square = 0;
                    for (int frame = 0; frame < Size; frame++)
                    {
                        int value = BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan((frame * track.Channels + channel) * sizeof(int)));
                        sampleBits |= value;
                        double sample = value / 2147483648d;
                        square += sample * sample;
                        fft[frame] = sample * Window[frame];
                    }
                    if (square / Size < 1e-8) continue;
                    active++;
                    Fft.Transform(fft);
                    double reference = 0;
                    for (int bin = 0; bin < power.Length; bin++)
                    {
                        power[bin] = fft[bin].Real * fft[bin].Real + fft[bin].Imaginary * fft[bin].Imaginary;
                        reference = Math.Max(reference, power[bin]);
                    }
                    for (int edge = 0; edge < edges.Length; edge++)
                    {
                        double binsPerHz = Size / (double)track.Rate;
                        int center = (int)(edges[edge] * binsPerHz);
                        int width = (int)(500 * binsPerHz);
                        double below = Max(power.AsSpan(center - width * 2, width));
                        double above = Max(power.AsSpan(center + width));
                        if (above > reference * 1e-5) aboveCutoff[edge]++;
                        if (below > reference * 1e-6 && above < below * 1e-3) votes[edge]++;
                    }
                }
            }
        }
        int match = Array.FindIndex(votes, count => count >= Math.Max(3, (active + 2) / 3));
        bool mixed = match >= 0 && aboveCutoff[match] > 0;
        string bandwidth = active < 3 ? "Inconclusive. Too little active audio was sampled." :
            match < 0 ? "No consistent cutoff detected at the frequencies checked." :
            mixed ? $"Inconclusive. Near {edges[match] / 1000d:0.##} kHz, {votes[match]} of {active} active channel windows showed roll-off. " +
                $"{aboveCutoff[match]} contained signal above the cutoff." :
            $"{(edges[match] is 22050 or 24000 or 44100 or 48000 ? "Possible upsampling" : "Bandwidth limited")}. " +
            $"Repeated roll-off near {edges[match] / 1000d:0.##} kHz ({votes[match]} of {active} active channel windows).";
        string precision = track.Bits == 16 ? "16-bit PCM. The padding check applies to 24-bit files." :
            active < 3 ? "Inconclusive. Too little active audio was sampled." :
            (sampleBits & 0xffff) == 0 ? "Sampled PCM fits 16-bit precision. The low eight valid bits were zero." :
            "Sampled PCM uses bits below 16-bit precision. Dither or processing can also set these bits.";
        string summary = active < 3 ? "There wasn’t enough sound to assess this file." :
            mixed ? "Inconclusive. Some parts of the audio have a high-frequency cutoff, while others still contain sound above it." :
            match >= 0 ? "The audio has a sharp high-frequency cutoff. It may come from a lower-sample-rate or bandwidth-limited source or from how it was mastered." :
            "The scan found no clear signs of a sharp frequency cutoff.";
        if (active >= 3 && track.Bits == 24 && (sampleBits & 0xffff) == 0)
            summary += " The file is labeled 24-bit, but the sampled audio could fit in 16 bits.";
        return new(summary, bandwidth, precision);
    }

    private static double Max(ReadOnlySpan<double> power)
    {
        double max = 0;
        foreach (double value in power) max = Math.Max(max, value);
        return max;
    }
}
