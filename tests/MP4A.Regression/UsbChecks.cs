using Soundroom;
using System.Diagnostics;

internal static class UsbChecks
{
    internal static async Task Run(string folder, string mode, string[] args)
    {
        if (mode == "padding")
        {
            CheckPadding();
            return;
        }
        if (mode == "mapping")
        {
            Mapping();
            return;
        }
        if (mode == "devices")
        {
            foreach (var endpoint in Playback.Devices())
                Console.WriteLine($"{endpoint.Name}: {endpoint.Rate} Hz, {endpoint.Channels} channels");
            return;
        }
        if (mode == "matrix")
        {
            await Matrix(args);
            return;
        }
        var files = Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
            .Where(f => Media.Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray();
        if (mode == "spatial")
        {
            await Spatial(files, args.Contains("device"));
            return;
        }
        if (mode != "soak") throw new ArgumentException();
        var track = await Media.ProbeAsync(files.First(f => f.EndsWith(".flac", StringComparison.OrdinalIgnoreCase)
            && new FileInfo(f).Length > 20000000));
        var device = Playback.Devices().First();
        Console.WriteLine($"Device {device.Name}, {track.Rate} Hz, {track.Duration:F2}s");
        using var player = new Playback(track, device, Route.Downmix, 0, DspSettings.Flat(), 0,
            new PlaybackOptions(NextTrack: _ => track));
        player.Open(device);
        await player.WaitUntilBufferedAsync(default);
        await player.ResumeAsync();
        var clock = Stopwatch.StartNew();
        using var proc = Process.GetCurrentProcess();
        int transitions = 0;
        while (clock.Elapsed.TotalSeconds < int.Parse(args[0]))
        {
            await Task.Delay(5000);
            proc.Refresh();
            while (player.TryTakeTransition(out _)) transitions++;
            Console.WriteLine($"{clock.Elapsed.TotalSeconds:F1},{player.Position:F2},{player.State},{player.Underruns},{player.EmptyDeviceBuffers},{player.MissingFrames},{transitions},{proc.WorkingSet64},{proc.TotalProcessorTime.TotalSeconds:F2},{GC.CollectionCount(2)}");
            if (player.State != NAudio.Wave.PlaybackState.Playing) throw new IOException("Playback stopped");
        }
    }

    private static async Task Spatial(string[] files, bool hardware)
    {
        var endpoint = hardware ? Playback.Devices().First() : new OutputDevice("", "Offline", 48000, 2);
        Console.WriteLine("file,offset,seconds,elapsedMs,allocated,peak,hash,underruns,empty,result");
        int index = 0;
        foreach (var file in files.Where(f => f.EndsWith(".m4a", StringComparison.OrdinalIgnoreCase)))
        {
            var track = await Media.ProbeAsync(file);
            if (!CavernSource.Supports(track)) continue;
            index++;
            foreach (double seconds in new[] { 0, 10.25, Math.Floor(track.Duration / 2), track.Duration - 8 })
            {
                try
                {
                    var clock = Stopwatch.StartNew();
                    long allocated = GC.GetTotalAllocatedBytes(true);
                    using var p = new Playback(track, endpoint, Route.Binaural, seconds, DspSettings.Flat(),
                        hardware ? 0 : 1, new PlaybackOptions(CavernAtmos: true));
                    if (!p.IsCavernLive) throw new InvalidOperationException("Channel fallback");
                    if (hardware)
                    {
                        p.Open(endpoint);
                        await p.WaitUntilBufferedAsync(default).WaitAsync(TimeSpan.FromSeconds(15));
                        await p.ResumeAsync().WaitAsync(TimeSpan.FromSeconds(10));
                        await Task.Delay(3000);
                        await p.PauseAsync().WaitAsync(TimeSpan.FromSeconds(5));
                        if (p.Position - seconds < 2 || p.Latest == null) throw new InvalidOperationException();
                        Console.WriteLine($"{index},{seconds:F3},{p.Position-seconds:F2},{clock.ElapsedMilliseconds},{GC.GetTotalAllocatedBytes(true)-allocated},,,{p.Underruns},{p.EmptyDeviceBuffers},Live");
                        continue;
                    }
                    byte[] buffer = new byte[4096];
                    using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
                    float peak = 0;
                    int bytes = 0;
                    while (bytes < 48000 * 8 * 6)
                    {
                        int count = p.Read(buffer, 0, buffer.Length);
                        if (count == 0) break;
                        hash.AppendData(buffer, 0, count);
                        for (int i = 0; i < count; i += 4)
                            peak = Math.Max(peak, Math.Abs(BitConverter.ToSingle(buffer, i)));
                        bytes += count;
                    }
                    if (!float.IsFinite(peak) || bytes < 48000 * 8 * 5) throw new InvalidDataException();
                    Console.WriteLine($"{index},{seconds:F3},{bytes/384000d:F3},{clock.ElapsedMilliseconds},{GC.GetTotalAllocatedBytes(true)-allocated},{peak:F6},{Convert.ToHexString(hash.GetHashAndReset())},0,0,Rendered");
                }
                catch (Exception e)
                {
                    Console.WriteLine($"{index},{seconds:F3},,,,,,,,{e.GetType().Name} {e.HResult:X8}");
                }
            }
        }
    }

    private static void CheckPadding()
    {
        var target = Playback.Devices().First(d => d.Name.Contains("Realtek"));
        using var enumerator = new NAudio.CoreAudioApi.MMDeviceEnumerator();
        foreach (int rate in new[] { 44100, 48000, 96000, 192000 })
        foreach (int bits in new[] { 16, 24 })
        {
            var track = Silence(rate,bits);
            using var endpoint = enumerator.GetDevice(target.Id);
            using var c = endpoint.AudioClient;
            var f = DirectFormat.Match(c, track, rate, ["FL","FR"]).Format;
            c.Initialize(NAudio.CoreAudioApi.AudioClientShareMode.Exclusive,
                NAudio.CoreAudioApi.AudioClientStreamFlags.None, 1000000, 0, f, Guid.Empty);
            var renderer = c.AudioRenderClient;
            int capacity = c.BufferSize;
            var trace = new int[30];
            var watch = Stopwatch.StartNew();
            for (int i = 0; i < trace.Length; i++)
            {
                trace[i] = c.CurrentPadding;
                int n = capacity - trace[i];
                if (n > 0)
                {
                    renderer.GetBuffer(n);
                    renderer.ReleaseBuffer(n, NAudio.CoreAudioApi.AudioClientBufferFlags.Silent);
                }
                if (i == 0) c.Start();
                Thread.Sleep(5);
            }
            c.Stop();
            Console.WriteLine($"{rate}/{bits} {capacity} {watch.ElapsedMilliseconds}ms {string.Join(" ", trace)}");
        }
    }

    private static void Mapping()
    {
        foreach (var (channels, mask, layout, expected) in new[]
        {
            (6, 0x60f, "5.1(side)", new[] { 0, 1, 2, 3, 6, 7 }),
            (6, 0x3f, "5.1", new[] { 0, 1, 2, 3, 4, 5 }),
            (8, 0x63f, "7.1", new[] { 0, 1, 2, 3, 4, 5, 6, 7 })
        })
        {
            string path = Path.Combine(Diagnostics.DataDirectory, $"map-{mask}.wav");
            var format = DirectFormat.Extensible(48000, channels, 16, 16, mask, false);
            using (var writer = new NAudio.Wave.WaveFileWriter(path, format))
            {
                var samples = new short[channels * channels * 24000];
                for (int ch = 0; ch < channels; ch++)
                    samples[(ch * 24000 + 2400) * channels + ch] = 2048;
                writer.WriteSamples(samples, 0, samples.Length);
            }
            var track = new Track(path, "Channel test", "", "", "pcm_s16le", 48000, channels, layout,
                16, 48000 * 16 * channels, channels * .5, new());
            using var p = new Playback(track, new OutputDevice("", "Fixture", 48000, 8), Route.Cable,
                0, DspSettings.Flat(), 1);
            byte[] data = new byte[24000 * channels * 8 * 4];
            if (p.Read(data, 0, data.Length) != data.Length) throw new InvalidDataException("Short render");
            var output = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(data);
            for (int i = 0; i < output.Length; i++)
            {
                int frame = i / 8;
                float value = frame % 24000 == 2400 && i % 8 == expected[frame / 24000] ? .0625f : 0;
                if (output[i] != value) throw new InvalidDataException($"Incorrect {layout} mapping at {i}.");
            }
            Console.WriteLine($"PASS {layout} channel isolation including silent slots");
            if (channels == 8)
            {
                string result = Path.Combine(Environment.CurrentDirectory, ".verify", "usb-dec", "routing.wav");
                using var writer = new NAudio.Wave.WaveFileWriter(result, p.WaveFormat);
                writer.Write(data, 0, data.Length);
            }
        }
    }

    private static async Task Matrix(string[] filters)
    {
        Console.WriteLine("endpoint,route,rate,bits,negotiatedRate,containerBits,validBits,position,underruns,emptyBuffers,startupEmpty,result");
        foreach (var device in Playback.Devices())
        {
            string label = device.Name.Contains("Realtek") ? "Realtek" :
                device.Name.Contains("Headset", StringComparison.OrdinalIgnoreCase) ? "USB" :
                device.Name.Contains("Hi-Fi Cable") ? "Cable" : "";
            if (!filters.Contains(label)) continue;
            foreach (var route in new[] { Route.Downmix, Route.Binaural, Route.Cable, Route.Exclusive, Route.ExclusiveDsp })
            {
                if (route == Route.Cable && device.Channels != 8) continue;
                bool exclusive = route is Route.Exclusive or Route.ExclusiveDsp;
                foreach (int rate in exclusive ? new[] { 44100, 48000, 88200, 96000, 176400, 192000 } : new[] { 48000 })
                foreach (int bits in exclusive ? new[] { 16, 24, 32 } : new[] { 16 })
                {
                    string prefix = $"{label},{route},{rate},{bits}";
                    try
                    {
                        var t = Silence(rate, bits);
                        var option = new PlaybackOptions(TargetRate: rate, OutputBits: bits,
                            StrictPcm: true, PauseFadeMilliseconds: 250);
                        using var p = new Playback(t, device, route, 0, DspSettings.Flat(), 1, option);
                        var timeout = TimeSpan.FromSeconds(8);
                        p.Open(device);
                        await p.WaitUntilBufferedAsync(default).WaitAsync(timeout);
                        await p.ResumeAsync().WaitAsync(timeout);
                        await Task.Delay(400);
                        bool meters = p.Latest?.Output.Length == (route == Route.Cable ? 8 : 2);
                        p.SetAnalysisEnabled(false);
                        await p.PauseAsync().WaitAsync(timeout);
                        double position = p.Position;
                        await Task.Delay(100);
                        bool stable = p.Position == position && position > 0;
                        await p.ResumeAsync().WaitAsync(timeout);
                        await Task.Delay(500);
                        bool passed = stable && meters && p.Position > position && p.Underruns == 0 &&
                            (!exclusive || p.WaveFormat.SampleRate == rate && p.OutputBits >= bits);
                        Console.WriteLine($"{prefix},{p.WaveFormat.SampleRate},{p.WaveFormat.BitsPerSample},{p.OutputBits},{p.Position:F3},{p.Underruns},{p.EmptyDeviceBuffers},{p.StartupEmptyBuffers},{(passed ? "Pass" : $"Check pause={stable} meters={meters}")}");
                    }
                    catch (Exception e)
                    {
                        Console.WriteLine($"{prefix},,,,,,,,{e.GetType().Name} {e.HResult:X8} {(e is NotSupportedException ? e.Message.Replace(",", "") : "")}");
                    }
                }
            }
        }
    }

    private static Track Silence(int rate, int bits)
    {
        string path = Path.Combine(Diagnostics.DataDirectory, $"silence-{rate}-{bits}.wav");
        var track = new Track(path, "Silence", "", "", $"pcm_s{bits}le", rate, 2, "stereo", bits,
            rate * bits * 2, 5, new());
        if (File.Exists(path)) return track;
        using var writer = new BinaryWriter(File.Create(path));
        int stride = 2 * bits / 8;
        int size = rate * stride * 5;
        writer.Write("RIFF"u8);
        writer.Write(36 + size);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)2);
        writer.Write(rate);
        writer.Write(rate * stride);
        writer.Write((short)stride);
        writer.Write((short)bits);
        writer.Write("data"u8);
        writer.Write(size);
        writer.BaseStream.SetLength(size + 44);
        return track;
    }
}
