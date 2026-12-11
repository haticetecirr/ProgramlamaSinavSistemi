using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProgLab.Server.Data;
using ProgLab.Server.Data.Entities;
using ProgLab.Server.Errors;
using ProgLab.Server.Grading;
using ProgLab.Shared;
using ProgLab.Shared.Dtos;
using ProgLab.Shared.Enums;

namespace ProgLab.Server.Services;

/// <summary>
/// [F7] Tasarım Bölüm 17: kod değerlendirme raporu ve sınıf istatistikleri. Raporlar yalnızca teslim edilmiş
/// gönderimleri (Submitted, AutoSubmitted) kapsar; sınıf istatistikleri v_exam_class_stats ve v_submission_summary
/// view'larından okunur, böylece rapordaki değerler veritabanı sorgusuyla birebir aynıdır.
/// </summary>
public sealed class ReportService(AppDbContext db, CodingGrader codingGrader)
{
    private static readonly SubmissionStatus[] Finished = [SubmissionStatus.Submitted, SubmissionStatus.AutoSubmitted];

    public async Task<ComplexityReportDto> GetComplexityReportAsync(int examId, CancellationToken ct)
    {
        var exam = await ExamAsync(examId, ct);
        var questions = await CodingQuestionsAsync(examId, ct);
        var submissions = await FinishedSubmissionsAsync(examId, ct);

        var answers = submissions.SelectMany(s => s.Answers).Where(a => questions.Any(q => q.Id == a.ExamQuestionId)).ToList();
        var answerIds = answers.Select(a => a.Id).ToList();
        var runs = await LatestOfficialRunsAsync(answerIds, ct);

        var history = await db.CodeRuns.AsNoTracking()
            .Where(r => answerIds.Contains(r.AnswerId))
            .GroupBy(r => r.AnswerId)
            .Select(g => new
            {
                AnswerId = g.Key,
                Trials = g.Count(r => r.Kind == RunKind.Trial),
                FirstCompiled = g.Where(r => r.CompiledOk == true).Min(r => (DateTimeOffset?)r.FinishedAt)
            })
            .ToDictionaryAsync(x => x.AnswerId, ct);

        var rows = new List<CodingReportRowDto>();
        foreach (var submission in submissions)
        {
            foreach (var question in questions)
            {
                var answer = submission.Answers.SingleOrDefault(a => a.ExamQuestionId == question.Id);
                var run = answer is null ? null : runs.GetValueOrDefault(answer.Id);
                var trial = answer is null ? null : history.GetValueOrDefault(answer.Id);
                rows.Add(Row(submission, question, answer, run, trial?.Trials ?? 0, trial?.FirstCompiled));
            }
        }

        var questionDtos = questions.Select(q =>
        {
            var weights = codingGrader.WeightsFor(q.Question!.CodingSpec);
            var spec = q.Question.CodingSpec!;
            return new CodingReportQuestionDto(q.Id, q.OrderNo, q.Question.Title, q.Points, spec.ExpectedTimeComplexity,
                spec.ExpectedSpaceComplexity, weights.Test, weights.Time, weights.Space);
        }).ToList();

        return new ComplexityReportDto(exam.Id, exam.Title, questionDtos,
            rows.OrderBy(r => r.Username, StringComparer.Ordinal).ThenBy(r => r.OrderNo).ToList());
    }

    public async Task<ClassReportDto> GetClassReportAsync(int examId, CancellationToken ct)
    {
        var exam = await ExamAsync(examId, ct);
        var className = await db.Classes.Where(c => c.Id == exam.ClassId).Select(c => c.Name).SingleAsync(ct);

        var stats = await db.Database.SqlQuery<ClassStatsRow>($"""
            SELECT member_count AS member_count, participant_count AS participant_count,
                   avg_score AS avg_score, median_score AS median_score, max_score AS max_score, min_score AS min_score,
                   avg_test_pass_ratio AS avg_test_pass_ratio,
                   time_complexity_match_rate AS time_match_rate, space_complexity_match_rate AS space_match_rate,
                   time_undetermined_count AS time_undetermined_count, space_undetermined_count AS space_undetermined_count,
                   question_success_rates::text AS question_success_rates
            FROM v_exam_class_stats WHERE exam_id = {examId}
            """).SingleAsync(ct);

        var summaries = await db.Database.SqlQuery<SubmissionSummaryRow>($"""
            SELECT v.submission_id AS submission_id, v.student_id AS student_id, v.status AS status,
                   v.total_score AS total_score, v.correct_count AS correct_count, v.test_pass_ratio AS test_pass_ratio,
                   v.avg_exec_time_ms AS avg_exec_time_ms, v.peak_memory_kb AS peak_memory_kb,
                   v.time_complexity_match_ratio AS time_match_ratio, v.space_complexity_match_ratio AS space_match_ratio,
                   u.username AS username, u.full_name AS full_name,
                   EXISTS (SELECT 1 FROM answers a WHERE a.submission_id = v.submission_id AND a.is_provisional) AS is_provisional
            FROM v_submission_summary v
            JOIN users u ON u.id = v.student_id
            WHERE v.exam_id = {examId} AND v.status IN (2, 3)
            """).ToListAsync(ct);

        var rates = JsonSerializer.Deserialize<Dictionary<string, decimal?>>(stats.QuestionSuccessRates) ?? [];

        var examQuestions = await db.ExamQuestions.AsNoTracking()
            .Where(q => q.ExamId == examId)
            .OrderBy(q => q.OrderNo)
            .Include(q => q.Question)
            .ToListAsync(ct);

        // Kod sorularında resmi değerlendirmelerin ortalama süresi, tepe belleği ve karmaşıklık dağılımı.
        var finishedAnswers = await db.Answers.AsNoTracking()
            .Where(a => a.Submission!.ExamId == examId && Finished.Contains(a.Submission.Status))
            .Select(a => new { a.Id, a.ExamQuestionId })
            .ToListAsync(ct);
        var runs = await LatestOfficialRunsAsync(finishedAnswers.Select(a => a.Id).ToList(), ct);
        var runsByQuestion = finishedAnswers
            .Where(a => runs.ContainsKey(a.Id))
            .GroupBy(a => a.ExamQuestionId)
            .ToDictionary(g => g.Key, g => g.Select(a => runs[a.Id]).ToList());

        var questionStats = examQuestions.Select(q =>
        {
            var questionRuns = runsByQuestion.GetValueOrDefault(q.Id) ?? [];
            var times = questionRuns.SelectMany(r => r.TestResults).Where(t => t.ExecTimeMs is not null).Select(t => t.ExecTimeMs!.Value).ToList();
            var memory = questionRuns.SelectMany(r => r.TestResults).Where(t => t.PeakMemoryKb is not null).Select(t => t.PeakMemoryKb!.Value).ToList();
            return new ClassQuestionStatDto(q.Id, q.OrderNo, q.Question!.Type, q.Question.Title, q.Points,
                rates.GetValueOrDefault(q.Id.ToString()),
                times.Count == 0 ? null : decimal.Round(times.Average(), 3),
                memory.Count == 0 ? null : memory.Max());
        }).ToList();

        var distribution = new List<ComplexityDistributionDto>();
        foreach (var q in examQuestions.Where(q => q.Question!.Type == QuestionType.Coding))
        {
            var results = (runsByQuestion.GetValueOrDefault(q.Id) ?? []).Select(r => r.ComplexityResult).OfType<ComplexityResult>().ToList();
            distribution.AddRange(results
                .GroupBy(c => c.TimeStatus == ComplexityStatus.Estimated ? c.TimeClass : null)
                .Select(g => new ComplexityDistributionDto(q.Id, q.OrderNo, true, g.Key, g.Count())));
            distribution.AddRange(results
                .GroupBy(c => c.SpaceStatus == ComplexityStatus.Estimated ? c.SpaceClass : null)
                .Select(g => new ComplexityDistributionDto(q.Id, q.OrderNo, false, g.Key, g.Count())));
        }

        var students = summaries
            .OrderBy(s => s.Username, StringComparer.Ordinal)
            .Select(s => new ClassStudentStatDto(s.StudentId, s.Username, s.FullName, s.SubmissionId, (SubmissionStatus)s.Status,
                s.TotalScore, (int)s.CorrectCount, s.TestPassRatio, s.AvgExecTimeMs, s.PeakMemoryKb, s.TimeMatchRatio,
                s.SpaceMatchRatio, s.IsProvisional))
            .ToList();

        return new ClassReportDto(exam.Id, exam.Title, className, examQuestions.Sum(q => q.Points),
            (int)stats.MemberCount, (int)stats.ParticipantCount, stats.AvgScore, stats.MedianScore, stats.MaxScore, stats.MinScore,
            stats.AvgTestPassRatio, stats.TimeMatchRate, stats.SpaceMatchRate,
            (int)stats.TimeUndeterminedCount, (int)stats.SpaceUndeterminedCount,
            questionStats, students,
            distribution.OrderBy(d => d.OrderNo).ThenByDescending(d => d.IsTime).ThenBy(d => d.Class is null).ThenBy(d => d.Class).ToList());
    }

    private CodingReportRowDto Row(Submission submission, ExamQuestion question, Answer? answer, CodeRun? run, int trials, DateTimeOffset? firstCompiled)
    {
        var tests = question.Question!.TestCases.OrderBy(t => t.OrderNo).ToList();
        var totalWeight = tests.Sum(t => t.Weight);
        var results = run?.TestResults.ToDictionary(t => t.TestCaseId) ?? [];
        var reportTests = tests
            .Where(t => results.ContainsKey(t.Id))
            .Select(t => new ReportTestDto(t.OrderNo, t.IsHidden, t.Weight, results[t.Id].Status, results[t.Id].ExecTimeMs, results[t.Id].PeakMemoryKb))
            .ToList();
        var passedWeight = tests.Where(t => results.TryGetValue(t.Id, out var r) && r.Status == TestStatus.Ok).Sum(t => t.Weight);

        var c = run?.ComplexityResult;
        var timeOk = CodingGrader.Effective(c?.InstructorTimeDecision, c?.TimeMatches);
        var spaceOk = CodingGrader.Effective(c?.InstructorSpaceDecision, c?.SpaceMatches);

        // Puan payları CodingGrader formülüyle aynı; derlenmeyen veya bitmemiş çalıştırmada paylar 0.
        var weights = codingGrader.WeightsFor(question.Question.CodingSpec);
        var graded = run is { Status: RunStatus.Done, CompiledOk: true } && totalWeight > 0;
        var testPart = graded ? Round(question.Points * weights.Test * passedWeight / totalWeight / 100m) : 0m;
        var timePart = graded && passedWeight > 0 && timeOk == true ? Round(question.Points * weights.Time / 100m) : 0m;
        var spacePart = graded && passedWeight > 0 && spaceOk == true ? Round(question.Points * weights.Space / 100m) : 0m;

        var diagnostics = run?.Diagnostics ?? [];
        return new CodingReportRowDto(
            submission.Id, submission.StudentId, submission.Student!.Username, submission.Student.FullName,
            question.Id, question.OrderNo,
            run?.Id, run?.Status, run?.CompiledOk, run?.ScanRejected ?? false,
            diagnostics.Count(d => d.Severity == DiagnosticSeverity.Error),
            diagnostics.Count(d => d.Severity == DiagnosticSeverity.Warning),
            diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).OrderBy(d => d.Id).Select(d => d.Line is { } line ? $"{line}: {d.Message}" : d.Message).FirstOrDefault(),
            passedWeight, totalWeight, reportTests,
            c?.TimeStatus, c?.TimeClass, c?.TimeFitR2, timeOk,
            c?.SpaceStatus, c?.SpaceClass, c?.SpaceFitR2, spaceOk,
            testPart, timePart, spacePart,
            answer?.Score, answer?.IsProvisional ?? false,
            trials, firstCompiled);
    }

    private static decimal Round(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);

    private async Task<Exam> ExamAsync(int examId, CancellationToken ct) =>
        await db.Exams.AsNoTracking().SingleOrDefaultAsync(e => e.Id == examId && e.Status != ExamStatus.Draft, ct)
        ?? throw new ApiException(StatusCodes.Status404NotFound, ErrorCodes.ExamNotFound, "Sınav bulunamadı.");

    private Task<List<ExamQuestion>> CodingQuestionsAsync(int examId, CancellationToken ct) =>
        db.ExamQuestions.AsNoTracking()
            .Where(q => q.ExamId == examId && q.Question!.Type == QuestionType.Coding)
            .OrderBy(q => q.OrderNo)
            .Include(q => q.Question).ThenInclude(q => q!.TestCases)
            .Include(q => q.Question).ThenInclude(q => q!.CodingSpec)
            .AsSplitQuery()
            .ToListAsync(ct);

    private Task<List<Submission>> FinishedSubmissionsAsync(int examId, CancellationToken ct) =>
        db.Submissions.AsNoTracking()
            .Where(s => s.ExamId == examId && Finished.Contains(s.Status))
            .Include(s => s.Student)
            .Include(s => s.Answers)
            .AsSplitQuery()
            .ToListAsync(ct);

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
            .Include(r => r.Diagnostics)
            .Include(r => r.ComplexityResult)
            .AsSplitQuery()
            .ToDictionaryAsync(r => r.AnswerId, ct);
    }

    private sealed class ClassStatsRow
    {
        public long MemberCount { get; set; }
        public long ParticipantCount { get; set; }
        public decimal? AvgScore { get; set; }
        public decimal? MedianScore { get; set; }
        public decimal? MaxScore { get; set; }
        public decimal? MinScore { get; set; }
        public decimal? AvgTestPassRatio { get; set; }
        public decimal? TimeMatchRate { get; set; }
        public decimal? SpaceMatchRate { get; set; }
        public long TimeUndeterminedCount { get; set; }
        public long SpaceUndeterminedCount { get; set; }
        public string QuestionSuccessRates { get; set; } = "{}";
    }

    private sealed class SubmissionSummaryRow
    {
        public long SubmissionId { get; set; }
        public int StudentId { get; set; }
        public short Status { get; set; }
        public decimal? TotalScore { get; set; }
        public long CorrectCount { get; set; }
        public decimal? TestPassRatio { get; set; }
        public decimal? AvgExecTimeMs { get; set; }
        public int? PeakMemoryKb { get; set; }
        public decimal? TimeMatchRatio { get; set; }
        public decimal? SpaceMatchRatio { get; set; }
        public string Username { get; set; } = "";
        public string FullName { get; set; } = "";
        public bool IsProvisional { get; set; }
    }
}
