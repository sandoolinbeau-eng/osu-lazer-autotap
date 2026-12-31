using System;
using System.IO;
using System.Text;

namespace OsuAutoTap
{
    /// <summary>
    /// Minimal best-effort file logger. Never throws; logging failures must not affect osu!.
    /// </summary>
    internal static class HookLog
    {
        private const long MAX_LOG_BYTES = 512 * 1024;

        private static readonly object gate = new object();
        private static string? logPath;

        public static void Initialize(string hookDirectory)
        {
            try
            {
                logPath = Path.Combine(hookDirectory, "OsuAutoTap.log");

                if (File.Exists(logPath) && new FileInfo(logPath).Length > MAX_LOG_BYTES)
                {
                    string oldPath = logPath + ".old";
                    try
                    {
                        if (File.Exists(oldPath))
                            File.Delete(oldPath);
                        File.Move(logPath, oldPath);
                    }
                    catch
                    {
                        // ignore rotation failures
                    }
                }
            }
            catch
            {
                logPath = null;
            }
        }

        public static void Info(string message) => write("INFO", message);

        public static void Warn(string message) => write("WARN", message);

        public static void Error(string message, Exception? exception = null)
            => write("ERROR", exception == null ? message : message + Environment.NewLine + exception);

        public static void TryWrite(string? directory, string message)
        {
            try
            {
                if (string.IsNullOrEmpty(directory))
                    return;

                string path = Path.Combine(directory, "OsuAutoTap.log");
                string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [ERROR] {message}{Environment.NewLine}";
                File.AppendAllText(path, line, Encoding.UTF8);
            }
            catch
            {
                // ignore
            }
        }

        private static void write(string level, string message)
        {
            try
            {
                lock (gate)
                {
                    if (logPath == null)
                        return;

                    string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{level}] {message}{Environment.NewLine}";
                    File.AppendAllText(logPath, line, Encoding.UTF8);
                }
            }
            catch
            {
                // ignore
            }
        }
    }
}
