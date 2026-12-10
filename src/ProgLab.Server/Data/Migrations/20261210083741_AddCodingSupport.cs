using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ProgLab.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCodingSupport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "max_code_runs",
                table: "exams",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "code_text",
                table: "answers",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "benchmark_inputs",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    question_id = table.Column<int>(type: "integer", nullable: false),
                    n = table.Column<int>(type: "integer", nullable: false),
                    seed = table.Column<int>(type: "integer", nullable: false),
                    input_data = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_benchmark_inputs", x => x.id);
                    table.ForeignKey(
                        name: "fk_benchmark_inputs_questions_question_id",
                        column: x => x.question_id,
                        principalTable: "questions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "code_runs",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    answer_id = table.Column<long>(type: "bigint", nullable: false),
                    kind = table.Column<short>(type: "smallint", nullable: false),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    code_snapshot = table.Column<string>(type: "text", nullable: false),
                    code_hash = table.Column<string>(type: "character(64)", nullable: false),
                    scan_rejected = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    compiled_ok = table.Column<bool>(type: "boolean", nullable: true),
                    compiler_output = table.Column<string>(type: "text", nullable: true),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_code_runs", x => x.id);
                    table.ForeignKey(
                        name: "fk_code_runs_answers_answer_id",
                        column: x => x.answer_id,
                        principalTable: "answers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "coding_specs",
                columns: table => new
                {
                    question_id = table.Column<int>(type: "integer", nullable: false),
                    starter_code = table.Column<string>(type: "text", nullable: true),
                    input_format = table.Column<string>(type: "jsonb", nullable: false),
                    expected_time_complexity = table.Column<short>(type: "smallint", nullable: false),
                    expected_space_complexity = table.Column<short>(type: "smallint", nullable: false),
                    time_limit_ms = table.Column<int>(type: "integer", nullable: false, defaultValue: 2000),
                    memory_limit_kb = table.Column<int>(type: "integer", nullable: false, defaultValue: 262144),
                    test_weight_pct = table.Column<short>(type: "smallint", nullable: true),
                    time_complexity_weight_pct = table.Column<short>(type: "smallint", nullable: true),
                    space_complexity_weight_pct = table.Column<short>(type: "smallint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_coding_specs", x => x.question_id);
                    table.CheckConstraint("ck_coding_specs_limits", "time_limit_ms > 0 AND memory_limit_kb > 0");
                    table.CheckConstraint("ck_coding_specs_weights", "(test_weight_pct IS NULL AND time_complexity_weight_pct IS NULL AND space_complexity_weight_pct IS NULL) OR (test_weight_pct IS NOT NULL AND time_complexity_weight_pct IS NOT NULL AND space_complexity_weight_pct IS NOT NULL AND test_weight_pct >= 0 AND time_complexity_weight_pct >= 0 AND space_complexity_weight_pct >= 0 AND test_weight_pct + time_complexity_weight_pct + space_complexity_weight_pct = 100)");
                    table.ForeignKey(
                        name: "fk_coding_specs_questions_question_id",
                        column: x => x.question_id,
                        principalTable: "questions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "test_cases",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    question_id = table.Column<int>(type: "integer", nullable: false),
                    order_no = table.Column<short>(type: "smallint", nullable: false),
                    input_data = table.Column<string>(type: "text", nullable: false),
                    expected_output = table.Column<string>(type: "text", nullable: false),
                    is_hidden = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    weight = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false, defaultValue: 1m)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_test_cases", x => x.id);
                    table.CheckConstraint("ck_test_cases_weight", "weight > 0");
                    table.ForeignKey(
                        name: "fk_test_cases_questions_question_id",
                        column: x => x.question_id,
                        principalTable: "questions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "compile_diagnostics",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    code_run_id = table.Column<long>(type: "bigint", nullable: false),
                    line = table.Column<int>(type: "integer", nullable: true),
                    col = table.Column<int>(type: "integer", nullable: true),
                    severity = table.Column<short>(type: "smallint", nullable: false),
                    message = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_compile_diagnostics", x => x.id);
                    table.ForeignKey(
                        name: "fk_compile_diagnostics_code_runs_code_run_id",
                        column: x => x.code_run_id,
                        principalTable: "code_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "complexity_measurements",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    code_run_id = table.Column<long>(type: "bigint", nullable: false),
                    benchmark_input_id = table.Column<int>(type: "integer", nullable: false),
                    n = table.Column<int>(type: "integer", nullable: false),
                    repeat_no = table.Column<short>(type: "smallint", nullable: false),
                    exec_time_ms = table.Column<decimal>(type: "numeric(10,3)", precision: 10, scale: 3, nullable: true),
                    peak_memory_kb = table.Column<int>(type: "integer", nullable: true),
                    timed_out = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_complexity_measurements", x => x.id);
                    table.ForeignKey(
                        name: "fk_complexity_measurements_benchmark_inputs_benchmark_input_id",
                        column: x => x.benchmark_input_id,
                        principalTable: "benchmark_inputs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_complexity_measurements_code_runs_code_run_id",
                        column: x => x.code_run_id,
                        principalTable: "code_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "complexity_results",
                columns: table => new
                {
                    code_run_id = table.Column<long>(type: "bigint", nullable: false),
                    time_class = table.Column<short>(type: "smallint", nullable: true),
                    time_fit_r2 = table.Column<decimal>(type: "numeric(5,4)", precision: 5, scale: 4, nullable: true),
                    time_status = table.Column<short>(type: "smallint", nullable: false),
                    time_matches = table.Column<bool>(type: "boolean", nullable: true),
                    space_class = table.Column<short>(type: "smallint", nullable: true),
                    space_fit_r2 = table.Column<decimal>(type: "numeric(5,4)", precision: 5, scale: 4, nullable: true),
                    space_status = table.Column<short>(type: "smallint", nullable: false),
                    space_matches = table.Column<bool>(type: "boolean", nullable: true),
                    instructor_time_decision = table.Column<bool>(type: "boolean", nullable: true),
                    instructor_space_decision = table.Column<bool>(type: "boolean", nullable: true),
                    decided_by = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_complexity_results", x => x.code_run_id);
                    table.ForeignKey(
                        name: "fk_complexity_results_code_runs_code_run_id",
                        column: x => x.code_run_id,
                        principalTable: "code_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_complexity_results_users_decided_by",
                        column: x => x.decided_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "test_results",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    code_run_id = table.Column<long>(type: "bigint", nullable: false),
                    test_case_id = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    exec_time_ms = table.Column<decimal>(type: "numeric(10,3)", precision: 10, scale: 3, nullable: true),
                    peak_memory_kb = table.Column<int>(type: "integer", nullable: true),
                    actual_output = table.Column<string>(type: "character varying(4096)", maxLength: 4096, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_test_results", x => x.id);
                    table.ForeignKey(
                        name: "fk_test_results_code_runs_code_run_id",
                        column: x => x.code_run_id,
                        principalTable: "code_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_test_results_test_cases_test_case_id",
                        column: x => x.test_case_id,
                        principalTable: "test_cases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_exams_max_code_runs",
                table: "exams",
                sql: "max_code_runs IS NULL OR max_code_runs > 0");

            migrationBuilder.CreateIndex(
                name: "ix_benchmark_inputs_question_id_n_seed",
                table: "benchmark_inputs",
                columns: new[] { "question_id", "n", "seed" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_code_runs_answer_id_kind",
                table: "code_runs",
                columns: new[] { "answer_id", "kind" });

            migrationBuilder.CreateIndex(
                name: "ix_code_runs_code_hash",
                table: "code_runs",
                column: "code_hash");

            migrationBuilder.CreateIndex(
                name: "ix_code_runs_status",
                table: "code_runs",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_compile_diagnostics_code_run_id",
                table: "compile_diagnostics",
                column: "code_run_id");

            migrationBuilder.CreateIndex(
                name: "ix_complexity_measurements_benchmark_input_id",
                table: "complexity_measurements",
                column: "benchmark_input_id");

            migrationBuilder.CreateIndex(
                name: "ix_complexity_measurements_code_run_id_n",
                table: "complexity_measurements",
                columns: new[] { "code_run_id", "n" });

            migrationBuilder.CreateIndex(
                name: "ix_complexity_results_decided_by",
                table: "complexity_results",
                column: "decided_by");

            migrationBuilder.CreateIndex(
                name: "ix_test_cases_question_id_order_no",
                table: "test_cases",
                columns: new[] { "question_id", "order_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_test_results_code_run_id_test_case_id",
                table: "test_results",
                columns: new[] { "code_run_id", "test_case_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_test_results_test_case_id",
                table: "test_results",
                column: "test_case_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "coding_specs");

            migrationBuilder.DropTable(
                name: "compile_diagnostics");

            migrationBuilder.DropTable(
                name: "complexity_measurements");

            migrationBuilder.DropTable(
                name: "complexity_results");

            migrationBuilder.DropTable(
                name: "test_results");

            migrationBuilder.DropTable(
                name: "benchmark_inputs");

            migrationBuilder.DropTable(
                name: "code_runs");

            migrationBuilder.DropTable(
                name: "test_cases");

            migrationBuilder.DropCheckConstraint(
                name: "ck_exams_max_code_runs",
                table: "exams");

            migrationBuilder.DropColumn(
                name: "max_code_runs",
                table: "exams");

            migrationBuilder.DropColumn(
                name: "code_text",
                table: "answers");
        }
    }
}
