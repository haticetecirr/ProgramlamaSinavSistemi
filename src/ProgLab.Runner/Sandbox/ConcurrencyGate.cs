namespace ProgLab.Runner.Sandbox;

/// <summary>
/// Paralel iş sınırı (Tasarım 15.3): derleme ve testler en fazla max(1, çekirdek − 2) paralel;
/// karmaşıklık ölçümleri süreleri bozulmasın diye tek tek ve hiçbir derleme/test ile aynı anda çalışmaz.
/// </summary>
public sealed class ConcurrencyGate(int maxParallelJobs)
{
    private readonly SemaphoreSlim _jobs = new(maxParallelJobs, maxParallelJobs);
    private readonly SemaphoreSlim _measurement = new(1, 1);

    public int MaxParallelJobs { get; } = maxParallelJobs;

    public async Task<IDisposable> EnterJobAsync(CancellationToken cancellationToken = default)
    {
        await _jobs.WaitAsync(cancellationToken);
        return new Releaser(() => _jobs.Release());
    }

    /// <summary>Ölçüm, tüm iş yuvalarını alarak başka hiçbir işin aynı anda çalışmamasını sağlar.</summary>
    public async Task<IDisposable> EnterMeasurementAsync(CancellationToken cancellationToken = default)
    {
        await _measurement.WaitAsync(cancellationToken);
        var taken = 0;
        try
        {
            for (; taken < MaxParallelJobs; taken++) await _jobs.WaitAsync(cancellationToken);
        }
        catch
        {
            if (taken > 0) _jobs.Release(taken);
            _measurement.Release();
            throw;
        }

        return new Releaser(() =>
        {
            _jobs.Release(MaxParallelJobs);
            _measurement.Release();
        });
    }

    private sealed class Releaser(Action release) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0) release();
        }
    }
}
