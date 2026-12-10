using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace LarpLauncher
{
    internal sealed class LauncherRelease
    {
        internal readonly string Tag;
        internal readonly LauncherReleaseAsset Asset;
        internal LauncherRelease(string tag, LauncherReleaseAsset asset) { Tag = tag; Asset = asset; }
    }

    internal sealed class LauncherReleaseAsset
    {
        internal readonly string Name, Sha256;
        internal readonly Uri Url;
        internal readonly long Size;
        internal LauncherReleaseAsset(string name, string sha256, Uri url, long size)
        {
            Name = name; Sha256 = sha256; Url = url; Size = size;
        }
    }

    internal static class LauncherReleaseCheck
    {
        private const string Repository = "Carrylin104/larp-launcher";
        internal const string Project = "https://github.com/" + Repository + "/releases";

        internal static LauncherRelease LatestStable()
        {
            var request = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + Repository + "/releases/latest");
            request.Timeout = 10000;
            request.ReadWriteTimeout = 10000;
            request.UserAgent = "Carrylin104-LarpLauncher";
            request.Accept = "application/vnd.github+json";
            request.Headers["X-GitHub-Api-Version"] = "2026-03-10";
            request.AllowAutoRedirect = false;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var result = (HttpWebResponse)request.GetResponse())
            using (var input = result.GetResponseStream())
            using (var reader = new StreamReader(input, Encoding.UTF8))
            {
                if (result.StatusCode != HttpStatusCode.OK) throw new IOException(EditorField.L("发布服务器没有返回版本。", "The release server did not return a version."));
                char[] buffer = new char[262145];
                int count = reader.ReadBlock(buffer, 0, buffer.Length);
                if (count == buffer.Length) throw new IOException(EditorField.L("版本响应过大。", "The release response was too large."));
                return ParseRelease(new string(buffer, 0, count));
            }
        }

        internal static string Parse(string data)
        {
            return ParseRelease(data).Tag;
        }

        internal static LauncherRelease ParseRelease(string data)
        {
            var item = new JavaScriptSerializer().Deserialize<ReleaseCatalog.ReleaseJson>(data);
            if (item == null || item.draft || item.prerelease || Number(item.tag_name) == null)
                throw new IOException(EditorField.L("启动器发布版本格式无效。", "The launcher release version is invalid."));
            var tag = item.tag_name;
            var expectedName = @"\Alarp[a-z0-9._-]*-v?" + Regex.Escape(tag.Substring(1)) + @"(?:-[a-z0-9.]+)*-win-x64\.zip\z";
            var matches = (item.assets ?? new ReleaseCatalog.AssetJson[0]).Where(asset => asset != null &&
                Regex.IsMatch(asset.name ?? "", expectedName, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) &&
                asset.size > 0 && asset.size <= 32 * 1024 * 1024 &&
                Regex.IsMatch(asset.digest ?? "", @"\Asha256:[a-fA-F0-9]{64}\z") &&
                asset.browser_download_url == Project + "/download/" + tag + "/" + asset.name).ToArray();
            var selected = matches.Length == 1 ? matches[0] : null;
            return new LauncherRelease(tag, selected == null ? null : new LauncherReleaseAsset(
                selected.name, selected.digest.Substring(7), new Uri(selected.browser_download_url), selected.size));
        }

        internal static Version Number(string tag)
        {
            if (!Regex.IsMatch(tag ?? "", @"\Av[0-9]{1,8}(?:\.[0-9]{1,8}){1,2}\z")) return null;
            var value = new Version(tag.Substring(1));
            return value.Build < 0 ? new Version(value.Major, value.Minor, 0) : value;
        }

        internal static bool IsNew(string tag, string acknowledged)
        {
            var installed = Number(LauncherWindow.LauncherVersion);
            var version = Number(tag);
            return version != null && version > installed && version > (Number(acknowledged) ?? installed);
        }

        internal static string ReleasePage(string tag)
        {
            if (Number(tag) == null) throw new ArgumentException("Invalid release tag.", "tag");
            return Project + "/tag/" + Uri.EscapeDataString(tag);
        }
    }

    internal sealed partial class LauncherWindow
    {
        private bool checkingLauncherRelease;
        private bool launcherReleaseClosed;
        private bool launcherUpdateInProgress;
        private DispatcherTimer launcherReleaseTimer, launcherNoticeTimer;
        private Button launcherReleaseBadge, launcherReleaseOpen, launcherReleaseRead, launcherReleaseRefresh;
        private Button launcherReleaseInstall, launcherReleaseRestore;
        private ProgressBar launcherReleaseProgress;
        private TextBlock launcherReleaseDetails;
        private LauncherRelease latestLauncherRelease;
        private string latestLauncherTag, launcherReadTag, launcherNotifiedTag, launcherReleaseMessage;
        private bool launcherReleaseError;
        private double launcherUpdateFraction;

        private void ShowBrowserPage(string url)
        {
            using (var process = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })) { }
        }

        private Button LauncherReleaseBadge()
        {
            launcherReleaseBadge = Button("", ViewLauncherUpdate, "SubtleBtn");
            launcherReleaseBadge.Margin = new Thickness(8, 0, 0, 0);
            launcherReleaseBadge.Visibility = Visibility.Collapsed;
            AutomationProperties.SetAutomationId(launcherReleaseBadge, "GitHubLauncherReleaseBadge");
            return launcherReleaseBadge;
        }

        private UIElement LauncherReleasePane()
        {
            var panel = new StackPanel();
            panel.Children.Add(Text(EditorField.L("GitHub 启动器更新", "GitHub launcher releases"), 17, "Text", true));
            launcherReleaseDetails = HomeText("", 12, "Muted");
            launcherReleaseDetails.Margin = new Thickness(0, 5, 0, 7);
            AutomationProperties.SetAutomationId(launcherReleaseDetails, "GitHubLauncherReleaseDetails");
            panel.Children.Add(launcherReleaseDetails);

            var automatic = new CheckBox
            {
                Content = EditorField.L("运行期间自动提醒 GitHub 新发布", "Notify about new GitHub releases while running"),
                IsChecked = LauncherReleaseNotificationsEnabled(),
                Margin = new Thickness(0, 0, 0, 6)
            };
            automatic.Click += delegate
            {
                try
                {
                    SaveLauncherReleasePreference("launcher_release_notifications", automatic.IsChecked == true ? "1" : "0");
                    if (automatic.IsChecked == true) RefreshLauncherRelease(false);
                }
                catch (Exception error)
                {
                    automatic.IsChecked = LauncherReleaseNotificationsEnabled();
                    Say(error.Message, true);
                }
            };
            panel.Children.Add(automatic);
            launcherReleaseProgress = new ProgressBar { Minimum = 0, Maximum = 1, Height = 4, Margin = new Thickness(0, 0, 0, 8) };
            panel.Children.Add(launcherReleaseProgress);
            var actions = new WrapPanel();
            launcherReleaseInstall = Button(EditorField.L("下载并安装…", "Download and install…"), InstallLauncherRelease, "Primary");
            AutomationProperties.SetAutomationId(launcherReleaseInstall, "GitHubLauncherInstall");
            launcherReleaseRestore = Button(EditorField.L("回退启动器…", "Restore launcher…"), RestoreLauncherRelease, "SubtleBtn");
            launcherReleaseRefresh = Button(EditorField.L("立即检查", "Check now"), CheckLauncherRelease, "SubtleBtn");
            launcherReleaseOpen = Button(EditorField.L("查看 GitHub 发布", "View GitHub release"), OpenLauncherRelease, "SubtleBtn");
            launcherReleaseRead = Button(EditorField.L("将本版标为已读", "Mark this release as read"), MarkLauncherReleaseRead, "SubtleBtn");
            foreach (var action in new[] { launcherReleaseInstall, launcherReleaseRestore, launcherReleaseRefresh, launcherReleaseOpen, launcherReleaseRead })
            {
                action.Margin = new Thickness(0, 0, 6, 4);
                actions.Children.Add(action);
            }
            panel.Children.Add(actions);
            RefreshLauncherReleaseUi();
            return Card(panel, new Thickness(16), new Thickness(0, 0, 7, 12));
        }

        private bool LauncherReleaseNotificationsEnabled()
        {
            try { return game.DesktopPreferences().GetEntry("launcher_release_notifications") != "0"; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private void SaveLauncherReleasePreference(string key, string value)
        {
            var edit = new GameFiles.EditableIni(game.DesktopPreferencesPath);
            var changed = new IniDocument(edit.Document.Original, true);
            changed.Set(null, key, value);
            edit.Write(changed);
        }

        private void StartLauncherReleaseChecks()
        {
            if (launcherReleaseTimer != null || launcherReleaseClosed) return;
            LoadLauncherReleasePreferences();
            launcherReleaseTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            launcherReleaseTimer.Tick += delegate
            {
                launcherReleaseTimer.Interval = TimeSpan.FromMinutes(30);
                if (LauncherReleaseNotificationsEnabled()) RefreshLauncherRelease(false);
            };
            launcherReleaseTimer.Start();
        }

        private void LoadLauncherReleasePreferences()
        {
            try
            {
                var prefs = game.DesktopPreferences();
                launcherReadTag = prefs.GetEntry("launcher_read_release");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private void StopLauncherReleaseChecks()
        {
            launcherReleaseClosed = true;
            if (launcherReleaseTimer != null) launcherReleaseTimer.Stop();
            if (launcherNoticeTimer != null) launcherNoticeTimer.Stop();
        }

        private void CheckLauncherRelease()
        {
            RefreshLauncherRelease(true);
        }

        private async void RefreshLauncherRelease(bool manual)
        {
            if (checkingLauncherRelease || launcherReleaseClosed || launcherUpdateInProgress) return;
            checkingLauncherRelease = true;
            launcherReleaseMessage = null;
            launcherReleaseError = false;
            RefreshLauncherReleaseUi();
            try
            {
                var release = await Task.Run((Func<LauncherRelease>)LauncherReleaseCheck.LatestStable);
                if (!launcherReleaseClosed)
                {
                    latestLauncherRelease = release;
                    ApplyLauncherRelease(release.Tag, !manual);
                }
            }
            catch (WebException error)
            {
                using (var response = error.Response as HttpWebResponse)
                {
                    launcherReleaseMessage = EditorField.L("暂时无法同步 GitHub 发布", "GitHub releases are temporarily unavailable") +
                        (response == null ? "。" : " · HTTP " + (int)response.StatusCode);
                    launcherReleaseError = true;
                }
            }
            catch (Exception)
            {
                launcherReleaseMessage = EditorField.L("暂时无法读取 GitHub 发布，稍后可重试。", "The GitHub release cannot be read right now. Try again later.");
                launcherReleaseError = true;
            }
            finally
            {
                checkingLauncherRelease = false;
                if (!launcherReleaseClosed) RefreshLauncherReleaseUi();
            }
        }

        private void ApplyLauncherRelease(string tag, bool automatic)
        {
            latestLauncherTag = tag;
            LoadLauncherReleasePreferences();
            if (automatic && LauncherReleaseCheck.IsNew(tag, launcherReadTag) && ClaimLauncherNotice(tag))
            {
                try { NotifyLauncherRelease(tag); }
                catch (System.ComponentModel.Win32Exception) { }
                catch (InvalidOperationException) { }
            }
            RefreshLauncherReleaseUi();
        }

        private bool ClaimLauncherNotice(string tag)
        {
            if (!LauncherReleaseCheck.IsNew(tag, launcherNotifiedTag)) return false;
            try
            {
                var edit = new GameFiles.EditableIni(game.DesktopPreferencesPath);
                if (edit.Document.GetEntry("launcher_release_notifications") == "0"
                    || !LauncherReleaseCheck.IsNew(tag, edit.Document.GetEntry("launcher_read_release"))
                    || !LauncherReleaseCheck.IsNew(tag, edit.Document.GetEntry("launcher_notified_release"))) return false;
                var changed = new IniDocument(edit.Document.Original, true);
                changed.Set(null, "launcher_notified_release", tag);
                edit.Write(changed);
                launcherNotifiedTag = tag;
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private void RefreshLauncherReleaseUi()
        {
            bool unread = LauncherReleaseCheck.IsNew(latestLauncherTag, launcherReadTag);
            if (launcherReleaseBadge != null)
            {
                launcherReleaseBadge.Visibility = unread ? Visibility.Visible : Visibility.Collapsed;
                launcherReleaseBadge.Content = unread ? EditorField.L("GitHub 新发布 ", "New GitHub release ") + latestLauncherTag : "";
                launcherReleaseBadge.ToolTip = EditorField.L("在启动器内查看与安装更新", "Review and install the update in the launcher");
            }
            if (launcherReleaseDetails == null) return;
            var summary = latestLauncherTag == null ? EditorField.L("跟踪 Carrylin104/larp-launcher 的正式发布。", "Following stable releases from Carrylin104/larp-launcher.")
                : EditorField.L("GitHub 最新正式版 ", "Latest stable on GitHub ") + latestLauncherTag +
                    (unread ? EditorField.L(" · 新发布", " · New release") : "");
            bool offered = LauncherReleaseCheck.IsNew(latestLauncherTag, null);
            bool installable = offered && latestLauncherRelease != null && latestLauncherRelease.Asset != null;
            if (offered && latestLauncherRelease != null && !installable)
                summary += "\n" + EditorField.L("此发布没有可校验的 Windows x64 安装 ZIP。", "This release has no verifiable Windows x64 ZIP.");
            string status = checkingLauncherRelease ? EditorField.L("正在同步 GitHub 发布…", "Checking GitHub releases…")
                : launcherReleaseMessage != null ? launcherReleaseMessage + (latestLauncherTag == null ? "" : "\n" +
                    EditorField.L("上次同步：", "Last successful check: ") + latestLauncherTag) : summary;
            launcherReleaseDetails.Text = EditorField.L("本机版本 ", "Installed version ") + LauncherVersion + "\n" + status;
            launcherReleaseDetails.Foreground = Brush(launcherReleaseError ? "Error" : unread ? "AccentInk" : "Muted");
            launcherReleaseRefresh.IsEnabled = !checkingLauncherRelease && !launcherUpdateInProgress;
            launcherReleaseInstall.IsEnabled = installable && !checkingLauncherRelease && !updating && !busy;
            launcherReleaseInstall.Visibility = installable ? Visibility.Visible : Visibility.Collapsed;
            bool canRestore = LauncherUpdater.HasBackup(game.Root);
            launcherReleaseRestore.Visibility = canRestore ? Visibility.Visible : Visibility.Collapsed;
            launcherReleaseRestore.IsEnabled = canRestore && !updating && !busy;
            launcherReleaseProgress.Visibility = launcherUpdateInProgress ? Visibility.Visible : Visibility.Collapsed;
            launcherReleaseProgress.Value = launcherUpdateFraction;
            launcherReleaseRead.Visibility = unread ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ViewLauncherUpdate()
        {
            if (autoHidden || autoMinimized) RestoreAfterGame();
            else if (WindowState == WindowState.Minimized) { WindowState = WindowState.Normal; Activate(); }
            if (tab != VersionsTab) SelectTab(VersionsTab);
            if (launcherReleaseDetails != null) launcherReleaseDetails.BringIntoView();
        }

        private void RequireLauncherSwitchReady()
        {
            RequireIdle();
            if (BlocksWindowClose || pending.Count != 0 || HomeSessionDirty() || LookDirty)
                throw new IOException(EditorField.L("请先完成当前操作并保存修改。", "Finish current operations and save your changes first."));
        }

        private async void InstallLauncherRelease()
        {
            var release = latestLauncherRelease;
            if (release == null || release.Asset == null || checkingLauncherRelease || updating ||
                !LauncherReleaseCheck.IsNew(release.Tag, null)) return;
            bool started = false;
            try
            {
                RequireLauncherSwitchReady();
                if (!ConfirmAction(EditorField.L("安装 GitHub 正式版 ", "Install the GitHub stable release ") + release.Tag +
                    EditorField.L("？将备份当前启动器与被替换的适配脚本，完成后自动重启。可通过同目录的 Larp-Launcher-Restore.exe 回退。",
                        "? The current launcher and replaced adapters will be backed up. The launcher restarts after installation. Use Larp-Launcher-Restore.exe to revert."))) return;
                started = launcherUpdateInProgress = updating = true;
                launcherUpdateFraction = 0;
                launcherReleaseError = false;
                launcherReleaseMessage = EditorField.L("正在下载启动器 ", "Downloading launcher ") + release.Tag;
                runtimePhase = launcherReleaseMessage;
                UpdateControls();
                string executable = System.Reflection.Assembly.GetExecutingAssembly().Location;
                var progress = new Progress<long>(bytes =>
                {
                    if (!launcherUpdateInProgress) return;
                    launcherUpdateFraction = Math.Max(0, Math.Min(1, (double)bytes / release.Asset.Size));
                    launcherReleaseMessage = launcherUpdateFraction >= 1
                        ? EditorField.L("正在核验下载包…", "Verifying the downloaded package…")
                        : EditorField.L("正在下载启动器 ", "Downloading launcher ") + release.Tag + " · " + launcherUpdateFraction.ToString("P0");
                    runtimePhase = launcherReleaseMessage;
                    RefreshLauncherReleaseUi();
                    RefreshFusionOperation();
                });
                string token = await Task.Run(() => LauncherUpdater.Prepare(game.Root, executable, LauncherVersion, release, progress, CancellationToken.None));
                launcherUpdateInProgress = updating = false;
                RequireLauncherSwitchReady();
                LauncherUpdater.StartWorker(game.Root, executable, token, "--install-launcher");
                Close();
            }
            catch (Exception error)
            {
                launcherReleaseMessage = error is WebException
                    ? EditorField.L("下载中断。请重试安装。", "Download interrupted. Try installing again.") : error.Message;
                launcherReleaseError = true;
            }
            finally
            {
                if (started)
                {
                    launcherUpdateInProgress = updating = false;
                    runtimePhase = null;
                }
                if (!launcherReleaseClosed) UpdateControls();
            }
        }

        private void RestoreLauncherRelease()
        {
            RequireLauncherSwitchReady();
            if (!LauncherUpdater.HasBackup(game.Root) || !ConfirmAction(EditorField.L(
                "恢复已备份的启动器并重启？", "Restore the backed-up launcher and restart?"))) return;
            LauncherUpdater.StartWorker(game.Root, System.Reflection.Assembly.GetExecutingAssembly().Location, "-", "--restore-launcher");
            Close();
        }

        private void OpenLauncherRelease()
        {
            ShowBrowserPage(latestLauncherTag == null ? LauncherReleaseCheck.Project : LauncherReleaseCheck.ReleasePage(latestLauncherTag));
            if (LauncherReleaseCheck.IsNew(latestLauncherTag, launcherReadTag)) MarkLauncherReleaseRead();
        }

        private void MarkLauncherReleaseRead()
        {
            LoadLauncherReleasePreferences();
            if (!LauncherReleaseCheck.IsNew(latestLauncherTag, launcherReadTag)) return;
            SaveLauncherReleasePreference("launcher_read_release", latestLauncherTag);
            launcherReadTag = latestLauncherTag;
            RefreshLauncherReleaseUi();
        }

        private void NotifyLauncherRelease(string tag)
        {
            EnsureLauncherTray();
            trayIcon.Visible = true;
            trayIcon.ShowBalloonTip(7000, EditorField.L("Larp 启动器 · GitHub 新发布", "Larp Launcher · New GitHub release"),
                EditorField.L("点击查看 ", "Click to view ") + tag, System.Windows.Forms.ToolTipIcon.Info);
            if (launcherNoticeTimer == null)
            {
                launcherNoticeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
                launcherNoticeTimer.Tick += delegate
                {
                    launcherNoticeTimer.Stop();
                    if (!autoHidden && trayIcon != null) trayIcon.Visible = false;
                };
            }
            launcherNoticeTimer.Stop();
            launcherNoticeTimer.Start();
        }
    }
}
