using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace LarpLauncher
{
    internal sealed class SettingsDiagnosis
    {
        private const string Overrides = "; fixed by the environment:";
        private static readonly Regex SessionStart = new Regex(@"^build\s{2,}\S");
        private static readonly Regex Summary = new Regex(
            @"^settings\s{2,}(?<path>.+?\.ini):\s*(?:(?<count>\d+ of \d+) options set:\s*|(?<default>every option at default[^;]*))(?<rest>.*)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Pair = new Regex(
            @"(?:^|,\s*)(?<key>[A-Za-z0-9_]+)=(?<value>.+?)(?=,\s*[A-Za-z0-9_]+=|$)", RegexOptions.CultureInvariant);
        private static readonly Regex Warning = new Regex(
            @"\bsettings:\s*(?<path>.+?\.ini)\s+line\s+(?<line>\d+):\s*(?<message>.+), ignored\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Rejected = new Regex(@"^" + (char)96 + @"(?<value>.*?)" + (char)96 + @" is not a value of (?<key>[A-Za-z0-9_]+)");
        private static readonly Regex Unknown = new Regex(@"^unknown key " + (char)96 + @"(?<key>.*?)" + (char)96);
        private static readonly Regex FileWarning = new Regex(@"\bsettings:\s*(?<path>.+?\.ini) (?<message>not (?:read|written) .*, the defaults are used)");
        private static readonly Regex Generation = new Regex(@"\blarp_gpu::[^ :]+:\s+(?:(?:DLSS|FSR|MVFG|DittoSR) )?frame generation: (?:on\b|off\b|[^;]+; the title's frames are presented as they are)");

        internal string ConfigPath, Count;
        internal bool Defaults;
        internal readonly Dictionary<string, string> Loaded = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        internal readonly Dictionary<string, string> Fixed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        internal readonly List<string> Issues = new List<string>();
        internal readonly string[] Evidence = new string[6];

        internal static SettingsDiagnosis Parse(string stdout, string stderr)
        {
            var report = new SettingsDiagnosis();
            string[] lines = stdout.Split('\n');
            int start = Array.FindLastIndex(lines, line => SessionStart.IsMatch(line)) + 1;
            foreach (string line in lines.Skip(start))
            {
                string clean = line.TrimEnd('\r');
                var match = Summary.Match(clean);
                if (match.Success)
                {
                    report.ConfigPath = match.Groups["path"].Value;
                    report.Count = match.Groups["count"].Value;
                    report.Defaults = match.Groups["default"].Success;
                    report.Loaded.Clear();
                    report.Fixed.Clear();
                    var pieces = match.Groups["rest"].Value.Split(new[] { Overrides }, 2, StringSplitOptions.None);
                    ReadPairs(pieces[0], report.Loaded);
                    if (pieces.Length == 2) ReadPairs(pieces[1], report.Fixed);
                }
                report.ReadEvidence(clean);
            }

            foreach (string line in lines.Skip(start).Concat(stderr.Split('\n')))
            {
                string clean = line.TrimEnd('\r');
                report.ReadIssue(clean);
            }
            // stderr is separate while the game runs. Its latest messages may be newer than stdout.
            foreach (string line in stderr.Split('\n')) report.ReadEvidence(line.TrimEnd('\r'));
            return report;
        }

        private static void ReadPairs(string text, Dictionary<string, string> target)
        {
            foreach (Match match in Pair.Matches(text.Trim()))
                target[match.Groups["key"].Value] = match.Groups["value"].Value.Trim();
        }

        private void ReadIssue(string line)
        {
            Match match = Warning.Match(line);
            string issue;
            if (match.Success)
            {
                if (!IsConfig(match.Groups["path"].Value)) return;
                string source = match.Groups["path"].Value + " #" + match.Groups["line"].Value + "  ";
                string message = match.Groups["message"].Value;
                var rejected = Rejected.Match(message);
                var unknown = Unknown.Match(message);
                if (rejected.Success)
                    issue = source + UiText.T("值无效") + "  " + rejected.Groups["key"].Value + " = " + rejected.Groups["value"].Value;
                else if (unknown.Success)
                    issue = source + UiText.T("未知键") + "  " + unknown.Groups["key"].Value;
                else if (message.StartsWith("not a ", StringComparison.Ordinal))
                    issue = source + UiText.T("格式错误，预期为 键 = 值");
                else
                    issue = source + message;
            }
            else
            {
                match = FileWarning.Match(line);
                if (!match.Success || !IsConfig(match.Groups["path"].Value)) return;
                issue = match.Groups["path"].Value + "  " + match.Groups["message"].Value;
            }
            if (!Issues.Contains(issue)) Issues.Add(issue);
        }

        private bool IsConfig(string path)
        {
            return ConfigPath == null || String.Equals(path.Replace('/', '\\'), ConfigPath.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase);
        }

        private void ReadEvidence(string line)
        {
            if (line.StartsWith("settings       the title's first settings apply:", StringComparison.Ordinal)) Evidence[0] = line;
            else if (line.StartsWith("resolution     the title's output size this run:", StringComparison.Ordinal)) Evidence[1] = line;
            else if (line.StartsWith("frame rate     the title's settings held a cap of ", StringComparison.Ordinal)) Evidence[2] = line;
            else if (line.IndexOf("streamed memory: the title's pool budget lowered from ", StringComparison.Ordinal) >= 0 ||
                line.IndexOf("streamed memory: the budget asked for (", StringComparison.Ordinal) >= 0) Evidence[3] = line;
            else if (Generation.IsMatch(line)) Evidence[4] = line;
            else if (line.IndexOf("loaded custom controls.ini", StringComparison.Ordinal) >= 0 ||
                line.IndexOf("no controls.ini found (default keybinds in use)", StringComparison.Ordinal) >= 0) Evidence[5] = line;
        }

        internal string FormatReport()
        {
            var text = new StringBuilder();
            if (ConfigPath == null) text.AppendLine(UiText.T("日志中没有可确认的启动设置摘要。"));
            else
            {
                text.AppendLine(ConfigPath);
                if (Defaults) text.AppendLine(UiText.T("日志记录的文件设置均为默认值。"));
                else text.AppendLine(UiText.T("日志记录的已读取项") + "  " + Count.Replace(" of ", " / "));
            }

            AppendSection(text, UiText.T("已读入的自定义值"),
                Loaded.Where(p => !Fixed.ContainsKey(p.Key)).Select(p => p.Key + " = " + p.Value),
                UiText.T("未记录已读入的自定义值。"));
            AppendSection(text, UiText.T("被启动参数或环境变量固定"),
                Fixed.Select(p =>
                {
                    string requested;
                    return p.Key + " = " + p.Value + (Loaded.TryGetValue(p.Key, out requested)
                        ? "  [" + UiText.T("文件值") + " " + requested + "]" : "");
                }),
                UiText.T("日志中没有记录覆盖。"));
            AppendSection(text, UiText.T("被忽略的设置和文件问题"), Issues, UiText.T("已读取的日志中没有这类警告。"));
            AppendSection(text, UiText.T("运行库日志证据"), Evidence.Where(l => l != null), UiText.T("运行库尚未写入可识别的生效记录。"));
            return text.ToString().TrimEnd();
        }

        private static void AppendSection(StringBuilder text, string title, IEnumerable<string> lines, string empty)
        {
            text.AppendLine().AppendLine(title);
            foreach (string line in lines.DefaultIfEmpty(empty)) text.Append("  ").AppendLine(line);
        }
    }

    internal sealed partial class GameFiles
    {
        internal string ReadSettingsDiagnosis()
        {
            string stdout = ReadDiagnosisLog(LogPath);
            string stderr = ReadDiagnosisLog(LogPath + ".err");
            if (stdout.Length == 0 && stderr.Length == 0) return UiText.T("启动一次游戏后，这里会显示运行库留下的设置记录。");
            string time = File.GetLastWriteTime(LogPath).ToString("yyyy-MM-dd HH:mm:ss");
            string date = File.Exists(LogPath) ? UiText.T("日志更新时间") + "  " + time + Environment.NewLine : "";
            return date + SettingsDiagnosis.Parse(stdout, stderr).FormatReport();
        }

        internal static string ReadDiagnosisLog(string path)
        {
            const int sample = 512 * 1024;
            try
            {
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(file, Encoding.UTF8, true, 4096, true))
                {
                    long length = file.Length;
                    var buffer = new char[sample + 1];
                    int count = reader.ReadBlock(buffer, 0, buffer.Length);
                    if (count <= sample) return new string(buffer, 0, count);
                    var head = new string(buffer, 0, count);
                    int end = head.LastIndexOf('\n');
                    var encoding = reader.CurrentEncoding;
                    long tail = Math.Max(0, length - sample);
                    if (encoding is UnicodeEncoding) tail -= tail % 2;
                    if (encoding is UTF32Encoding) tail -= tail % 4;
                    file.Position = tail;
                    using (var suffixReader = new StreamReader(file, encoding, false))
                    {
                        count = suffixReader.ReadBlock(buffer, 0, sample);
                        int first = Array.IndexOf(buffer, '\n', 0, count);
                        return (end < 0 ? "" : head.Substring(0, end + 1)) +
                            (first < 0 ? "" : new string(buffer, first + 1, count - first - 1));
                    }
                }
            }
            catch (FileNotFoundException) { return ""; }
            catch (DirectoryNotFoundException) { return ""; }
        }
    }
}
