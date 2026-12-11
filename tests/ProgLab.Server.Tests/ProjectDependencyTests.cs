using System.Xml.Linq;

namespace ProgLab.Server.Tests;

/// <summary>
/// Tasarımdaki bağımlılık kurallarını csproj dosyalarından doğrular:
/// Shared hiçbir projeye bağlı değildir; Client.Core yalnızca Shared'a, Server Shared'a ve [FİNAL] Runner'a,
/// iki masaüstü uygulaması yalnızca Client.Core'a bağlıdır.
/// [FİNAL] Runner veritabanını ve sunucuyu bilmez; yalnızca Shared'a bağlıdır.
/// </summary>
public sealed class ProjectDependencyTests
{
    [Theory]
    [InlineData("ProgLab.Shared")]
    [InlineData("ProgLab.Server", "ProgLab.Runner", "ProgLab.Shared")]
    [InlineData("ProgLab.Client.Core", "ProgLab.Shared")]
    [InlineData("ProgLab.InstructorApp", "ProgLab.Client.Core")]
    [InlineData("ProgLab.StudentApp", "ProgLab.Client.Core")]
    [InlineData("ProgLab.Runner", "ProgLab.Shared")]
    public void Project_ReferencesOnlyAllowedProjects(string project, params string[] allowed)
    {
        var csproj = Path.Combine(FindSolutionRoot(), "src", project, $"{project}.csproj");

        var references = XDocument.Load(csproj)
            .Descendants("ProjectReference")
            .Select(r => Path.GetFileNameWithoutExtension(r.Attribute("Include")!.Value.Replace('\\', '/')))
            .Order()
            .ToArray();

        Assert.Equal(allowed.Order().ToArray(), references);
    }

    [Fact]
    public void RunnerProjects_ExistInFinalVersion()
    {
        // Vizede bu iki proje yoktu (v1.0-vize). Final F2 ile eklendi.
        var root = FindSolutionRoot();

        Assert.True(File.Exists(Path.Combine(root, "src", "ProgLab.Runner", "ProgLab.Runner.csproj")));
        Assert.True(File.Exists(Path.Combine(root, "tests", "ProgLab.Runner.Tests", "ProgLab.Runner.Tests.csproj")));
    }

    private static string FindSolutionRoot() => Infrastructure.SolutionPaths.Root;
}
