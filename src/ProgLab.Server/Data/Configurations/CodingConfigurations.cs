using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProgLab.Server.Data.Entities;

namespace ProgLab.Server.Data.Configurations;

// [FİNAL] Tasarım Bölüm 14.2: kod sorusu, çalıştırma ve karmaşıklık tabloları.
// Silme kuralı vizedekiyle aynı: sahiplik ilişkileri CASCADE, diğer bağımlılıklar RESTRICT.

public sealed class CodingSpecConfiguration : IEntityTypeConfiguration<CodingSpec>
{
    public void Configure(EntityTypeBuilder<CodingSpec> b)
    {
        b.ToTable(t =>
        {
            // IS NOT NULL şart: NULL içeren karşılaştırma NULL döner ve CHECK onu geçirir.
            // Üç ağırlık ya hep boştur (sunucu varsayılanı) ya da hepsi doludur ve toplamları 100'dür.
            t.HasCheckConstraint("ck_coding_specs_weights",
                "(test_weight_pct IS NULL AND time_complexity_weight_pct IS NULL AND space_complexity_weight_pct IS NULL) OR " +
                "(test_weight_pct IS NOT NULL AND time_complexity_weight_pct IS NOT NULL AND space_complexity_weight_pct IS NOT NULL AND " +
                "test_weight_pct >= 0 AND time_complexity_weight_pct >= 0 AND space_complexity_weight_pct >= 0 AND " +
                "test_weight_pct + time_complexity_weight_pct + space_complexity_weight_pct = 100)");
            t.HasCheckConstraint("ck_coding_specs_limits", "time_limit_ms > 0 AND memory_limit_kb > 0");
        });

        b.HasKey(x => x.QuestionId);
        b.Property(x => x.QuestionId).ValueGeneratedNever();
        b.Property(x => x.InputFormat).HasColumnType("jsonb");
        b.Property(x => x.TimeLimitMs).HasDefaultValue(2000);
        b.Property(x => x.MemoryLimitKb).HasDefaultValue(262144);

        b.HasOne(x => x.Question).WithOne(q => q.CodingSpec)
            .HasForeignKey<CodingSpec>(x => x.QuestionId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class TestCaseConfiguration : IEntityTypeConfiguration<TestCase>
{
    public void Configure(EntityTypeBuilder<TestCase> b)
    {
        b.ToTable(t => t.HasCheckConstraint("ck_test_cases_weight", "weight > 0"));

        b.Property(x => x.IsHidden).HasDefaultValue(false);
        b.Property(x => x.Weight).HasPrecision(5, 2).HasDefaultValue(1m);

        b.HasIndex(x => new { x.QuestionId, x.OrderNo }).IsUnique();

        b.HasOne(x => x.Question).WithMany(q => q.TestCases).HasForeignKey(x => x.QuestionId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class BenchmarkInputConfiguration : IEntityTypeConfiguration<BenchmarkInput>
{
    public void Configure(EntityTypeBuilder<BenchmarkInput> b)
    {
        b.HasIndex(x => new { x.QuestionId, x.N, x.Seed }).IsUnique();

        b.HasOne(x => x.Question).WithMany().HasForeignKey(x => x.QuestionId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class CodeRunConfiguration : IEntityTypeConfiguration<CodeRun>
{
    public void Configure(EntityTypeBuilder<CodeRun> b)
    {
        b.Property(x => x.CodeHash).HasColumnType("character(64)");
        b.Property(x => x.ScanRejected).HasDefaultValue(false);

        b.HasIndex(x => new { x.AnswerId, x.Kind });
        b.HasIndex(x => x.Status);      // Kuyruk sorgusu
        b.HasIndex(x => x.CodeHash);    // Aynı kodun ölçüm sonucunu yeniden kullanmak için

        b.HasOne(x => x.Answer).WithMany().HasForeignKey(x => x.AnswerId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class CompileDiagnosticConfiguration : IEntityTypeConfiguration<CompileDiagnostic>
{
    public void Configure(EntityTypeBuilder<CompileDiagnostic> b)
    {
        b.HasOne(x => x.CodeRun).WithMany(r => r.Diagnostics).HasForeignKey(x => x.CodeRunId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class TestResultConfiguration : IEntityTypeConfiguration<TestResult>
{
    public void Configure(EntityTypeBuilder<TestResult> b)
    {
        b.Property(x => x.ExecTimeMs).HasPrecision(10, 3);
        b.Property(x => x.ActualOutput).HasMaxLength(4096);

        b.HasIndex(x => new { x.CodeRunId, x.TestCaseId }).IsUnique();

        b.HasOne(x => x.CodeRun).WithMany(r => r.TestResults).HasForeignKey(x => x.CodeRunId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.TestCase).WithMany().HasForeignKey(x => x.TestCaseId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ComplexityMeasurementConfiguration : IEntityTypeConfiguration<ComplexityMeasurement>
{
    public void Configure(EntityTypeBuilder<ComplexityMeasurement> b)
    {
        b.Property(x => x.ExecTimeMs).HasPrecision(10, 3);

        b.HasIndex(x => new { x.CodeRunId, x.N });

        b.HasOne(x => x.CodeRun).WithMany(r => r.Measurements).HasForeignKey(x => x.CodeRunId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.BenchmarkInput).WithMany().HasForeignKey(x => x.BenchmarkInputId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ComplexityResultConfiguration : IEntityTypeConfiguration<ComplexityResult>
{
    public void Configure(EntityTypeBuilder<ComplexityResult> b)
    {
        b.HasKey(x => x.CodeRunId);
        b.Property(x => x.CodeRunId).ValueGeneratedNever();
        b.Property(x => x.TimeFitR2).HasPrecision(5, 4);
        b.Property(x => x.SpaceFitR2).HasPrecision(5, 4);

        b.HasOne(x => x.CodeRun).WithOne(r => r.ComplexityResult)
            .HasForeignKey<ComplexityResult>(x => x.CodeRunId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Decider).WithMany().HasForeignKey(x => x.DecidedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
