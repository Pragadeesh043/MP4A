using Soundroom;

internal static class SourceQualityChecks
{
    internal static async Task Run(string directory)
    {
        foreach (int rate in new[] { 44100, 48000, 96000, 192000 })
        foreach (int bits in new[] { 16, 24 })
        {
            await Check(rate, bits, "native");
            if (bits == 24) await Check(rate, bits, "padded");
            await Check(rate, bits, "quiet");
        }
        await Check(96000, 24, "edge");
        await Check(192000, 24, "edge");
        await Check(192000, 24, "mixed");

        async Task Check(int rate, int bits, string fixture)
        {
            string path = Path.Combine(directory, $"{rate}-{bits}-{fixture}.wav");
            using (var writer = new NAudio.Wave.WaveFileWriter(path, new NAudio.Wave.WaveFormat(rate, bits, 2)))
            {
                var random = new Random(1);
                double edge = rate == 96000 ? 23150 : 47150;
                for (int frame = 0; frame < rate * 2; frame++)
                for (int channel = 0; channel < 2; channel++)
                {
                    int sample = fixture switch
                    {
                        "quiet" => 0,
                        "edge" => (int)(Math.Sin(2 * Math.PI * edge * frame / rate) * 1000000),
                        "mixed" when channel == 0 => (int)(Math.Sin(2 * Math.PI * edge * frame / rate) * 1000000),
                        _ => random.Next(-1000000, 1000000)
                    };
                    if (bits == 24) writer.WriteByte((byte)(fixture == "padded" ? 0 : sample));
                    writer.WriteByte((byte)(sample >> 8));
                    writer.WriteByte((byte)(sample >> 16));
                }
            }
            var track = await Media.ProbeAsync(path);
            var result = SourceQualityCheck.Scan(track, default);
            string expected = fixture switch { "quiet" or "mixed" => "Inconclusive", "edge" => "Possible upsampling", _ => "No consistent cutoff" };
            if (!result.Bandwidth.StartsWith(expected) ||
                (fixture == "padded" && !result.Precision.StartsWith("Sampled PCM fits 16-bit")) ||
                (fixture == "native" && bits == 24 && !result.Precision.StartsWith("Sampled PCM uses bits")))
                throw new InvalidOperationException($"{rate}/{bits} {fixture}: {result}");
            Console.WriteLine($"PASS {rate}/{bits} {fixture}");
        }
    }
}
