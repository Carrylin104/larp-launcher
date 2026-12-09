using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace LarpLauncher
{
    internal static class LocalFiles
    {
        internal static string ExportName(string name, string fallback, string extension)
        {
            var invalid = Path.GetInvalidFileNameChars();
            string clean = new string((name ?? "").Select(c => invalid.Contains(c) || Char.IsControl(c) ? '_' : c).Take(80).ToArray()).Trim(' ', '.');
            if (clean.Length == 0) clean = fallback;
            if (Regex.IsMatch(clean, @"^(?:CON|PRN|AUX|NUL|COM[¹²³1-9]|LPT[¹²³1-9])(?:\.|$)", RegexOptions.IgnoreCase)) clean = "_" + clean;
            return clean + extension;
        }

        internal static void RequireRegular(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException(UiText.T("目录或文件包含链接，操作已取消。"));
        }

        internal static IEnumerable<FileInfo> Files(string directory)
        {
            if (!Directory.Exists(directory)) yield break;
            RequireRegular(directory);
            var folders = new Stack<DirectoryInfo>();
            folders.Push(new DirectoryInfo(directory));
            while (folders.Count > 0)
            {
                var next = folders.Pop();
                RequireRegular(next.FullName);
                foreach (var item in next.EnumerateFileSystemInfos())
                {
                    RequireRegular(item.FullName);
                    var folder = item as DirectoryInfo;
                    if (folder != null) folders.Push(folder);
                    else yield return (FileInfo)item;
                }
            }
        }

        internal static string Size(long bytes)
        {
            if (bytes >= 1073741824) return (bytes / 1073741824d).ToString("0.##") + " GiB";
            if (bytes >= 1048576) return (bytes / 1048576d).ToString("0.##") + " MiB";
            return (bytes / 1024d).ToString("0.#") + " KiB";
        }

        internal static void WriteNew(string path, Action<Stream> write)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) write(stream);
                if (File.Exists(path))
                {
                    RequireRegular(path);
                    File.Replace(temp, path, null);
                }
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        internal static void RemoveTree(string directory)
        {
            RequireRegular(directory);
            foreach (var item in new DirectoryInfo(directory).EnumerateFileSystemInfos())
            {
                RequireRegular(item.FullName);
                if (item is DirectoryInfo) RemoveTree(item.FullName);
                else item.Delete();
            }
            Directory.Delete(directory);
        }
    }

    internal sealed partial class GameFiles
    {
        internal long CacheSize() { return LocalFiles.Files(CachePath).Sum(file => file.Length); }

        internal void ClearCache()
        {
            if (IsGameRunning()) throw new IOException(UiText.T("请先退出游戏。"));
            if (!Directory.Exists(CachePath)) return;
            LocalFiles.RequireRegular(Root);
            CacheSize(); // Validate the entire tree before changing its name.
            if (IsGameRunning()) throw new IOException(UiText.T("请先退出游戏。"));
            string retired = Path.Combine(Root, ".cache-clearing-" + Guid.NewGuid().ToString("N"));
            Directory.Move(CachePath, retired);
            try { LocalFiles.RemoveTree(retired); }
            catch (Exception error)
            {
                if (!Directory.Exists(CachePath) && Directory.Exists(retired)) Directory.Move(retired, CachePath);
                throw new IOException(UiText.T("缓存未能完全清理。请关闭正在使用缓存的程序后重试。"), error);
            }
        }

        internal Dictionary<int, DateTime> VerifiedGameProcesses()
        {
            var matches = new Dictionary<int, DateTime>();
            foreach (string name in Runtimes)
                foreach (var process in Process.GetProcessesByName(name))
                    using (process)
                        if (IsVerifiedProcess(process))
                            try { matches.Add(process.Id, process.StartTime); }
                            catch (InvalidOperationException) { }
                            catch (Win32Exception) { }
            return matches;
        }

        private bool IsVerifiedProcess(Process process)
        {
            try
            {
                string name = process.ProcessName;
                return !process.HasExited && Runtimes.Contains(name, StringComparer.OrdinalIgnoreCase) &&
                    Same(process.MainModule.FileName, Path.Combine(Root, "bin", name + ".exe"));
            }
            catch (Win32Exception) { return false; }
            catch (InvalidOperationException) { return false; }
        }

        internal int StopProcesses(IDictionary<int, DateTime> confirmed)
        {
            int stopped = 0;
            var failures = new List<int>();
            foreach (var entry in confirmed)
            {
                try
                {
                    using (var process = Process.GetProcessById(entry.Key))
                    {
                        if (!IsVerifiedProcess(process) || process.StartTime != entry.Value) continue;
                        process.Kill();
                        stopped++;
                    }
                }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
                catch (Win32Exception) { failures.Add(entry.Key); }
            }
            if (failures.Count != 0)
                throw new IOException(UiText.T("部分游戏进程无法结束。") + "  PID " + String.Join(", ", failures));
            return stopped;
        }
    }

    internal static class SupportReport
    {
        private static readonly Regex Warnings = new Regex(
            @"\b(?:WARN(?:ING)?|ERROR|FATAL)\s+(?:larp[_:\w]+|[^\s:]+:)|^\s*(?:WARN(?:ING)?|ERROR|FATAL)\b|\b0x887a[0-9a-f]{4}\b|\b(?:panicked at|unhandled exception|device removed)\b|\bsettings:.*\bignored\b|\bmod\b.*\bfailed\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex AnsiLog = new Regex("\u001b\\[[0-?]*[ -/]*[@-~]");

        // Unquoted paths can contain spaces. Stop at message punctuation and parenthesized
        // metadata, while retaining common directory names such as Program Files (x86).
        private const string PathBody = @"(?:(?!(?:\s+\((?!(?:x86|x64)\))|\s+—|\s+-\s))[^,\r\n""'<>|:;])+";
        private const string WinRoot = @"(?:[a-z]:[\\/]|\\\\(?:\?\\(?:[a-z]:[\\/]|UNC\\)|(?=[^\\\r\n]+\\[^\\\r\n]+\\)))";

        internal static string FilterLog(string text)
        {
            return String.Join(Environment.NewLine, text.Split('\n').Where(line => Warnings.IsMatch(line)).Select(line => line.TrimEnd('\r')));
        }

        internal static string ReadWarnings(string path)
        {
            const int headCount = 70, tailCount = 350;
            var head = new List<string>();
            var tail = new Queue<string>();
            var headSet = new HashSet<string>(StringComparer.Ordinal);
            int omitted = 0;
            foreach (string raw in SessionPerformance.Lines(path).Concat(SessionPerformance.Lines(path + ".err")))
            {
                string line = AnsiLog.Replace(raw, "");
                if (!Warnings.IsMatch(line)) continue;
                if (line.Length > 1500) line = line.Substring(0, 1500) + "…";
                if (head.Count < headCount)
                {
                    if (headSet.Add(line)) head.Add(line);
                    continue;
                }
                if (headSet.Contains(line)) continue;
                tail.Enqueue(line);
                if (tail.Count <= tailCount) continue;
                tail.Dequeue();
                omitted++;
            }
            if (omitted != 0) head.Add(String.Format(UiText.T("… 已折叠中间 {0} 条重复或较早的警告／错误 …"), omitted));
            return String.Join(Environment.NewLine, head.Concat(tail));
        }

        internal static string CrashHint(string text)
        {
            var last = Regex.Matches(text ?? "", @"\b0x(?:887a(?:000[4567]|0020)|c0000005)\b", RegexOptions.IgnoreCase).Cast<Match>().LastOrDefault();
            if (last == null) return "";
            string code = last.Value.ToUpperInvariant().Replace("0X", "0x");
            string reason;
            switch (code)
            {
                case "0xC0000005": return code + "  " + UiText.T("内存访问冲突。可先停用 Mod，对照运行库和游戏版本。");
                case "0x887A0004": return code + "  " + UiText.T("所请求的图形功能不受支持。请核对运行库、显卡和驱动。");
                case "0x887A0005": reason = UiText.T("显卡设备失效或已被移除"); break;
                case "0x887A0006": reason = UiText.T("显卡设备停止响应"); break;
                case "0x887A0007": reason = UiText.T("显卡设备已重置"); break;
                default: reason = UiText.T("显卡驱动内部错误"); break;
            }
            return code + "  " + reason + "。" + UiText.T("先停用 Mod 或叠加层对照，检查驱动和 GPU 超频。更新驱动后仍花屏时，可清理缓存再重试。");
        }

        internal static string Redact(string text, params string[] paths)
        {
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string hiddenPath = UiText.T("<本机路径>");
            string hiddenDirectory = UiText.T("<用户目录>");
            var flags = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
            // Quoted paths can also contain commas. Preserve both surrounding quotes.
            text = Regex.Replace(text, @"(?<quote>[""'])" + WinRoot + @"[^\r\n""'<>|]+?\k<quote>",
                m => m.Groups["quote"].Value + hiddenPath + m.Groups["quote"].Value, flags);
            foreach (string path in paths.Where(value => !String.IsNullOrWhiteSpace(value)).Distinct().OrderByDescending(value => value.Length))
            {
                string hidden = String.Equals(path, profile, StringComparison.OrdinalIgnoreCase) ? hiddenDirectory : hiddenPath;
                string pattern = String.Join(@"[\\/]", path.Replace('\\', '/').TrimEnd('/').Split('/').Select(Regex.Escape));
                text = Regex.Replace(text, pattern + @"(?![\w.-])(?:[\\/]" + PathBody + ")?", _ => hidden, flags);
            }
            text = Regex.Replace(text, WinRoot + PathBody, _ => hiddenPath, flags);
            text = Regex.Replace(text, @"\b(?:users|documents and settings)[\\/]" + PathBody, _ => hiddenDirectory, flags);
            if (!String.IsNullOrWhiteSpace(Environment.UserName))
                text = Regex.Replace(text, @"\b(?<field>user(?:name| name)?\s*[:=]\s*[""']?)" + Regex.Escape(Environment.UserName) + @"(?![\w-])",
                    m => m.Groups["field"].Value + UiText.T("<用户>"), flags);
            return text;
        }

        internal static string Capture(GameFiles game, bool separateChinese, HomeMachine hardware)
        {
            var report = new StringBuilder();
            string sha = RuntimeUpdate.Fingerprint(game.RuntimePath(separateChinese));
            report.AppendLine("Larp Launcher " + FileVersionInfo.GetVersionInfo(typeof(GameFiles).Assembly.Location).ProductVersion);
            report.AppendLine(DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture));
            report.AppendLine("OS  " + Environment.OSVersion.VersionString).AppendLine("GPU  " + hardware.Gpu + " | Driver  " + hardware.Driver);
            report.AppendLine("CPU  " + hardware.Cpu).AppendLine("RAM  " + hardware.Ram).AppendLine("Display  " + hardware.Screen);
            report.AppendLine("Runtime  " + (RuntimeUpdate.KnownVersion(sha) ?? RuntimeUpdate.ImportedVersion(game, sha) ?? UiText.T("未知版本")));
            report.AppendLine("SHA-256  " + (sha ?? "—")).AppendLine("Script  " + StableWindows.Describe(game.DetectScript()));
            report.AppendLine().AppendLine(UiText.T("设置生效诊断")).AppendLine(game.ReadSettingsDiagnosis());
            var crash = new StringBuilder();
            GameFiles.AppendTail(crash, game.CrashPath, false);
            report.AppendLine().AppendLine(UiText.T("最近崩溃记录")).AppendLine(crash.Length == 0 ? "—" : crash.ToString());
            string logs = game.LogTail();
            report.AppendLine(UiText.T("Mod 状态"));
            string mods = Path.Combine(game.Root, "mods");
            try
            {
                if (Directory.Exists(mods)) report.AppendLine(String.Join(", ", LocalFiles.Files(mods)
                    .Where(file => file.Extension.Equals(".dll", StringComparison.OrdinalIgnoreCase) || file.Extension.Equals(".asi", StringComparison.OrdinalIgnoreCase))
                    .Select(file => file.Name)));
            }
            catch (IOException e) { report.AppendLine(e.Message); }
            catch (UnauthorizedAccessException e) { report.AppendLine(e.Message); }
            report.AppendLine(String.Join(Environment.NewLine, GameFiles.ReadDiagnosisLog(game.LogPath).Split('\n').Select(line => line.TrimEnd('\r')).Where(line =>
                Regex.IsMatch(line, @"\bmod\b.*\b(?:loaded|failed|skipped|disabled)\b", RegexOptions.IgnoreCase))));
            report.AppendLine().AppendLine("play.log").AppendLine(logs);
            return Redact(report.ToString(), game.Root, game.GameDirectory(), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        }
    }

    internal sealed partial class LauncherWindow
    {
        private Button stopGame, clearCache;
        private TextBlock cacheStatus, crashHint;
        private CheckBox logWarnings;
        private bool onlyWarnings, measuringCache, clearingCache, collectingReport;
        private bool readingWarnings;
        private string warningStamp, warningText;

        private bool ConfirmAction(string message)
        {
            return MessageBox.Show(this, message, Title, MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
        }

        private void ForceStopGame()
        {
            var confirmed = game.VerifiedGameProcesses();
            if (confirmed.Count == 0) { Say(UiText.T("没有找到可确认路径的游戏进程。"), true); return; }
            if (!ConfirmAction(UiText.T("强制结束游戏会丢失尚未保存的进度。继续？"))) return;
            if (!ConfirmAction(UiText.T("再次确认结束本游戏目录下的进程") + "  PID " + String.Join(", ", confirmed.Keys) + "？")) return;
            int stopped = game.StopProcesses(confirmed);
            Say(UiText.T("已发出结束请求，进程数") + " " + stopped, false);
        }

        private async void MeasureCache()
        {
            if (measuringCache || clearingCache || cacheStatus == null) return;
            measuringCache = true;
            if (kpiCacheVal != null) kpiCacheVal.Text = "…";
            cacheStatus.Text = UiText.T("正在测量缓存大小…");
            try
            {
                long bytes = await Task.Run((Func<long>)game.CacheSize);
                if (cacheStatus == null) return;
                string formatted = LocalFiles.Size(bytes);
                if (kpiCacheVal != null)
                {
                    kpiCacheVal.Text = formatted;
                    cacheStatus.Text = EditorField.L("cache\\ · 清理后重编管线", "cache\\ · rebuilds on clear");
                }
                else cacheStatus.Text = UiText.T("着色器缓存") + "  " + formatted;
            }
            catch (Exception e) { if (cacheStatus != null) cacheStatus.Text = e.Message; }
            finally { measuringCache = false; }
        }

        private async void ClearCacheAction()
        {
            RequireIdle();
            if (clearingCache || updating || !ConfirmAction(UiText.T("清理 cache 目录？下次进游戏会重新编译着色器和管线，首次加载会更久。"))) return;
            await RunCacheOperation(() => { game.BackupCacheIfEnabled(); game.ClearCache(); },
                UiText.T("缓存已清理，下次启动会重新编译管线。"));
        }

        private async void ExportSupport(bool copy)
        {
            if (collectingReport) return;
            string destination = null;
            if (!copy)
            {
                var dialog = new SaveFileDialog { FileName = "larp-diagnostics-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), Filter = "ZIP (*.zip)|*.zip", AddExtension = true };
                if (dialog.ShowDialog(this) != true) return;
                destination = dialog.FileName;
            }
            collectingReport = true;
            try
            {
                bool chinese = UsesSeparateChineseRuntime;
                var machine = homeMachine;
                string report = await Task.Run(() => SupportReport.Capture(game, chinese, machine ?? HomeMachine.Read()));
                if (copy) Clipboard.SetText(report);
                else await Task.Run(() => LocalFiles.WriteNew(destination, stream =>
                {
                    using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                    using (var text = new StreamWriter(zip.CreateEntry("larp-diagnostics.txt").Open(), new UTF8Encoding(false)))
                        text.Write(report);
                }));
                Say(UiText.T(copy ? "脱敏诊断已复制。" : "脱敏诊断 ZIP 已保存。"), false);
            }
            catch (Exception e) { Say(e.Message, true); }
            finally { collectingReport = false; }
        }

        private void AddLogSupport(WrapPanel tools)
        {
            AddTool(tools, UiText.T("复制排障诊断"), delegate { ExportSupport(true); });
            AddTool(tools, UiText.T("打包排障诊断"), delegate { ExportSupport(false); });
            AddTool(tools, UiText.T("查看帧率历史"), ShowPerformanceHistory);
            AddTool(tools, EditorField.L("实测对比", "Compare sessions"), CompareSessionPerformance);
            AddCacheSnapshots(tools);
        }

        private async void RefreshWarnings()
        {
            if (readingWarnings) return;
            string stamp = File.GetLastWriteTimeUtc(game.LogPath).Ticks + "|" + File.GetLastWriteTimeUtc(game.LogPath + ".err").Ticks;
            if (warningStamp != stamp)
            {
                readingWarnings = true;
                try
                {
                    warningText = await Task.Run(() => SupportReport.ReadWarnings(game.LogPath));
                    warningStamp = stamp;
                }
                catch (IOException e) { if (onlyWarnings && tab == 2) Say(e.Message, true); }
                catch (UnauthorizedAccessException e) { if (onlyWarnings && tab == 2) Say(e.Message, true); }
                finally { readingWarnings = false; }
            }
            if (onlyWarnings && tab == 2 && log != null && warningStamp == stamp)
            {
                string text = String.IsNullOrEmpty(warningText) ? UiText.T("目前没有警告或错误。") : warningText;
                if (log.Text == text) return;
                log.Text = text;
                log.ScrollToEnd();
            }
        }

        private void UpdateSupportControls()
        {
            if (stopGame != null)
            {
                stopGame.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
                stopGame.IsEnabled = busy;
            }
            if (clearCache != null) clearCache.IsEnabled = !busy && !updating && !clearingCache;
            if (exportCache != null) exportCache.IsEnabled = restoreCache.IsEnabled = !busy && !updating && !clearingCache;
            if (launch != null && clearingCache) launch.IsEnabled = false;
        }
    }
}
