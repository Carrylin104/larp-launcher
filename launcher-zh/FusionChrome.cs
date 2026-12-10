using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace LarpLauncher
{
    internal sealed partial class LauncherWindow
    {
        private const double MonitorWidth = 320;
        private const double MonitorGutter = 12;
        private const double MinimumContentBesideMonitor = 810;
        private static readonly FontFamily TelemetryFont = new FontFamily("Consolas, Microsoft YaHei UI");
        private Button fusionStatus, monitorToggle;
        private TextBlock fusionPhase, monitorCaption, trendCaption, monitorFps, monitorP99, monitorMemory, monitorProtection, monitorLog;
        private ProgressBar fusionProgress, monitorBudget;
        private Border monitorPanel, railMarker;
        private Grid railTrack;
        private ColumnDefinition monitorColumn;
        private TranslateTransform railOffset, monitorOffset;
        private FrameTrend trend;
        private readonly SortedDictionary<long, FrameWindow> trendSamples = new SortedDictionary<long, FrameWindow>();
        private SessionPerformance.Telemetry liveSession;
        private string lastMonitorLog = "", launchFailure, runtimePhase;
        private bool monitorOpen, gameReady, runtimeReady, launchReady, sessionEnded, gameProcessSeen;
        private static bool AnimateUi { get { return SystemParameters.ClientAreaAnimation; } }

        private static void Slide(TranslateTransform transform, DependencyProperty axis, double from, double to, int milliseconds)
        {
            transform.BeginAnimation(axis, null);
            transform.SetValue(axis, to);
            if (AnimateUi && Math.Abs(to - from) > 0.5)
                transform.BeginAnimation(axis, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(milliseconds))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop
                });
        }

        private static void Reveal(UIElement element, double opacity, int milliseconds)
        {
            element.BeginAnimation(OpacityProperty, null);
            if (AnimateUi)
                element.BeginAnimation(OpacityProperty, new DoubleAnimation(opacity, 1, TimeSpan.FromMilliseconds(milliseconds))
                { FillBehavior = FillBehavior.Stop });
        }

        private Grid RailTrack(StackPanel buttons)
        {
            railTrack = new Grid();
            railTrack.Children.Add(buttons);
            railOffset = new TranslateTransform();
            railMarker = new Border
            {
                Background = Brush("AccentInk"), CornerRadius = new CornerRadius(2),
                Width = 3, Height = 20, Margin = new Thickness(1, 0, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                RenderTransform = railOffset, IsHitTestVisible = false, Visibility = Visibility.Hidden
            };
            railTrack.Children.Add(railMarker);
            railTrack.Loaded += delegate { MoveRailMarker(false); };
            railTrack.SizeChanged += delegate { MoveRailMarker(false); };
            return railTrack;
        }

        private void MoveRailMarker(bool animate)
        {
            var item = navigation[tab == 1 ? 0 : tab];
            if (railTrack == null || !railTrack.IsLoaded || item.ActualHeight <= 0) return;
            double y = item.TranslatePoint(new Point(0, (item.ActualHeight - railMarker.Height) / 2), railTrack).Y;
            if (animate && railMarker.IsVisible) Slide(railOffset, TranslateTransform.YProperty, railOffset.Y, y, 205);
            else
            {
                railOffset.BeginAnimation(TranslateTransform.YProperty, null);
                railOffset.Y = y;
            }
            railMarker.Visibility = Visibility.Visible;
        }

        private UIElement FusionHeader()
        {
            var panel = new StackPanel();
            var title = new DockPanel { LastChildFill = true };
            monitorToggle = Button(EditorField.L("运行面板", "Activity"), ToggleMonitor, "SubtleBtn");
            monitorToggle.Margin = new Thickness(8, 0, 0, 0);
            monitorToggle.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetAutomationId(monitorToggle, "FusionMonitorToggle");
            DockPanel.SetDock(monitorToggle, Dock.Right);
            title.Children.Add(monitorToggle);
            var release = LauncherReleaseBadge();
            DockPanel.SetDock(release, Dock.Right);
            release.VerticalAlignment = VerticalAlignment.Center;
            title.Children.Add(release);
            fusionStatus = Button("", OpenFusionStatus, "SubtleBtn");
            fusionStatus.Margin = new Thickness(8, 0, 0, 0);
            fusionStatus.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetAutomationId(fusionStatus, "FusionLaunchStatus");
            DockPanel.SetDock(fusionStatus, Dock.Right);
            title.Children.Add(fusionStatus);
            pageHeading = Text("", 23, "Text", true);
            pageHeading.VerticalAlignment = VerticalAlignment.Center;
            pageHeading.TextTrimming = TextTrimming.CharacterEllipsis;
            title.Children.Add(pageHeading);
            panel.Children.Add(title);

            var operation = new DockPanel { LastChildFill = true };
            fusionProgress = new ProgressBar { Minimum = 0, Maximum = 1, Width = 75, Height = 3,
                VerticalAlignment = VerticalAlignment.Center, Foreground = Brush("AccentInk"), Margin = new Thickness(0, 0, 8, 0) };
            operation.Children.Add(fusionProgress);
            fusionPhase = Text("", 11, "Muted");
            fusionPhase.TextTrimming = TextTrimming.CharacterEllipsis;
            operation.Children.Add(fusionPhase);
            panel.Children.Add(operation);
            fusionProgress.Visibility = fusionPhase.Visibility = Visibility.Collapsed;
            return panel;
        }

        private Grid FusionBody()
        {
            var body = new Grid { ClipToBounds = true };
            body.ColumnDefinitions.Add(new ColumnDefinition());
            monitorColumn = new ColumnDefinition { Width = new GridLength(0) };
            body.ColumnDefinitions.Add(monitorColumn);
            Add(body, content, 0);
            monitorPanel = BuildMonitor();
            Add(body, monitorPanel, 0);
            Grid.SetColumnSpan(monitorPanel, 2);
            Panel.SetZIndex(monitorPanel, 2);
            body.SizeChanged += delegate { LayoutMonitor(body.ActualWidth); };
            return body;
        }

        private Border BuildMonitor()
        {
            var panel = new StackPanel();
            monitorCaption = HomeText("", 17, "Text", true);
            panel.Children.Add(monitorCaption);
            AddLaunchActivity(panel);
            trend = new FrameTrend { Height = 76, Margin = new Thickness(0, 10, 0, 5), IsHitTestVisible = false };
            panel.Children.Add(trend);
            trendCaption = Text("", 11, "Muted");
            panel.Children.Add(trendCaption);
            monitorFps = MonitorMetric(panel, EditorField.L("原生帧率", "Native FPS"));
            monitorP99 = MonitorMetric(panel, EditorField.L("P99 帧时间", "P99 frame time"));
            monitorMemory = MonitorMetric(panel, EditorField.L("显存 / 系统预算", "VRAM / system budget"));
            monitorBudget = new ProgressBar { Minimum = 0, Maximum = 1, Height = 4, Margin = new Thickness(0, 6, 0, 0), Foreground = Brush("AccentInk") };
            panel.Children.Add(monitorBudget);
            monitorProtection = HomeText("", 11.5, "AccentInk");
            monitorProtection.Margin = new Thickness(0, 10, 0, 0);
            panel.Children.Add(monitorProtection);
            var logsHeading = Text(EditorField.L("最近日志", "Recent log"), 12, "Text", true);
            logsHeading.Margin = new Thickness(0, 16, 0, 5);
            panel.Children.Add(logsHeading);
            monitorLog = Text("", 11, "Muted");
            monitorLog.FontFamily = TelemetryFont;
            monitorLog.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(monitorLog);
            var logs = Button(EditorField.L("查看日志与帧率历史", "Open logs & frame history"),
                delegate { if (monitorColumn.Width.Value == 0) ToggleMonitor(); SelectTab(2); }, "SubtleBtn");
            logs.HorizontalAlignment = HorizontalAlignment.Left;
            logs.Margin = new Thickness(0, 12, 0, 0);
            panel.Children.Add(logs);
            monitorOffset = new TranslateTransform();
            var shell = new Border { Background = Brush("Surface"), BorderBrush = Brush("AccentWash"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9), Padding = new Thickness(14, 13, 14, 13), Width = MonitorWidth,
                Margin = new Thickness(0, 12, MonitorGutter, 12), HorizontalAlignment = HorizontalAlignment.Right, ClipToBounds = true,
                RenderTransform = monitorOffset, Visibility = Visibility.Collapsed, Child = Scroll(panel) };
            AutomationProperties.SetAutomationId(shell, "FusionMonitorPanel");
            return shell;
        }

        private TextBlock MonitorMetric(StackPanel parent, string label)
        {
            var row = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 7, 0, 0) };
            var value = Text("—", 12, "Text", true);
            value.FontFamily = TelemetryFont;
            DockPanel.SetDock(value, Dock.Right);
            row.Children.Add(value);
            row.Children.Add(Text(label, 11.5, "Muted"));
            parent.Children.Add(row);
            return value;
        }

        private void LayoutMonitor(double width)
        {
            if (width <= 0) return;
            monitorPanel.Width = Math.Min(MonitorWidth, Math.Max(1, width - 2 * MonitorGutter));
            double dockWidth = MonitorWidth + MonitorGutter;
            var desired = new GridLength(monitorOpen && width - dockWidth >= MinimumContentBesideMonitor ? dockWidth : 0);
            if (monitorColumn.Width != desired) monitorColumn.Width = desired;
        }

        private void ToggleMonitor()
        {
            monitorOpen = !monitorOpen;
            monitorPanel.Visibility = monitorOpen ? Visibility.Visible : Visibility.Collapsed;
            var body = (Grid)monitorPanel.Parent;
            LayoutMonitor(body.ActualWidth);
            monitorToggle.Content = monitorOpen ? EditorField.L("收起运行面板", "Close activity") : EditorField.L("运行面板", "Activity");
            if (!monitorOpen) return;
            RefreshMonitor();
            Slide(monitorOffset, TranslateTransform.XProperty, 18, 0, 200);
            Reveal(monitorPanel, .55, 170);
        }

        private void OpenFusionStatus()
        {
            if (!String.IsNullOrEmpty(launchFailure)) { ShowLaunchActivity(); return; }
            if (busy || updating || sessionEnded)
            {
                ShowLaunchActivity();
                return;
            }
            setupDismissed = false;
            setupRequested = true;
            if (tab != HomeTab) SelectTab(HomeTab);
            else RefreshSetupGuide();
            if (setupGuide != null) setupGuide.BringIntoView();
        }

        private void LaunchFromUi()
        {
            try { Launch(); }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                SetLaunchIssue(e);
                ShowLaunchActivity();
            }
        }

        private void StartFusionSession()
        {
            launchFailure = null;
            launchRemedy = LaunchRemedy.None;
            sessionExitCode = null;
            sessionScriptErrors = null;
            sessionReachedGameplay = false;
            sessionClock = System.Diagnostics.Stopwatch.StartNew();
            sessionEnded = gameProcessSeen = false;
            liveSession = null;
            lastMonitorLog = "";
            trendSamples.Clear();
        }

        private void RefreshFusionStatus()
        {
            if (fusionStatus == null || launch == null) return;
            string label, color;
            if (updating) { label = launcherUpdateInProgress ? EditorField.L("正在更新启动器", "Launcher update")
                : EditorField.L("正在处理运行库", "Runtime operation"); color = "AccentInk"; }
            else if (busy)
            {
                label = LaunchStage();
                color = "AccentInk";
            }
            else if (!String.IsNullOrEmpty(launchFailure)) { label = EditorField.L("查看启动详情", "Launch details"); color = "Error"; }
            else if (!gameReady) { label = EditorField.L("定位游戏", "Locate game"); color = "AccentInk"; }
            else if (!runtimeReady) { label = EditorField.L("配置运行库", "Set up runtime"); color = "AccentInk"; }
            else if (!launchReady) { label = EditorField.L("检查启动配置", "Check launch setup"); color = "AccentInk"; }
            else if (sessionEnded) { label = EditorField.L("查看上次运行", "View last session"); color = "Muted"; }
            else { label = EditorField.L("可以启动", "Ready to launch"); color = "Success"; }
            fusionStatus.Content = label;
            fusionStatus.Foreground = Brush(color);
            fusionStatus.ToolTip = gameReady ? gameDirectory : EditorField.L("打开启动准备", "Open launch setup");
            if (homeHeroSummary != null)
            {
                string explanation = busy ? label :
                    !String.IsNullOrEmpty(launchFailure) ? EditorField.L("查看运行面板中的上次启动问题。", "Open Activity for the last launch issue.") :
                    !gameReady ? EditorField.L("先选择包含游戏程序的文件夹。", "Start by choosing the folder containing the game.") :
                    !runtimeReady ? EditorField.L("准备 Larp 运行库后就能启动。", "Set up the Larp runtime to play.") :
                    !launchReady ? EditorField.L("检查当前存档和启动配置。", "Check your active save and launch setup.") :
                    pending.Count > 0 || HomeSessionDirty() ? EditorField.L("启动时会保存当前修改。", "Launching will save your current changes.") : "";
                homeHeroSummary.Text = explanation;
                homeHeroSummary.Visibility = explanation.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            string action = busy ? (HasFreshPipelineQueue
                ? EditorField.L("正在编译管线", "Compiling pipelines") : label) : PrimaryLaunchLabel();
            if (!Equals(launch.Content, action)) { launch.Content = action; if (IsLoaded) Reveal(launch, .73, 140); }
            launch.IsEnabled = CanUseLaunchAction && (!checkingReleases || launchReady || !gameReady);

            RefreshFusionOperation();
            if (monitorOpen) RefreshMonitor();
        }

        private void RefreshFusionOperation()
        {
            if (fusionPhase == null) return;
            bool directoryTask = directoryDownloadCts != null;
            bool officialTask = officialDownload != null;
            fusionPhase.Text = directoryTask ? directoryDownloadMessage : officialTask ? releaseMessage : runtimePhase;
            fusionPhase.ToolTip = fusionPhase.Text;
            fusionPhase.Visibility = fusionProgress.Visibility = updating && !String.IsNullOrEmpty(fusionPhase.Text)
                ? Visibility.Visible : Visibility.Collapsed;
            fusionProgress.IsIndeterminate = !launcherUpdateInProgress && fusionProgress.IsVisible && AnimateUi &&
                (directoryTask ? directoryDownloadIndeterminate : !officialTask || installingOfficial);
            fusionProgress.Value = Math.Min(1, Math.Max(0, launcherUpdateInProgress ? launcherUpdateFraction :
                directoryTask ? directoryDownloadFraction : downloadFraction));
        }

        private void CaptureMonitor(string tail, SessionPerformance.Telemetry live)
        {
            liveSession = busy ? live : null;
            if (busy)
            {
                long now = DateTime.UtcNow.Ticks;
                long cutoff = Math.Max(launchedAt.UtcTicks, now - TimeSpan.FromMinutes(1).Ticks);
                foreach (var sample in SessionPerformance.ReadFrameWindows(tail))
                    if (sample.Playable && sample.Stamp >= cutoff && sample.Stamp <= now) trendSamples[sample.Stamp] = sample;
                sessionReachedGameplay |= trendSamples.Count > 0;
                foreach (var old in trendSamples.Keys.TakeWhile(stamp => stamp < cutoff).ToArray())
                    trendSamples.Remove(old);
            }
            var lines = tail.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Trim()).Where(line => line.Length > 0);
            lastMonitorLog = String.Join("\n", lines.Where(line => !line.Contains(" INFO larp_gpu::host:"))
                .Reverse().Take(3).Reverse()
                .Select(line => line.Length > 140 ? line.Substring(0, 140) + "…" : line));
            RefreshFusionStatus();
        }

        private void RefreshMonitor()
        {
            monitorCaption.Text = busy ? EditorField.L("当前运行", "Current session") : EditorField.L("最近一次运行", "Last session");
            RefreshLaunchActivity();
            trend.Visibility = trendCaption.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            trendCaption.Text = trendSamples.Count > 0
                ? EditorField.L("最近 60 秒 · 原生帧率", "Last 60 seconds · Native FPS")
                : EditorField.L("等待有效的游戏场景样本", "Waiting for valid gameplay samples");
            long now = DateTime.UtcNow.Ticks;
            var sample = busy ? trendSamples.Values.LastOrDefault() : null;
            if (sample != null && now - sample.Stamp > TimeSpan.FromSeconds(20).Ticks) sample = null;
            trend.SetSamples(busy ? trendSamples.Values : Enumerable.Empty<FrameWindow>(), now, Brush("Rule"), Brush("AccentInk"));
            var past = !busy ? currentPerformance : null;
            double? fps = sample != null ? sample.Fps : past != null && past.Windows > 0 ? (double?)past.RecentFps : null;
            double? p99 = sample != null ? sample.P99 : past != null && past.Windows > 0 ? (double?)past.RecentP99 : null;
            monitorFps.Text = fps.HasValue ? fps.Value.ToString("F1", CultureInfo.CurrentCulture) + " FPS" : "—";
            monitorP99.Text = p99.HasValue ? p99.Value.ToString("F1", CultureInfo.CurrentCulture) + " ms" : "—";
            var used = busy && liveSession != null ? liveSession.Vram : past != null ? past.PeakVramMb : null;
            var budget = busy && liveSession != null ? liveSession.Budget : past != null ? past.VramBudgetAtPeakMb : null;
            monitorMemory.Text = used.HasValue && budget > 0
                ? String.Format("{0:F1} / {1:F1} GiB", used / 1024d, budget / 1024d) : "—";
            monitorBudget.Visibility = used.HasValue && budget > 0 ? Visibility.Visible : Visibility.Collapsed;
            double pressure = used.HasValue && budget > 0 ? Math.Min(1, (double)used.Value / budget.Value) : 0;
            if (!Equals(monitorBudget.GetAnimationBaseValue(ProgressBar.ValueProperty), pressure))
            {
                double previous = monitorBudget.Value;
                monitorBudget.BeginAnimation(ProgressBar.ValueProperty, null);
                monitorBudget.Value = pressure;
                if (AnimateUi && monitorBudget.IsVisible)
                    monitorBudget.BeginAnimation(ProgressBar.ValueProperty,
                        new DoubleAnimation(previous, pressure, TimeSpan.FromMilliseconds(180)) { FillBehavior = FillBehavior.Stop });
            }
            monitorProtection.Text = FrameProtectionStatus();
            monitorLog.Text = lastMonitorLog.Length > 0 ? lastMonitorLog : EditorField.L("暂无其他运行消息", "No other runtime messages");
        }
    }

    internal sealed class FrameTrend : FrameworkElement
    {
        private readonly long window = TimeSpan.FromMinutes(1).Ticks;
        private FrameWindow[] samples = new FrameWindow[0];
        private long end;
        private Brush rule, accent;

        internal void SetSamples(IEnumerable<FrameWindow> values, long now, Brush ruleColor, Brush lineColor)
        {
            samples = values.Where(value => value.Stamp >= now - window).ToArray();
            end = now;
            rule = ruleColor;
            accent = lineColor;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext context)
        {
            if (rule == null || ActualWidth <= 0 || ActualHeight <= 0) return;
            double width = ActualWidth - 2, height = ActualHeight - 4;
            if (width <= 0 || height <= 0) return;
            var gridPen = new Pen(rule, 1);
            for (int i = 0; i <= 3; i++)
                context.DrawLine(gridPen, new Point(1, 2 + height * i / 3), new Point(width + 1, 2 + height * i / 3));
            double ceiling = Math.Max(60, Math.Ceiling(samples.Select(sample => sample.Fps).DefaultIfEmpty(0).Max() / 30) * 30);
            var linePen = new Pen(accent, 1.7);
            Point? previous = null;
            long previousStamp = 0;
            foreach (var sample in samples)
            {
                var point = new Point(1 + width * (sample.Stamp - end + window) / window, 2 + height * (1 - sample.Fps / ceiling));
                if (previous.HasValue && sample.Stamp - previousStamp <= TimeSpan.FromSeconds(12).Ticks)
                    context.DrawLine(linePen, previous.Value, point);
                else context.DrawEllipse(accent, null, point, 1.7, 1.7);
                previous = point;
                previousStamp = sample.Stamp;
            }
        }
    }
}
