namespace ProgLab.Runner.Sandbox;

/// <summary>
/// Her çalıştırmanın geçici klasörü: runs/&lt;ad&gt;/. Yalnızca main.c ve prog bulunur; iş bitince silinir.
/// Windows'ta süreç yeni bittiğinde dosya kısa süre kilitli kalabilir, silme birkaç kez denenir.
/// </summary>
public sealed class WorkDirectory : IDisposable
{
    private WorkDirectory(string path) => Path = path;

    public string Path { get; }

    public static WorkDirectory Create(string root, string? name = null)
    {
        var fullRoot = System.IO.Path.GetFullPath(root);
        var path = System.IO.Path.Combine(fullRoot, name ?? Guid.NewGuid().ToString("N"));
        if (Directory.Exists(path))
        {
            throw new InvalidOperationException($"Çalışma klasörü zaten var: {path}");
        }

        Directory.CreateDirectory(path);
        return new WorkDirectory(path);
    }

    public string PathOf(string fileName) => System.IO.Path.Combine(Path, fileName);

    public void Dispose()
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(50 * (attempt + 1));
            }
        }
    }
}
