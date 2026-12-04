namespace GramLint.Services;

public static class ModelDownloader
{
    /// <summary>Downloads to a .part file, then renames, so a cancelled download never looks like a model.</summary>
    /// <param name="url">Address of the model file.</param>
    /// <param name="destination">Where to save it.</param>
    /// <param name="progress">Receives the completed fraction, 0 to 1 (only when the server reports the size).</param>
    /// <param name="ct">Cancels the download.</param>
    /// <returns>A task that completes when the file is in place.</returns>
    public static async Task DownloadAsync(string url, string destination, IProgress<double> progress, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var part = destination + ".part";

        using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("GramLint/0.1");
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength ?? -1;

        await using (var source = await response.Content.ReadAsStreamAsync(ct))
        await using (var target = File.Create(part))
        {
            var buffer = new byte[1 << 20];
            long done = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, ct)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), ct);
                done += read;
                if (total > 0)
                {
                    progress.Report((double)done / total);
                }
            }
        }

        File.Move(part, destination, overwrite: true);
    }
}
