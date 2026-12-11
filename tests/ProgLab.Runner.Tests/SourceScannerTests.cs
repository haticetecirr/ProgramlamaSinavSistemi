using ProgLab.Runner.Compilation;

namespace ProgLab.Runner.Tests;

public sealed class SourceScannerTests
{
    [Fact]
    public void FT01_SystemCall_IsRejected_WithLineNumber()
    {
        var findings = SourceScanner.Scan("#include <stdlib.h>\nint main(void) {\n    system(\"del /q *\");\n    return 0;\n}\n");

        var finding = Assert.Single(findings);
        Assert.Equal(3, finding.Line);
        Assert.Equal("system", finding.Token);
    }

    [Theory]
    [InlineData("int main(void){ /* system(\"x\") */ return 0; }")]
    [InlineData("int main(void){ // fork() yasak\n return 0; }")]
    [InlineData("#include <stdio.h>\nint main(void){ printf(\"system fork socket remove\\n\"); return 0; }")]
    [InlineData("int main(void){ char c = 'r'; int systemCount = 0; int my_fork = 1; return c + systemCount + my_fork; }")]
    public void ForbiddenWords_InCommentsStringsOrLongerNames_AreAllowed(string source)
    {
        Assert.Empty(SourceScanner.Scan(source));
    }

    [Theory]
    [InlineData("popen(\"ls\", \"r\");", "popen")]
    [InlineData("fork();", "fork")]
    [InlineData("execvp(a, b);", "execvp")]
    [InlineData("_execl(a, b, 0);", "_execl")]
    [InlineData("CreateProcessA(0,0,0,0,0,0,0,0,0,0);", "CreateProcessA")]
    [InlineData("ShellExecuteW(0,0,0,0,0,0);", "ShellExecuteW")]
    [InlineData("int s = socket(2, 1, 0);", "socket")]
    [InlineData("remove(\"a.txt\");", "remove")]
    [InlineData("rename(\"a\", \"b\");", "rename")]
    [InlineData("int (*p)(const char*) = system;", "system")]
    public void ForbiddenCalls_AreRejected(string statement, string token)
    {
        var findings = SourceScanner.Scan($"int main(void) {{\n  {statement}\n  return 0;\n}}\n");

        Assert.Contains(findings, f => f.Token == token && f.Line == 2);
    }

    [Theory]
    [InlineData("#include <windows.h>")]
    [InlineData("#  include <winsock2.h>")]
    [InlineData("#include <sys/socket.h>")]
    [InlineData("#include \"process.h\"")]
    public void ForbiddenHeaders_AreRejected(string include)
    {
        var finding = Assert.Single(SourceScanner.Scan(include + "\nint main(void){ return 0; }\n"));
        Assert.Equal(1, finding.Line);
    }

    [Fact]
    public void AllowedHeaders_AreAccepted()
    {
        Assert.Empty(SourceScanner.Scan("#include <stdio.h>\n#include <stdlib.h>\n#include <string.h>\n#include <math.h>\n#include <unistd.h>\nint main(void){ return 0; }\n"));
    }

    [Theory]
    [InlineData("\"w\"", true)]
    [InlineData("\"a\"", true)]
    [InlineData("\"r+\"", true)]
    [InlineData("\"wb\"", true)]
    [InlineData("mode", true)]      // kip değişkense doğrulanamaz
    [InlineData("\"r\"", false)]
    [InlineData("\"rb\"", false)]
    public void Fopen_OnlyReadModeIsAllowed(string mode, bool rejected)
    {
        var findings = SourceScanner.Scan($"#include <stdio.h>\nint main(void) {{\n  FILE* f = fopen(\"veri.txt\", {mode});\n  return f == 0;\n}}\n");

        Assert.Equal(rejected, findings.Any(f => f.Token == "fopen" && f.Line == 3));
    }

    [Fact]
    public void Freopen_StdoutForWriting_IsRejected()
    {
        Assert.Single(SourceScanner.Scan("#include <stdio.h>\nint main(void){ freopen(\"out.txt\", \"w\", stdout); return 0; }\n"));
    }

    [Fact]
    public void LineNumbers_StayCorrect_AfterMultilineComment()
    {
        var finding = Assert.Single(SourceScanner.Scan("/* satır 1\n satır 2\n satır 3 */\nint main(void){\n  system(\"x\");\n}\n"));
        Assert.Equal(5, finding.Line);
    }
}
