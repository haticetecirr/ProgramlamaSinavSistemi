using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using ProgLab.Server.Data;
using ProgLab.Server.Data.Entities;
using ProgLab.Shared.Enums;

namespace ProgLab.Server.CodeRuns;

/// <summary>
/// [FİNAL] Teslimde ve süre sonu otomatik teslimde resmi değerlendirme (FT-10): kod sorularındaki kayıtlı son kod
/// <c>Official</c> çalıştırma olarak yazılır. Kuyruğa konması işlem kaydedildikten sonra yapılır (<see cref="EnqueuePending"/>);
/// işlem geri alınırsa kuyruğa hiçbir şey girmez.
/// </summary>
public sealed class OfficialRunScheduler(AppDbContext db, CodeRunQueue queue)
{
    private readonly List<CodeRun> _created = [];

    /// <summary>
    /// Çağıranın işlemi içinde çalışır. Çalıştırmalar hemen yazılır (işlem henüz onaylanmaz): ardından gelen puanlama
    /// bekleyen resmi değerlendirmeyi görmeli ve kod sorusunun puanını geçici işaretlemelidir. [F8] Önceden yazılmadığı için
    /// puanlama çalıştırmayı göremiyor, kod sorusuna kesin 0 veriyordu (sonuç gelince düzeliyordu).
    /// </summary>
    public async Task AddForSubmissionAsync(long submissionId, CancellationToken ct)
    {
        var answers = await db.Answers
            .Where(a => a.SubmissionId == submissionId
                && a.ExamQuestion!.Question!.Type == QuestionType.Coding
                && a.CodeText != null && a.CodeText.Trim() != "")
            .Select(a => new { a.Id, a.CodeText })
            .ToListAsync(ct);

        var now = DateTimeOffset.UtcNow;
        foreach (var answer in answers)
        {
            var run = NewRun(answer.Id, RunKind.Official, answer.CodeText!, now);
            db.CodeRuns.Add(run);
            _created.Add(run);
        }

        if (answers.Count > 0)
        {
            await db.SaveChangesAsync(ct);
        }
    }

    /// <summary>İşlem kaydedildikten sonra çağrılır.</summary>
    public void EnqueuePending()
    {
        foreach (var run in _created)
        {
            queue.Enqueue(run.Id);
        }

        _created.Clear();
    }

    /// <summary>İşlem geri alındıysa oluşturulan çalıştırmalar unutulur.</summary>
    public void Discard() => _created.Clear();

    public static CodeRun NewRun(long answerId, RunKind kind, string code, DateTimeOffset now) => new()
    {
        AnswerId = answerId,
        Kind = kind,
        Status = RunStatus.Queued,
        CodeSnapshot = code,
        CodeHash = Hash(code),
        RequestedAt = now
    };

    public static string Hash(string code) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(code)));
}
