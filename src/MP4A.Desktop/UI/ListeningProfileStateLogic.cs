using System.Text.Json;

namespace Soundroom;

internal static class ListeningProfileStateLogic
{
    internal static bool MatchesLive(ListeningProfile profile, string? deviceId, OutputProfile live)
    {
        if (profile.DeviceId != deviceId)
            return false;
        return JsonSerializer.Serialize(profile.Output) == JsonSerializer.Serialize(live);
    }
}
