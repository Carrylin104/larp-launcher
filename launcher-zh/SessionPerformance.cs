using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace LarpLauncher
{
    internal sealed class SessionPerformance
    {
        private static readonly Regex Ansi = new Regex("\u001b\\[[0-?]*[ -/]*[@-~]");
        private static readonly Regex Time = new Regex(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d+)?Z");
        private static readonly Regex Intervals = new Regex(
            @"times between presents over (\d+) frames:.*?median ([0-9.]+), 95th percentile [0-9.]+, 99th ([0-9.]+)");
        private static readonly Regex Rate = new Regex(
            @"larp_gpu::host:\s+([0-9.]+) fps, [^\r\n]*?, (\d+) draws/frame;[^\r\n]*?\((\d+) being made\)");
        private static readonly Regex Pipeline = new Regex(
            @"pipelines: the title's render phases are built.*?\bms\s*=\s*([0-9.]+)");
        internal static readonly Regex Memory = new Regex(@"card.s own in use (\d+) MB of a budget of (\d+) MB", RegexOptions.Compiled);
        internal static readonly Regex GpuBusy = new Regex(@"the card about (\d+)% busy", RegexOptions.Compiled);
        private static readonly Regex ConfirmedCardBudget = new Regex(@"larp_gpu::cardmem:\s+card memory: budget (\d+) MB \(--card-budget\)");
        private const string QueueFinished = "pipelines: every queued one is made, the title gets its input";

        public long StartedUtc { get; set; }
        public string Preset { get; set; }
        public int Windows { get; set; }
        public long Frames { get; set; }
        public double Seconds { get; set; }
        public double WorstP99 { get; set; }
        public double? PipelineMs { get; set; }
        public double? PipelineQueueMs { get; set; }
        private long queueStart, queueFinish;
        public double RecentFps { get; set; }
        public double RecentMedian { get; set; }
        public double RecentP99 { get; set; }
        public int? PeakVramMb { get; set; }
        public int? VramBudgetAtPeakMb { get; set; }
        public int? PeakGpuPercent { get; set; }
        public int? FrameProtectionBudget { get; set; }

        private static double Value(Match match, int group)
        {
            double value;
            return Double.TryParse(match.Groups[group].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ? value : 0;
        }

        internal static SessionPerformance Read(string path, string preset, FrameProtectionReceipt receipt = null)
        {
            var result = new SessionPerformance { Preset = preset };
            var samples = new HashSet<string>(StringComparer.Ordinal);
            long latest = 0;
            // Keep the interval/rate pairing local to each stream. During shutdown stderr can
            // still exist after the same timestamped records have been appended to stdout.
            foreach (string file in new[] { path, path + ".err" })
            {
                result.ReadStream(file, samples, ref latest, receipt);
            }
            if (result.queueStart > 0 && result.queueFinish >= result.queueStart)
                result.PipelineQueueMs = TimeSpan.FromTicks(result.queueFinish - result.queueStart).TotalMilliseconds;
            return result;
        }

        private void ReadStream(string path, ISet<string> samples, ref long latest, FrameProtectionReceipt receipt)
        {
            int frames = 0;
            double median = 0, p99 = 0;
            int distance = 0;
            foreach (string raw in Lines(path))
            {
                string line = Ansi.Replace(raw, "");
                long stamp = Stamp(line);
                if (stamp > 0 && (StartedUtc == 0 || stamp < StartedUtc)) StartedUtc = stamp;
                if (receipt != null && !FrameProtectionBudget.HasValue && stamp >= receipt.Started &&
                    stamp - receipt.Started <= TimeSpan.FromMinutes(2).Ticks)
                {
                    var budget = ConfirmedCardBudget.Match(line);
                    if (budget.Success && Value(budget, 1) == receipt.Budget) FrameProtectionBudget = receipt.Budget;
                }
                var interval = Intervals.Match(line);
                if (interval.Success)
                {
                    frames = (int)Value(interval, 1);
                    median = Value(interval, 2);
                    p99 = Value(interval, 3);
                    distance = 0;
                    continue;
                }
                var rate = Rate.Match(line);
                if (rate.Success)
                {
                    var gpu = GpuBusy.Match(line);
                    if (gpu.Success) PeakGpuPercent = Math.Max(PeakGpuPercent ?? 0, (int)Value(gpu, 1));
                    double fps = Value(rate, 1);
                    if (Value(rate, 3) > 0)
                        MarkQueueStart(stamp);
                    if (Value(rate, 2) > 8 && Value(rate, 3) == 0 && fps > 0 && frames > 0 && distance <= 3 &&
                        (stamp == 0 || samples.Add(line)))
                    {
                        Frames += frames;
                        Seconds += frames / fps;
                        Windows++;
                        WorstP99 = Math.Max(WorstP99, p99);
                        if (stamp >= latest)
                        {
                            latest = stamp;
                            RecentFps = fps;
                            RecentMedian = median;
                            RecentP99 = p99;
                        }
                    }
                    frames = 0;
                }
                distance++;
                ReadPipelines(line);
                var memory = Memory.Match(line);
                if (memory.Success && (!PeakVramMb.HasValue || Value(memory, 1) > PeakVramMb.Value))
                {
                    PeakVramMb = (int)Value(memory, 1);
                    VramBudgetAtPeakMb = (int)Value(memory, 2);
                }
            }
        }

        private void MarkQueueStart(long stamp)
        {
            if (stamp > 0 && (queueStart == 0 || stamp < queueStart)) queueStart = stamp;
        }

        internal static long Stamp(string line)
        {
            DateTimeOffset time;
            return DateTimeOffset.TryParse(Time.Match(line).Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out time)
                ? time.UtcTicks : 0;
        }

        private void ReadPipelines(string line)
        {
            var match = Pipeline.Match(line);
            if (match.Success) PipelineMs = Math.Max(PipelineMs ?? 0, Value(match, 1));
            if (line.Contains("pipelines: those of the title's creations in earlier runs are queued"))
                MarkQueueStart(Stamp(line));
            if (line.Contains(QueueFinished))
            {
                long finish = Stamp(line);
                if (finish > 0 && (queueFinish == 0 || finish < queueFinish)) queueFinish = finish;
            }
        }

        internal sealed class Telemetry
        {
            internal int? Remaining, Gpu, Vram, Budget;
            internal long QueueStarted, QueueUpdated;
        }

        internal static IEnumerable<FrameWindow> ReadFrameWindows(string tail)
        {
            var samples = new List<FrameWindow>();
            FrameWindow window = null;
            long intervalStamp = 0;
            double median = 0, p99 = 0;
            long pairTicks = TimeSpan.FromSeconds(2).Ticks;
            foreach (string raw in tail.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.StartsWith("────────", StringComparison.Ordinal))
                {
                    if (window != null) samples.Add(window);
                    window = null;
                    intervalStamp = 0;
                    continue;
                }
                if (line.IndexOf("larp_gpu::host:", StringComparison.Ordinal) < 0) continue;
                long stamp = Stamp(line);
                if (stamp == 0) continue;
                var interval = Intervals.Match(line);
                var rate = Rate.Match(line);
                if (interval.Success || rate.Success)
                {
                    if (window != null) samples.Add(window);
                    window = null;
                    if (interval.Success)
                    {
                        median = Value(interval, 2);
                        p99 = Value(interval, 3);
                        intervalStamp = Value(interval, 1) > 0 && median > 0 && p99 >= median ? stamp : 0;
                    }
                    else
                    {
                        window = new FrameWindow { Stamp = stamp, Fps = Value(rate, 1), Median = median, P99 = p99,
                            Playable = intervalStamp > 0 && stamp >= intervalStamp && stamp - intervalStamp <= pairTicks &&
                                Value(rate, 1) > 0 && Value(rate, 2) > 8 && Value(rate, 3) == 0 };
                        intervalStamp = 0;
                    }
                    continue;
                }
                if (window == null || stamp < window.Stamp || stamp - window.Stamp > pairTicks) continue;
                var memory = Memory.Match(line);
                if (!memory.Success) continue;
                window.Used = (int)Value(memory, 1);
                window.Budget = (int)Value(memory, 2);
                samples.Add(window);
                window = null;
            }
            return samples.GroupBy(sample => sample.Stamp)
                .Select(group => group.OrderByDescending(sample => sample.Budget).First()).OrderBy(sample => sample.Stamp);
        }

        internal static Telemetry ReadTelemetry(string tail, long since)
        {
            var result = new Telemetry();
            long rateStamp = 0, memoryStamp = 0;
            foreach (string line in tail.Split('\n'))
            {
                if (!line.Contains("larp_gpu::") && !line.Contains(QueueFinished)) continue;
                long time = Stamp(line);
                if (time < since) continue;
                var rate = Rate.Match(line);
                if (rate.Success)
                {
                    int remaining = (int)Value(rate, 3);
                    if (remaining > 0 && (result.QueueStarted == 0 || time < result.QueueStarted)) result.QueueStarted = time;
                    if (time >= rateStamp)
                    {
                        rateStamp = time;
                        result.Remaining = remaining;
                        result.QueueUpdated = time;
                        var gpu = GpuBusy.Match(line);
                        if (gpu.Success) result.Gpu = (int)Value(gpu, 1);
                    }
                }
                else if (line.Contains(QueueFinished) && time >= rateStamp)
                {
                    rateStamp = time;
                    result.Remaining = 0;
                }
                var memory = Memory.Match(line);
                if (memory.Success && time >= memoryStamp)
                {
                    memoryStamp = time;
                    result.Vram = (int)Value(memory, 1);
                    result.Budget = (int)Value(memory, 2);
                }
            }
            return result;
        }

        internal static IEnumerable<string> Lines(string path)
        {
            FileStream stream;
            try { stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); }
            catch (FileNotFoundException) { yield break; }
            catch (DirectoryNotFoundException) { yield break; }
            catch (UnauthorizedAccessException)
            {
                if (!path.EndsWith(".err", StringComparison.OrdinalIgnoreCase) || File.Exists(path)) throw;
                yield break; // Windows may deny an open while the merged stderr file is being deleted.
            }
            using (stream)
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                string line;
                while ((line = reader.ReadLine()) != null) yield return line;
            }
        }

        internal string Summary()
        {
            string frames = Windows == 0 ? UiText.T("暂无有效游戏场景样本") :
                String.Format(UiText.T("平均原生 FPS {0:F1} · 最差 P99 {1:F1} ms · {2} 组样本"), Frames / Seconds, WorstP99, Windows);
            return frames + "  |  " + (PipelineQueueMs.HasValue
                ? String.Format(UiText.T("首批管线队列约 {0:F2} 秒"), PipelineQueueMs.Value / 1000)
                : PipelineMs.HasValue ? String.Format(UiText.T("启动管线等待 {0:F2} 秒"), PipelineMs.Value / 1000)
                : UiText.T("启动管线耗时未记录")) +
                (FrameProtectionBudget.HasValue ? "  |  " + FrameProtectionLabel() : "");
        }

        internal string FrameProtectionLabel()
        {
            return String.Format(EditorField.L("已使用帧时间保护 · {0:N0} MiB", "Frame-time protection applied · {0:N0} MiB"), FrameProtectionBudget);
        }
    }

    internal sealed partial class LauncherWindow
    {
        private TextBlock sessionPerformanceText;
        private SessionPerformance currentPerformance;
        private bool readingPerformance, performanceNeedsArchive, archivingPerformance;
        private int performanceEpoch;
        private DateTime lastPerformanceWrite;
        private string sessionPresetLabel;
        private TextBlock liveTelemetryText;
        private long liveQueueSince;
        private string PerformanceHistoryPath { get { return Path.Combine(game.Root, ".larp-launcher", "frame-history.json"); } }

        private List<SessionPerformance> PerformanceHistory(string contents)
        {
            return contents.Length == 0 ? new List<SessionPerformance>() :
                (new JavaScriptSerializer().Deserialize<List<SessionPerformance>>(contents) ?? new List<SessionPerformance>());
        }

        private void SavePerformanceHistory(SessionPerformance session)
        {
            if (session == null || session.StartedUtc == 0 || (session.Windows == 0 && !session.PipelineMs.HasValue && !session.PipelineQueueMs.HasValue)) return;
            string file = PerformanceHistoryPath, previous = GameFiles.ReadText(file);
            var history = PerformanceHistory(previous);
            var old = history.FirstOrDefault(item => item.StartedUtc == session.StartedUtc);
            if (old != null && old.Windows > session.Windows) return;
            if (old != null && session.Preset == null) session.Preset = old.Preset;
            if (old != null && !session.FrameProtectionBudget.HasValue) session.FrameProtectionBudget = old.FrameProtectionBudget;
            history.RemoveAll(item => item.StartedUtc == session.StartedUtc);
            history.Add(session);
            GameFiles.WriteText(file, previous, new JavaScriptSerializer().Serialize(history.OrderByDescending(item => item.StartedUtc).Take(30)));
        }

        private async void UpdateSessionPerformance(bool archive = false)
        {
            performanceNeedsArchive |= archive;
            if (readingPerformance) return;
            if (!File.Exists(game.LogPath) && !File.Exists(game.LogPath + ".err"))
            {
                performanceNeedsArchive = false;
                return;
            }
            DateTime stamp = (new[] { File.GetLastWriteTimeUtc(game.LogPath), File.GetLastWriteTimeUtc(game.LogPath + ".err") }).Max();
            if (!performanceNeedsArchive && stamp == lastPerformanceWrite) { RefreshSessionPerformanceText(); return; }
            // A read only fulfills an archive request that was already queued before it started.
            // If the game finishes while a live read is in-flight, the finally block reads again.
            readingPerformance = true;
            archivingPerformance = performanceNeedsArchive && !busy;
            if (archivingPerformance) performanceNeedsArchive = false;
            try
            {
                string preset = sessionPresetLabel;
                int epoch = performanceEpoch;
                var result = await Task.Run(() => SessionPerformance.Read(game.LogPath, preset, game.ReadFrameProtection().LastStart));
                if (epoch != performanceEpoch) return;
                currentPerformance = result;
                lastPerformanceWrite = stamp;
                if (archivingPerformance && !busy) SavePerformanceHistory(result);
                RefreshSessionPerformanceText();
                RefreshFrameProtection();
                if (monitorOpen) RefreshMonitor();
            }
            catch (IOException e) { if (tab == 2) Say(e.Message, true); }
            catch (UnauthorizedAccessException e) { if (tab == 2) Say(e.Message, true); }
            catch (InvalidOperationException e) { if (tab == 2) Say(e.Message, true); }
            catch (ArgumentException e) { if (tab == 2) Say(e.Message, true); }
            finally
            {
                readingPerformance = false;
                archivingPerformance = false;
                if (performanceNeedsArchive && !busy) UpdateSessionPerformance();
            }
        }

        private void RefreshSessionPerformanceText()
        {
            if (tab != 2 || sessionPerformanceText == null) return;
            sessionPerformanceText.Text = currentPerformance == null ? UiText.T("正在读取本次或上次的帧率统计…") : currentPerformance.Summary();
            if (kpiFpsVal == null) return;
            if (currentPerformance == null || currentPerformance.Windows == 0)
            {
                kpiFpsVal.Text = "—";
                kpiFpsSub.Text = UiText.T("暂无有效游戏场景样本");
                kpiP99Val.Text = "—";
                kpiP99Sub.Text = currentPerformance != null && currentPerformance.PipelineQueueMs.HasValue
                    ? String.Format(UiText.T("首批管线队列约 {0:F2} 秒"), currentPerformance.PipelineQueueMs.Value / 1000)
                    : currentPerformance != null && currentPerformance.PipelineMs.HasValue
                        ? String.Format(UiText.T("启动管线等待 {0:F2} 秒"), currentPerformance.PipelineMs.Value / 1000)
                        : UiText.T("启动管线耗时未记录");
            }
            else
            {
                double avg = currentPerformance.Seconds > 0 ? currentPerformance.Frames / currentPerformance.Seconds : currentPerformance.RecentFps;
                kpiFpsVal.Text = avg.ToString("F1", CultureInfo.InvariantCulture) + " FPS";
                kpiFpsSub.Text = String.Format(EditorField.L("最近 {0:F1} · 中位 {1:F1} ms", "Latest {0:F1} · Med {1:F1} ms"), currentPerformance.RecentFps, currentPerformance.RecentMedian);
                kpiP99Val.Text = currentPerformance.WorstP99.ToString("F1", CultureInfo.InvariantCulture) + " ms";
                kpiP99Sub.Text = String.Format(EditorField.L("最近 {0:F1} ms · {1} 组样本", "Latest {0:F1} ms · {1} windows"), currentPerformance.RecentP99, currentPerformance.Windows);
            }
            if (currentPerformance != null && currentPerformance.PeakVramMb.HasValue && kpiVramVal != null && kpiVramVal.Text == "—")
            {
                UpdateVramTile(currentPerformance.PeakVramMb.Value, currentPerformance.VramBudgetAtPeakMb ?? 0, currentPerformance.PeakGpuPercent);
            }
        }

        private void UpdateVramTile(int vramMb, int budgetMb, int? gpuPercent)
        {
            if (kpiVramVal == null) return;
            kpiVramVal.Text = (vramMb / 1024.0).ToString("0.00", CultureInfo.InvariantCulture) + " GB";
            if (budgetMb > 0)
            {
                double pct = Math.Max(0, 100.0 * vramMb / budgetMb);
                kpiVramBar.Value = Math.Min(100, pct);
                kpiVramBar.Visibility = Visibility.Visible;
                if (kpiVramPct != null) kpiVramPct.Text = pct.ToString("0", CultureInfo.InvariantCulture) + "%";
                kpiVramSub.Text = String.Format(CultureInfo.InvariantCulture, "{0:N0} / {1:N0} MB", vramMb, budgetMb) +
                    (gpuPercent.HasValue ? " · GPU " + gpuPercent.Value + "%" : "");
            }
            else
            {
                kpiVramBar.Visibility = Visibility.Collapsed;
                if (kpiVramPct != null) kpiVramPct.Text = gpuPercent.HasValue ? gpuPercent.Value + "%" : "";
                kpiVramSub.Text = gpuPercent.HasValue ? "GPU " + gpuPercent.Value + "%" : "";
            }
        }

        private void ShowPerformanceHistory()
        {
            var recorded = PerformanceHistory(GameFiles.ReadText(PerformanceHistoryPath));
            if (currentPerformance != null && currentPerformance.StartedUtc != 0)
            {
                var past = recorded.FirstOrDefault(item => item.StartedUtc == currentPerformance.StartedUtc);
                if (past != null)
                {
                    if (currentPerformance.Preset == null) currentPerformance.Preset = past.Preset;
                    if (!currentPerformance.FrameProtectionBudget.HasValue) currentPerformance.FrameProtectionBudget = past.FrameProtectionBudget;
                }
                recorded.RemoveAll(item => item.StartedUtc == currentPerformance.StartedUtc);
                recorded.Insert(0, currentPerformance);
            }
            var report = new StringBuilder();
            foreach (var item in recorded)
                report.Append(new DateTime(item.StartedUtc, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"))
                    .Append("  ").AppendLine(item.Preset ?? UiText.T("未记录预设")).AppendLine(item.Summary()).AppendLine();
            ShowTextDialog(UiText.T("帧率历史"), report.Length == 0 ? UiText.T("暂无历史采样。") : report.ToString());
        }

        private string UpdateLiveTelemetry(string text)
        {
            ObserveFrameProtection(text);
            long since = launchedAt == default(DateTimeOffset) ? DateTime.UtcNow.AddMinutes(-1).Ticks : launchedAt.UtcTicks;
            var live = SessionPerformance.ReadTelemetry(text, since);
            CaptureMonitor(text, live);
            if (live.QueueStarted > 0 && liveQueueSince == 0) liveQueueSince = live.QueueStarted;
            string resources = "";
            if (live.Vram.HasValue) resources = String.Format(EditorField.L("显存 {0:N0} / {1:N0} MB", "VRAM {0:N0} / {1:N0} MB"), live.Vram, live.Budget);
            if (live.Gpu.HasValue) resources += (resources.Length == 0 ? "" : "  ·  ") + String.Format(EditorField.L("GPU 占用 {0}%", "GPU load {0}%"), live.Gpu);
            string queue = "";
            if (busy && live.Remaining > 0)
            {
                double elapsed = liveQueueSince == 0 ? 0 : Math.Max(0, TimeSpan.FromTicks(DateTime.UtcNow.Ticks - liveQueueSince).TotalSeconds);
                queue = String.Format(EditorField.L("正在编译管线 · 待处理 {0:N0} · 已用 {1:F0} 秒", "Compiling pipelines · {0:N0} pending · {1:F0}s elapsed"), live.Remaining, elapsed);
            }
            if (tab == 2 && liveTelemetryText != null)
            {
                liveTelemetryText.Text = String.Join("  |  ", new[] { queue, resources }.Where(value => value.Length > 0));
                liveTelemetryText.Visibility = liveTelemetryText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                if (live.Vram.HasValue) UpdateVramTile(live.Vram.Value, live.Budget ?? 0, live.Gpu);
            }
            return queue;
        }

        private static string Metric(double? value, string format, string unit)
        {
            return value.HasValue ? value.Value.ToString(format, CultureInfo.CurrentCulture) + unit : "—";
        }

        private void CompareSessionPerformance()
        {
            var records = PerformanceHistory(GameFiles.ReadText(PerformanceHistoryPath));
            if (currentPerformance != null && currentPerformance.StartedUtc > 0 &&
                (busy || !records.Any(item => item.StartedUtc == currentPerformance.StartedUtc)))
            {
                records.RemoveAll(item => item.StartedUtc == currentPerformance.StartedUtc);
                records.Insert(0, currentPerformance);
            }
            if (records.Count == 0) { ShowTextDialog(UiText.T("帧率历史"), UiText.T("暂无历史采样。")); return; }
            var title = EditorField.L("画质预设实测对比", "Graphics preset comparison");
            var dialog = SessionDialog(title, 1015, 625);
            var layout = DialogLayout(dialog);
            var head = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            head.Children.Add(HomeText(title, 21, "Text", true));
            head.Children.Add(HomeText(EditorField.L("每行是一场游玩。旧日志没有记录的指标显示为 —。", "Each row is a session. A dash indicates an unavailable metric."), 12, "Muted"));
            var names = records.Select(item => item.Preset ?? UiText.T("未记录预设")).Distinct().ToArray();
            var scope = new ComboBox { ItemsSource = new[] { EditorField.L("全部预设", "All presets") }.Concat(names), SelectedIndex = 0, Margin = new Thickness(0, 7, 0, 0) };
            head.Children.Add(scope); Add(layout, head, 0);
            var table = new StackPanel { MinWidth = 785 };
            var viewer = new ScrollViewer { Content = table, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
            Add(layout, viewer, 1);
            Action render = () =>
            {
                table.Children.Clear();
                var headers = new[] { EditorField.L("画质预设 / 开始时间", "Preset / start time"),
                    EditorField.L("平均原生 FPS", "Avg native FPS"), EditorField.L("最差 P99", "Worst P99"),
                    EditorField.L("显存峰值 / 预算", "VRAM peak / budget"), EditorField.L("峰值 GPU", "Peak GPU"), EditorField.L("首批管线", "Startup pipelines") };
                var weights = new[] { 27, 14, 12, 19, 11, 17 };
                Action<string[], bool> row = (values, header) =>
                {
                    var grid = new Grid { Margin = new Thickness(0, 3, 0, 3) };
                    for (int col = 0; col < weights.Length; col++)
                    {
                        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(weights[col], GridUnitType.Star) });
                        var text = HomeText(values[col], 13, header ? "AccentInk" : "Text", header);
                        text.Margin = new Thickness(9, 6, 7, 6);
                        Add(grid, text, 0, col);
                    }
                    table.Children.Add(grid);
                    table.Children.Add(Rule());
                };
                row(headers, true);
                foreach (var item in records.Where(entry => scope.SelectedIndex <= 0 || names[scope.SelectedIndex - 1] == (entry.Preset ?? UiText.T("未记录预设"))))
                {
                    double? average = item.Seconds > 0 ? (double?)(item.Frames / item.Seconds) : null;
                    string vram = Metric(item.PeakVramMb, "N0", " MB");
                    if (item.VramBudgetAtPeakMb.HasValue) vram += " / " + Metric(item.VramBudgetAtPeakMb, "N0", " MB");
                    row(new[] { (item.Preset ?? UiText.T("未记录预设")) + Environment.NewLine + new DateTime(item.StartedUtc, DateTimeKind.Utc).ToLocalTime().ToString("MM-dd HH:mm") +
                                (item.FrameProtectionBudget.HasValue ? Environment.NewLine + item.FrameProtectionLabel() : ""),
                        Metric(average, "F1", ""), Metric(item.Windows > 0 ? (double?)item.WorstP99 : null, "F1", " ms"), vram,
                        Metric(item.PeakGpuPercent, "N0", "%"), Metric((item.PipelineQueueMs ?? item.PipelineMs) / 1000, "F1", " s") }, false);
                }
            };
            scope.SelectionChanged += delegate { render(); };
            render();
            Add(layout, DialogActions(dialog, UiText.T("关闭窗口")), 2);
            dialog.ShowDialog();
        }
    }
}
