using Soundroom;

internal static class ListeningProfileChecks
{
    public static void Run(string root, string validFir, string invalidChannels)
    {
        const int rate = 48000;
        var imported = AutoEq.Read("Preamp: -6 dB\nFilter 1: ON PK Fc 1000 Hz Gain 6 dB Q 1\n");
        if (imported.Parametric.Length != 1 || imported.Preamp != -6)
            throw new Exception("AutoEq parsing changed.");
        try { _ = AutoEq.Read("Preamp: 0 dB\nFilter 1: ON PK Fc 1000 Hz Gain 25 dB Q 1\n"); throw new Exception("AutoEQ accepted an excessive gain."); }
        catch (IOException) { }
        try { _ = AutoEq.Read("Preamp: -25 dB\nFilter 1: ON PK Fc 1000 Hz Gain 0 dB Q 1\n"); throw new Exception("AutoEQ accepted excessive preamp."); }
        catch (IOException) { }
        Console.WriteLine("PASS AutoEQ rejects unsafe gain and preamp values");
        var filter = imported.Filters(rate)[0];
        double expectedDb = imported.Preamp + filter.Response(1000, rate);
        var engine = new StereoDsp(rate);
        double inputPower = 0, outputPower = 0;
        const int frames = 48000;
        for (int start = 0; start < frames; start += 512)
        {
            int count = Math.Min(512, frames - start);
            var block = new double[count * 2];
            for (int i = 0; i < count; i++)
                block[2 * i] = block[2 * i + 1] = .1 * Math.Sin(2 * Math.PI * 1000 * (start + i) / rate);
            engine.Apply(block, count, imported, 1, 0);
            if (start < rate / 2) continue;
            for (int i = 0; i < count; i++)
            {
                double input = .1 * Math.Sin(2 * Math.PI * 1000 * (start + i) / rate);
                inputPower += input * input;
                outputPower += block[2 * i] * block[2 * i];
            }
        }
        double measuredDb = 10 * Math.Log10(outputPower / inputPower);
        if (Math.Abs(measuredDb - expectedDb) > .15)
            throw new Exception($"EQ response mismatch: expected {expectedDb:0.00}, measured {measuredDb:0.00} dB.");

        var before = imported with { Parametric = [], Preamp = -3, Limiter = true };
        var after = imported with { Limiter = true };
        var transition = new StereoDsp(rate);
        transition.Prepare(before);
        var first = Enumerable.Repeat(.25, 1024).ToArray();
        var second = Enumerable.Repeat(.25, 1024).ToArray();
        transition.Apply(first, 512, before, 1, 0);
        transition.Prepare(after);
        transition.Apply(second, 512, after, 1, 0);
        if (Math.Abs(second[0] - first[^2]) > .02 || second.Any(sample => !double.IsFinite(sample) || Math.Abs(sample) > 1))
            throw new Exception("EQ comparison introduced a discontinuity or clipping.");
        Console.WriteLine("PASS imported EQ software response and smooth, bounded comparison");

        var impulse = ImpulseResponse.Load(validFir, rate);
        if (impulse.Left.Length != 257 || impulse.Right.Length != 257)
            throw new Exception("Valid stereo FIR sample count changed.");
        try { _ = ImpulseResponse.Load(invalidChannels, rate); throw new Exception("Six-channel FIR was accepted."); }
        catch (IOException) { }
        Console.WriteLine("PASS FIR PCM import and channel validation");

        string profilePath = Path.Combine(root, "listening-profile-store");
        var library = new Library(profilePath, "fixture-v1");
        var saved = new ListeningProfileState([new("Synthetic", "missing-device", "Fixture IEM", "Fixture source",
            "Published", new OutputProfile(Route.Exclusive, Dsp: imported))]);
        library.Put("listening-profiles-v1", saved);
        var reloaded = new Library(profilePath, "fixture-v1").Get<ListeningProfileState>("listening-profiles-v1");
        if (reloaded?.Profiles.Single().Output.Route != Route.Exclusive ||
            reloaded.Profiles[0].Output.Dsp?.Parametric.Length != 1)
            throw new Exception("Listening profile did not persist its route and EQ.");
        var live = saved.Profiles[0].Output;
        if (!ListeningProfileStateLogic.MatchesLive(saved.Profiles[0], "missing-device", live) ||
            ListeningProfileStateLogic.MatchesLive(saved.Profiles[0], "other-device", live) ||
            ListeningProfileStateLogic.MatchesLive(saved.Profiles[0], "missing-device", live with { Volume = 42 }))
            throw new Exception("Listening profile active-state matching changed.");
        Console.WriteLine("PASS listening profile active state follows live route and settings");
        using (var db = SoundroomSqlite.Open($"Data Source={Path.Combine(profilePath, "library.db")}"))
        using (var command = db.CreateCommand())
        {
            command.CommandText = "UPDATE settings SET data = '{broken' WHERE name = 'listening-profiles-v1'";
            command.ExecuteNonQuery();
        }
        if (library.Get<ListeningProfileState>("listening-profiles-v1") is not null)
            throw new Exception("Corrupt listening profile JSON was accepted.");
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Console.WriteLine("PASS listening profile persistence and corrupt data recovery");
    }
}
