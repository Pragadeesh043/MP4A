using Soundroom;

internal static class ListeningProfileChecks
{
    public static void RunDeletion(string root)
    {
        string folder = Path.Combine(root, "saved-dsp-deletion");
        var library = new Library(folder, "fixture-v1");
        if (library.Presets().Count != 0)
            throw new Exception("A clean database must not seed custom DSP presets.");
        var live = DspSettings.Flat() with { Width = 101 };
        var first = new ListeningProfile("Active", "missing-device", null, null, "Manual",
            new OutputProfile(Route.Exclusive, Dsp: live));
        var other = first with { Name = "Other" };
        var rollback = first with { Name = "Previous", Output = first.Output with { Volume = 42 } };
        var state = new ListeningProfileState([first, other], rollback, first.Name);
        var withoutOther = state.WithoutSavedProfile("other");
        if (withoutOther.Profiles.Single() != first || withoutOther.Active != first.Name || withoutOther.Previous != rollback)
            throw new Exception("Deleting an unrelated profile changed Active or rollback.");
        var removed = state.WithoutSavedProfile("active");
        if (removed.Active is not null || removed.Profiles.Single() != other || removed.Previous != rollback ||
            state.Profiles.Count != 2 || first.Output.Dsp != live)
            throw new Exception("Deleting an active saved profile must preserve live settings and rollback.");
        try
        {
            _ = state.WithoutSavedProfile("Missing");
            throw new Exception("An unknown profile deletion was accepted.");
        }
        catch (InvalidOperationException) { }
        library.Put("listening-profiles-v1", removed);
        library.SavePreset("WIDE", live);
        library.SavePreset("Other's EQ", DspSettings.Flat());
        if (!library.DeletePreset("wide") || library.DeletePreset("WIDE") || library.DeletePreset("Missing"))
            throw new Exception("Custom DSP preset deletion must be case-insensitive and report missing names.");
        var reopened = new Library(folder, "fixture-v2");
        var saved = reopened.Get<ListeningProfileState>("listening-profiles-v1");
        if (saved is null || saved.Active is not null || saved.Profiles.Single().Name != other.Name ||
            saved.Previous?.Output.Volume != rollback.Output.Volume ||
            reopened.Presets().Count != 1 || !reopened.Presets().ContainsKey("Other's EQ"))
            throw new Exception("Deletion or unrelated data did not persist after upgrade.");
        if (!reopened.DeletePreset("Other's EQ") || reopened.Presets().Count != 0)
            throw new Exception("Deleting a quoted preset name failed.");
        // The user can deliberately create a new preset with this name again.
        reopened.SavePreset("WIDE", live);
        if (!reopened.Presets().ContainsKey("WIDE"))
            throw new Exception("Preset deletion should never prohibit future user-created names.");
        Console.WriteLine("PASS saved DSP and listening profile deletion, clean defaults, and persistence");
    }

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
        string oversizedAutoEq = Path.Combine(root, "oversized-autoeq.txt");
        File.WriteAllText(oversizedAutoEq, new string('x', AutoEq.MaxImportBytes + 1));
        try { _ = AutoEq.ReadFileAsync(oversizedAutoEq).GetAwaiter().GetResult(); throw new Exception("Oversized AutoEQ was accepted."); }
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
        var active = saved.Profiles.Single();
        var rollback = active with { Name = "Previous" };
        var activeState = saved with { Active = active.Name, Previous = rollback };
        var replacement = active with { Name = active.Name.ToUpperInvariant(),
            Output = active.Output with { Dsp = imported with { Preamp = -12 } } };
        var exactOverwrite = activeState.WithSavedProfile(replacement with { Name = active.Name });
        if (exactOverwrite.Active is not null || exactOverwrite.Profiles.Count != 1)
            throw new Exception("Saving an active profile under the same name must clear Active.");
        var overwritten = activeState.WithSavedProfile(replacement);
        if (overwritten.Active is not null || overwritten.Profiles.Count != 1 ||
            overwritten.Profiles[0].Output.Dsp?.Preamp != -12)
            throw new Exception("Overwriting the active profile must clear Active and save the replacement.");
        if (overwritten.Previous != rollback || activeState.Profiles[0] != active || active.Output.Dsp?.Preamp != -6)
            throw new Exception("Saving a profile must preserve the live snapshot and rollback state.");
        var unrelated = activeState.WithSavedProfile(replacement with { Name = "Other" });
        if (unrelated.Active != active.Name || unrelated.Profiles.Count != 2 || unrelated.Previous != rollback)
            throw new Exception("Saving an unrelated profile must preserve the active profile and undo state.");
        library.Put("listening-profiles-v1", overwritten);
        var persisted = new Library(profilePath, "fixture-v1").Get<ListeningProfileState>("listening-profiles-v1");
        if (persisted is null || persisted.Active is not null || persisted.Profiles.Single().Output.Dsp?.Preamp != -12 ||
            persisted.Previous?.Name != rollback.Name)
            throw new Exception("Overwritten profile and cleared Active state did not persist.");
        Console.WriteLine("PASS active profile overwrite, case-insensitive matching, and rollback preservation");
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
