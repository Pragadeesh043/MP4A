using System.Text.Json;

namespace Soundroom;

internal sealed record ListeningProfile(string Name, string DeviceId, string? Headphone, string? EqSource,
    string Target, OutputProfile Output);

internal sealed record ListeningProfileState(List<ListeningProfile> Profiles, ListeningProfile? Previous = null,
    string? Active = null)
{
    public ListeningProfileState WithSavedProfile(ListeningProfile profile)
    {
        var profiles = Profiles.Where(item => !item.Name.Equals(profile.Name, StringComparison.OrdinalIgnoreCase)).ToList();
        profiles.Add(profile);
        // Saving changes stored settings, not the live output. An overwritten active
        // profile must be applied again, including when only the name's casing changes.
        return this with { Profiles = profiles,
            Active = string.Equals(Active, profile.Name, StringComparison.OrdinalIgnoreCase) ? null : Active };
    }

    public ListeningProfileState WithoutSavedProfile(string name)
    {
        var profiles = Profiles.Where(item => !item.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (profiles.Count == Profiles.Count)
            throw new InvalidOperationException("That listening profile is unavailable.");
        return this with { Profiles = profiles,
            Active = string.Equals(Active, name, StringComparison.OrdinalIgnoreCase) ? null : Active };
    }
}

public sealed partial class MainWindow
{
    private const string ListeningProfilesKey = "listening-profiles-v1";

    private ListeningProfileState SavedListeningProfiles() =>
        library.Get<ListeningProfileState>(ListeningProfilesKey) is { Profiles: not null } saved
            ? saved : new([]);

    private object ReadListeningProfiles()
    {
        var saved = SavedListeningProfiles();
        var live = outputProfile with { Volume = outputVolume, Dsp = dsp };
        string? active = saved.Active;
        var activeProfile = active is null ? null : saved.Profiles.FirstOrDefault(item => item.Name == active);
        if (active is not null && (activeProfile is null ||
            !ListeningProfileStateLogic.MatchesLive(activeProfile, outputDevice?.Id, live)))
        {
            active = null;
            if (saved.Active is not null)
                library.Put(ListeningProfilesKey, saved with { Active = null });
        }
        return new { saved.Profiles, Active = active, CanUndo = saved.Previous is not null,
            DeviceId = outputDevice?.Id, Current = outputProfile with { Volume = outputVolume, Dsp = dsp },
            Devices = outputDevices.Select(device => new { device.Id, device.Name }).ToArray(),
            Processed = playback?.IsProcessed ?? SelectedRoute is Route.Binaural or Route.Downmix or Route.ExclusiveDsp or Route.AsioPcm };
    }

    private object SaveListeningProfile(JsonElement args)
    {
        if (outputDevice is null)
            throw new InvalidOperationException("Select an available output before saving a listening profile.");
        string name = WebText(args, "name").Trim();
        if (name.Length is < 1 or > 100)
            throw new InvalidOperationException("Enter a profile name of 1–100 characters.");
        var settings = args.GetProperty("dsp").Deserialize<DspSettings>(WebJson)
            ?? throw new InvalidOperationException("Invalid DSP settings.");
        ValidateDsp(settings);
        var saved = SavedListeningProfiles();
        var profile = new ListeningProfile(name, outputDevice.Id, WebText(args, "headphone").Trim(),
            WebText(args, "eqSource").Trim(), WebText(args, "target").Trim(),
            outputProfile with { Volume = outputVolume, Dsp = settings with {
                ImpulsePath = dsp.ImpulsePath, ImpulseBypassed = dsp.ImpulseBypassed } });
        library.Put(ListeningProfilesKey, saved.WithSavedProfile(profile));
        return ReadListeningProfiles();
    }

    private object DeleteListeningProfile(JsonElement args)
    {
        if (!args.TryGetProperty("confirmed", out var confirmed) || confirmed.ValueKind != JsonValueKind.True)
            throw new InvalidOperationException("Confirm deletion of the saved listening profile.");
        string name = WebText(args, "name").Trim();
        if (name.Length is < 1 or > 100)
            throw new InvalidOperationException("Enter a profile name of 1–100 characters.");
        // Deleting a saved snapshot never switches the live output or DSP. Retain
        // the independent rollback snapshot even when the active name is removed.
        var saved = SavedListeningProfiles();
        library.Put(ListeningProfilesKey, saved.WithoutSavedProfile(name));
        return ReadListeningProfiles();
    }

    private async Task<object> ApplyListeningProfile(JsonElement args)
    {
        if (!args.GetProperty("confirmed").GetBoolean())
            throw new InvalidOperationException("Confirm the route, volume and DSP changes before applying.");
        var saved = SavedListeningProfiles();
        string name = WebText(args, "name");
        var selected = saved.Profiles.FirstOrDefault(item => item.Name == name)
            ?? throw new InvalidOperationException("That listening profile is unavailable.");
        if (outputDevice is null || !outputDevices.Any(device => device.Id == selected.DeviceId))
            throw new InvalidOperationException("The saved output device is disconnected. Connect it or choose another profile.");
        await SwitchListeningProfile(selected, saved with { Previous = new("Previous", outputDevice.Id,
            null, null, "Previous state", outputProfile with { Volume = outputVolume, Dsp = dsp }), Active = name });
        return ReadListeningProfiles();
    }

    private async Task<object> UndoListeningProfile()
    {
        var saved = SavedListeningProfiles();
        if (saved.Previous is not { } previous)
            throw new InvalidOperationException("There is no previous listening profile to restore.");
        if (!outputDevices.Any(device => device.Id == previous.DeviceId))
            throw new InvalidOperationException("The previous output device is disconnected.");
        await SwitchListeningProfile(previous, saved with { Previous = null, Active = null });
        return ReadListeningProfiles();
    }

    private async Task SwitchListeningProfile(ListeningProfile selected, ListeningProfileState next)
    {
        var oldDevice = outputDevice;
        var oldOutput = outputProfile;
        var oldDsp = dsp;
        double oldVolume = outputVolume;
        var settings = selected.Output;
        if (settings.Dsp is null || settings.Volume is < 0 or > 100 || !Enum.IsDefined(settings.Route) ||
            !Enum.IsDefined(settings.VolumeMode) || !OutputRates.Contains(settings.TargetRate) ||
            settings.OutputBits is not (0 or 16 or 24 or 32))
            throw new InvalidOperationException("The saved profile is damaged or contains unsupported settings.");
        ValidateDsp(settings.Dsp);
        if (settings.Dsp.ImpulsePath is { } impulse && !File.Exists(impulse))
            throw new InvalidOperationException("The profile's FIR file is missing. Restore the file before applying.");
        var device = outputDevices.First(item => item.Id == selected.DeviceId);
        if (settings.VolumeMode == VolumeMode.Hardware && !device.HardwareVolume)
            throw new InvalidOperationException("Hardware volume is unavailable on this output.");
        if (settings.Route == Route.Dop && !settings.DopConfirmed)
            throw new InvalidOperationException("DoP support has not been confirmed for this output.");
        if (settings.Route is Route.NativeDsd or Route.AsioPcm &&
            (string.IsNullOrEmpty(settings.AsioDriver) || !(await Task.Run(NAudio.Wave.AsioOut.GetDriverNames)).Contains(settings.AsioDriver)))
            throw new InvalidOperationException("The profile's ASIO driver is unavailable.");
        // Save the rollback state before changing playback or the preferred device.
        try
        {
            followDefault = false;
            outputDevice = device;
            outputProfile = settings;
            dsp = settings.Dsp;
            outputVolume = settings.Volume;
            RefreshVolumeMode();
            if (!await RestartPlaybackAsync())
                throw new IOException("MP4A could not open the selected profile output.");
            library.Put("output:" + device.Id, settings);
            library.Put("preferred-output", device.Id);
            library.Put(ListeningProfilesKey, next);
        }
        catch (Exception error)
        {
            outputDevice = oldDevice;
            outputProfile = oldOutput;
            dsp = oldDsp;
            outputVolume = oldVolume;
            RefreshVolumeMode();
            if (track is not null)
            {
                try { await RestartPlaybackAsync(); }
                catch { }
            }
            throw new IOException("Listening profile was not applied because the output could not be opened.", error);
        }
    }

    private void InvalidateListeningProfileActive()
    {
        var saved = SavedListeningProfiles();
        if (saved.Active is not null)
            library.Put(ListeningProfilesKey, saved with { Active = null });
    }
}
