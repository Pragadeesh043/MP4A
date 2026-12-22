using System.Text.Json;

namespace Soundroom;

public sealed partial class MainWindow
{
    private string? impulseDetails;
    private string? pendingImpulsePath;
    private string? pendingImpulseDetails;
    private double pendingImpulseTrimDb;
    private object ReadDsp(DspSettings? preview = null)
    {
        var settings = preview ?? dsp;
        int rate = playback?.WaveFormat.SampleRate ?? 48000;
        double[] Response(EqChannel channel)
        {
            var filters = settings.Filters(rate, channel);
            double preamp = settings.Preamp + settings.PresetTrimDb;
            return Enumerable.Range(0, 120).Select(index =>
                settings.Enabled ? preamp + filters.Sum(filter => filter.Response(
                    Math.Min(20 * Math.Pow(1000, index / 119.0), rate / 2.0), rate)) : 0).ToArray();
        }
        return new { settings = settings with { ImpulsePath = null }, impulse = Path.GetFileName(dsp.ImpulsePath), impulseDetails,
            pendingImpulse = Path.GetFileName(pendingImpulsePath), pendingImpulseDetails,
            curvePresets = GraphicEqPreset.All,
            presets = library.Presets().Keys.Order().ToArray(), left = Response(EqChannel.Left), right = Response(EqChannel.Right),
            bypassed = playback is { IsProcessed: false } };
    }

    private async Task<object> EditDsp(JsonElement args)
    {
        string action = WebText(args, "action");
        string name = WebText(args, "name").Trim();
        switch (action)
        {
            case "preview":
            case "apply":
                var settings = args.GetProperty("settings").Deserialize<DspSettings>(WebJson)
                    ?? throw new InvalidOperationException("Invalid DSP settings.");
                ValidateDsp(settings);
                if (action == "preview")
                    return ReadDsp(settings);
                await ApplyDsp(settings with { ImpulsePath = dsp.ImpulsePath, ImpulseBypassed = dsp.ImpulseBypassed });
                break;
            case "reset":
                await ApplyDsp(DspSettings.Flat());
                break;
            case "load":
                if (!library.Presets().TryGetValue(name, out var preset))
                    throw new InvalidOperationException("That DSP preset is unavailable.");
                await ApplyDsp(preset);
                break;
            case "save":
                if (name.Length == 0)
                    throw new InvalidOperationException("Enter a name for the DSP preset.");
                library.SavePreset(name, dsp);
                status = $"Saved {name}.";
                break;
            case "autoeq":
                if (await PickFile(".txt") is { } eq)
                {
                    var imported = AutoEq.Read(await File.ReadAllTextAsync(eq.Path));
                    AutoEq.ValidateImported(imported);
                    await ApplyDsp(imported);
                    status = $"Imported {imported.Parametric.Length} EQ bands from {eq.Name}.";
                }
                break;
            case "impulse":
                if (await PickFile(".wav") is { } wav)
                {
                    int rate = playback?.WaveFormat.SampleRate ?? 48000;
                    var source = await Media.ProbeAsync(wav.Path);
                    var impulse = await Task.Run(() => ImpulseResponse.Load(wav.Path, rate));
                    double peak = impulse.Left.Concat(impulse.Right).Max(value => Math.Abs(value));
                    double worstGain = Math.Max(impulse.Left.Sum(value => Math.Abs(value)),
                        impulse.Right.Sum(value => Math.Abs(value)));
                    pendingImpulseTrimDb = Math.Min(24, Math.Max(0, 20 * Math.Log10(Math.Max(1, worstGain)) + 1));
                    pendingImpulsePath = wav.Path;
                    pendingImpulseDetails = $"{source.Channels} channel(s), source {source.Rate:N0} Hz · " +
                        $"{impulse.Left.Length:N0} taps at {rate:N0} Hz after resampling · peak {peak:0.###} · " +
                        $"recommended conservative trim {pendingImpulseTrimDb:0.0} dB";
                }
                break;
            case "applyImpulse":
                if (pendingImpulsePath is null)
                    throw new InvalidOperationException("Choose and preview a FIR WAV first.");
                await ApplyDsp(dsp with { ImpulsePath = pendingImpulsePath, ImpulseBypassed = false,
                    Preamp = Math.Max(-24, dsp.Preamp - pendingImpulseTrimDb), Limiter = true,
                    Headroom = Math.Max(1, dsp.Headroom) });
                impulseDetails = pendingImpulseDetails;
                pendingImpulsePath = null;
                pendingImpulseDetails = null;
                break;
            case "discardImpulse":
                pendingImpulsePath = null;
                pendingImpulseDetails = null;
                break;
            case "toggleImpulse":
                if (dsp.ImpulsePath is null)
                    throw new InvalidOperationException("Load a FIR WAV before comparing the signal.");
                await ApplyDsp(dsp with { ImpulseBypassed = !dsp.ImpulseBypassed });
                break;
            case "clearImpulse":
                impulseDetails = null;
                await ApplyDsp(dsp with { ImpulsePath = null, ImpulseBypassed = false });
                break;
            default:
                throw new InvalidOperationException("Unknown DSP action.");
        }
        return ReadDsp();
    }

    private static void ValidateDsp(DspSettings settings)
    {
        static bool Range(double value, double minimum, double maximum) => value >= minimum && value <= maximum;
        if (!Range(settings.Preamp, -24, 6) || !Range(settings.Bass, -12, 12) || !Range(settings.Width, 0, 200) ||
            !Range(settings.Crossfeed, 0, 100) || !Range(settings.Balance, -1, 1) || !Range(settings.Headroom, 0, 12) ||
            !Enum.IsDefined(settings.Dither) || !Enum.IsDefined(settings.Normalization) ||
            settings.Graphic is null || settings.Graphic.Length != DspSettings.Centers.Length ||
            settings.Graphic.Any(value => !Range(value, -12, 12)) ||
            (settings.GraphicPreset is not null &&
                (settings.Curve is not { } curve || !settings.Graphic.SequenceEqual(curve.Gains))) ||
            settings.Parametric is null || settings.Parametric.Length > 64 || settings.Parametric.Any(band =>
                band is null || !Enum.IsDefined(band.Shape) || !Enum.IsDefined(band.Channel) ||
                !Range(band.Frequency, 20, 22000) || !Range(band.Gain, -30, 24) || !Range(band.Q, .05, 30)))
            throw new InvalidOperationException("One or more DSP controls are out of range.");
    }

    private async Task ApplyDsp(DspSettings settings)
    {
        if (!ready)
            return;
        bool impulseChanged = dsp.ImpulsePath != settings.ImpulsePath;
        dsp = settings;
        InvalidateListeningProfileActive();
        if (impulseChanged)
        {
            impulseDetails = null;
            await RestartPlaybackAsync();
        }
        else
            playback?.Update(dsp, DigitalVolume());
    }
}
