using System.Collections.Concurrent;

namespace MCP;

internal static class GameThread {
    private static readonly ConcurrentQueue<Action> Queue = new();

    public static int Pending => Queue.Count;

    public static T Run<T>(Func<T> fn, int timeoutMs = 60000) {
        var tcs = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled = 0;

        Queue.Enqueue(() => {
            if(Volatile.Read(ref cancelled) != 0) {
                return;
            }

            try {
                tcs.TrySetResult(fn());
            } catch(Exception ex) {
                tcs.TrySetException(ex);
            }
        });

        try {
            tcs.Task.Wait(timeoutMs);
        } catch(AggregateException) {
            // Unwrapped below so callers get the original exception.
        }

        if(!tcs.Task.IsCompleted) {
            Interlocked.Exchange(ref cancelled, 1);
            throw new TimeoutException("the game did not process the request in time");
        }

        return (T)tcs.Task.GetAwaiter().GetResult();
    }

    public static void Drain(int maxActions = 32) {
        for(int i = 0; i < maxActions && Queue.TryDequeue(out var action); i++) {
            try {
                action();
            } catch {
                // The waiting request already received the exception.
            }
        }
    }
}
