using System.Collections.Concurrent;

namespace Soundroom;

internal static class AudioOutputWorker
{
    private static readonly BlockingCollection<Action> Queue = new();
    private static readonly Thread Worker = StartWorker();

    internal static Task RunAsync(Action action) => RunAsync(() =>
    {
        action();
        return true;
    });

    internal static Task<T> RunAsync<T>(Func<T> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Queue.Add(() =>
        {
            try { completion.TrySetResult(action()); }
            catch (Exception error) { completion.TrySetException(error); }
        });
        return completion.Task;
    }

    private static Thread StartWorker()
    {
        var worker = new Thread(Run)
        {
            IsBackground = true,
            Name = "MP4A audio output lifecycle"
        };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        return worker;
    }

    private static void Run()
    {
        foreach (var action in Queue.GetConsumingEnumerable())
            action();
    }
}
