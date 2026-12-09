using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace LarpLauncher
{
    internal static class DarnerRuntime
    {
        internal const string Tag = "v2026.12.08.01";
        internal const string GameExecutable = "game_scarlett_master.exe";
        internal const string Executable = "darner.exe";
        internal const string ReleasePage = "https://github.com/tyr0nsur/Darner/releases/tag/" + Tag;
        internal static readonly ReleasePackage Package = new ReleasePackage(Executable,
            "8af09ac299e4fe8caacf60412d71be3bdf0c466f5cd5feb7322bdd54771e25c3",
            new Uri("https://github.com/tyr0nsur/Darner/releases/download/" + Tag + "/" + Executable), 31400960);

        private const string VersionKey = "DARNER_MENU_SETTINGS_VERSION";
        private const int SettingsVersion = 3;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        internal static bool Verified(string path, ReleasePackage package = null)
        {
            package = package ?? Package;
            if (!File.Exists(path)) return false;
            LocalFiles.RequireRegular(path);
            return new FileInfo(path).Length == package.Size &&
                String.Equals(RuntimeUpdate.Fingerprint(path), package.Hash, StringComparison.OrdinalIgnoreCase);
        }

        internal static string Install(string source, string gameDirectory, ReleasePackage package = null)
        {
            RequireStopped();
            if (!QuickInstaller.HasGame(gameDirectory))
                throw new IOException(EditorField.L("请先选择含有游戏主程序的目录。", "Select a folder containing the game executable first."));
            LocalFiles.RequireRegular(gameDirectory);
            if (!Verified(source, package))
                throw new IOException(EditorField.L("该文件的 SHA-256 与指定的 Darner 发布版不符。", "The executable does not match the selected Darner release SHA-256."));
            string target = Path.Combine(gameDirectory, Executable);
            if (Verified(target, package)) return null;
            string id = Guid.NewGuid().ToString("N");
            string temp = target + "." + id + ".part";
            try
            {
                File.Copy(source, temp);
                if (!Verified(temp, package))
                    throw new IOException(EditorField.L("复制后的 Darner 文件校验失败。", "The copied Darner executable failed verification."));
                RequireStopped();
                if (File.Exists(target))
                {
                    LocalFiles.RequireRegular(target);
                    string previous = target + ".before-" + id.Substring(0, 8);
                    File.Replace(temp, target, previous, true);
                    return previous;
                }
                File.Move(temp, target);
                return null;
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        internal static ProcessStartInfo LaunchInfo(string gameDirectory, ReleasePackage package = null)
        {
            string title = Path.Combine(gameDirectory, GameExecutable);
            string runtime = Path.Combine(gameDirectory, Executable);
            if (!File.Exists(title))
                throw new FileNotFoundException(EditorField.L("找不到游戏主程序。", "Game executable not found."), title);
            if (!Verified(runtime, package))
                throw new IOException(EditorField.L("请先安装已校验的 Darner " + Tag + "。", "Install the verified Darner " + Tag + " first."));
            return new ProcessStartInfo(runtime, "play \"" + title + "\"")
            {
                WorkingDirectory = gameDirectory,
                UseShellExecute = false
            };
        }

        internal static SaveLibrary Saves(string gameDirectory, string home)
        {
            string data = Environment.GetEnvironmentVariable("DARNER_DATA_DIR");
            if (String.IsNullOrWhiteSpace(data)) data = ConfigPathValue(gameDirectory, "data_dir");
            string activeRoot = String.IsNullOrWhiteSpace(data) ? Path.Combine(home, "data") :
                Path.GetFullPath(Path.Combine(gameDirectory, data));
            return new SaveLibrary(Path.Combine(home, ".launcher-save-library"), activeRoot);
        }

        internal static bool IsWithin(string path, string directory)
        {
            string full = Path.GetFullPath(path).TrimEnd('\\', '/');
            string root = Path.GetFullPath(directory).TrimEnd('\\', '/');
            return String.Equals(full, root, StringComparison.OrdinalIgnoreCase) ||
                full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        internal static void WithLock(string home, Action action)
        {
            string path = Path.Combine(home, ".launcher-operation.lock");
            Directory.CreateDirectory(home);
            LocalFiles.RequireRegular(home);
            if (File.Exists(path)) LocalFiles.RequireRegular(path);
            FileStream held;
            try { held = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException error) { throw new IOException(EditorField.L("另一项 Darner 操作正在写入数据。", "Another Darner operation is writing data."), error); }
            using (held)
            {
                RequireStopped();
                action();
            }
        }

        private static string ConfigPathValue(string gameDirectory, string key)
        {
            string selected = Environment.GetEnvironmentVariable("DARNER_CONFIG");
            string path = Path.Combine(gameDirectory, String.IsNullOrWhiteSpace(selected) ? "darner.toml" : selected);
            if (!File.Exists(path) && !String.IsNullOrWhiteSpace(selected))
                throw new FileNotFoundException(EditorField.L("找不到指定的 Darner 配置文件。", "The specified Darner configuration file is missing."), path);
            string raw = new IniDocument(GameFiles.ReadText(path)).SectionValue("paths", key);
            if (String.IsNullOrEmpty(raw)) return null;
            if (raw.Length >= 2 && raw.StartsWith("'") && raw.EndsWith("'")) return raw.Substring(1, raw.Length - 2);
            if (raw.StartsWith("\"") && raw.EndsWith("\"")) return new JavaScriptSerializer().Deserialize<string>(raw);
            throw new IOException(EditorField.L("无法解析 Darner 配置中的目录。", "A directory in the Darner configuration could not be parsed.") + " " + key);
        }

        internal static string Cache(string gameDirectory, string home)
        {
            var lines = GameFiles.ReadText(Path.Combine(DefaultHome(), "folders.txt")).Split('\n');
            string selected = Environment.GetEnvironmentVariable("DARNER_CACHE_DIR");
            bool external = !String.IsNullOrWhiteSpace(selected) && Environment.GetEnvironmentVariable("DARNER_CACHE_DIR_PICKED") != "1";
            if (!external && FolderValue(lines, "MOVE_CACHE_FROM").Length != 0)
                throw new IOException(EditorField.L("先启动 Darner 完成缓存迁移。", "Start Darner to finish the cache move."));
            if (!external) selected = FolderValue(lines, "DARNER_CACHE_DIR");
            if (String.IsNullOrWhiteSpace(selected)) selected = ConfigPathValue(gameDirectory, "cache_dir");
            string cache = Path.GetFullPath(String.IsNullOrWhiteSpace(selected) ? Path.Combine(home, "cache") : Path.Combine(gameDirectory, selected));
            string data = Path.GetDirectoryName(Saves(gameDirectory, home).TitleDirectory(SaveLibrary.DefaultId));
            var reserved = new[] { home, gameDirectory, data, Path.Combine(home, "logs"), Path.Combine(home, "mods"), Path.Combine(home, ".launcher-save-library") };
            if (reserved.Any(path => IsWithin(path, cache)) || reserved.Skip(2).Any(path => IsWithin(cache, path)))
                throw new IOException(EditorField.L("缓存目录与游戏、存档或其他 Darner 数据重叠。", "The cache overlaps the game, saves or other Darner data."));
            for (var folder = new DirectoryInfo(cache); folder != null; folder = folder.Parent)
                if (folder.Exists) LocalFiles.RequireRegular(folder.FullName);
            return cache;
        }

        private static string DefaultHome()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "darner");
        }


        internal static bool IsRunning()
        {
            var processes = Process.GetProcessesByName("darner");
            try { return processes.Any(process => !process.HasExited); }
            finally { foreach (var process in processes) process.Dispose(); }
        }

        internal static void RequireStopped()
        {
            if (IsRunning()) throw new IOException(EditorField.L("请先退出 Darner。", "Exit Darner first."));
        }

        internal static string Home(string gameDirectory, out bool movePending)
        {
            movePending = false;
            string fallback = DefaultHome();
            string homeOverride = Environment.GetEnvironmentVariable("DARNER_HOME");
            if (!String.IsNullOrEmpty(homeOverride) && Environment.GetEnvironmentVariable("DARNER_HOME_PICKED") != "1")
                return Path.GetFullPath(Path.Combine(gameDirectory, homeOverride));
            string[] lines = GameFiles.ReadText(Path.Combine(fallback, "folders.txt")).Split('\n');
            string home = FolderValue(lines, "DARNER_HOME");
            string previous = FolderValue(lines, "MOVE_HOME_FROM");
            string selected = home.Length == 0 ? fallback : Path.GetFullPath(Path.Combine(gameDirectory, home));
            if (previous.Length == 0) return selected;
            string old = Path.GetFullPath(Path.Combine(gameDirectory, previous));
            movePending = !QuickInstaller.SameDirectory(old, selected);
            return movePending ? old : selected;
        }

        private static string FolderValue(string[] lines, string key)
        {
            string value = "";
            foreach (var line in lines)
            {
                int separator = line.IndexOf('=');
                if (separator > 0 && line.Substring(0, separator).Trim() == key)
                    value = line.Substring(separator + 1).Trim();
            }
            return value;
        }

        internal static string SettingsPath(string home) { return Path.Combine(home, "darner-settings.txt"); }

        internal static Dictionary<string, string> SettingValues(string content)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            using (var reader = new StringReader(content))
            {
                for (string line = reader.ReadLine(); line != null; line = reader.ReadLine())
                {
                    int separator = line.IndexOf('=');
                    if (separator < 1) continue;
                    string key = SettingKey(line, separator);
                    if (key.StartsWith("DARNER_", StringComparison.Ordinal))
                        result[key] = line.Substring(separator + 1).Trim().Trim('"', '\'', '`').Trim();
                }
            }
            return result;
        }

        private static string SettingKey(string line, int separator)
        {
            string key = line.Substring(0, separator).Trim();
            if (key.StartsWith("VICTORY_", StringComparison.Ordinal)) key = "DARNER_" + key.Substring(8);
            if (key.StartsWith("DARNER_LARP_", StringComparison.Ordinal)) key = "DARNER_PORTED_" + key.Substring(12);
            return key;
        }

        private static int FormatVersion(Dictionary<string, string> settings)
        {
            string raw;
            int value;
            return settings.TryGetValue(VersionKey, out raw) && Int32.TryParse(raw, NumberStyles.None,
                CultureInfo.InvariantCulture, out value) ? value : 0;
        }

        internal static bool IsLegacy(string content, Dictionary<string, string> settings)
        {
            return !String.IsNullOrWhiteSpace(content) && FormatVersion(settings) < SettingsVersion;
        }

        internal static bool IsNewer(Dictionary<string, string> settings) { return FormatVersion(settings) > SettingsVersion; }

        internal static string UpdatedSettings(string content, Dictionary<string, string> values)
        {
            var settings = SettingValues(content);
            var updates = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var value in values)
            {
                string before;
                settings.TryGetValue(value.Key, out before);
                if (value.Value != before) updates[value.Key] = DarnerMenu.Validate(value.Key, value.Value);
            }
            if (updates.Count == 0) return content;
            if (IsLegacy(content, settings))
                throw new IOException(EditorField.L("先启动一次新版 Darner，让它迁移旧设置。", "Start the new Darner once to let it migrate older settings."));
            if (IsNewer(settings))
                throw new IOException(EditorField.L("此设置来自更新版本的 Darner。", "These settings belong to a newer Darner version."));
            if (!settings.ContainsKey(VersionKey)) updates[VersionKey] = SettingsVersion.ToString(CultureInfo.InvariantCulture);

            var lines = new List<string>();
            using (var reader = new StringReader(content))
            {
                for (string line = reader.ReadLine(); line != null; line = reader.ReadLine())
                {
                    int separator = line.IndexOf('=');
                    if (separator < 1 || !updates.ContainsKey(SettingKey(line, separator))) lines.Add(line);
                }
            }
            foreach (var value in updates)
                if (value.Value != null) lines.Add(value.Key + "=" + value.Value);
            string newline = content.IndexOf('\n') >= 0 && !content.Contains("\r\n") ? "\n" : "\r\n";
            return String.Join(newline, lines) + newline;
        }

        internal static void SaveSettings(string path, string content, Dictionary<string, string> values)
        {
            RequireStopped();
            var updated = UpdatedSettings(content, values);
            if (updated == content) return;
            if (File.Exists(path)) LocalFiles.RequireRegular(path);
            GameFiles.WriteText(path, content, updated, Utf8);
        }

        internal static string LatestLog(string home)
        {
            string logs = Path.Combine(home, "logs");
            if (!Directory.Exists(logs)) return null;
            return new DirectoryInfo(logs).EnumerateFiles("darner-*.log")
                .Where(file => file.Name.StartsWith("darner-play-", StringComparison.OrdinalIgnoreCase) ||
                    file.Name.StartsWith("darner-nvidia-", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(file => file.LastWriteTimeUtc).Select(file => file.FullName).FirstOrDefault();
        }

        internal static string LogText(string path)
        {
            var text = new StringBuilder();
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(stream, Utf8, true))
            {
                var header = reader.ReadLine();
                if (header != null && header.StartsWith("# console=", StringComparison.Ordinal) && stream.Length > 36000)
                    text.AppendLine(header).AppendLine();
            }
            GameFiles.AppendTail(text, path, false);
            return Regex.Replace(text.ToString(), "\u001B\\[[0-?]*[ -/]*[@-~]", "");
        }
    }
}
