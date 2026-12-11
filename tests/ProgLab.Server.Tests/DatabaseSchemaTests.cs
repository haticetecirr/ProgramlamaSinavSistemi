using Microsoft.EntityFrameworkCore;
using Npgsql;
using ProgLab.Server.Tests.Infrastructure;

namespace ProgLab.Server.Tests;

/// <summary>Migration'ın ürettiği gerçek şemayı dokümandaki "Tablolar" bölümüyle karşılaştırır.</summary>
public sealed class DatabaseSchemaTests(MigratedDatabaseFixture fixture) : IClassFixture<MigratedDatabaseFixture>
{
    private const string Ts = "timestamptz";

    // Biçim: kolon:tip, sonunda ? varsa NULL olabilir.
    private static readonly Dictionary<string, string[]> ExpectedTables = new()
    {
        ["users"] = ["id:int", "username:varchar(32)", "full_name:varchar(100)", "email:varchar(150)?", "role:smallint",
            "password_hash:varchar(100)?", "must_change_password:boolean", "is_active:boolean", $"verified_at:{Ts}?",
            "external_ref:varchar(50)?", $"created_at:{Ts}"],
        ["classes"] = ["id:int", "name:varchar(100)", "term:varchar(20)", "instructor_id:int", $"created_at:{Ts}"],
        ["class_members"] = ["class_id:int", "student_id:int", $"added_at:{Ts}"],
        ["categories"] = ["id:int", "name:varchar(100)", "parent_id:int?"],
        ["questions"] = ["id:int", "category_id:int", "type:smallint", "title:varchar(200)", "text:text",
            "default_points:numeric(6,2)", "version_no:int", "previous_version_id:int?", "is_current:boolean",
            "is_locked:boolean", "is_deleted:boolean", "created_by:int", $"created_at:{Ts}", $"updated_at:{Ts}"],
        ["question_options"] = ["id:int", "question_id:int", "order_no:smallint", "text:varchar(500)", "is_correct:boolean"],
        ["classic_answer_keys"] = ["id:int", "question_id:int", "accepted_text:varchar(500)", "normalized_text:varchar(500)"],
        ["exams"] = ["id:int", "title:varchar(200)", "description:text?", "kind:smallint", "class_id:int",
            "duration_minutes:int?", $"starts_at:{Ts}?", $"ends_at:{Ts}?", "status:smallint", $"published_at:{Ts}?",
            $"completed_at:{Ts}?", $"results_published_at:{Ts}?", "created_by:int", $"created_at:{Ts}", $"updated_at:{Ts}",
            "max_code_runs:int?"],
        ["exam_questions"] = ["id:int", "exam_id:int", "question_id:int", "order_no:smallint", "points:numeric(6,2)"],
        ["submissions"] = ["id:bigint", "exam_id:int", "student_id:int", "status:smallint", $"started_at:{Ts}",
            $"last_saved_at:{Ts}?", $"submitted_at:{Ts}?", "submit_count:int", "total_score:numeric(7,2)?",
            $"graded_at:{Ts}?", "client_ip:inet?"],
        ["answers"] = ["id:bigint", "submission_id:bigint", "exam_question_id:int", "selected_option_id:int?",
            "text_answer:varchar(2000)?", "score:numeric(6,2)?", "graded_by:smallint?", "graded_note:varchar(300)?", $"updated_at:{Ts}",
            "code_text:text?", "is_provisional:boolean"],
        ["activity_logs"] = ["id:bigint", $"occurred_at:{Ts}", "event_type:varchar(40)", "user_id:int?", "exam_id:int?",
            "submission_id:bigint?", "ip:inet?", "details:jsonb?"],

        // [FİNAL] Bölüm 14.2: kod soruları, çalıştırma ve karmaşıklık tabloları.
        ["coding_specs"] = ["question_id:int", "starter_code:text?", "input_format:jsonb", "expected_time_complexity:smallint",
            "expected_space_complexity:smallint", "time_limit_ms:int", "memory_limit_kb:int", "test_weight_pct:smallint?",
            "time_complexity_weight_pct:smallint?", "space_complexity_weight_pct:smallint?"],
        ["test_cases"] = ["id:int", "question_id:int", "order_no:smallint", "input_data:text", "expected_output:text",
            "is_hidden:boolean", "weight:numeric(5,2)"],
        ["benchmark_inputs"] = ["id:int", "question_id:int", "n:int", "seed:int", "input_data:text", $"created_at:{Ts}"],
        ["code_runs"] = ["id:bigint", "answer_id:bigint", "kind:smallint", "status:smallint", "code_snapshot:text",
            "code_hash:character", "scan_rejected:boolean", "compiled_ok:boolean?", "compiler_output:text?",
            $"requested_at:{Ts}", $"started_at:{Ts}?", $"finished_at:{Ts}?"],
        ["compile_diagnostics"] = ["id:bigint", "code_run_id:bigint", "line:int?", "col:int?", "severity:smallint", "message:text"],
        ["test_results"] = ["id:bigint", "code_run_id:bigint", "test_case_id:int", "status:smallint", "exec_time_ms:numeric(10,3)?",
            "peak_memory_kb:int?", "actual_output:varchar(4096)?"],
        ["complexity_measurements"] = ["id:bigint", "code_run_id:bigint", "benchmark_input_id:int", "n:int", "repeat_no:smallint",
            "exec_time_ms:numeric(10,3)?", "peak_memory_kb:int?", "timed_out:boolean"],
        ["complexity_results"] = ["code_run_id:bigint", "time_class:smallint?", "time_fit_r2:numeric(5,4)?", "time_status:smallint",
            "time_matches:boolean?", "space_class:smallint?", "space_fit_r2:numeric(5,4)?", "space_status:smallint",
            "space_matches:boolean?", "instructor_time_decision:boolean?", "instructor_space_decision:boolean?", "decided_by:int?"],
    };

    [Fact]
    public async Task Schema_HasExactlyTheMidtermAndFinalTables()
    {
        // Vizenin 12 tablosu aynen kalır, final 8 tablo ekler. View'lar ayrı testte denetlenir.
        var tables = await ReadStringsAsync(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = @schema AND table_type = 'BASE TABLE' AND table_name NOT LIKE '\\_\\_EF%'");

        Assert.Equal(ExpectedTables.Keys.Order(), tables.Order());
    }

    [Theory]
    [InlineData("users")]
    [InlineData("classes")]
    [InlineData("class_members")]
    [InlineData("categories")]
    [InlineData("questions")]
    [InlineData("question_options")]
    [InlineData("classic_answer_keys")]
    [InlineData("exams")]
    [InlineData("exam_questions")]
    [InlineData("submissions")]
    [InlineData("answers")]
    [InlineData("activity_logs")]
    [InlineData("coding_specs")]
    [InlineData("test_cases")]
    [InlineData("benchmark_inputs")]
    [InlineData("code_runs")]
    [InlineData("compile_diagnostics")]
    [InlineData("test_results")]
    [InlineData("complexity_measurements")]
    [InlineData("complexity_results")]
    public async Task Table_ColumnsMatchDesign(string table)
    {
        var columns = await ReadStringsAsync(
            """
            SELECT column_name || ':' ||
                   CASE data_type
                       WHEN 'integer' THEN 'int'
                       WHEN 'character varying' THEN 'varchar(' || character_maximum_length || ')'
                       WHEN 'numeric' THEN 'numeric(' || numeric_precision || ',' || numeric_scale || ')'
                       WHEN 'timestamp with time zone' THEN 'timestamptz'
                       ELSE data_type
                   END ||
                   CASE is_nullable WHEN 'YES' THEN '?' ELSE '' END
            FROM information_schema.columns
            WHERE table_schema = @schema AND table_name = @table
            """,
            ("table", table));

        Assert.Equal(ExpectedTables[table].Order(), columns.Order());
    }

    [Theory]
    [InlineData("users", "id")]
    [InlineData("classes", "id")]
    [InlineData("categories", "id")]
    [InlineData("questions", "id")]
    [InlineData("question_options", "id")]
    [InlineData("classic_answer_keys", "id")]
    [InlineData("exams", "id")]
    [InlineData("exam_questions", "id")]
    [InlineData("submissions", "id")]
    [InlineData("answers", "id")]
    [InlineData("activity_logs", "id")]
    [InlineData("test_cases", "id")]
    [InlineData("benchmark_inputs", "id")]
    [InlineData("code_runs", "id")]
    [InlineData("compile_diagnostics", "id")]
    [InlineData("test_results", "id")]
    [InlineData("complexity_measurements", "id")]
    public async Task PrimaryKey_IsGeneratedAlwaysAsIdentity(string table, string column)
    {
        var generation = await ReadStringsAsync(
            "SELECT identity_generation FROM information_schema.columns WHERE table_schema = @schema AND table_name = @table AND column_name = @column",
            ("table", table), ("column", column));

        Assert.Equal("ALWAYS", Assert.Single(generation));
    }

    [Theory]
    [InlineData("ix_users_username", "UNIQUE", "(username)")]
    [InlineData("ix_users_email_lower", "UNIQUE", "lower(")]
    [InlineData("ix_users_role", "", "(role)")]
    [InlineData("ix_classes_name_term", "UNIQUE", "(name, term)")]
    [InlineData("ix_class_members_student_id", "", "(student_id)")]
    [InlineData("ix_categories_parent_id_name", "UNIQUE", "NULLS NOT DISTINCT")]
    [InlineData("ix_questions_category_id_current", "", "WHERE")]
    [InlineData("ix_questions_type", "", "(type)")]
    [InlineData("ix_questions_previous_version_id", "UNIQUE", "(previous_version_id)")]
    [InlineData("ix_question_options_question_id_order_no", "UNIQUE", "(question_id, order_no)")]
    [InlineData("ix_question_options_single_correct", "UNIQUE", "WHERE is_correct")]
    [InlineData("ix_classic_answer_keys_question_id_normalized_text", "UNIQUE", "(question_id, normalized_text)")]
    [InlineData("ix_exams_class_id_status", "", "(class_id, status)")]
    [InlineData("ix_exams_status_ends_at", "", "(status, ends_at)")]
    [InlineData("ix_exam_questions_exam_id_question_id", "UNIQUE", "(exam_id, question_id)")]
    [InlineData("ix_exam_questions_exam_id_order_no", "UNIQUE", "(exam_id, order_no)")]
    [InlineData("ix_submissions_exam_id_student_id", "UNIQUE", "(exam_id, student_id)")]
    [InlineData("ix_submissions_exam_id_status", "", "(exam_id, status)")]
    [InlineData("ix_answers_submission_id_exam_question_id", "UNIQUE", "(submission_id, exam_question_id)")]
    [InlineData("ix_activity_logs_exam_id_occurred_at", "", "(exam_id, occurred_at)")]
    [InlineData("ix_activity_logs_user_id_occurred_at", "", "(user_id, occurred_at)")]
    [InlineData("ix_activity_logs_event_type", "", "(event_type)")]
    [InlineData("ix_test_cases_question_id_order_no", "UNIQUE", "(question_id, order_no)")]
    [InlineData("ix_benchmark_inputs_question_id_n_seed", "UNIQUE", "(question_id, n, seed)")]
    [InlineData("ix_code_runs_answer_id_kind", "", "(answer_id, kind)")]
    [InlineData("ix_code_runs_status", "", "(status)")]
    [InlineData("ix_code_runs_code_hash", "", "(code_hash)")]
    [InlineData("ix_test_results_code_run_id_test_case_id", "UNIQUE", "(code_run_id, test_case_id)")]
    [InlineData("ix_complexity_measurements_code_run_id_n", "", "(code_run_id, n)")]
    public async Task Index_ExistsAsDesigned(string name, string uniqueness, string definitionPart)
    {
        var definitions = await ReadStringsAsync(
            "SELECT indexdef FROM pg_indexes WHERE schemaname = @schema AND indexname = @name", ("name", name));

        var definition = Assert.Single(definitions);
        Assert.Contains(definitionPart, definition);
        Assert.Equal(uniqueness == "UNIQUE", definition.StartsWith("CREATE UNIQUE"));
    }

    [Theory]
    [InlineData("class_members", "class_id", "CASCADE")]
    [InlineData("class_members", "student_id", "RESTRICT")]
    [InlineData("question_options", "question_id", "CASCADE")]
    [InlineData("classic_answer_keys", "question_id", "CASCADE")]
    [InlineData("exam_questions", "exam_id", "CASCADE")]
    [InlineData("exam_questions", "question_id", "RESTRICT")]
    [InlineData("answers", "submission_id", "CASCADE")]
    [InlineData("answers", "exam_question_id", "RESTRICT")]
    [InlineData("exams", "class_id", "RESTRICT")]
    [InlineData("coding_specs", "question_id", "CASCADE")]
    [InlineData("test_cases", "question_id", "CASCADE")]
    [InlineData("benchmark_inputs", "question_id", "CASCADE")]
    [InlineData("code_runs", "answer_id", "CASCADE")]
    [InlineData("compile_diagnostics", "code_run_id", "CASCADE")]
    [InlineData("test_results", "code_run_id", "CASCADE")]
    [InlineData("test_results", "test_case_id", "RESTRICT")]
    [InlineData("complexity_measurements", "code_run_id", "CASCADE")]
    [InlineData("complexity_measurements", "benchmark_input_id", "RESTRICT")]
    [InlineData("complexity_results", "code_run_id", "CASCADE")]
    [InlineData("complexity_results", "decided_by", "RESTRICT")]
    public async Task ForeignKey_HasDesignedDeleteRule(string table, string column, string expectedRule)
    {
        var rules = await ReadStringsAsync(
            """
            SELECT rc.delete_rule
            FROM information_schema.referential_constraints rc
            JOIN information_schema.key_column_usage k
              ON k.constraint_name = rc.constraint_name AND k.constraint_schema = rc.constraint_schema
            WHERE rc.constraint_schema = @schema AND k.table_name = @table AND k.column_name = @column
            """,
            ("table", table), ("column", column));

        Assert.Equal(expectedRule, Assert.Single(rules));
    }

    [Theory]
    [InlineData("v_submission_summary", "submission_id", "exam_id", "student_id", "correct_count", "total_score", "test_pass_ratio",
        "avg_exec_time_ms", "peak_memory_kb", "time_complexity_match_ratio", "space_complexity_match_ratio")]
    [InlineData("v_exam_class_stats", "exam_id", "class_id", "member_count", "participant_count", "avg_score", "median_score",
        "max_score", "min_score", "question_success_rates", "time_complexity_match_rate", "space_complexity_match_rate")]
    public async Task ReportView_Exists_WithDesignedColumns(string view, params string[] requiredColumns)
    {
        var columns = await ReadStringsAsync(
            """
            SELECT c.column_name FROM information_schema.columns c
            JOIN information_schema.views v ON v.table_schema = c.table_schema AND v.table_name = c.table_name
            WHERE c.table_schema = @schema AND c.table_name = @view
            """,
            ("view", view));

        Assert.Empty(requiredColumns.Except(columns));
    }

    private async Task<List<string>> ReadStringsAsync(string sql, params (string Name, string Value)[] parameters)
    {
        await using var db = fixture.CreateDbContext();
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("schema", fixture.Schema);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        var values = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }
}
