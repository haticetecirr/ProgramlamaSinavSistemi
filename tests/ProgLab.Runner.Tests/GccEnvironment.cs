using ProgLab.Runner.Execution;

namespace ProgLab.Runner.Tests;

/// <summary>
/// Testlerin kullanacağı gcc: PROGLAB_GCC ortam değişkeni, PATH ya da bilinen kurulum yerleri.
/// gcc yoksa gerçek derleme testleri "atlandı" olarak görünür; geçmiş gibi gösterilmez.
/// </summary>
public static class GccEnvironment
{
    public static readonly string? GccPath = Locate();

    private static string? Locate()
    {
        var fromEnvironment = Environment.GetEnvironmentVariable("PROGLAB_GCC");
        if (!string.IsNullOrWhiteSpace(fromEnvironment)) return ExecutableLocator.Find(fromEnvironment);

        return ExecutableLocator.Find("gcc")
               ?? new[] { @"C:\msys64\ucrt64\bin\gcc.exe", @"C:\msys64\mingw64\bin\gcc.exe", @"C:\MinGW\bin\gcc.exe", "/usr/bin/gcc" }
                   .FirstOrDefault(File.Exists);
    }

    public static RunnerOptions Options(string workRoot) => new()
    {
        GccPath = GccPath ?? "gcc",
        WorkRoot = workRoot,
        MaxParallelJobs = 4,
    };
}

/// <summary>gcc bulunamazsa testi atlar.</summary>
public sealed class GccFactAttribute : FactAttribute
{
    public GccFactAttribute()
    {
        if (GccEnvironment.GccPath is null) Skip = "gcc bulunamadı (PROGLAB_GCC ile yol verilebilir).";
    }
}
