namespace Soundroom;

public sealed partial class MainWindow
{
    private sealed record PlaybackHealthEvent(DateTimeOffset Time, string Event, string Detail, double Position);
    private readonly Queue<PlaybackHealthEvent> playbackHealth = new();
    private Playback? healthSession;
    private int lastUnderruns, lastEmptyBuffers;
    private long lastMissingFrames;
    private string? lastHealthRoute;

    private void RecordPlaybackHealth(string name, string detail, double position)
    {
        if (playbackHealth.Count == 60)
            playbackHealth.Dequeue();
        playbackHealth.Enqueue(new(DateTimeOffset.Now, name, detail, position));
    }

    private void InspectPlaybackHealth(Playback session)
    {
        if (!ReferenceEquals(healthSession, session))
        {
            healthSession = session;
            lastUnderruns = lastEmptyBuffers = 0;
            lastMissingFrames = 0;
        }
        int underruns = session.Underruns;
        int empty = session.EmptyDeviceBuffers;
        long missing = session.MissingFrames;
        if (underruns > lastUnderruns || empty > lastEmptyBuffers)
            RecordPlaybackHealth("Buffer interruption",
                $"{underruns - lastUnderruns} source underruns ({missing - lastMissingFrames} unfilled frames) · {empty - lastEmptyBuffers} empty output buffers", session.Position);
        lastUnderruns = underruns;
        lastMissingFrames = missing;
        lastEmptyBuffers = empty;
    }

    private void RecordPlaybackRoute(Playback session)
    {
        string route = $"{session.Device.Name} · {session.OutputRoute} · {session.WaveFormat.SampleRate:N0} Hz";
        if (lastHealthRoute != route)
            RecordPlaybackHealth(lastHealthRoute is null ? "Output opened" : "Output route changed", route, session.Position);
        lastHealthRoute = route;
    }
}
