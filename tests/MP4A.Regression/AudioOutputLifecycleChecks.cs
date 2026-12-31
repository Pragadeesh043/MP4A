using Soundroom;

internal static class AudioOutputLifecycleChecks
{
    public static async Task RunAsync()
    {
        int callerThread = Environment.CurrentManagedThreadId;
        var first = await AudioOutputWorker.RunAsync(() =>
            (Environment.CurrentManagedThreadId, Thread.CurrentThread.GetApartmentState()));
        var second = await AudioOutputWorker.RunAsync(() =>
            (Environment.CurrentManagedThreadId, Thread.CurrentThread.GetApartmentState()));
        if (first.Item1 == callerThread || first != second || first.Item2 != ApartmentState.STA)
            throw new InvalidOperationException("Audio output lifecycle work must use one dedicated STA thread.");
        Console.WriteLine("PASS audio output lifecycle work stays off the caller on a stable STA thread");
    }
}
