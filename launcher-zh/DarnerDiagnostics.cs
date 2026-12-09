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
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace LarpLauncher
{
    internal sealed class DarnerPerformance
    {
        private static readonly Regex Ansi = new Regex("\u001b\\[[0-?]*[ -/]*[@-~]");
        private static readonly Regex FrameStats = new Regex(@"darner_gpu::frame_times:.*? (\d+) frames, median ([0-9.]+) ms, p95 [0-9.]+, p99 ([0-9.]+)");
        private static readonly Regex Rate = new Regex(@"darner_gpu::host:\s+([0-9.]+) fps,\s+([0-9.]+) ms/frame");
        private static readonly Regex Draws = new Regex(@"([0-9]+) draws/frame");
        private static readonly Regex Pipelines = new Regex(@"\((\d+) being made\)");
        private static readonly Regex Memory = new Regex(@"(?:card.s own (\d+) MB in use of a budget of (\d+) MB|card.s own: budget (\d+) MB, in use (\d+) MB)");
        private static readonly Regex Startup = new Regex(@"(?:render phases are built|preload).*?\bms\s*=\s*([0-9.]+)", RegexOptions.IgnoreCase);
        internal readonly SessionPerformance Stats = new SessionPerformance();
        internal string LatestFps = "—", LatestFrameTime = "—", LatestP99 = "—", Pending = "—";
        internal int? Vram, Budget, Gpu;
        private long queueSince;
        internal long QueueSince { get { return Pending == "0" || Pending == "—" ? 0 : queueSince; } }

        internal static DarnerPerformance Read(string path, string preset)
        {
            var data = new DarnerPerformance();
            data.Stats.Preset = preset;
            data.Stats.StartedUtc = File.GetCreationTimeUtc(path).Ticks;
            int frames = 0;
            double fps = 0, median = 0, p99 = 0;
            long frameStamp = 0, rateStamp = 0;
            bool gameplay = false, sawStamp = false;
            foreach (string raw in SessionPerformance.Lines(path))
            {
                string line = Ansi.Replace(raw, "");
                long stamp = SessionPerformance.Stamp(line);
                if (stamp > 0 && !sawStamp) { data.Stats.StartedUtc = stamp; sawStamp = true; }
                var match = FrameStats.Match(line);
                if (match.Success)
                {
                    frames = (int)Number(match, 1);
                    median = Number(match, 2);
                    p99 = Number(match, 3);
                    frameStamp = stamp;
                    data.LatestP99 = match.Groups[3].Value + " ms";
                }
                match = Rate.Match(line);
                if (match.Success)
                {
                    fps = Number(match, 1);
                    rateStamp = stamp;
                    data.LatestFps = match.Groups[1].Value + " FPS";
                    data.LatestFrameTime = match.Groups[2].Value + " ms";
                    var remaining = Pipelines.Match(line);
                    if (remaining.Success) data.UpdateQueue(remaining.Groups[1].Value, stamp);
                    var draws = Draws.Match(line);
                    gameplay = (!draws.Success || Number(draws, 1) > 8) && data.Pending == "0";
                }
                if (frames > 0 && fps > 0)
                {
                    long distance = frameStamp - rateStamp;
                    if (frameStamp == 0 || rateStamp == 0 || Math.Abs(distance) <= TimeSpan.TicksPerSecond / 2)
                    {
                        if (gameplay)
                        {
                            data.Stats.Windows++;
                            data.Stats.Frames += frames;
                            data.Stats.Seconds += frames / fps;
                            data.Stats.WorstP99 = Math.Max(data.Stats.WorstP99, p99);
                            data.Stats.RecentFps = fps;
                            data.Stats.RecentMedian = median;
                            data.Stats.RecentP99 = p99;
                        }
                        frames = 0;
                        fps = 0;
                    }
                    else if (distance > 0) fps = 0;
                    else frames = 0;
                }
                match = Memory.Match(line);
                if (match.Success)
                {
                    bool usedFirst = match.Groups[1].Success;
                    data.Vram = (int)Number(match, usedFirst ? 1 : 4);
                    data.Budget = (int)Number(match, usedFirst ? 2 : 3);
                    if (data.Vram > (data.Stats.PeakVramMb ?? 0))
                    {
                        data.Stats.PeakVramMb = data.Vram;
                        data.Stats.VramBudgetAtPeakMb = data.Budget;
                    }
                }
                match = SessionPerformance.GpuBusy.Match(line);
                if (!match.Success) match = Regex.Match(line, @"the card about (\d+)% busy", RegexOptions.IgnoreCase);
                if (match.Success)
                {
                    data.Gpu = (int)Number(match, 1);
                    data.Stats.PeakGpuPercent = Math.Max(data.Stats.PeakGpuPercent ?? 0, data.Gpu.Value);
                }
                match = Startup.Match(line);
                if (match.Success) data.Stats.PipelineMs = Math.Max(data.Stats.PipelineMs ?? 0, Number(match, 1));
                if (line.Contains("every queued one is made")) data.UpdateQueue("0", stamp);
            }
            return data;
        }

        private void UpdateQueue(string remaining, long stamp)
        {
            Pending = remaining;
            if (stamp <= 0) return;
            if (remaining != "0" && queueSince == 0) queueSince = stamp;
            if (remaining == "0" && queueSince > 0 && stamp >= queueSince)
            {
                if (!Stats.PipelineQueueMs.HasValue) Stats.PipelineQueueMs = TimeSpan.FromTicks(stamp - queueSince).TotalMilliseconds;
                queueSince = 0;
            }
        }

        private static double Number(Match match, int group)
        {
            double number;
            return Double.TryParse(match.Groups[group].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out number) ? number : 0;
        }
    }

    internal sealed partial class LauncherWindow
    {
        private bool darnerOnlyWarnings, readingDarnerPerformance, archiveDarnerPerformance, finalDarnerRead;
        private DarnerPerformance darnerPerformance;
        private string darnerPerformanceLog, darnerRunPreset;
        private DateTime darnerPerformanceStamp, darnerStartedUtc;
        private TextBlock darnerPerformanceSummary, darnerResources, darnerCrashHint;
        private string DarnerHistoryPath { get { return IOPath("darner-frame-history.json"); } }

        private string DarnerCapturedCrash()
        {
            string path = Path.Combine(DarnerSaveLibrary().TitleDirectory(darnerProfile), "crashes.log");
            var output = new StringBuilder();
            GameFiles.AppendTail(output, path, false);
            string folder = Path.Combine(darnerHome, "logs");
            if (Directory.Exists(folder))
            {
                var crash = new DirectoryInfo(folder).EnumerateFiles("darner-*.crash.log")
                    .OrderByDescending(file => file.LastWriteTimeUtc).FirstOrDefault();
                if (crash != null) GameFiles.AppendTail(output, crash.FullName, false);
            }
            return output.ToString();
        }

        private string DarnerDiagnosis()
        {
            string path = DarnerRuntime.LatestLog(darnerHome);
            var content = new StringBuilder(EditorField.L("已保存的 Darner 设置", "Saved Darner settings")).AppendLine();
            foreach (var setting in darnerSaved.Where(item => item.Key != "DARNER_MENU_SETTINGS_VERSION").OrderBy(item => item.Key))
                content.Append(setting.Key).Append(" = ").AppendLine(setting.Value.Length == 0 ? EditorField.L("原生空值", "Explicit empty") : setting.Value);
            content.AppendLine().AppendLine(EditorField.L("最近启动记录的生效参数与覆盖", "Effective launch settings and overrides"));
            if (path == null) return content.AppendLine("—").ToString();
            foreach (string line in SessionPerformance.Lines(path).Where(line => line.StartsWith("# ", StringComparison.Ordinal) ||
                line.IndexOf("ignored", StringComparison.OrdinalIgnoreCase) >= 0 || line.StartsWith("settings", StringComparison.OrdinalIgnoreCase)).Take(35))
                content.AppendLine(line);
            return content.ToString();
        }

        private string DarnerReport()
        {
            var hardware = homeMachine ?? HomeMachine.Read();
            var data = new StringBuilder("Larp Launcher / Darner").AppendLine().AppendLine(DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture));
            string exe = Path.Combine(DarnerGameRoot, DarnerRuntime.Executable);
            data.AppendLine("Runtime  " + (darnerInstalledRelease == null ? "—" : darnerInstalledRelease.Tag))
                .AppendLine("SHA-256  " + (RuntimeUpdate.Fingerprint(exe) ?? "—"))
                .AppendLine("Entry  darner.exe play").AppendLine("OS  " + Environment.OSVersion.VersionString)
                .AppendLine("GPU  " + hardware.Gpu + " · " + hardware.Driver).AppendLine("CPU  " + hardware.Cpu)
                .AppendLine("RAM  " + hardware.Ram).AppendLine("Display  " + hardware.Screen);
            data.AppendLine().AppendLine(DarnerDiagnosis());
            if (darnerPerformance != null) data.AppendLine(darnerPerformance.Stats.Summary());
            data.AppendLine(UiText.T("Mod 状态"));
            foreach (var mod in new GameFiles(darnerHome).ReadMods())
                data.AppendLine(mod.Name + (mod.Active ? " · enabled" : " · disabled"));
            data.AppendLine(UiText.T("最近崩溃记录")).AppendLine(DarnerCapturedCrash());
            string path = DarnerRuntime.LatestLog(darnerHome);
            if (path != null) data.AppendLine(Path.GetFileName(path)).AppendLine(DarnerRuntime.LogText(path));
            return SupportReport.Redact(data.ToString(), DarnerGameRoot, darnerHome, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        }

        private void ExportDarnerReport()
        {
            var picker = new SaveFileDialog { Filter = "ZIP|*.zip", FileName = "darner-diagnostics.zip", AddExtension = true };
            if (picker.ShowDialog(this) != true) return;
            string text = DarnerReport();
            LocalFiles.WriteNew(picker.FileName, stream =>
            {
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                using (var writer = new StreamWriter(zip.CreateEntry("darner-diagnostics.txt").Open(), new UTF8Encoding(false)))
                    writer.Write(text);
            });
            Say(EditorField.L("Darner 排障包已导出。", "Darner diagnostics exported."), false);
        }

        private void AddDarnerDiagnostics(WrapPanel tools)
        {
            AddTool(tools, UiText.T("设置生效诊断"), () => ShowTextDialog(UiText.T("设置生效诊断"), DarnerDiagnosis()));
            AddTool(tools, EditorField.L("检测闪退", "Detect crashes"), () =>
            {
                string crash = DarnerCapturedCrash();
                string path = DarnerRuntime.LatestLog(darnerHome);
                string warnings = path == null ? "" : SupportReport.ReadWarnings(path);
                string hint = SupportReport.CrashHint(crash + "\n" + warnings);
                ShowTextDialog(EditorField.L("Darner 崩溃诊断", "Darner crash diagnostics"),
                    String.Join("\n\n", new[] { hint, crash, warnings }.Where(line => line.Length > 0).DefaultIfEmpty(
                        EditorField.L("暂无崩溃或警告记录。", "No crash or warning entries were found."))));
            });
            AddTool(tools, EditorField.L("复制排障诊断", "Copy diagnostics"), () =>
            {
                Clipboard.SetText(DarnerReport());
                Say(EditorField.L("已复制脱敏的 Darner 排障诊断。", "Redacted Darner diagnostics copied."), false);
            });
            AddTool(tools, EditorField.L("打包排障诊断", "Export diagnostics ZIP"), ExportDarnerReport);
            AddTool(tools, UiText.T("帧率历史"), () => ShowPerformanceHistory(DarnerHistoryPath, darnerPerformance == null ? null : darnerPerformance.Stats));
            AddTool(tools, EditorField.L("实测对比", "Compare sessions"), () =>
                CompareSessionPerformance(DarnerHistoryPath, darnerPerformance == null ? null : darnerPerformance.Stats, darnerSession));
            var filter = new CheckBox { Margin = new Thickness(7, 5, 0, 4), Content = EditorField.L("仅看警告和错误", "Warnings and errors only"),
                IsChecked = darnerOnlyWarnings };
            filter.Checked += delegate { darnerOnlyWarnings = true; RefreshDarnerLog(true); };
            filter.Unchecked += delegate { darnerOnlyWarnings = false; RefreshDarnerLog(true); };
            tools.Children.Add(filter);
        }

        private async void UpdateDarnerPerformance(bool archive = false)
        {
            archiveDarnerPerformance |= archive;
            if (readingDarnerPerformance) return;
            string path = DarnerRuntime.LatestLog(darnerHome);
            if (path == null)
            {
                archiveDarnerPerformance = false;
                return;
            }
            DateTime created = File.GetCreationTimeUtc(path), stamp = File.GetLastWriteTimeUtc(path);
            bool final = archiveDarnerPerformance;
            if (!final && path == darnerPerformanceLog && stamp == darnerPerformanceStamp) return;
            readingDarnerPerformance = true;
            finalDarnerRead = final;
            archiveDarnerPerformance = false;
            string home = darnerHome, preset = darnerRunPreset;
            var start = darnerStartedUtc;
            try
            {
                var record = await Task.Run(() => DarnerPerformance.Read(path, preset));
                if (darnerHome != home) return;
                darnerPerformance = record;
                darnerPerformanceLog = path;
                darnerPerformanceStamp = stamp;
                if (final && start != DateTime.MinValue && stamp >= start.AddSeconds(-2) && created >= start.AddSeconds(-2))
                    SavePerformanceHistory(DarnerHistoryPath, record.Stats);
                ShowDarnerMetrics();
            }
            catch (Exception error) { if (darnerWorkspace) Say(error.Message, true); }
            finally
            {
                readingDarnerPerformance = false;
                finalDarnerRead = false;
                if (archiveDarnerPerformance) UpdateDarnerPerformance();
            }
        }

        private void ShowDarnerMetrics()
        {
            if (!darnerWorkspace || tab != 2 || darnerStats == null || darnerPerformance == null) return;
            darnerStats[0].Text = darnerPerformance.LatestFps;
            darnerStats[1].Text = darnerPerformance.LatestFrameTime;
            darnerStats[2].Text = darnerPerformance.LatestP99;
            darnerStats[3].Text = darnerPerformance.Pending;
            if (darnerPerformanceSummary != null) darnerPerformanceSummary.Text = darnerPerformance.Stats.Summary();
            if (darnerResources != null)
            {
                var parts = new List<string>();
                if (darnerPerformance.Vram.HasValue)
                    parts.Add(String.Format(CultureInfo.CurrentCulture, EditorField.L("显存 {0:N0} / {1:N0} MB", "VRAM {0:N0} / {1:N0} MB"),
                        darnerPerformance.Vram, darnerPerformance.Budget));
                if (darnerPerformance.Gpu.HasValue) parts.Add("GPU " + darnerPerformance.Gpu.Value + "%");
                if (darnerSession && darnerPerformance.QueueSince > 0)
                    parts.Add(EditorField.L("管线已编译 ", "Compiling for ") +
                        Math.Max(0, (DateTime.UtcNow - new DateTime(darnerPerformance.QueueSince, DateTimeKind.Utc)).TotalSeconds).ToString("F0") + " s");
                darnerResources.Text = String.Join(" · ", parts);
            }
        }

        private Dictionary<int, DateTime> DarnerProcesses()
        {
            var matches = new Dictionary<int, DateTime>();
            foreach (var process in Process.GetProcessesByName("darner"))
                using (process)
                    if (IsDarnerProcess(process))
                        try { matches.Add(process.Id, process.StartTime); }
                        catch (InvalidOperationException) { }
                        catch (Win32Exception) { }
            return matches;
        }

        private bool IsDarnerProcess(Process process)
        {
            try { return !process.HasExited && QuickInstaller.SameDirectory(process.MainModule.FileName, Path.Combine(DarnerGameRoot, "darner.exe")); }
            catch (InvalidOperationException) { return false; }
            catch (Win32Exception) { return false; }
        }

        private void ForceStopDarner()
        {
            var targets = DarnerProcesses();
            if (targets.Count == 0) { Say(EditorField.L("未找到此目录的运行中 Darner。", "No Darner process belongs to this game folder."), false); return; }
            if (!ConfirmAction(EditorField.L("强制结束 Darner 会丢失未保存进度。继续？", "Force stopping Darner can lose unsaved progress. Continue?")) ||
                !ConfirmAction(EditorField.L("确认立即结束以上游戏进程？", "End the selected Darner processes now?"))) return;
            int stopped = 0;
            foreach (var item in targets)
            {
                try
                {
                    using (var process = Process.GetProcessById(item.Key))
                        if (IsDarnerProcess(process) && process.StartTime == item.Value) { process.Kill(); stopped++; }
                }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
                catch (Win32Exception error) { Say(error.Message, true); return; }
            }
            Say(EditorField.L("已结束 Darner 进程数 · ", "Darner processes stopped · ") + stopped, false);
        }
    }
}
