using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProgLab.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddReportViews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Rapor view'ları (Tasarım Bölüm 14.5). EF modeli view'ları bilmez; SQL migration içinde sabittir.
            // Bu view'ların kullandığı bir kolon ileride değişirse view önce silinip yeniden oluşturulmalıdır.
            migrationBuilder.Sql(@"-- Öğrenci bazında özet: her gönderim için bir satır.
-- Kod sorularında yalnızca her cevabın son başarılı resmi değerlendirmesi (kind = 2 Official, status = 3 Done) sayılır.
CREATE VIEW v_submission_summary AS
WITH official_runs AS (
    SELECT DISTINCT ON (r.answer_id) r.answer_id, r.id AS code_run_id
    FROM code_runs r
    WHERE r.kind = 2 AND r.status = 3
    ORDER BY r.answer_id, r.id DESC
),
run_tests AS (
    SELECT o.answer_id,
           COALESCE(sum(tc.weight) FILTER (WHERE tr.status = 1), 0) AS passed_weight,
           sum(tc.weight) AS total_weight,
           avg(tr.exec_time_ms) AS avg_exec_time_ms,
           max(tr.peak_memory_kb) AS peak_memory_kb
    FROM official_runs o
    JOIN test_results tr ON tr.code_run_id = o.code_run_id
    JOIN test_cases tc ON tc.id = tr.test_case_id
    GROUP BY o.answer_id
),
run_complexity AS (
    -- ""Belirlenemedi"" durumunda eğitmen kararı ölçümün yerine geçer.
    SELECT o.answer_id,
           COALESCE(c.instructor_time_decision, c.time_matches) AS time_ok,
           COALESCE(c.instructor_space_decision, c.space_matches) AS space_ok
    FROM official_runs o
    JOIN complexity_results c ON c.code_run_id = o.code_run_id
)
SELECT s.id AS submission_id,
       s.exam_id,
       s.student_id,
       s.status,
       s.total_score,
       count(a.id) FILTER (WHERE a.score = eq.points) AS correct_count,
       round(sum(rt.passed_weight) / NULLIF(sum(rt.total_weight), 0), 4) AS test_pass_ratio,
       round(avg(rt.avg_exec_time_ms), 3) AS avg_exec_time_ms,
       max(rt.peak_memory_kb) AS peak_memory_kb,
       round(avg(CASE WHEN rc.time_ok THEN 1.0 WHEN NOT rc.time_ok THEN 0.0 END), 4) AS time_complexity_match_ratio,
       round(avg(CASE WHEN rc.space_ok THEN 1.0 WHEN NOT rc.space_ok THEN 0.0 END), 4) AS space_complexity_match_ratio
FROM submissions s
LEFT JOIN answers a ON a.submission_id = s.id
LEFT JOIN exam_questions eq ON eq.id = a.exam_question_id
LEFT JOIN run_tests rt ON rt.answer_id = a.id
LEFT JOIN run_complexity rc ON rc.answer_id = a.id
GROUP BY s.id, s.exam_id, s.student_id, s.status, s.total_score;

-- Sınıf bazında istatistik: her sınav için bir satır. Yalnızca teslim edilmiş gönderimler (status 2, 3) sayılır.
CREATE VIEW v_exam_class_stats AS
WITH finished AS (
    SELECT * FROM v_submission_summary WHERE status IN (2, 3)
),
official_runs AS (
    SELECT DISTINCT ON (r.answer_id) r.answer_id, r.id AS code_run_id
    FROM code_runs r
    WHERE r.kind = 2 AND r.status = 3
    ORDER BY r.answer_id, r.id DESC
),
complexity AS (
    SELECT f.exam_id,
           avg(CASE WHEN COALESCE(c.instructor_time_decision, c.time_matches) THEN 1.0
                    WHEN NOT COALESCE(c.instructor_time_decision, c.time_matches) THEN 0.0 END) AS time_ok_rate,
           avg(CASE WHEN COALESCE(c.instructor_space_decision, c.space_matches) THEN 1.0
                    WHEN NOT COALESCE(c.instructor_space_decision, c.space_matches) THEN 0.0 END) AS space_ok_rate,
           count(*) FILTER (WHERE c.time_status = 2) AS time_undetermined_count,
           count(*) FILTER (WHERE c.space_status = 2) AS space_undetermined_count
    FROM finished f
    JOIN answers a ON a.submission_id = f.submission_id
    JOIN official_runs o ON o.answer_id = a.id
    JOIN complexity_results c ON c.code_run_id = o.code_run_id
    GROUP BY f.exam_id
),
question_rates AS (
    -- Anahtar exam_questions.id, değer o soruyu tam puanla yapanların teslim edenlere oranı.
    SELECT eq.exam_id,
           jsonb_object_agg(eq.id::text, round(
               (SELECT count(*) FROM answers a JOIN finished f ON f.submission_id = a.submission_id
                WHERE a.exam_question_id = eq.id AND a.score = eq.points)::numeric
               / NULLIF((SELECT count(*) FROM finished f WHERE f.exam_id = eq.exam_id), 0), 4)) AS rates
    FROM exam_questions eq
    GROUP BY eq.exam_id
)
SELECT e.id AS exam_id,
       e.class_id,
       (SELECT count(*) FROM class_members m WHERE m.class_id = e.class_id) AS member_count,
       (SELECT count(*) FROM finished f WHERE f.exam_id = e.id) AS participant_count,
       (SELECT round(avg(f.total_score), 2) FROM finished f WHERE f.exam_id = e.id) AS avg_score,
       (SELECT round((percentile_cont(0.5) WITHIN GROUP (ORDER BY f.total_score))::numeric, 2)
        FROM finished f WHERE f.exam_id = e.id) AS median_score,
       (SELECT max(f.total_score) FROM finished f WHERE f.exam_id = e.id) AS max_score,
       (SELECT min(f.total_score) FROM finished f WHERE f.exam_id = e.id) AS min_score,
       (SELECT round(avg(f.test_pass_ratio), 4) FROM finished f WHERE f.exam_id = e.id) AS avg_test_pass_ratio,
       round(c.time_ok_rate, 4) AS time_complexity_match_rate,
       round(c.space_ok_rate, 4) AS space_complexity_match_rate,
       COALESCE(c.time_undetermined_count, 0) AS time_undetermined_count,
       COALESCE(c.space_undetermined_count, 0) AS space_undetermined_count,
       COALESCE(q.rates, '{}'::jsonb) AS question_success_rates
FROM exams e
LEFT JOIN complexity c ON c.exam_id = e.id
LEFT JOIN question_rates q ON q.exam_id = e.id;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW IF EXISTS v_exam_class_stats;");
            migrationBuilder.Sql("DROP VIEW IF EXISTS v_submission_summary;");
        }
    }
}
