using ProgLab.Runner.Compilation;
using ProgLab.Shared.Enums;

namespace ProgLab.Runner.Tests;

public sealed class DiagnosticParserTests
{
    [Fact]
    public void ErrorsAndWarnings_AreParsed_WithLineAndColumn()
    {
        const string output = """
            main.c: In function 'main':
            main.c:4:13: error: expected expression before ';' token
                 int x = ;
                         ^
            main.c:5:9: warning: unused variable 'y' [-Wunused-variable]
            main.c:7:1: note: some note
            """;

        var diagnostics = DiagnosticParser.Parse(output);

        Assert.Equal(2, diagnostics.Count);
        Assert.Equal(new CompilerDiagnostic(4, 13, DiagnosticSeverity.Error, "expected expression before ';' token"), diagnostics[0]);
        Assert.Equal(new CompilerDiagnostic(5, 9, DiagnosticSeverity.Warning, "unused variable 'y' [-Wunused-variable]"), diagnostics[1]);
    }

    [Fact]
    public void FatalError_AndMissingColumn_AreParsed()
    {
        var diagnostics = DiagnosticParser.Parse("main.c:1:10: fatal error: yok.h: No such file or directory\nmain.c:3: error: old style\n");

        Assert.Equal(DiagnosticSeverity.Error, diagnostics[0].Severity);
        Assert.Equal(1, diagnostics[0].Line);
        Assert.Equal(3, diagnostics[1].Line);
        Assert.Null(diagnostics[1].Col);
    }

    [Fact]
    public void WindowsFullPath_IsParsed()
    {
        var diagnostic = Assert.Single(DiagnosticParser.Parse(@"C:\ProgLab\runs\abc\main.c:12:5: error: 'n' undeclared"));
        Assert.Equal(12, diagnostic.Line);
        Assert.Equal(5, diagnostic.Col);
    }

    [Fact]
    public void LinkerError_HasNoLine()
    {
        var diagnostics = DiagnosticParser.Parse(
            "C:\\Temp\\ccX.o:main.c:(.text+0x1a): undefined reference to `topla'\ncollect2.exe: error: ld returned 1 exit status\n");

        var diagnostic = Assert.Single(diagnostics);
        Assert.Null(diagnostic.Line);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains("topla", diagnostic.Message);
    }
}
