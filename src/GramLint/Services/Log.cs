namespace GramLint.Services;

/// <summary>Tiny append-only log in the data folder (gramlint.log), for diagnosing platform issues.</summary>
public static class Log
{
    private static readonly object Gate = new();

    public static string Path { get; } = System.IO.Path.Combine(AppSettings.DataDir, "gramlint.log");

    public static void Write(string message)
    {
        try
        {
            lock (Gate)
            {
                if (File.Exists(Path) && new FileInfo(Path).Length > 1_000_000)
                {
                    File.Delete(Path);
                }

                File.AppendAllText(Path, $"{DateTime.Now:HH:mm:ss.fff} {message}{Environment.NewLine}");
            }
        }
        catch (IOException) { }
    }
}
