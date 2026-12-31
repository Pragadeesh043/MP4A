using Soundroom;

string regressionRoot = Environment.GetEnvironmentVariable("MP4A_REGRESSION_ROOT") is { Length: > 0 } configuredRoot
    ? Path.GetFullPath(configuredRoot) : Path.GetTempPath();
Directory.CreateDirectory(regressionRoot);
var root = Directory.CreateDirectory(Path.Combine(regressionRoot, "MP4A-regression-" + Guid.NewGuid().ToString("N")));
Environment.SetEnvironmentVariable("MP4A_DATA_DIRECTORY", root.FullName);
Media.FFmpegFolder = Path.GetFullPath(args[0]);
try
{
    if (args.Contains("--lifecycle-checks"))
    {
        await AudioOutputLifecycleChecks.RunAsync();
        int waitMilliseconds = 0, canceled = 0;
        bool exited = CavernSource.WaitForPacketProcessExit(milliseconds =>
        {
            waitMilliseconds = milliseconds;
            return false;
        }, () => canceled++);
        if (exited || waitMilliseconds != 5000 || canceled != 1)
            throw new InvalidOperationException("Cavern packet process timeout was not bounded and canceled.");
        Console.WriteLine("PASS Cavern packet process timeout cancels the child");
        return;
    }
    if (args.Contains("--measure-analysis"))
    {
        var fixture = await Fixture("analysis.wav", 48000 * 12, 2, 8192);
        var endpoint = new OutputDevice("", "Fixture", 48000, 2);
        foreach (bool enabled in new[] { false, true, true, false })
        {
            using var playback = new Playback(fixture, endpoint, Route.Downmix, 0, DspSettings.Flat(), 1);
            playback.SetAnalysisEnabled(enabled);
            byte[] output = new byte[512 * playback.WaveFormat.BlockAlign];
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            int blocks = 0;
            while (playback.Read(output, 0, output.Length) > 0)
                blocks++;
            double milliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            Console.WriteLine($"analysis={enabled} blocks={blocks} elapsed_ms={milliseconds:F2} thread_alloc_bytes={GC.GetAllocatedBytesForCurrentThread() - allocated}");
        }
        return;
    }
    if (args.Contains("--measure-dsp-devices"))
    {
        await ResamplerMeasurements.RunDspDevices(root.FullName);
        return;
    }
    if (args.Contains("--measure-resampler"))
    {
        await ResamplerMeasurements.Run(root.FullName, args.Contains("--device"));
        return;
    }
    if (args.Length == 2 && args[1] == "--source-quality")
    {
        await SourceQualityChecks.Run(root.FullName);
        return;
    }
    if (args.Length == 2 && args[1] == "--dsp-saved-deletion")
    {
        try { ListeningProfileChecks.RunDeletion(root.FullName); }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); }
        return;
    }
    if (args.Length == 2 && args[1] == "--library-recovery")
    {
        try { LibraryRecoveryChecks.Run(root.FullName); }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); }
        return;
    }
    if (args.Length == 2 && args[1] == "--catalog-load")
    {
        try { await CatalogLoadChecks.RunAsync(root.FullName); }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); }
        return;
    }
    if (args.Length is 2 or 3 && args[1] == "--desktop-recovery")
    {
        string executable = args.Length == 3 ? Path.GetFullPath(args[2]) : Path.Combine(AppContext.BaseDirectory, "MP4A.exe");
        try { await LibraryRecoveryChecks.RunDesktopAsync(root.FullName, executable); }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); }
        return;
    }
    if (args.Length >= 4 && args[1] == "--usb")
    {
        await UsbChecks.Run(args[2], args[3], args[4..]);
        return;
    }
    var first = await Fixture("first.wav", 257, 2, 8192);
    var next = await Fixture("next.wav", 8192, 2, 8192);
    var six = await Fixture("six.wav", 1024, 6, 31000);
    var activeSession = new object();
    var outgoingSession = new object();
    Check(PlaybackRequestGuard.IsCurrent(7, 7, activeSession, activeSession),
        "current replacement request is accepted");
    Check(!PlaybackRequestGuard.IsCurrent(6, 7, outgoingSession, activeSession) &&
        !PlaybackRequestGuard.IsCurrent(7, 7, outgoingSession, activeSession),
        "stale outgoing completion cannot advance a replacement");
    Check(PlaybackRequestGuard.PreserveIntent(true, false) &&
        !PlaybackRequestGuard.PreserveIntent(false, true) &&
        !PlaybackRequestGuard.PreserveIntent(false, false) &&
        PlaybackRequestGuard.PreserveIntent(true, true),
        "ordinary start, paused seek, and pause or resume during preparation preserve latest intent");
    Check(PlaybackRequestGuard.IsCurrent(8, 8, activeSession, activeSession) &&
        !PlaybackRequestGuard.IsCurrent(7, 8, outgoingSession, activeSession),
        "rapid replacement keeps only the newest session completion");
    ListeningProfileChecks.RunDeletion(root.FullName);
    ListeningProfileChecks.Run(root.FullName, first.Path, six.Path);
    Check(first.Channels == 2 && first.Bits == 16 && first.Rate == 48000, "WAV metadata");
    const string syntheticPrivateName = "SyntheticPrivateTrack.flac";
    Diagnostics.Write("Synthetic decoder failure",
        new FFmpegFailure(@"C:\Private\ffmpeg.exe", 17, syntheticPrivateName));
    string logged = File.ReadAllText(Diagnostics.LogFile);
    Check(logged.Contains("exitCode=17") && !logged.Contains(syntheticPrivateName) &&
        !logged.Contains(@"C:\Private"), "decoder diagnostics keep the exit code and omit paths and stderr");

    var fir = new ImpulseResponse([.5], [.5]);
    var activeFir = DspSettings.Flat() with { Enabled = true };
    var filtered = Enumerable.Repeat(.25, 1024).ToArray();
    var bypassed = filtered.ToArray();
    new StereoDsp(48000, fir).Apply(filtered, 512, activeFir, 1, 0);
    new StereoDsp(48000, fir).Apply(bypassed, 512, activeFir with { ImpulseBypassed = true }, 1, 0);
    Check(Math.Abs(filtered[^1] - .125) < 1e-6 && Math.Abs(bypassed[^1] - .25) < 1e-6,
        "FIR comparison bypass preserves the dry signal");
    using (var decoder = new PcmDecoder(next, 0, 48000, "s16le"))
    {
        byte[] bytes = new byte[8192 * 4];
        int count = 0;
        while (count < bytes.Length)
        {
            int n = decoder.Read(bytes.AsSpan(count, Math.Min(111, bytes.Length - count)));
            if (n == 0) break;
            count += n;
        }
        byte[] reference = File.ReadAllBytes(next.Path)[44..];
        if (args.Contains("--mismatch")) reference[0] ^= 1;
        Check(count == bytes.Length && decoder.Read(new byte[4]) == 0 &&
            bytes.SequenceEqual(reference), "integer PCM including startup frames and odd read sizes");
    }

    next.Tags["replaygain_track_gain"] = "-12 dB";
    var settings = DspSettings.Flat() with { Normalization = LoudnessMode.ReplayGainTrack };
    var device = new OutputDevice("", "Fixture", 48000, 2);
    var samples = Enumerable.Repeat(.25, 1024).ToArray();
    var baseline = samples.ToArray();
    new StereoDsp(48000).Apply(baseline, 512, settings, 1, 0);
    new StereoDsp(48000).Apply(samples, 512, settings, 1, 0, transitions: [(next, 1257)], firstFrame: 1000);
    Check(samples.Take(514).SequenceEqual(baseline.Take(514)) && samples[514] < baseline[514],
        "gain starts at frame 257");
    double FilteredRms(double frequency)
    {
        const int frames = 48000;
        var signal = new double[frames * 2];
        for (int frame = 0; frame < frames; frame++)
            signal[frame * 2] = signal[frame * 2 + 1] = .25 * Math.Sin(2 * Math.PI * frequency * frame / 48000);
        var filter = new StereoDsp(48000);
        var rumble = DspSettings.Flat() with { SubsonicFilter = true };
        for (int frame = 0; frame < frames; frame += 512)
        {
            int count = Math.Min(512, frames - frame);
            var block = new double[count * 2];
            Array.Copy(signal, frame * 2, block, 0, block.Length);
            filter.Apply(block, count, rumble, 1, 0);
            Array.Copy(block, 0, signal, frame * 2, block.Length);
        }
        return Math.Sqrt(signal.Skip(24000 * 2).Where((_, index) => index % 2 == 0)
            .Select(value => value * value).Average());
    }
    Check(FilteredRms(5) < FilteredRms(100) / 10, "subsonic filter rejects rumble without removing bass");
    var antiPhase = Enumerable.Range(0, 512).SelectMany(_ => new[] { .95, -.95 }).ToArray();
    foreach (double width in new[] { 100d, 120d, 200d })
    {
        var wide = antiPhase.ToArray();
        new StereoDsp(48000).Apply(wide, 512, DspSettings.Flat() with { Width = width }, 1, 0);
        Check(wide.Max(Math.Abs) <= 1 && (width != 100 || wide.SequenceEqual(antiPhase)),
            $"stereo width {width:0}% preserves digital headroom");
    }
    using (var playback = new Playback(first, device, Route.Downmix, 0, settings, 1,
        new PlaybackOptions(Following: [next])))
    {
        var bytes = new byte[8449 * 8];
        Check(playback.Read(bytes, 0, bytes.Length) == bytes.Length &&
            Math.Abs(BitConverter.ToSingle(bytes, 256 * 8) - .25f) < .00001 &&
            BitConverter.ToSingle(bytes, 8000 * 8) < .1f, "gapless decoder and gain integration");
    }
    using (var mix = new Playback(six, device, Route.Downmix, 0, DspSettings.Flat() with { Enabled = false },
        1, new PlaybackOptions(MatrixHeadroom: true)))
    {
        byte[] output = new byte[1024 * 8];
        Check(mix.Read(output, 0, output.Length) == output.Length &&
            Math.Abs(BitConverter.ToSingle(output) - 31000f / 32768) < .00001, "coherent six-channel headroom");
    }
    var budget = new RamPlaybackBudget(16);
    using (var decoder = new PcmDecoder(next, 0, 48000, "s16le"))
    using (var cache = MemoryAudioSource.TryLoad(decoder, budget, 4, default))
        Check(cache != null && budget.Available < 16 * 1024 * 1024, "memory reservation");
    Check(budget.Available == 16 * 1024 * 1024, "reservation released");
    var text = await MediaLimits.CaptureAsync(new StringReader(new string('a', 100000) + "end"));
    Check(text.Length == 32768 && text.EndsWith("end"), "bounded diagnostics");
    await Reject(() => MediaLimits.CaptureAsync(new StringReader(new string('x', 4194305)), true), "metadata limit");
    string list = Path.Combine(root.FullName, "test.m3u8");
    await File.WriteAllTextAsync(list, new string('x', 32769));
    await Reject(() => PlaylistFiles.ReadEntriesAsync(list, default), "playlist line limit");
    await File.WriteAllTextAsync(list, "#EXTM3U\nfirst.wav\n");
    Check((await PlaylistFiles.ReadEntriesAsync(list, default)).Single() == "first.wav", "valid playlist recovery");
    Check(WebArtworkHeaders.SafePreview("data:image/jpeg;base64,AQID") &&
        !WebArtworkHeaders.SafePreview("data:image/jpeg;base64,AQID\r\nX-Injected: yes") &&
        !WebArtworkHeaders.SafePreview("data:text/html;base64,AQID"), "artwork preview header validation");
    string cue = Path.Combine(root.FullName, "test.cue");
    await File.WriteAllTextAsync(cue, "FILE \"next.wav\" WAVE\nTRACK 01 AUDIO\nTITLE \"Test\"\nINDEX 01 00:00:00\n",
        System.Text.Encoding.Unicode);
    Check((await CueSheet.ReadAsync(cue)).Single().Title == "Test", "UTF-16 CUE with BOM");
    string remoteCue = Path.Combine(root.FullName, "remote.cue");
    await File.WriteAllTextAsync(remoteCue, "FILE \"https://example.invalid/track.flac\" WAVE\nTRACK 01 AUDIO\nINDEX 01 00:00:00\n");
    try { _ = await CueSheet.ReadAsync(remoteCue); throw new Exception("CUE network reference was accepted without consent."); }
    catch (IOException error) when (error.Message.Contains("explicit consent", StringComparison.Ordinal)) { }
    foreach (string networkReference in new[] {
        @"\\server\share\track.flac",
        @"\\?\UNC\server\share\track.flac",
        @"\Device\Mup\server\share\track.flac",
        "file://server/share/track.flac" })
    {
        _ = CueSheet.NormalizeReference(networkReference, out bool network);
        Check(network, "CUE network reference classification");
    }
    Console.WriteLine("PASS CUE network references require explicit consent");
    string flac = Path.Combine(root.FullName, "track.flac");
    File.Copy(Path.Combine(AppContext.BaseDirectory, "test-fixtures", "flac-identity.flac"), flac, true);
    string flacSource = Path.Combine(AppContext.BaseDirectory, "test-fixtures", "flac-source.wav");
    var flacTrack = await Media.ProbeAsync(flac);
    using (var decoder = new PcmDecoder(flacTrack, 0, 48000, "s16le"))
    {
        var bytes = new byte[8192 * 4];
        int count = 0;
        while (count < bytes.Length)
        {
            int read = decoder.Read(bytes.AsSpan(count));
            if (read == 0) break;
            count += read;
        }
        Check(bytes.SequenceEqual(File.ReadAllBytes(flacSource)[44..]), "FLAC PCM identity");
    }
    if (CavernSource.Available)
    {
        string stereoPath = Path.Combine(root.FullName, "stereo.m4a");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "test-fixtures", "stereo-eac3.m4a"), stereoPath, true);
        var stereo = await Media.ProbeAsync(stereoPath);
        using (var candidate = CavernSource.TryOpen(stereo, 0, default))
            Check(candidate == null, "unsupported stereo E-AC-3 fallback");
        using (var pcm = new PcmDecoder(stereo, 0, 48000, "f64le"))
            Check(pcm.Read(new byte[4096]) > 0, "stereo E-AC-3 fallback audio");
        string surroundPath = Path.Combine(root.FullName, "surround.m4a");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "test-fixtures", "surround-eac3.m4a"), surroundPath, true);
        var plain = await Media.ProbeAsync(surroundPath);
        Check(plain.Channels == 6 && CavernSource.Supports(plain), "Cavern E-AC-3 recognition");
        for (int i = 0; i < 3; i++)
        {
            using var candidate = CavernSource.TryOpen(plain, 0, default);
            Check(candidate == null, "non-object E-AC-3 fallback");
        }
    }
    if (args.Contains("--device"))
    {
        var silent = await Fixture("silent.wav", 48000 * 8, 2, 0);
        var endpoint = Playback.Devices().First();
        var timeout = TimeSpan.FromSeconds(10);
        for (int cycle = 0; cycle < 2; cycle++)
        {
            using var playback = new Playback(silent, endpoint, Route.Downmix, 0, DspSettings.Flat(), 1);
            await Task.Run(() => playback.Open(endpoint)).WaitAsync(timeout);
            await playback.WaitUntilBufferedAsync(default).WaitAsync(timeout);
            await playback.ResumeAsync().WaitAsync(timeout);
            await Task.Delay(500);
            await playback.PauseAsync().WaitAsync(timeout);
            double paused = playback.Position;
            await Task.Delay(200);
            Check(paused > 0 && playback.Position == paused, "WASAPI pause");
            playback.SetAnalysisEnabled(false);
            await playback.ResumeAsync().WaitAsync(timeout);
            await Task.Delay(750);
            Check(playback.Position > paused && playback.Underruns == 0, "WASAPI resume and progression");
        }
    }
}
finally
{
    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    // A WebView child can hold its profile lock briefly after the desktop process exits.
    int retries = args.Contains("--desktop-recovery") ? 20 : 0;
    while (true)
    {
        try { root.Delete(true); break; }
        catch (IOException) when (retries-- > 0) { await Task.Delay(250); }
        catch (IOException error) when (args.Contains("--desktop-recovery"))
        {
            Console.Error.WriteLine($"The isolated desktop fixture at {root.FullName} was not fully removed: {error.Message}");
            break;
        }
    }
}

async Task<Track> Fixture(string name, int frames, short channels, short level)
{
    string file = Path.Combine(root.FullName, name);
    using (var writer = new BinaryWriter(File.Create(file)))
    {
        int size = frames * channels * 2;
        writer.Write("RIFF"u8);
        writer.Write(36 + size);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write(channels);
        writer.Write(48000);
        writer.Write(48000 * channels * 2);
        writer.Write((short)(channels * 2));
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(size);
        for (int i = 0; i < frames * channels; i++) writer.Write(level);
    }
    return await Media.ProbeAsync(file);
}

static void Check(bool result, string name)
{
    if (!result) throw new InvalidOperationException(name);
    Console.WriteLine($"PASS {name}");
}

static async Task Reject(Func<Task> action, string name)
{
    try { await action(); }
    catch (InvalidDataException) { Console.WriteLine($"PASS {name}"); return; }
    throw new InvalidOperationException(name);
}
