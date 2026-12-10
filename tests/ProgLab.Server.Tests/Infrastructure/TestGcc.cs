using ProgLab.Runner.Execution;

namespace ProgLab.Server.Tests.Infrastructure;

/// <summary>
/// [FİNAL] Sunucu testlerinin kullanacağı gcc: PROGLAB_GCC, PATH ya da bilinen kurulum yerleri.
/// gcc yoksa gerçek derleme yapan testler "atlandı" görünür; geçmiş gibi gösterilmez.
/// </summary>
public static class TestGcc
{
    public static readonly string? Path = Locate();

    private static string? Locate()
    {
        var fromEnvironment = Environment.GetEnvironmentVariable("PROGLAB_GCC");
        if (!string.IsNullOrWhiteSpace(fromEnvironment)) return ExecutableLocator.Find(fromEnvironment);

        return ExecutableLocator.Find("gcc")
               ?? new[] { @"C:\msys64\ucrt64\bin\gcc.exe", @"C:\msys64\mingw64\bin\gcc.exe", @"C:\MinGW\bin\gcc.exe", "/usr/bin/gcc" }
                   .FirstOrDefault(File.Exists);
    }
}

public sealed class GccFactAttribute : FactAttribute
{
    public GccFactAttribute()
    {
        if (TestGcc.Path is null) Skip = "gcc bulunamadı (PROGLAB_GCC ile yol verilebilir).";
    }
}
