using System.Threading.Channels;

namespace ProgLab.Server.CodeRuns;

/// <summary>
/// [FİNAL] Tasarım 15.3: çalıştırma kuyruğu. İstek önce code_runs'a <c>Queued</c> olarak yazılır, sonra kimliği
/// buraya konur; sunucu kapanırsa kuyruktaki işler açılışta veritabanından yeniden alınır (<see cref="CodeRunWorker"/>).
/// </summary>
public sealed class CodeRunQueue
{
    private readonly Channel<long> _channel = Channel.CreateUnbounded<long>(new UnboundedChannelOptions { SingleReader = true });
    private int _waiting;

    /// <summary>Kuyrukta bekleyen (henüz başlamamış) iş sayısı; öğrenciye sıra olarak gösterilir.</summary>
    public int Waiting => Volatile.Read(ref _waiting);

    public void Enqueue(long runId)
    {
        Interlocked.Increment(ref _waiting);
        if (!_channel.Writer.TryWrite(runId))
        {
            Interlocked.Decrement(ref _waiting);
        }
    }

    public async IAsyncEnumerable<long> ReadAllAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var id in _channel.Reader.ReadAllAsync(ct))
        {
            Interlocked.Decrement(ref _waiting);
            yield return id;
        }
    }
}
