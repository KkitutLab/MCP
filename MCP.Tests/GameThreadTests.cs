using System.Collections.Concurrent;
using Xunit;

namespace MCP.Tests;

public class GameThreadTests : IDisposable {
    public GameThreadTests() => GameThread.Drain(10000);

    public void Dispose() => GameThread.Drain(10000);

    [Fact]
    public async Task Run_ExecutesWhenDrained() {
        var task = Task.Run(() => GameThread.Run(() => 42));
        Assert.True(SpinWait.SpinUntil(() => GameThread.Pending > 0, 2000));

        GameThread.Drain();

        Assert.Equal(42, await task);
    }

    [Fact]
    public async Task Run_PreservesEnqueueOrder() {
        var order = new ConcurrentQueue<int>();
        var tasks = new List<Task<int>>();

        for(int i = 0; i < 5; i++) {
            int captured = i;
            tasks.Add(Task.Run(() => GameThread.Run(() => {
                order.Enqueue(captured);
                return captured;
            })));

            int expectedPending = i + 1;
            Assert.True(SpinWait.SpinUntil(() => GameThread.Pending == expectedPending, 2000));
        }

        GameThread.Drain();
        await Task.WhenAll(tasks);

        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, order);
    }

    [Fact]
    public void Run_TimedOutJob_IsNotExecutedLater() {
        bool executed = false;

        Assert.Throws<TimeoutException>(() => GameThread.Run(() => {
            executed = true;
            return 1;
        }, 30));

        GameThread.Drain();

        Assert.False(executed);
        Assert.Equal(0, GameThread.Pending);
    }

    [Fact]
    public async Task Run_PropagatesJobException() {
        var task = Task.Run(() => GameThread.Run<int>(() => throw new InvalidOperationException("boom")));
        Assert.True(SpinWait.SpinUntil(() => GameThread.Pending > 0, 2000));

        GameThread.Drain();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () => await task);
        Assert.Equal("boom", exception.Message);
    }

    [Fact]
    public async Task Drain_HonorsActionLimit() {
        int executed = 0;
        var tasks = Enumerable.Range(0, 3)
            .Select(_ => Task.Run(() => GameThread.Run(() => Interlocked.Increment(ref executed))))
            .ToArray();

        Assert.True(SpinWait.SpinUntil(() => GameThread.Pending == 3, 2000));
        GameThread.Drain(1);
        Assert.Equal(1, Volatile.Read(ref executed));

        GameThread.Drain(10);
        await Task.WhenAll(tasks);
        Assert.Equal(3, Volatile.Read(ref executed));
    }
}
