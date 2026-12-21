using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.Wave;
using Soundroom;

internal static class ResamplerMeasurements
{
    private const int SourceRate = 96000, TargetRate = 44100;

    public static async Task RunDspDevices(string root)
    {
        string path = Path.Combine(root, "synthetic-music.wav");
        double[] roots = [130.81, 110, 87.31, 98];
        using (var writer = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(SourceRate, 2)))
        {
            for (int frame = 0; frame < 16 * SourceRate; frame++)
            {
                double time = (double)frame / SourceRate;
                double beat = time % .5;
                double rootNote = roots[(int)(time / 2) % roots.Length];
                double bass = .19 * Math.Exp(-4 * beat) * Tone(rootNote / 2, time);
                double kick = .13 * Math.Exp(-24 * beat) * Tone(51, time);
                double melody = .10 * Math.Exp(-8 * (time % .25)) * Tone(rootNote * 3, time);
                double percussion = .05 * Math.Exp(-85 * (time % .25)) *
                    (Tone(3719, time) + Tone(6197, time));
                double chordLeft = .10 * Tone(rootNote * 1.25, time) + .07 * Tone(rootNote * 2, time);
                double chordRight = .10 * Tone(rootNote * 1.5, time) + .07 * Tone(rootNote * 2.01, time);
                writer.WriteSample((float)(bass + kick + melody + percussion + chordLeft));
                writer.WriteSample((float)(bass + kick + melody - percussion + chordRight));
            }
        }
        var track = await Media.ProbeAsync(path);
        var settings = DspSettings.Flat() with
        {
            Preamp = -3, Bass = 2, Width = 115, Crossfeed = 20, SubsonicFilter = true, Limiter = true,
            Parametric = [new(220, -2), new(1500, 1.5), new(6100, -2, 1.4)]
        };
        int passed = 0, failed = 0, skipped = 0;
        var devices = Playback.Devices();
        for (int index = 0; index < devices.Count; index++)
        {
            var device = devices[index];
            string endpoint = $"Endpoint {index + 1}: {device.Name}";
            if (device.Rate == track.Rate)
            {
                Console.WriteLine($"SKIP {endpoint}: source and mix rates match.");
                skipped++;
                continue;
            }
            for (int trial = 0; trial < 2; trial++)
            for (int step = 0; step < 4; step++)
            {
                int mode = trial == 0 ? step : 3 - step;
                var options = new PlaybackOptions(MinimumPhase: mode >= 2, Sharper: (mode & 1) != 0);
                string label = $"{endpoint}, trial {trial + 1}, " +
                    $"{(options.MinimumPhase ? "minimum" : "linear")}/{(options.Sharper ? "steep" : "standard")}";
                try
                {
                    await MeasureWorker(track, options, device, settings, 8000, .025f, label);
                    passed++;
                }
                catch (Exception error)
                {
                    Console.WriteLine($"FAIL {label}: {error.GetType().Name} (0x{error.HResult:X8})");
                    failed++;
                }
            }
        }
        Console.WriteLine($"Device matrix: {passed} passed, {failed} failed, {skipped} endpoints skipped.");
        if (passed == 0 || failed != 0)
            throw new InvalidOperationException("The endpoint matrix did not pass.");
    }

    private static double Tone(double frequency, double time) => Math.Sin(2 * Math.PI * frequency * time);

    public static async Task Run(string root, bool measureDevice)
    {
        var tones = new Dictionary<int, Track>();
        foreach (int frequency in new[] { 1000, 18000, 20000, 21000, 23000, 24000, 30000 })
            tones.Add(frequency, await Fixture(root, $"tone-{frequency}.wav", 2,
                frame => .5 * Math.Sin(2 * Math.PI * frequency * frame / SourceRate)));
        var impulse = await Fixture(root, "impulse.wav", 2, frame => frame == SourceRate ? .5 : 0);
        var silence = measureDevice ? await Fixture(root, "silence.wav", 12, _ => 0) : null;
        foreach (bool minimumPhase in new[] { false, true })
        foreach (bool steep in new[] { false, true })
        {
            var options = new PlaybackOptions(Sharper: steep, MinimumPhase: minimumPhase);
            Console.WriteLine($"{(minimumPhase ? "Minimum" : "Linear")} / {(steep ? "Steep" : "Standard")}");
            double reference = Rms(Decode(tones[1000], options));
            foreach (var (frequency, track) in tones)
                Console.WriteLine($"  {frequency,5} Hz  {20 * Math.Log10(Math.Max(Rms(Decode(track, options)), 1e-15) / reference):F2} dB");
            double[] response = Decode(impulse, options);
            double peak = response.Max(value => Math.Abs(value));
            if (peak <= 0) throw new InvalidOperationException("Empty impulse response.");
            int center = Array.FindIndex(response, sample => Math.Abs(sample) == peak);
            int first = Array.FindIndex(response, sample => Math.Abs(sample) >= peak * 1e-4);
            int last = Array.FindLastIndex(response, sample => Math.Abs(sample) >= peak * 1e-4);
            Console.WriteLine($"  Impulse >= -80 dB: {first - center}..{last - center} samples relative to peak, peak offset {center - TargetRate}");
            if (silence is not null)
                await MeasureWorker(silence, options);
        }
    }

    private static async Task<Track> Fixture(string root, string name, int seconds, Func<int, double> sample)
    {
        string path = Path.Combine(root, name);
        using (var writer = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(SourceRate, 1)))
            for (int frame = 0; frame < SourceRate * seconds; frame++)
                writer.WriteSample((float)sample(frame));
        return await Media.ProbeAsync(path);
    }

    private static double[] Decode(Track track, PlaybackOptions options)
    {
        using IDecodedSource decoder = options.MinimumPhase
            ? new MinimumPhaseSource(track, 0, TargetRate, options.Sharper)
            : new PcmDecoder(track, 0, TargetRate, "f64le", options.ResamplingFilter(TargetRate));
        using var output = new MemoryStream();
        var block = new byte[4096];
        int count;
        while ((count = decoder.Read(block)) != 0)
            output.Write(block, 0, count);
        if (Math.Abs(output.Length / sizeof(double) - TargetRate * 2) > 1)
            throw new InvalidOperationException("Unexpected resampler output length.");
        return MemoryMarshal.Cast<byte, double>(output.GetBuffer().AsSpan(0, (int)output.Length)).ToArray();
    }

    private static double Rms(double[] signal)
    {
        var center = signal.AsSpan(TargetRate / 4, signal.Length - TargetRate / 2);
        double squares = 0;
        foreach (double value in center)
            squares += value * value;
        return Math.Sqrt(squares / center.Length);
    }

    private static async Task MeasureWorker(Track silence, PlaybackOptions options)
    {
        var device = Playback.Devices().First();
        await MeasureWorker(silence, options, device, DspSettings.Flat(), 5000, 1, "");
    }

    private static async Task MeasureWorker(Track track, PlaybackOptions options, OutputDevice device,
        DspSettings settings, int milliseconds, float volume, string label)
    {
        if (device.Rate == track.Rate)
            throw new InvalidOperationException("Use a shared endpoint whose mix rate differs from the fixture rate.");
        using var player = new Playback(track, device, Route.Downmix, 0, settings, volume, options);
        player.SetAnalysisEnabled(false);
        await Task.Run(() => player.Open(device)).WaitAsync(TimeSpan.FromSeconds(10));
        await player.WaitUntilBufferedAsync(default).WaitAsync(TimeSpan.FromSeconds(10));
        await player.ResumeAsync().WaitAsync(TimeSpan.FromSeconds(10));
        await Task.Delay(750);
        long previous = player.ReadWorkerCpuTicks();
        if (previous < 0)
            throw new InvalidOperationException("The audio worker did not report CPU time.");
        double position = player.Position;
        var timer = Stopwatch.StartNew();
        await Task.Delay(milliseconds);
        var cpu = TimeSpan.FromTicks(player.ReadWorkerCpuTicks() - previous);
        double elapsed = timer.Elapsed.TotalSeconds;
        double played = player.Position - position;
        Console.WriteLine($"  {label} Shared {device.Rate} Hz: worker {cpu.TotalMilliseconds:F1} ms in {elapsed:F2} s " +
            $"({cpu.TotalSeconds / elapsed:P2} of one logical CPU), played {played:F2} s, underruns {player.Underruns}");
        if (played < elapsed * .8 || player.Underruns != 0 || cpu.Ticks < 0)
            throw new InvalidOperationException("The worker benchmark did not sustain playback without underruns.");
    }
}
