using Microsoft.EntityFrameworkCore;
using ProgLab.Server.Data;
using ProgLab.Server.Data.Entities;
using ProgLab.Server.Errors;
using ProgLab.Server.Grading;
using ProgLab.Shared;
using ProgLab.Shared.Dtos;
using ProgLab.Shared.Enums;

namespace ProgLab.Server.Services;

/// <summary>Eğitmenin sonuç ekranları. Şubede olup katılmayan öğrenci de listede yer alır.</summary>
public sealed class ResultService(AppDbContext db, CodingGrader codingGrader)
{
    public async Task<ExamResultsDto> GetResultsAsync(int examId, CancellationToken ct)
    {
        var exam = await db.Exams.AsNoTracking().SingleOrDefaultAsync(e => e.Id == examId && e.Status != ExamStatus.Draft, ct)
            ?? throw new ApiException(StatusCodes.Status404NotFound, ErrorCodes.ExamNotFound, "Sınav bulunamadı.");

        var points = await db.ExamQuestions.AsNoTracking().Where(q => q.ExamId == examId).Select(q => q.Points).ToListAsync(ct);

        var submissions = await db.Submissions.AsNoTracking()
            .Where(s => s.ExamId == examId)
            .Select(s => new
            {
                s.Id,
                s.StudentId,
                s.Status,
                s.SubmittedAt,
                s.TotalScore,
                Correct = s.Answers.Count(a => a.Score != null && a.Score == a.ExamQuestion!.Points),
                Provisional = s.Answers.Any(a => a.IsProvisional)
            })
            .ToDictionaryAsync(s => s.StudentId, ct);

        // Sonradan şubeden çıkarılan öğrencinin gönderimi de görünür.
        var studentIds = submissions.Keys.ToList();
        var students = await db.Users.AsNoTracking()
            .Where(u => studentIds.Contains(u.Id) || db.ClassMembers.Any(m => m.ClassId == exam.ClassId && m.StudentId == u.Id))
            .OrderBy(u => u.Username)
            .Select(u => new { u.Id, u.Username, u.FullName })
            .ToListAsync(ct);

        var rows = students.Select(u =>
        {
            var submission = submissions.GetValueOrDefault(u.Id);
            var isDone = submission is not null && submission.Status != SubmissionStatus.InProgress;
            return new ExamResultRowDto(
                u.Id,
                u.Username,
                u.FullName,
                submission?.Id,
                submission?.Status,
                isDone ? submission!.SubmittedAt : null,
                isDone ? submission!.Correct : null,
                isDone ? submission!.TotalScore : null,
                isDone && submission!.Provisional);
        }).ToList();

        return new ExamResultsDto(exam.Id, exam.Title, exam.Status, points.Count, points.Sum(), rows);
    }

    public async Task<SubmissionDetailDto> GetSubmissionAsync(long submissionId, CancellationToken ct)
    {
        var submission = await db.Submissions.AsNoTracking()
            .Include(s => s.Student)
            .Include(s => s.Exam)
            .Include(s => s.Answers)
            .AsSplitQuery()
            .SingleOrDefaultAsync(s => s.Id == submissionId, ct)
            ?? throw new ApiException(StatusCodes.Status404NotFound, ErrorCodes.SubmissionNotFound, "Gönderim bulunamadı.");

        // Sınav kilitli soru sürümüne bağlıdır: gösterilen metin ve anahtar puanlananla aynıdır.
        var questions = await db.ExamQuestions.AsNoTracking()
            .Where(q => q.ExamId == submission.ExamId)
            .OrderBy(q => q.OrderNo)
            .Include(q => q.Question).ThenInclude(q => q!.Options)
            .Include(q => q.Question).ThenInclude(q => q!.AnswerKeys)
            .Include(q => q.Question).ThenInclude(q => q!.TestCases)
            .Include(q => q.Question).ThenInclude(q => q!.CodingSpec)
            .AsSplitQuery()
            .ToListAsync(ct);

        var officialRuns = await LatestOfficialRunsAsync(submission.Answers.Select(a => a.Id).ToList(), ct);

        var items = questions.Select(q =>
        {
            var answer = submission.Answers.SingleOrDefault(a => a.ExamQuestionId == q.Id);
            var question = q.Question!;
            var isClassic = question.Type == QuestionType.Classic;

            // [F6] Kod sorusu: cevap kodun kendisi; "doğru cevap" yerine değerlendirme ölçütleri gösterilir.
            if (question.Type == QuestionType.Coding)
            {
                var run = answer is null ? null : officialRuns.GetValueOrDefault(answer.Id);
                return new QuestionResultDto(q.Id, q.OrderNo, question.Type, question.Text, q.Points, answer?.Id, answer?.CodeText,
                    CodingCriteria(question), answer?.Score, answer?.GradedBy, answer?.GradedNote, false,
                    answer?.IsProvisional ?? false, CodingResult(question, run));
            }

            string? OptionLabel(int? id) => question.Options.FirstOrDefault(o => o.Id == id) is { } option
                ? $"{(char)('A' + option.OrderNo - 1)}) {option.Text}"
                : null;

            return new QuestionResultDto(
                q.Id,
                q.OrderNo,
                question.Type,
                question.Text,
                q.Points,
                answer?.Id,
                isClassic ? answer?.TextAnswer : OptionLabel(answer?.SelectedOptionId),
                isClassic
                    ? string.Join(" / ", question.AnswerKeys.Select(k => k.AcceptedText))
                    : OptionLabel(question.Options.Single(o => o.IsCorrect).Id)!,
                answer?.Score,
                answer?.GradedBy,
                answer?.GradedNote,
                isClassic && answer is not null && submission.Status != SubmissionStatus.InProgress);
        }).ToList();

        return new SubmissionDetailDto(
            submission.Id,
            submission.ExamId,
            submission.Exam!.Title,
            submission.Student!.Username,
            submission.Student.FullName,
            submission.Status,
            submission.Status == SubmissionStatus.InProgress ? null : submission.SubmittedAt,
            submission.Status == SubmissionStatus.InProgress ? null : submission.TotalScore,
            questions.Sum(q => q.Points),
            items,
            submission.Status != SubmissionStatus.InProgress && submission.Answers.Any(a => a.IsProvisional));
    }

    private async Task<Dictionary<long, CodeRun>> LatestOfficialRunsAsync(List<long> answerIds, CancellationToken ct)
    {
        if (answerIds.Count == 0) return [];
        var latestIds = await db.CodeRuns
            .Where(r => answerIds.Contains(r.AnswerId) && r.Kind == RunKind.Official)
            .GroupBy(r => r.AnswerId)
            .Select(g => g.Max(r => r.Id))
            .ToListAsync(ct);
        return await db.CodeRuns.AsNoTracking()
            .Where(r => latestIds.Contains(r.Id))
            .Include(r => r.TestResults)
            .Include(r => r.ComplexityResult)
            .AsSplitQuery()
            .ToDictionaryAsync(r => r.AnswerId, ct);
    }

    private static string CodingCriteria(Question question)
    {
        var spec = question.CodingSpec;
        var hidden = question.TestCases.Count(t => t.IsHidden);
        var expected = spec is null ? "" : $"; beklenen karmaşıklık: zaman {spec.ExpectedTimeComplexity.ToBigO()}, bellek {spec.ExpectedSpaceComplexity.ToBigO()}";
        return $"{question.TestCases.Count} test case ({hidden} gizli){expected}";
    }

    private CodingResultDto CodingResult(Question question, CodeRun? run)
    {
        var weights = codingGrader.WeightsFor(question.CodingSpec);
        var passed = run?.TestResults.Where(t => t.Status == TestStatus.Ok).Select(t => t.TestCaseId).ToHashSet() ?? [];
        var c = run?.ComplexityResult;
        var complexity = c is null
            ? null
            : new ComplexityResultDto(c.TimeStatus, c.TimeClass, c.TimeFitR2, c.TimeMatches, c.SpaceStatus, c.SpaceClass, c.SpaceFitR2,
                c.SpaceMatches, question.CodingSpec?.ExpectedTimeComplexity, question.CodingSpec?.ExpectedSpaceComplexity,
                c.InstructorTimeDecision, c.InstructorSpaceDecision, []);
        return new CodingResultDto(run?.Id, run?.Status, run?.CompiledOk, run?.ScanRejected ?? false,
            question.TestCases.Where(t => passed.Contains(t.Id)).Sum(t => t.Weight), question.TestCases.Sum(t => t.Weight),
            weights.Test, weights.Time, weights.Space, complexity);
    }
}
