namespace Everpoint.Core.Services;

/// <summary>
/// Minimal thread-safe file logger. One line per entry:
/// <c>2026-11-30 12:34:56.789 [ERROR] Message | InvalidNoteException: details</c>
/// </summary>
public static class Logger
{
    private static readonly Lock Sync = new();

    /// <summary>Default location: ~/Library/Application Support/Everpoint/Logger.txt on macOS, %LocalAppData%\Everpoint\Logger.txt on Windows.</summary>
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Everpoint", "Logger.txt");

    public static string FilePath { get; set; } = DefaultPath;

    public static void Info(string message) => Write("INFO ", message);

    public static void Warn(string message) => Write("WARN ", message);

    // Overloaded Error
    public static void Error(string message) => Write("ERROR", message);

    public static void Error(string message, Exception ex) =>
        Write("ERROR", $"{message} | {ex.GetType().Name}: {ex.Message}{Environment.NewLine}{ex.StackTrace}");

    private static void Write(string level, string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}";
        try
        {
            lock (Sync)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.AppendAllText(FilePath, line);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Logging must never crash the app.
            System.Diagnostics.Debug.WriteLine($"Logger failed: {ex.Message}. Line: {line}");
        }
    }
}
