using ProgLab.Runner;
using ProgLab.Server.Data.Entities;
using ProgLab.Shared.Enums;

namespace ProgLab.Server.Grading;

/// <summary>Kod sorusunda kullanılan puan dağılımı (yüzde, toplamı 100).</summary>
public readonly record struct CodingWeights(short Test, short Time, short Space);

/// <summary>
/// [FİNAL] Tasarım 16.7 ve kararlar K1, K3: kod sorusu puanı en son resmi çalıştırmadan hesaplanır.
/// <code>
/// puan = P × (w_test × t + w_zaman × K_z + w_bellek × K_b) / 100
/// t   = geçen testlerin ağırlık toplamı / tüm testlerin ağırlık toplamı
/// K   = 1 (beklenen veya daha iyi) · 0 (beklenenden kötü) · eğitmen kararı varsa o
/// </code>
/// <list type="bullet">
/// <item>Çalıştırma bitmediyse puan 0 ve geçicidir; bitince gönderim yeniden puanlanır.</item>
/// <item>Derlenmeyen veya taramada reddedilen kod 0 puandır (kesin).</item>
/// <item>Hiç test geçmeyen kodun karmaşıklığı ölçülmez, K = 0 (kesin).</item>
/// <item>Karmaşıklık "Belirlenemedi" ise ve eğitmen karar vermediyse o pay 0 sayılır ve puan geçicidir.</item>
/// <item>Eğitmen kararı ölçümden önce gelir: O(n) ile O(n log n) gibi ölçümün güvenilir ayıramadığı durumlarda eğitmen düzeltebilir.</item>
/// </list>
/// </summary>
public sealed class CodingGrader(RunnerOptions options)
{
    public CodingWeights WeightsFor(CodingSpec? spec) =>
        spec is { TestWeightPct: { } test, TimeComplexityWeightPct: { } time, SpaceComplexityWeightPct: { } space }
            ? new CodingWeights(test, time, space)
            : new CodingWeights(options.DefaultTestWeightPct, options.DefaultTimeWeightPct, options.DefaultSpaceWeightPct);

    /// <summary>Karmaşıklık payının çarpanı: eğitmen kararı, yoksa ölçümle uyum; ikisi de yoksa boş (karar bekliyor).</summary>
    public static bool? Effective(bool? instructorDecision, bool? measuredMatch) => instructorDecision ?? measuredMatch;

    public GradeResult Grade(ExamQuestion examQuestion, CodeRun? latestOfficialRun)
    {
        if (latestOfficialRun is null)
        {
            return GradeResult.Zero();
        }

        if (latestOfficialRun.Status is RunStatus.Queued or RunStatus.Running)
        {
            return new GradeResult(0m, IsProvisional: true);
        }

        if (latestOfficialRun is not { Status: RunStatus.Done, CompiledOk: true })
        {
            return GradeResult.Zero();
        }

        var question = examQuestion.Question!;
        var tests = question.TestCases;
        var totalWeight = tests.Sum(t => t.Weight);
        if (totalWeight <= 0)
        {
            return GradeResult.Zero();
        }

        var passed = latestOfficialRun.TestResults.Where(r => r.Status == TestStatus.Ok).Select(r => r.TestCaseId).ToHashSet();
        var passedWeight = tests.Where(t => passed.Contains(t.Id)).Sum(t => t.Weight);
        var testRatio = passedWeight / totalWeight;

        var weights = WeightsFor(question.CodingSpec);
        var provisional = false;
        decimal timeFactor = 0, spaceFactor = 0;
        if (passedWeight > 0)
        {
            var complexity = latestOfficialRun.ComplexityResult;
            var time = Effective(complexity?.InstructorTimeDecision, complexity?.TimeMatches);
            var space = Effective(complexity?.InstructorSpaceDecision, complexity?.SpaceMatches);
            provisional = (weights.Time > 0 && time is null) || (weights.Space > 0 && space is null);
            timeFactor = time == true ? 1 : 0;
            spaceFactor = space == true ? 1 : 0;
        }

        var score = examQuestion.Points * (weights.Test * testRatio + weights.Time * timeFactor + weights.Space * spaceFactor) / 100m;
        return new GradeResult(decimal.Round(score, 2, MidpointRounding.AwayFromZero), provisional);
    }
}
