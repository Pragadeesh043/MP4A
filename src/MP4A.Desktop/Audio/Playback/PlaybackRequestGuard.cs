namespace Soundroom;

internal static class PlaybackRequestGuard
{
    internal static bool IsCurrent(int request, int currentGeneration, object session, object? activeSession) =>
        request == currentGeneration && ReferenceEquals(session, activeSession);

    internal static bool PreserveIntent(bool latestIntent, bool initialIntent) => latestIntent;
}
