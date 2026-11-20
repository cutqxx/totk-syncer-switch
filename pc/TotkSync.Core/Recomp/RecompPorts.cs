using System.Diagnostics;
using System.Net.Http.Headers;

namespace TotkSync.Core.Recomp;

public interface IFileDownloader
{
    /// <summary>Streams url into destination, reporting (bytes received, total or null). Throws on failure.</summary>
    Task DownloadAsync(Uri url, string destination, Action<long, long?> progress, CancellationToken ct);
}

public interface IInstallerRunner
{
    /// <summary>Starts the installer and returns a task that completes when its process exits. Throws when it can't start.</summary>
    Task StartAsync(string exePath, CancellationToken ct);
}

public sealed class HttpFileDownloader(HttpClient http) : IFileDownloader
{
    private const int BufferBytes = 1 << 16;

    public async Task DownloadAsync(Uri url, string destination, Action<long, long?> progress, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("TotkSync", "1"));
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;
        await using var source = await response.Content.ReadAsStreamAsync(ct);
        await using var target = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferBytes, useAsync: true);
        var buffer = new byte[BufferBytes];
        long received = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, ct)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), ct);
            received += read;
            progress(received, total);
        }
    }
}

/// <summary>Starts TotK-Setup.exe through the shell, so Windows can ask for elevation if the installer wants it.</summary>
public sealed class ProcessInstallerRunner : IInstallerRunner
{
    public Task StartAsync(string exePath, CancellationToken ct)
    {
        var info = new ProcessStartInfo(exePath)
        {
            WorkingDirectory = Path.GetDirectoryName(exePath)!,
            UseShellExecute = true,
        };
        var process = Process.Start(info) ?? throw new IOException("Windows did not start the installer");
        return WaitAndDisposeAsync(process, ct);
    }

    private static async Task WaitAndDisposeAsync(Process process, CancellationToken ct)
    {
        using (process)
        {
            await process.WaitForExitAsync(ct);
        }
    }
}
