using System.Diagnostics;
using System.IO;
using LiquidIsland.Configuration;

namespace LiquidIsland.Services;

/// <summary>
/// Thread-safe, lightweight file & debug logger for diagnosing WinRT/GSMTC/artwork issues without ever crashing the UI.
/// </summary>
public sealed class LogService : ILogService
{
    private readonly object _sync = new();
    private readonly string _logPath;
    private const long MaxLogBytes = 2 * 1024 * 1024;

    public LogService()
    {
        string logDir = Path.Combine(AppSettings.DataDirectory, "logs");
        try
        {
            Directory.CreateDirectory(logDir);
        }
        catch
        {
            // Ignore directory creation failures
        }
        _logPath = Path.Combine(logDir, "liquid-island.log");
    }

    public void Info(string category, string message) => Write("INFO", category, message, null);
    public void Warn(string category, string message) => Write("WARN", category, message, null);
    public void Error(string category, string message, Exception? exception = null) => Write("ERROR", category, message, exception);

    private void Write(string level, string category, string message, Exception? exception)
    {
        string line = exception is null
            ? $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff}] [{level}] [{category}] {message}"
            : $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff}] [{level}] [{category}] {message} :: {exception.GetType().Name}: {exception.Message}";

        Debug.WriteLine(line);

        lock (_sync)
        {
            try
            {
                if (File.Exists(_logPath) && new FileInfo(_logPath).Length > MaxLogBytes)
                {
                    string rotated = _logPath + ".1";
                    File.Move(_logPath, rotated, overwrite: true);
                }
                File.AppendAllText(_logPath, line + Environment.NewLine);
            }
            catch
            {
                // Logging must never crash the application
            }
        }
    }
}
