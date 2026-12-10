using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace LarpLauncher
{
    internal enum LaunchRemedy { None, GameFolder, Runtime, Language, Save, Options, Clean }

    internal sealed class LaunchCheckError : IOException
    {
        internal readonly LaunchRemedy Remedy;
        internal LaunchCheckError(LaunchRemedy remedy, string message) : base(message) { Remedy = remedy; }
    }

    internal sealed partial class LauncherWindow
    {
        private LaunchRemedy launchRemedy;
        private TextBlock monitorStage, monitorIssue;
        private Button monitorFix, monitorLogs;
        private Stopwatch sessionClock;
        private bool sessionWasClean, sessionReachedGameplay;
        private int? sessionExitCode;
        private sealed class ScriptErrors { internal volatile bool MissingGameFolder; }
        private ScriptErrors sessionScriptErrors;

        private bool CanUseLaunchAction
        {
            get { return !busy && !updating && !backingUpSave && !clearingCache && !saveBusy && !archivingPerformance && !performanceNeedsArchive; }
        }

        private string PrimaryLaunchLabel()
        {
            if (!gameReady) return EditorField.L("选择游戏目录", "Choose game folder");
            if (!runtimeReady)
                return CanInstallRuntimeFromSetup ? EditorField.L("下载并安装 Larp", "Download and install Larp")
                    : EditorField.L("配置运行库", "Set up runtime");
            if (!launchReady) return EditorField.L("修复启动配置", "Fix launch setup");
            return pending.Count > 0 || HomeSessionDirty()
                ? EditorField.L("保存并启动", "Save and launch") : UiText.T("启动游戏");
        }

        private bool CanInstallRuntimeFromSetup
        {
            get { return detectedScript == ScriptKind.Missing || !File.Exists(game.RuntimePath(false)); }
        }

        private void PrimaryLaunchAction()
        {
            if (!CanUseLaunchAction) return;
            if (!gameReady) { PickGame(); return; }
            if (!runtimeReady) { OpenRuntimeSetup(); return; }
            if (!launchReady)
            {
                if (RunSetupPreflight() == null) ShowLaunchActivity();
                return;
            }
            LaunchFromUi();
        }

        private async void OpenRuntimeSetup()
        {
            if (!CanUseLaunchAction || checkingReleases) return;
            if (!CanInstallRuntimeFromSetup)
            {
                directoryExpanded = true;
                SelectTab(VersionsTab);
                return;
            }

            officialExpanded = true;
            // Reuse the existing release lookup, progress and cancellation controls.
            if (!DirectoryCurrent()) checkedReleases = true;
            SelectTab(VersionsTab);
            if (!DirectoryCurrent()) await RefreshOfficialReleases();
            if (!DirectoryCurrent() || !CanUseLaunchAction) return;
            var release = releases.FirstOrDefault(item => item.Full.OfficialFullTag != null ||
                StableWindows.Eq(item.Tag, StableWindows.Tag130));
            if (release == null)
            {
                Say(EditorField.L("未找到带官方 SHA-256 的 Windows NVIDIA 完整包。可导入本地 ZIP。",
                    "No Windows NVIDIA full package with an official SHA-256 was found. You can import a local ZIP."), true);
                return;
            }
            chosenRelease = release.Tag;
            FillReleaseList();
            await InstallOfficialRelease(release, true);
        }

        private string RunSetupPreflight()
        {
            try
            {
                string report = game.CheckBeforeLaunch(gameDirectory, WantsChinese && !builtInLanguage);
                lastSetupCheck = true;
                launchFailure = null;
                launchRemedy = LaunchRemedy.None;
                RefreshSetupGuide();
                RefreshFusionStatus();
                return report;
            }
            catch (LaunchCheckError error)
            {
                SetLaunchIssue(error);
                return null;
            }
        }

        private void SetLaunchIssue(Exception error)
        {
            var check = error as LaunchCheckError;
            launchRemedy = check == null ? LaunchRemedy.None : check.Remedy;
            launchFailure = error.Message;
            if (check != null) lastSetupCheck = false;
            RefreshSetupGuide();
            RefreshFusionStatus();
            Say(launchFailure, true);
        }

        private void ShowLaunchActivity()
        {
            if (!monitorOpen) ToggleMonitor();
            else RefreshMonitor();
        }

        private string LaunchStage()
        {
            if (HasFreshPipelineQueue)
                return String.Format(EditorField.L("正在编译管线 · 剩余 {0:N0} 项", "Compiling pipelines · {0:N0} pending"), liveSession.Remaining);
            if (sessionReachedGameplay) return EditorField.L("游戏运行中", "Game running");
            return gameProcessSeen ? EditorField.L("正在加载游戏", "Loading game") : EditorField.L("正在启动", "Starting");
        }

        private bool HasFreshPipelineQueue
        {
            get { return liveSession != null && liveSession.Remaining > 0 &&
                DateTime.UtcNow.Ticks - liveSession.QueueUpdated <= TimeSpan.FromSeconds(30).Ticks; }
        }

        private void AddLaunchActivity(Panel panel)
        {
            monitorStage = HomeText("", 12, "AccentInk", true);
            monitorStage.Margin = new Thickness(0, 4, 0, 10);
            AutomationProperties.SetName(monitorStage, EditorField.L("启动阶段与耗时", "Launch stage and elapsed time"));
            panel.Children.Add(monitorStage);

            monitorIssue = HomeText("", 12, "Error");
            monitorIssue.Margin = new Thickness(0, 4, 0, 6);
            panel.Children.Add(monitorIssue);
            var actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            monitorFix = Button("", ApplyLaunchRemedy, "SubtleBtn");
            monitorFix.Margin = new Thickness(0, 0, 6, 4);
            actions.Children.Add(monitorFix);
            monitorLogs = Button(EditorField.L("查看日志", "View log"), delegate {
                if (monitorColumn.Width.Value == 0) ToggleMonitor();
                SelectTab(2);
            }, "SubtleBtn");
            actions.Children.Add(monitorLogs);
            panel.Children.Add(actions);
            actions.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding("Visibility") { Source = monitorIssue });
        }

        private string RemedyLabel()
        {
            switch (launchRemedy)
            {
                case LaunchRemedy.GameFolder: return EditorField.L("重新选择游戏目录", "Choose game folder again");
                case LaunchRemedy.Runtime: return EditorField.L("配置运行库", "Set up runtime");
                case LaunchRemedy.Language: return EditorField.L("打开运行库语言设置", "Open runtime language");
                case LaunchRemedy.Save: return EditorField.L("选择可用存档", "Choose a valid save");
                case LaunchRemedy.Options: return EditorField.L("编辑启动参数", "Edit launch arguments");
                case LaunchRemedy.Clean: return EditorField.L("本次无 Mod 启动", "Launch once without mods");
                default: return "";
            }
        }

        private void ApplyLaunchRemedy()
        {
            if (!CanUseLaunchAction) return;
            switch (launchRemedy)
            {
                case LaunchRemedy.GameFolder: PickGame(); break;
                case LaunchRemedy.Runtime: OpenRuntimeSetup(); break;
                case LaunchRemedy.Language: SelectTab(VersionsTab); runtime.BringIntoView(); runtime.Focus(); break;
                case LaunchRemedy.Save: SelectTab(SavesTab); break;
                case LaunchRemedy.Options: ShowLaunchOptionEditor(); break;
                case LaunchRemedy.Clean:
                    bool previous = cleanLaunch;
                    cleanLaunch = true;
                    try { Launch(); }
                    catch (OperationCanceledException) { cleanLaunch = previous; }
                    catch (Exception error) { cleanLaunch = previous; SetLaunchIssue(error); }
                    break;
            }
        }

        internal static bool ReportsMissingGameDirectory(string tail)
        {
            return tail.IndexOf("no game-dir.txt: run configure.cmd first", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void ClassifySessionFailure()
        {
            launchRemedy = LaunchRemedy.None;
            if ((sessionScriptErrors != null && sessionScriptErrors.MissingGameFolder) ||
                (launchedAt != default(DateTimeOffset) && File.GetLastWriteTimeUtc(game.LogPath + ".err") >= launchedAt.UtcDateTime &&
                ReportsMissingGameDirectory(game.LogTail())))
            {
                launchRemedy = LaunchRemedy.GameFolder;
                launchFailure = EditorField.L("启动脚本找不到游戏目录配置 game-dir.txt。", "The launch script could not find game-dir.txt.");
                return;
            }
            if (sessionWasClean || !runtimeReady) return;
            try
            {
                if (game.ReadMods().Any(mod => mod.Active))
                {
                    launchRemedy = LaunchRemedy.Clean;
                    launchFailure += "\n" + EditorField.L("已启用 Mod。可以用一次无 Mod 启动对照。", "Mods are enabled. Try one launch without mods to compare.");
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static Process StartObservedLaunch(ProcessStartInfo info, ScriptErrors errors)
        {
            info.RedirectStandardError = true;
            var process = new Process { StartInfo = info };
            process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs args) {
                if (args.Data != null && ReportsMissingGameDirectory(args.Data)) errors.MissingGameFolder = true;
            };
            try
            {
                if (!process.Start()) throw new IOException(EditorField.L("无法启动 Larp 进程。", "Could not start the Larp process."));
                process.BeginErrorReadLine();
                return process;
            }
            catch { process.Dispose(); throw; }
        }

        private void RefreshLaunchActivity()
        {
            if (monitorStage == null) return;
            monitorStage.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            if (busy)
            {
                var elapsed = sessionClock == null ? TimeSpan.Zero : sessionClock.Elapsed;
                monitorStage.Text = LaunchStage() + "\n" + String.Format(EditorField.L("已用 {0:D2}:{1:D2}", "Elapsed {0:D2}:{1:D2}"),
                    (int)elapsed.TotalMinutes, elapsed.Seconds);
            }
            monitorIssue.Text = launchFailure ?? "";
            monitorIssue.Visibility = !busy && !String.IsNullOrEmpty(launchFailure) ? Visibility.Visible : Visibility.Collapsed;
            monitorFix.Content = RemedyLabel();
            monitorFix.Visibility = launchRemedy == LaunchRemedy.None ? Visibility.Collapsed : Visibility.Visible;
            monitorFix.IsEnabled = CanUseLaunchAction && !checkingReleases;
        }
    }
}
