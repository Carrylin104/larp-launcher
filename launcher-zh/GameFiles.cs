using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace LarpLauncher
{
    internal sealed class GraphicsOption
    {
        public readonly string Key, Section, Name, Description, Effect;
        public readonly string[] Values;

        private GraphicsOption(string[] fields)
        {
            Key = fields[0];
            Section = fields[1];
            Name = fields[2];
            Description = fields[3];
            Effect = fields[4];
            Values = new[] { "default" }.Concat(fields[5].Split('|')).ToArray();
        }

        public bool Accepts(string value)
        {
            return Values.Contains(value, StringComparer.OrdinalIgnoreCase);
        }

        public static List<GraphicsOption> ReadCatalog()
        {
            var options = new List<GraphicsOption>();
            using (var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(UiText.English ? "settings.en.tsv" : "settings.tsv")))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                    options.Add(new GraphicsOption(line.Split('\t')));
            }
            return options;
        }
    }

    internal sealed class IniDocument
    {
        private static readonly Regex Assignment = new Regex(
            @"^(\s*(?<key>[^\s;#\[=]+)\s*=\s*)(?<value>[^;#]*?)(\s*(?:[;#].*)?)$",
            RegexOptions.CultureInvariant);
        private readonly List<string> lines;
        private readonly string newline;
        private readonly bool endsWithNewline;
        internal readonly string Original;
        internal string SourcePath;
        private readonly bool ignoreCase;
        private readonly IDictionary<string, string> renamedKeys;

        public IniDocument(string text, bool ignoreCase = false, IDictionary<string, string> renamedKeys = null)
        {
            this.ignoreCase = ignoreCase;
            this.renamedKeys = renamedKeys;
            Original = text;
            newline = text.IndexOf("\r\n", StringComparison.Ordinal) >= 0 ? "\r\n" : "\n";
            endsWithNewline = text.EndsWith("\n", StringComparison.Ordinal) || text.Length == 0;
            lines = text.Length == 0 ? new List<string>() : Regex.Split(text, @"\r?\n").ToList();
            if (endsWithNewline && lines.Count != 0) lines.RemoveAt(lines.Count - 1);
        }

        private int Find(string key, bool skipEmpty = false)
        {
            string renamedKey = null;
            if (renamedKeys != null) renamedKeys.TryGetValue(key, out renamedKey);
            var comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                var match = Assignment.Match(lines[i]);
                if (!match.Success) continue;
                string name = match.Groups["key"].Value;
                if (String.Equals(name, key, comparison) || String.Equals(name, renamedKey, comparison))
                {
                    if (!skipEmpty || !String.IsNullOrWhiteSpace(match.Groups["value"].Value)) return i;
                }
            }
            return -1;
        }

        public string Get(string key)
        {
            return GetEntry(key) ?? "default";
        }

        internal string GetEntry(string key, bool skipEmpty = false)
        {
            int index = Find(key, skipEmpty);
            return index < 0 ? null : Assignment.Match(lines[index]).Groups["value"].Value.Trim();
        }

        public void Set(string section, string key, string value)
        {
            int index = Find(key);
            if (index >= 0)
            {
                var part = Assignment.Match(lines[index]).Groups["value"];
                lines[index] = lines[index].Substring(0, part.Index) + value +
                    lines[index].Substring(part.Index + part.Length);
                return;
            }
            var line = key + " = " + value;
            if (section == null) { lines.Add(line); return; }
            int start = lines.FindIndex(s => s.Trim() == "[" + section + "]");
            if (start < 0)
            {
                if (lines.Count > 0) lines.Add("");
                lines.Add("[" + section + "]");
                lines.Add(line);
                return;
            }
            int end = start + 1;
            while (end < lines.Count && !lines[end].TrimStart().StartsWith("[", StringComparison.Ordinal)) end++;
            while (end > start + 1 && String.IsNullOrWhiteSpace(lines[end - 1])) end--;
            lines.Insert(end, line);
        }

        internal void Remove(string key)
        {
            int index;
            while ((index = Find(key)) >= 0) lines.RemoveAt(index);
        }

        internal string SectionValue(string section, string key, string value = null)
        {
            int start = lines.FindIndex(line => line.Trim().Equals("[" + section + "]", StringComparison.OrdinalIgnoreCase));
            if (start < 0)
            {
                if (value != null)
                {
                    if (lines.Count != 0) lines.Add("");
                    lines.Add("[" + section + "]");
                    lines.Add(key + " = " + value);
                }
                return null;
            }
            int end = start + 1;
            while (end < lines.Count && !lines[end].TrimStart().StartsWith("[", StringComparison.Ordinal)) end++;
            for (int i = end - 1; i > start; i--)
            {
                var match = Assignment.Match(lines[i]);
                if (!match.Success || !String.Equals(match.Groups["key"].Value, key, StringComparison.OrdinalIgnoreCase)) continue;
                var part = match.Groups["value"];
                if (value != null) lines[i] = lines[i].Substring(0, part.Index) + value + lines[i].Substring(part.Index + part.Length);
                return part.Value.Trim();
            }
            if (value != null) lines.Insert(end, key + " = " + value);
            return null;
        }

        public string Text()
        {
            return String.Join(newline, lines) + (endsWithNewline && lines.Count != 0 ? newline : "");
        }
    }

    internal sealed partial class GameFiles
    {
        private const string Title = "game_scarlett_master.exe";
        private static readonly string[] Runtimes = { "larp", "larp-zhCN" };
        public static readonly string[] PromptStyles = { "auto", "xbox", "playstation", "keys" };
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly Regex CrashHeader = new Regex(
            @"^unix time (?<time>\d+), process \d+\r?\n(?<reason>[^\r\n]+)", RegexOptions.Multiline);
        private static readonly Regex ExceptionCode = new Regex(@"unhandled exception (?<code>0x[0-9a-f]+)", RegexOptions.IgnoreCase);
        public readonly string Root;
        public readonly SaveLibrary Saves;
        // The modern stock launch scripts ignore save_profile from enhanced setups.
        private bool ModernStockOptions
        {
            get
            {
                var script = RuntimeUpdate.Fingerprint(ScriptPath);
                if (StableWindows.ModernStock(StableWindows.Kind(script))) return true;
                var identity = OfficialRuntimeIdentity.Read(OfficialIdentityPath);
                return identity != null && StableWindows.Eq(script, identity.ScriptHash);
            }
        }
        public string SaveProfileId { get { if(ModernStockOptions)return SaveLibrary.DefaultId; return new IniDocument(ReadText(OptionsPath), true).Get("save_profile").ToLowerInvariant(); } }
        public string TitleDataPath
        {
            get
            {
                string id = SaveProfileId;
                return Saves.TitleDirectory(SaveLibrary.IsId(id) && Saves.Ready(id) ? id : SaveLibrary.DefaultId);
            }
        }
        public string SettingsPath { get { return Path.Combine(TitleDataPath, "settings.ini"); } }
        public string OptionsPath { get { return Path.Combine(Root, "options.ini"); } }
        public string LogPath { get { return Path.Combine(Root, "logs", "play.log"); } }
        public string CrashPath { get { return Path.Combine(TitleDataPath, "crashes.log"); } }
        public string SavePath { get { return Path.Combine(TitleDataPath, "saves"); } }
        public string CachePath { get { return Path.Combine(Root, "cache"); } }
        public string ScriptPath { get { return Path.Combine(Root, "bin", "launch.ps1"); } }
        public string RuntimeBackupPath { get { return Path.Combine(Root, "bin", "larp.previous.bak"); } }
        public string RuntimeVersionsPath { get { return Path.Combine(Root, "bin", ".larp-releases.ini"); } }
        private string GameDirPath { get { return Path.Combine(Root, "game-dir.txt"); } }

        public GameFiles(string root)
        {
            Root = Path.GetFullPath(root);
            Saves = new SaveLibrary(Root);
        }

        public static string RuntimeName(bool chinese) { return (chinese ? Runtimes[1] : Runtimes[0]) + ".exe"; }
        public string RuntimePath(bool chinese) { return Path.Combine(Root, "bin", RuntimeName(chinese)); }

        public string GameDirectory()
        {
            var saved = ReadText(GameDirPath).Split(new[] { '\r', '\n' })[0].Trim();
            return saved.Length == 0 && ValidGame(Root) ? Root : saved;
        }

        public static bool ValidGame(string folder)
        {
            return !String.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder, Title));
        }

        public string SetGameDirectory(string folder)
        {
            folder = Path.GetFullPath(folder);
            if (!ValidGame(folder)) throw new IOException(UiText.T("该目录里没有 ") + Title + "。");
            var old = ReadText(GameDirPath);
            if (!String.Equals(old.Trim(), folder, StringComparison.OrdinalIgnoreCase))
                WriteText(GameDirPath, old, folder + Environment.NewLine, new UTF8Encoding(true));
            return folder;
        }

        // Keep accepting the legacy spellings from the catalog after F10 rewrites these keys in v1.2.4.
        private static readonly Dictionary<string, string> RenamedGraphicsKeys = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "lod_scale", "object_detail_distance" },
            { "tex_lod_scale_global", "texture_distance_all" },
            { "tex_lod_scale_mat_high", "texture_distance_high_mat" },
            { "tex_lod_scale_mat_med", "texture_distance_medium_mat" },
            { "tex_lod_scale_mat_low", "texture_distance_low_mat" },
            { "tex_lod_scale_buildings", "texture_distance_buildings" },
            { "tex_lod_scale_objects", "texture_distance_objects" },
            { "tex_lod_scale_hd", "texture_distance_hd_models" },
            { "tex_lod_scale_orphan_hd", "texture_distance_lone_hd" },
            { "tex_lod_scale_lod", "texture_distance_distant" },
            { "tex_lod_scale_slod1", "texture_distance_far_1" },
            { "tex_lod_scale_slod2", "texture_distance_far_2" },
            { "tex_lod_scale_slod3", "texture_distance_far_3" },
            { "tex_lod_scale_slod4", "texture_distance_far_4" },
            { "max_tex_upgrades_per_frame", "texture_upgrades_a_frame" },
            { "decoration_resolution_shift", "decoration_texture_shift" },
            { "manual_mip_bias", "texture_level_bias" },
            { "ped_max_texture_quality", "people_texture_limit" },
            { "ped_prop_max_texture_quality", "people_props_texture_limit" },
            { "vehicle_max_texture_quality", "vehicle_texture_limit" },
            { "weapon_max_texture_quality", "weapon_texture_limit" }
        };

        public IniDocument ReadGraphics()
        {
            string path = SettingsPath;
            return new IniDocument(ReadText(path), renamedKeys: RenamedGraphicsKeys) { SourcePath = path };
        }
        public string FrameOverride() { return new IniDocument(ReadText(OptionsPath), true).GetEntry("frame_rate") ?? (ModernStockOptions?"60":"default"); }

        public void ClearFrameOverride()
        {
            RequireEnhancedScript();
            var document = new IniDocument(ReadText(OptionsPath), true);
            document.Set(null, "frame_rate", "default");
            WriteText(OptionsPath, document.Original, document.Text());
        }

        // UI-only preference. Unsupported scripts reject extra options.ini keys; never write them there.
        private string PendingPromptPath { get { return Path.Combine(Root, ".larp-launcher", "prompt-choice.ini"); } }
        internal int RememberedPrompt()
        {
            try {
                var f = new FileInfo(PendingPromptPath);
                if (!f.Exists || f.Length > 80) return -1;
                string value = ReadText(f.FullName).Trim();
                return Array.FindIndex(PromptStyles, style => Same(style, value));
            }
            catch (IOException) { return -1; }
            catch (UnauthorizedAccessException) { return -1; }
            catch (DecoderFallbackException) { return -1; }
        }
        private static string CheckedPrompt(int index)
        {
            if (index < 0 || index >= PromptStyles.Length) throw new ArgumentOutOfRangeException("index");
            return PromptStyles[index];
        }
        internal void RememberPrompt(int selection)
        {
            string value = CheckedPrompt(selection);
            WriteText(PendingPromptPath, ReadText(PendingPromptPath), value + Environment.NewLine);
        }
        internal void ClearRememberedPrompt()
        {
            if (RememberedPrompt() >= 0) WriteText(PendingPromptPath, ReadText(PendingPromptPath), "");
        }

        public int PromptStyle()
        {
            var value = new IniDocument(ReadText(OptionsPath), true).Get("prompt_style");
            return Math.Max(0, Array.FindIndex(PromptStyles, style => Same(style, value)));
        }

        public void SetPromptStyle(int selection)
        {
            RequireEnhancedScript();
            var document = new IniDocument(ReadText(OptionsPath), true);
            document.Set(null, "prompt_style", CheckedPrompt(selection));
            WriteText(OptionsPath, document.Original, document.Text());
        }

        public void SelectSaveProfile(string id)
        {
            WithSaveSelectionLock(delegate
            {
                RequireEnhancedScript();
                if (!SaveLibrary.IsId(id) || !Saves.Ready(id)) throw new IOException(UiText.T("这份存档档案已不存在。"));
                var document = new IniDocument(ReadText(OptionsPath), true);
                document.Set(null, "save_profile", id);
                WriteText(OptionsPath, document.Original, document.Text());
            });
        }

        public void SaveGraphics(IEnumerable<GraphicsOption> catalog, IniDocument baseline, IDictionary<string, string> changes)
        {
            if (changes.Count == 0) return;
            string profile;
            string path = ActiveGraphicsPath(out profile);
            if (!String.Equals(path, baseline.SourcePath, StringComparison.OrdinalIgnoreCase))
                throw new IOException(UiText.T("当前存档档案与编辑时不同。请重新读取后再保存，不会写入其他档案。"));
            var current = new IniDocument(ReadText(path), renamedKeys: RenamedGraphicsKeys);
            foreach (var option in catalog)
            {
                string value;
                if (!changes.TryGetValue(option.Key, out value)) continue;
                if (!option.Accepts(value)) throw new IOException(option.Name + UiText.T("的值无效。"));
                string onDisk = current.Get(option.Key);
                if (!Same(onDisk, baseline.Get(option.Key)) && !Same(onDisk, value))
                    throw new IOException(UiText.T("游戏或其他程序修改了“") + option.Name + UiText.T("”。请重新读取设置后再修改。"));
                current.Set(option.Section, option.Key, value);
            }
            WithGraphicsLock(profile, delegate { SaveRecoverable(path, profile, current.Original, current.Text()); });
        }

        private static bool Same(string l, string r)
        {
            return String.Equals(l, r, StringComparison.OrdinalIgnoreCase);
        }

        public bool IsGameRunning()
        {
            foreach (string name in Runtimes)
            {
                var target = Path.Combine(Root, "bin", name + ".exe");
                foreach (var process in Process.GetProcessesByName(name))
                {
                    using (process)
                    {
                        try
                        {
                            if (!process.HasExited && Same(process.MainModule.FileName, target)) return true;
                        }
                        catch (Win32Exception)
                        {
                            if (!process.HasExited) return true;
                        }
                        catch (InvalidOperationException) { }
                    }
                }
            }
            return false;
        }

        public ProcessStartInfo LaunchInfo(bool chinese, bool seriesS, bool intro, bool builtInLanguage = false, bool namedHome = false,
            bool noMods = false, int? cardBudget = null)
        {
            string powershell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            ScriptKind kind=DetectScript();
            if(kind!=ScriptKind.Enhanced && !StableWindows.Stock(kind))throw new IOException(UiText.T("未识别启动脚本，未生成启动命令。"));
            if (cardBudget.HasValue && (kind != ScriptKind.Stock130 || cardBudget.Value < 3072 || cardBudget.Value > 1048576))
                throw new IOException(EditorField.L("当前运行库或显存预算不适用。", "The runtime or VRAM budget does not support protection."));
            if(StableWindows.Stock(kind) && chinese)throw new IOException(UiText.T("官方标准脚本不支持指定中文参数。"));
            string language = StableWindows.Stock(kind)?"":builtInLanguage ? (chinese ? " -RuntimeLanguage zh-CN" : " -RuntimeLanguage en") :
                (chinese ? " -Chinese" : "");
            bool useAdapter = namedHome && !StableWindows.UsesOfficialScript(kind);
            bool forceSeriesX = namedHome && kind == ScriptKind.Stock131Rc3 && !seriesS;
            string path = useAdapter ? HomeAdapter(kind, chinese && !builtInLanguage) : ScriptPath;
            string arguments = language + (seriesS ? " -SeriesS" : "") + (intro ? " -Intro" : "");
            var start = new ProcessStartInfo(powershell, "-NoProfile -ExecutionPolicy Bypass " + TunedStartArguments(path, kind, useAdapter, arguments, noMods, cardBudget, forceSeriesX))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Root
            };
            if (String.IsNullOrWhiteSpace(start.EnvironmentVariables["RUST_LOG"]))
                start.EnvironmentVariables["RUST_LOG"] = "warn,larp_gpu::host=info,larp_gpu::pipeline::make=info";
            else if (StableWindows.ModernStock(kind))
            {
                string filter = start.EnvironmentVariables["RUST_LOG"];
                // Inherited levels such as "warn" suppress the measurements used by the monitor.
                if (!filter.Split(',').Any(part => Regex.IsMatch(part.Trim(), @"^larp_gpu::host=(info|debug|trace)$", RegexOptions.IgnoreCase)))
                    start.EnvironmentVariables["RUST_LOG"] = filter + ",larp_gpu::host=info";
            }
            if (cardBudget.HasValue) start.EnvironmentVariables["RUST_LOG"] += ",larp_gpu::cardmem=info";
            return start;
        }

        internal static string ReadText(string path)
        {
            try
            {
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(file, Utf8, true))
                    return reader.ReadToEnd();
            }
            catch (FileNotFoundException) { return ""; }
            catch (DirectoryNotFoundException) { return ""; }
        }

        public string LogTail()
        {
            var output = new StringBuilder();
            AppendTail(output, LogPath, false);
            AppendTail(output, LogPath + ".err", true);
            return Regex.Replace(output.ToString(), "\u001B\\[[0-?]*[ -/]*[@-~]", "");
        }

        public string LatestCrash(out DateTimeOffset time)
        {
            time = default(DateTimeOffset);
            var text = new StringBuilder();
            AppendTail(text, CrashPath, false);
            var entries = CrashHeader.Matches(text.ToString());
            if (entries.Count == 0) return null;
            var latest = entries[entries.Count - 1];
            long seconds;
            if (!Int64.TryParse(latest.Groups["time"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out seconds) ||
                seconds < 0 || seconds > DateTimeOffset.MaxValue.ToUnixTimeSeconds()) return null;
            time = DateTimeOffset.FromUnixTimeSeconds(seconds);
            string reason = latest.Groups["reason"].Value;
            if (reason.IndexOf("host GPU failure", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var code = Regex.Match(reason, @"device removed: .*?\((0x[0-9a-f]+)\)", RegexOptions.IgnoreCase);
                return code.Success ? UiText.T("显卡设备中断（") + code.Groups[1].Value + "）" : UiText.T("显卡设备中断");
            }
            var exception = ExceptionCode.Match(reason);
            return exception.Success ? UiText.T("游戏报告未处理的异常（") + exception.Groups["code"].Value + "）" : UiText.T("Larp 记录了异常退出");
        }

        internal static void AppendTail(StringBuilder to, string path, bool error)
        {
            try
            {
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    const int maxBytes = 36000;
                    file.Position = Math.Max(0, file.Length - maxBytes);
                    using (var reader = new StreamReader(file, Encoding.UTF8, true))
                    {
                        if (file.Position > 0) reader.ReadLine();
                        var text = reader.ReadToEnd();
                        if (text.Length > 0)
                        {
                            if (error && to.Length > 0) to.AppendLine().AppendLine(UiText.T("──────── 运行诊断 ────────"));
                            to.Append(text);
                        }
                    }
                }
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (UnauthorizedAccessException) { if (!error || File.Exists(path)) throw; }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool MoveFileEx(string existing, string destination, uint flags);

        internal static void WriteText(string path, string expected, string content, Encoding encoding = null)
        {
            if (String.Equals(expected, content, StringComparison.Ordinal)) return;
            WriteObservedText(path, content, encoding ?? Utf8, delegate
            {
                return String.Equals(ReadText(path), expected, StringComparison.Ordinal);
            });
        }

        private static void WriteObservedText(string path, string content, Encoding encoding, Func<bool> matches)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, content, encoding);
                if (!matches())
                    throw new IOException(UiText.T("配置文件刚被其他程序修改。请重新读取后再保存。"));
                const uint replaceExisting = 1, writeThrough = 8;
                if (!MoveFileEx(temporary, path, replaceExisting | writeThrough))
                    throw new IOException(UiText.T("无法写入 ") + Path.GetFileName(path) + "。", new Win32Exception());
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
    }
}
