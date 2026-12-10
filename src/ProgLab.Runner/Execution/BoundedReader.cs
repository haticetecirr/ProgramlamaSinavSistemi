namespace ProgLab.Runner.Execution;

/// <summary>Bir akışı sonuna kadar okur ama en fazla <c>limit</c> bayt saklar.</summary>
internal static class BoundedReader
{
    /// <param name="onLimitExceeded">Sınır aşıldığı an bir kez çağrılır (ör. süreci sonlandırmak için).</param>
    public static async Task<byte[]> ReadAsync(Stream stream, int limit, Action? onLimitExceeded)
    {
        var kept = new MemoryStream();
        var buffer = new byte[16 * 1024];
        var exceeded = false;
        try
        {
            int read;
            while ((read = await stream.ReadAsync(buffer).ConfigureAwait(false)) > 0)
            {
                var room = limit - (int)kept.Length;
                if (room > 0) kept.Write(buffer, 0, Math.Min(room, read));
                if (read > room && !exceeded)
                {
                    exceeded = true;
                    onLimitExceeded?.Invoke();
                }
            }
        }
        catch (IOException)
        {
            // Süreç sonlandırılınca boru kırılabilir; okunan kadarı yeterlidir.
        }
        catch (ObjectDisposedException)
        {
        }

        return kept.ToArray();
    }

    public static async Task WriteAndCloseAsync(Stream stream, byte[] data)
    {
        try
        {
            await stream.WriteAsync(data).ConfigureAwait(false);
            await stream.FlushAsync().ConfigureAwait(false);
        }
        catch (IOException)
        {
            // Program girdinin tamamını okumadan bitebilir; bu bir hata değildir.
        }
        catch (ObjectDisposedException)
        {
        }
        finally
        {
            try { await stream.DisposeAsync().ConfigureAwait(false); } catch (IOException) { }
        }
    }
}
