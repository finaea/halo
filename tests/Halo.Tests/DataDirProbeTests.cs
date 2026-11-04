using System.Collections.Concurrent;
using System.IO;
using Halo.Shared;
using Xunit;

namespace Halo.Tests;

/// <summary>
/// The collector and the widgets start from their logon tasks at the same instant, and both resolve
/// <see cref="Paths.DataDir"/> by probing the same folder. A probe that loses must not send its
/// process to the %TEMP% fallback, which reads no config and draws every default.
///
/// <para>
/// Threads stand in for the two processes here because <see cref="Paths.TryPrepare"/> takes no lock:
/// the collision is in the file system, not in anything a process shares with itself. Measured
/// against the shared <c>.writetest</c> name, 8 workers × 200 rounds: 1181, 1165 and 1173 of 1600
/// probes failed in three runs, so this cannot pass against a regression.
/// </para>
/// </summary>
public sealed class DataDirProbeTests : IDisposable
{
    private const int Workers = 8;
    private const int Rounds = 200;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "Halo.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* temp dir */ }
    }

    [Fact]
    public void SimultaneousProbesOfOneFolder_AllSucceed()
    {
        var failures = new ConcurrentQueue<string>();
        using var start = new Barrier(Workers);
        Thread[] threads = Enumerable.Range(0, Workers).Select(_ => new Thread(() =>
        {
            for (int i = 0; i < Rounds; i++)
            {
                start.SignalAndWait();
                if (!Paths.TryPrepare(_dir, out string? why)) failures.Enqueue(why ?? "(no reason)");
            }
        })).ToArray();
        foreach (Thread t in threads) t.Start();
        foreach (Thread t in threads) t.Join();

        Assert.True(failures.IsEmpty,
            $"{failures.Count} of {Workers * Rounds} probes failed; first: {failures.FirstOrDefault()}");
        Assert.Empty(Directory.GetFiles(_dir));
    }
}
