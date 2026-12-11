using System.Collections.Concurrent;
using ProgLab.Client.Core;
using ProgLab.Shared.Dtos;
using ProgLab.Shared.Enums;

namespace ProgLab.StudentApp.ViewModels;

/// <summary>[FİNAL] Kod sorusunun sunucuyla konuştuğu yer: denemeyi başlatır ve sonucu bekler.</summary>
public interface ICodeRunGateway
{
    Task<RunCodeResponse> RunAsync(int examQuestionId, string code, CancellationToken ct = default);

    Task<StudentCodeRunDto> GetAsync(long runId, CancellationToken ct = default);

    /// <summary>Çalıştırma bitene kadar bekler ve sonucu döner.</summary>
    Task<StudentCodeRunDto> WaitAsync(long runId, CancellationToken ct = default);

    /// <summary>[F8] Testler bittikten sonra karmaşıklık ölçümünün de bitmesini bekler.</summary>
    Task<StudentCodeRunDto> WaitForComplexityAsync(long runId, CancellationToken ct = default);
}

/// <summary>
/// Sonuç <c>CodeRunFinished</c> bildirimiyle hemen alınır; bildirim kaçarsa (bağlantı koptu) kısa aralıklarla sorgulanır.
/// </summary>
public sealed class CodeRunGateway(ApiClient api, Func<long> submissionId, ExamHubClient? hub, TimeSpan? pollInterval = null) : ICodeRunGateway, IDisposable
{
    private readonly TimeSpan _poll = pollInterval ?? TimeSpan.FromSeconds(1);
    private readonly ConcurrentDictionary<long, TaskCompletionSource> _signals = new();
    private bool _subscribed;

    public Task<RunCodeResponse> RunAsync(int examQuestionId, string code, CancellationToken ct = default)
    {
        Subscribe();
        return api.RunCodeAsync(submissionId(), examQuestionId, code, ct);
    }

    public Task<StudentCodeRunDto> GetAsync(long runId, CancellationToken ct = default) => api.GetStudentCodeRunAsync(runId, ct);

    public Task<StudentCodeRunDto> WaitAsync(long runId, CancellationToken ct = default) =>
        WaitUntilAsync(runId, run => run.Status is RunStatus.Done or RunStatus.Failed, _poll, ct);

    // Ölçüm birkaç saniye sürer ve bildirim gelir; sorgu yalnızca bildirim kaçarsa diye seyrek yapılır.
    public Task<StudentCodeRunDto> WaitForComplexityAsync(long runId, CancellationToken ct = default) =>
        WaitUntilAsync(runId, run => !run.ComplexityPending, _poll * 3, ct);

    private async Task<StudentCodeRunDto> WaitUntilAsync(long runId, Func<StudentCodeRunDto, bool> isDone, TimeSpan poll, CancellationToken ct)
    {
        var signal = _signals.GetOrAdd(runId, _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        try
        {
            while (true)
            {
                var run = await api.GetStudentCodeRunAsync(runId, ct);
                if (isDone(run))
                {
                    return run;
                }

                await Task.WhenAny(Task.Delay(poll, ct), signal.Task);
                if (signal.Task.IsCompleted)
                {
                    // Bildirim bir kez kullanılır: aynı çalıştırmanın ikinci bildirimi (ölçüm bitti) yeniden beklenebilsin.
                    signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    _signals[runId] = signal;
                }

                ct.ThrowIfCancellationRequested();
            }
        }
        finally
        {
            _signals.TryRemove(runId, out _);
        }
    }

    public void Dispose()
    {
        if (_subscribed && hub is not null)
        {
            hub.CodeRunFinished -= OnFinished;
        }
    }

    private void Subscribe()
    {
        if (!_subscribed && hub is not null)
        {
            hub.CodeRunFinished += OnFinished;
            _subscribed = true;
        }
    }

    private void OnFinished(CodeRunFinishedEvent finished)
    {
        if (_signals.TryGetValue(finished.RunId, out var signal))
        {
            signal.TrySetResult();
        }
    }
}
