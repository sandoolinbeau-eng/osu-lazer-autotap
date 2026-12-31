using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace OsuAutoTap
{
    /// <summary>
    /// Simple key=value configuration stored next to the hook DLL (config.ini).
    /// </summary>
    public sealed class AutoTapConfig
    {
        public const string FileName = "config.ini";

        public bool Enabled { get; set; } = true;

        public string ToggleKey { get; set; } = "F8";

        public bool PerfectTiming { get; set; }

        public bool AutoSpin { get; set; } = true;

        public bool ShowNotifications { get; set; } = true;

        public static string DefaultPath(string hookDirectory) => Path.Combine(hookDirectory, FileName);

        public static AutoTapConfig Load(string path) => Load(path, out _);

        public static AutoTapConfig Load(string path, out string? error)
        {
            var config = new AutoTapConfig();
            error = null;

            try
            {
                if (!File.Exists(path))
                    return config;

                int lineNumber = 0;

                foreach (string rawLine in File.ReadAllLines(path))
                {
                    lineNumber++;
                    string line = rawLine.Trim();

                    if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal) || line.StartsWith(";", StringComparison.Ordinal))
                        continue;

                    int separator = line.IndexOf('=');
                    if (separator <= 0)
                        continue;

                    string key = line.Substring(0, separator).Trim().ToLowerInvariant();
                    string value = line.Substring(separator + 1).Trim();

                    switch (key)
                    {
                        case "enabled":
                            config.Enabled = parseBool(key, value, lineNumber, config.Enabled, ref error);
                            break;

                        case "toggle_key":
                            if (value.Length > 0)
                                config.ToggleKey = value;
                            else
                                appendError(ref error, $"line {lineNumber}: empty toggle_key ignored");
                            break;

                        case "perfect_timing":
                            config.PerfectTiming = parseBool(key, value, lineNumber, config.PerfectTiming, ref error);
                            break;

                        case "auto_spin":
                            config.AutoSpin = parseBool(key, value, lineNumber, config.AutoSpin, ref error);
                            break;

                        case "show_notifications":
                            config.ShowNotifications = parseBool(key, value, lineNumber, config.ShowNotifications, ref error);
                            break;

                        default:
                            // Unknown keys are ignored for forward compatibility.
                            break;
                    }
                }
            }
            catch (Exception e)
            {
                appendError(ref error, e.Message);
            }

            return config;
        }

        public bool TrySave(string path, out string? error)
        {
            error = null;

            try
            {
                var builder = new StringBuilder();
                builder.AppendLine("# OsuAutoTap configuration");
                builder.AppendLine("# Changes made with the in-game toggle key are saved back to this file.");
                builder.AppendLine("# enabled: master switch (can also be toggled in-game with toggle_key)");
                builder.AppendLine("# toggle_key: any osuTK Key name, e.g. F8, F9, Insert");
                builder.AppendLine("# perfect_timing: true = click exactly at object start times (built-in Relax 'Perfect timing' behaviour)");
                builder.AppendLine("# auto_spin: true = automatically complete spinners (button held + rotation supplied for you)");
                builder.AppendLine("# show_notifications: true = show osu! notifications when AutoTap activates / toggles");
                builder.AppendLine($"enabled={(Enabled ? "true" : "false")}");
                builder.AppendLine($"toggle_key={ToggleKey}");
                builder.AppendLine($"perfect_timing={(PerfectTiming ? "true" : "false")}");
                builder.AppendLine($"auto_spin={(AutoSpin ? "true" : "false")}");
                builder.AppendLine($"show_notifications={(ShowNotifications ? "true" : "false")}");

                string? directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                string tempPath = path + ".tmp";
                File.WriteAllText(tempPath, builder.ToString(), new UTF8Encoding(false));
                File.Move(tempPath, path, true);
                return true;
            }
            catch (Exception e)
            {
                error = e.Message;
                return false;
            }
        }

        private static bool parseBool(string key, string value, int lineNumber, bool fallback, ref string? error)
        {
            if (bool.TryParse(value, out bool parsed))
                return parsed;

            if (value == "1")
                return true;

            if (value == "0")
                return false;

            appendError(ref error, $"line {lineNumber}: invalid boolean for '{key}' ('{value}'), using {fallback.ToString().ToLowerInvariant()}");
            return fallback;
        }

        private static void appendError(ref string? error, string message)
        {
            if (error == null)
                error = message;
            else
                error += "; " + message;
        }
    }
}
