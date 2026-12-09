using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace LarpLauncher
{
    internal static class LauncherReleaseCheck
    {
        private const string Repository = "Carrylin104/larp-launcher";
        internal const string Project = "https://github.com/" + Repository + "/releases";
        internal const string TrackedBase = "v0.25.0";

        internal static string LatestStable()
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
                return Parse(new string(buffer, 0, count));
            }
        }

        internal static string Parse(string data)
        {
            var item = new JavaScriptSerializer().Deserialize<ReleaseCatalog.ReleaseJson>(data);
            if (item == null || item.draft || item.prerelease || Number(item.tag_name) == null)
                throw new IOException(EditorField.L("启动器发布版本格式无效。", "The launcher release version is invalid."));
            return item.tag_name;
        }

        internal static Version Number(string tag)
        {
            if (!Regex.IsMatch(tag ?? "", @"\Av[0-9]{1,8}(?:\.[0-9]{1,8}){1,2}\z")) return null;
            var value = new Version(tag.Substring(1));
            return value.Build < 0 ? new Version(value.Major, value.Minor, 0) : value;
        }

        internal static bool IsNew(string tag, string acknowledged)
        {
            var version = Number(tag);
            return version != null && version > Number(TrackedBase) && version > (Number(acknowledged) ?? Number(TrackedBase));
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
        private DispatcherTimer launcherReleaseTimer, launcherNoticeTimer;
        private Button launcherReleaseBadge, launcherReleaseOpen, launcherReleaseRead, launcherReleaseRefresh;
        private TextBlock launcherReleaseDetails;
        private string latestLauncherTag, launcherReadTag, launcherNotifiedTag, launcherReleaseMessage;
        private bool launcherReleaseError;

        private void ShowBrowserPage(string url)
        {
            using (var process = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })) { }
        }

        private Button LauncherReleaseBadge()
        {
            launcherReleaseBadge = Button("", OpenLauncherRelease, "SubtleBtn");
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
            var actions = new WrapPanel();
            launcherReleaseRefresh = Button(EditorField.L("立即检查", "Check now"), CheckLauncherRelease, "SubtleBtn");
            launcherReleaseOpen = Button(EditorField.L("查看 GitHub 发布", "View GitHub release"), OpenLauncherRelease, "SubtleBtn");
            launcherReleaseRead = Button(EditorField.L("将本版标为已读", "Mark this release as read"), MarkLauncherReleaseRead, "SubtleBtn");
            foreach (var action in new[] { launcherReleaseRefresh, launcherReleaseOpen, launcherReleaseRead })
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
            if (checkingLauncherRelease || launcherReleaseClosed) return;
            checkingLauncherRelease = true;
            launcherReleaseMessage = null;
            launcherReleaseError = false;
            RefreshLauncherReleaseUi();
            try
            {
                string tag = await Task.Run((Func<string>)LauncherReleaseCheck.LatestStable);
                if (!launcherReleaseClosed) ApplyLauncherRelease(tag, !manual);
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
                launcherReleaseBadge.ToolTip = EditorField.L("在浏览器打开启动器发布页", "Open the launcher release in your browser");
            }
            if (launcherReleaseDetails == null) return;
            var summary = latestLauncherTag == null ? EditorField.L("跟踪 Carrylin104/larp-launcher 的正式发布。", "Following stable releases from Carrylin104/larp-launcher.")
                : EditorField.L("GitHub 最新正式版 ", "Latest stable on GitHub ") + latestLauncherTag +
                    (unread ? EditorField.L(" · 新发布", " · New release") : "");
            launcherReleaseDetails.Text = checkingLauncherRelease ? EditorField.L("正在同步 GitHub 发布…", "Checking GitHub releases…")
                : launcherReleaseMessage != null ? launcherReleaseMessage + (latestLauncherTag == null ? "" : "\n" +
                    EditorField.L("上次同步：", "Last successful check: ") + latestLauncherTag) : summary;
            launcherReleaseDetails.Foreground = Brush(launcherReleaseError ? "Error" : unread ? "AccentInk" : "Muted");
            launcherReleaseRefresh.IsEnabled = !checkingLauncherRelease;
            launcherReleaseRead.Visibility = unread ? Visibility.Visible : Visibility.Collapsed;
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
