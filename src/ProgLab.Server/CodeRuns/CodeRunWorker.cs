using Microsoft.EntityFrameworkCore;
using ProgLab.Runner;
using ProgLab.Server.Data;
using ProgLab.Shared.Enums;

namespace ProgLab.Server.CodeRuns;

/// <summary>
/// [FİNAL] Kuyruktaki çalıştırmaları işleyen arka plan servisi. Aynı anda en fazla
/// <see cref="RunnerOptions.EffectiveParallelJobs"/> iş çalışır (ConcurrencyGate ayrıca sınırlar).
/// </summary>
public sealed class CodeRunWorker(
    CodeRunQueue queue,
    IServiceScopeFactory scopes,
    RunnerOptions options,
    ILogger<CodeRunWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await RecoverAsync(stoppingToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Bekleyen kod çalıştırmaları yeniden kuyruğa alınamadı.");
        }

        using var slots = new SemaphoreSlim(options.EffectiveParallelJobs);
        var running = new List<Task>();
        try
        {
            await foreach (var runId in queue.ReadAllAsync(stoppingToken))
            {
                await slots.WaitAsync(stoppingToken);
                running.RemoveAll(t => t.IsCompleted);
                running.Add(Task.Run(async () =>
                {
                    try
                    {
                        await ProcessAsync(runId, stoppingToken);
                    }
                    finally
                    {
                        slots.Release();
                    }
                }, CancellationToken.None));
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }

        await Task.WhenAll(running);
    }

    /// <summary>Sunucu iş ortasında kapandıysa yarım kalan çalıştırmalar baştan işlenir.</summary>
    private async Task RecoverAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.CodeRuns.Where(r => r.Status == RunStatus.Running)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, RunStatus.Queued).SetProperty(r => r.StartedAt, (DateTimeOffset?)null), ct);
        var pending = await db.CodeRuns.Where(r => r.Status == RunStatus.Queued).OrderBy(r => r.Id).Select(r => r.Id).ToListAsync(ct);
        foreach (var id in pending)
        {
            queue.Enqueue(id);
        }

        if (pending.Count > 0)
        {
            logger.LogInformation("{Count} bekleyen kod çalıştırması yeniden kuyruğa alındı.", pending.Count);
        }
    }

    private async Task ProcessAsync(long runId, CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var evaluation = scope.ServiceProvider.GetRequiredService<CodeEvaluationService>();
            await evaluation.ExecuteAsync(runId, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Kapanışta yarım kalan iş açılışta yeniden işlenir.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Kod çalıştırması {RunId} işlenemedi.", runId);
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<CodeEvaluationService>().MarkFailedAsync(runId, CancellationToken.None);
            }
            catch (Exception inner)
            {
                logger.LogError(inner, "Kod çalıştırması {RunId} hatalı olarak işaretlenemedi.", runId);
            }
        }
    }
}
