using ProgLab.Server.Data.Entities;
using ProgLab.Shared.Enums;

namespace ProgLab.Server.Grading;

/// <summary>
/// [FİNAL] Kod sorusu puanı, en son resmi çalıştırmanın test sonuçlarından hesaplanır:
/// puan × (geçen testlerin ağırlık toplamı / tüm testlerin ağırlık toplamı).
/// <para>
/// F4 ara hâli: karmaşıklık payları (varsayılan %15 + %15) F5–F6'da eklenecek; o zamana kadar puanın
/// tamamı testlerden gelir. Çalıştırma henüz bitmediyse, derlenmediyse veya taramada reddedildiyse puan 0'dır;
/// çalıştırma bitince gönderim yeniden puanlanır.
/// </para>
/// </summary>
public sealed class CodingGrader
{
    public GradeResult Grade(ExamQuestion examQuestion, CodeRun? latestOfficialRun)
    {
        if (latestOfficialRun is not { Status: RunStatus.Done, CompiledOk: true })
        {
            return GradeResult.Zero();
        }

        var tests = examQuestion.Question!.TestCases;
        var totalWeight = tests.Sum(t => t.Weight);
        if (totalWeight <= 0)
        {
            return GradeResult.Zero();
        }

        var passed = latestOfficialRun.TestResults.Where(r => r.Status == TestStatus.Ok).Select(r => r.TestCaseId).ToHashSet();
        var passedWeight = tests.Where(t => passed.Contains(t.Id)).Sum(t => t.Weight);
        return new GradeResult(decimal.Round(examQuestion.Points * passedWeight / totalWeight, 2, MidpointRounding.AwayFromZero));
    }
}
