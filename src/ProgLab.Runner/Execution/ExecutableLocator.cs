namespace ProgLab.Runner.Execution;

/// <summary>Bir programın tam yolunu bulur (tam yol verilmişse onu, değilse PATH'te arar).</summary>
public static class ExecutableLocator
{
    public static string? Find(string nameOrPath)
    {
        if (Path.IsPathRooted(nameOrPath) || nameOrPath.Contains(Path.DirectorySeparatorChar) || nameOrPath.Contains('/'))
        {
            var full = Path.GetFullPath(nameOrPath);
            return ExistingVariant(full);
        }

        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = ExistingVariant(Path.Combine(directory.Trim('"'), nameOrPath));
            if (candidate is not null) return candidate;
        }

        return null;
    }

    private static string? ExistingVariant(string path)
    {
        if (File.Exists(path)) return path;
        if (OperatingSystem.IsWindows() && !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path + ".exe"))
            return path + ".exe";
        return null;
    }
}
