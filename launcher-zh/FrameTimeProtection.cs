using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace LarpLauncher
{
    internal sealed class FrameWindow
    {
        internal long Stamp;
        internal int Used, Budget;
        internal double Fps, Median, P99;
        internal bool Playable;

        internal bool UnderPressure { get { return Playable && Budget > 0 && 100L * Used >= 95L * Budget; } }
        internal bool HasSlowFrames { get { return P99 >= Median * 1.5 && P99 >= Median + 10; } }
    }

    internal sealed class FrameTimeProtection
    {
        private static readonly long MaxGap = TimeSpan.FromSeconds(12).Ticks;
        private static readonly long MaxAge = TimeSpan.FromSeconds(20).Ticks;
        internal static readonly long Warmup = TimeSpan.FromSeconds(15).Ticks;
        private readonly Queue<FrameWindow> windows = new Queue<FrameWindow>(3);
        internal FrameWindow Latest { get; private set; }
        internal bool HasSustainedPressure { get; private set; }

        internal int? Observe(IEnumerable<FrameWindow> samples, long started, long now, long enabledSince = 0)
        {
            long earliest = Math.Max(enabledSince, Math.Max(started + Warmup, now - MaxAge));
            foreach (var sample in samples)
            {
                if (sample.Stamp < earliest || sample.Stamp > now ||
                    (Latest != null && sample.Stamp <= Latest.Stamp)) continue;
                if (!sample.UnderPressure || (Latest != null && sample.Stamp - Latest.Stamp > MaxGap)) windows.Clear();
                Latest = sample;
                if (!sample.UnderPressure) continue;
                if (windows.Count == 3) windows.Dequeue();
                windows.Enqueue(sample);
            }
            while (windows.Count > 0 && now - windows.Peek().Stamp > MaxAge) windows.Dequeue();
            HasSustainedPressure = windows.Count == 3 && windows.Count(sample => sample.HasSlowFrames) >= 2;
            return HasSustainedPressure ? (int?)windows.Min(sample => sample.Budget) : null;
        }

        internal static int? RecommendBudget(int budget, int? existing)
        {
            int reserve = Math.Max(512, (int)Math.Ceiling(budget * 0.05));
            int target = (budget - reserve) / 128 * 128;
            // Crossing 10 GiB changes Larp 1.3.0's alias-pool allocation policy.
            if (budget >= 10240) target = Math.Max(target, 10240);
            if (target < 3072 || budget - target < 256 || (existing.HasValue && existing.Value <= target)) return null;
            return target;
        }
    }

    internal sealed class FrameProtectionRequest
    {
        public int Budget { get; set; }
        public long Expires { get; set; }
        public string Scope { get; set; }

        internal bool IsFresh(long now) { return Budget >= 3072 && Budget <= 1048576 && Expires > now && !String.IsNullOrEmpty(Scope); }
    }

    internal sealed class FrameProtectionReceipt
    {
        public long Started { get; set; }
        public int Budget { get; set; }
    }

    internal sealed class FrameProtectionState
    {
        public bool Automatic { get; set; }
        public long EnabledSince { get; set; }
        public FrameProtectionRequest Next { get; set; }
        public FrameProtectionReceipt LastStart { get; set; }
    }

    internal sealed partial class GameFiles
    {
        private string FrameProtectionPath { get { return Path.Combine(Root, ".larp-launcher", "frame-protection.json"); } }
        private string MenuSettingsPath { get { return Path.Combine(TitleDataPath, "menu_style.ini"); } }

        internal int? SavedCardBudget()
        {
            string value = null;
            foreach (string line in ReadText(MenuSettingsPath).Split('\n'))
            {
                int equals = line.IndexOf('=');
                if (equals > 0 && line.Substring(0, equals).Trim() == "card_budget") value = line.Substring(equals + 1).Trim();
            }
            int number;
            return Int32.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number) && number >= 1 && number <= 1048576
                ? (int?)number : null;
        }

        internal string FrameProtectionScope(string folder, string runtimeHash, bool seriesS, int preset)
        {
            if (String.IsNullOrEmpty(folder)) return null;
            string[] parts = { Path.GetFullPath(folder).TrimEnd('\\').ToUpperInvariant(), runtimeHash,
                seriesS ? "S" : "X", preset.ToString(CultureInfo.InvariantCulture), RuntimeUpdate.Fingerprint(SettingsPath),
                RuntimeUpdate.Fingerprint(OptionsPath), RuntimeUpdate.Fingerprint(MenuSettingsPath), RuntimeUpdate.Fingerprint(TuningEdit().Path) };
            using (var sha = SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(String.Join("\0", parts))));
        }

        private static FrameProtectionState ParseFrameProtection(string text)
        {
            if (text.Length == 0) return new FrameProtectionState();
            try { return new JavaScriptSerializer().Deserialize<FrameProtectionState>(text) ?? new FrameProtectionState(); }
            catch (ArgumentException) { return new FrameProtectionState(); }
            catch (InvalidOperationException) { return new FrameProtectionState(); }
        }

        internal FrameProtectionState ReadFrameProtection() { return ParseFrameProtection(ReadText(FrameProtectionPath)); }

        private FileStream LockFrameProtection()
        {
            string directory = Path.GetDirectoryName(FrameProtectionPath);
            Directory.CreateDirectory(directory);
            return new FileStream(Path.Combine(directory, "frame-protection.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }

        internal void SetAutomaticFrameProtection(bool enabled, long now)
        {
            using (LockFrameProtection())
            {
                string old = ReadText(FrameProtectionPath);
                var state = ParseFrameProtection(old);
                if (state.Automatic == enabled) return;
                state.Automatic = enabled;
                state.EnabledSince = enabled ? now : 0;
                state.Next = null;
                WriteText(FrameProtectionPath, old, new JavaScriptSerializer().Serialize(state));
            }
        }

        internal void ScheduleAutomaticFrameProtection(string scope, int systemBudget, long now, long enabledSince)
        {
            if (String.IsNullOrEmpty(scope)) return;
            using (LockFrameProtection())
            {
                string old = ReadText(FrameProtectionPath);
                var state = ParseFrameProtection(old);
                if (!state.Automatic || state.EnabledSince != enabledSince ||
                    (state.Next != null && state.Next.Scope == scope && state.Next.IsFresh(now))) return;
                int? target = FrameTimeProtection.RecommendBudget(systemBudget, SavedCardBudget());
                if (!target.HasValue) return;
                state.Next = new FrameProtectionRequest { Budget = target.Value, Scope = scope, Expires = new DateTime(now).AddHours(24).Ticks };
                WriteText(FrameProtectionPath, old, new JavaScriptSerializer().Serialize(state));
            }
        }

        internal Process StartWithFrameProtection(string scope, long started, Func<int?, Process> start)
        {
            var active = ReadFrameProtection();
            if (!active.Automatic || active.Next == null) return start(null);
            using (LockFrameProtection())
            {
                string old = ReadText(FrameProtectionPath);
                var state = ParseFrameProtection(old);
                var next = state.Next;
                if (!state.Automatic || next == null) return start(null);
                if (IsGameRunning()) throw new IOException(EditorField.L("游戏已在运行。", "The game is already running."));
                int? budget = null;
                if (next.IsFresh(started) && scope == next.Scope)
                {
                    int? manual = SavedCardBudget();
                    if (!manual.HasValue || manual.Value > next.Budget) budget = next.Budget;
                }
                state.Next = null;
                state.LastStart = budget.HasValue ? new FrameProtectionReceipt { Started = started, Budget = budget.Value } : null;
                string updated = new JavaScriptSerializer().Serialize(state);
                WriteText(FrameProtectionPath, old, updated);
                try { return start(budget); }
                catch
                {
                    WriteText(FrameProtectionPath, updated, old);
                    throw;
                }
            }
        }
    }

    internal sealed partial class LauncherWindow
    {
        private FrameTimeProtection frameMonitor = new FrameTimeProtection();
        private long frameMonitoringSince;
        private TextBlock frameProtectionText;
        private CheckBox automaticFrameProtection;

        private string CurrentProtectionScope()
        {
            return detectedScript == ScriptKind.Stock130
                ? game.FrameProtectionScope(gameDirectory, installedFingerprint, console.SelectedIndex == 1, namedHome) : null;
        }

        private UIElement FrameProtectionRow()
        {
            var panel = new StackPanel();
            automaticFrameProtection = new CheckBox
            {
                Content = EditorField.L("自动调整显存预算", "Adjust VRAM budget automatically"),
                Margin = new Thickness(0, 0, 0, 5)
            };
            automaticFrameProtection.Click += delegate
            {
                Try(() => game.SetAutomaticFrameProtection(automaticFrameProtection.IsChecked == true, DateTime.UtcNow.Ticks));
                RefreshFrameProtection();
            };
            panel.Children.Add(automaticFrameProtection);
            panel.Children.Add(HomeText(EditorField.L(
                "显存持续吃紧并出现慢帧时，下次启动会应用一次预算。适用于官方 Larp 1.3.0。",
                "Apply a one-time budget at the next launch after sustained VRAM pressure and slow frames. Works with official Larp 1.3.0."), 12, "Muted"));
            frameProtectionText = HomeText("", 12, "Muted");
            frameProtectionText.Margin = new Thickness(0, 3, 0, 0);
            panel.Children.Add(frameProtectionText);
            RefreshFrameProtection();
            return Card(panel, new Thickness(14, 10, 14, 10), new Thickness(0, 0, 0, 10));
        }

        private void ObserveFrameProtection(string tail)
        {
            if (!busy || launchedAt == default(DateTimeOffset)) return;
            var state = game.ReadFrameProtection();
            if (frameMonitoringSince != state.EnabledSince)
            {
                frameMonitor = new FrameTimeProtection();
                frameMonitoringSince = state.EnabledSince;
            }
            long now = DateTime.UtcNow.Ticks;
            if (state.Automatic && detectedScript == ScriptKind.Stock130)
            {
                var budget = frameMonitor.Observe(SessionPerformance.ReadFrameWindows(tail), launchedAt.UtcTicks, now, state.EnabledSince);
                if (budget.HasValue)
                {
                    string scope = CurrentProtectionScope();
                    if (state.Next == null || state.Next.Scope != scope || !state.Next.IsFresh(now))
                        game.ScheduleAutomaticFrameProtection(scope, budget.Value, now, state.EnabledSince);
                }
            }
            RefreshFrameProtection();
        }

        private void RefreshFrameProtection()
        {
            if (tab != 0 || frameProtectionText == null) return;
            var state = game.ReadFrameProtection();
            automaticFrameProtection.IsChecked = state.Automatic;
            frameProtectionText.Text = FrameProtectionStatus(state);
        }

        private string FrameProtectionStatus(FrameProtectionState state = null)
        {
            long now = DateTime.UtcNow.Ticks;
            state = state ?? game.ReadFrameProtection();
            var queued = state.Automatic ? state.Next : null;
            string text;
            if (queued != null && queued.IsFresh(now) && queued.Scope == CurrentProtectionScope())
                text = String.Format(EditorField.L("下次启动将自动使用 {0:N0} MiB", "Next launch will use {0:N0} MiB"), queued.Budget);
            else if (busy && currentPerformance != null && currentPerformance.FrameProtectionBudget.HasValue)
                text = String.Format(EditorField.L("本次显存预算 {0:N0} MiB 已生效", "This session uses a {0:N0} MiB VRAM budget"), currentPerformance.FrameProtectionBudget);
            else if (!state.Automatic)
                text = EditorField.L("自动调整已关闭", "Automatic adjustment is off");
            else if (detectedScript != ScriptKind.Stock130)
                text = EditorField.L("当前运行库未匹配自动调整", "Automatic adjustment is unavailable for this runtime");
            else if (busy && frameMonitor.HasSustainedPressure)
                text = EditorField.L("检测到显存压力与慢帧 · 当前配置暂无可用预算", "VRAM pressure and slow frames observed · no budget adjustment available");
            else if (busy && frameMonitor.Latest != null && frameMonitor.Latest.UnderPressure && now - frameMonitor.Latest.Stamp <= TimeSpan.FromSeconds(20).Ticks)
                text = EditorField.L("显存接近预算，正在观察帧时间", "VRAM is close to budget · monitoring frame times");
            else
                text = EditorField.L("等待显存压力与慢帧样本", "Monitoring for VRAM pressure and slow frames");
            return text;
        }
    }
}
