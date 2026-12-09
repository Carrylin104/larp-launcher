using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace LarpLauncher
{
    internal sealed partial class LauncherWindow
    {
        private void OpenPluginMarket()
        {
            string title = EditorField.L("插件市场", "Plugin market");
            var dialog = SessionDialog(title, 720, 540);
            var layout = DialogLayout(dialog);
            var head = new StackPanel();
            head.Children.Add(HomeText(title, 23, "Text", true));
            var hint = HomeText(EditorField.L("粘贴 GitHub 公开仓库、发布页或附件链接，安装 Windows x64 插件。",
                "Paste a public GitHub repository, release, or attachment URL to install Windows x64 plugins."), 13, "Muted");
            hint.Margin = new Thickness(0, 5, 0, 12);
            head.Children.Add(hint);

            var lookupRow = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 12) };
            var lookup = new Button { Content = EditorField.L("查询发布", "Find release"), Style = (Style)FindResource("Primary") };
            lookup.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(lookup, Dock.Right);
            lookupRow.Children.Add(lookup);
            var link = new TextBox { MinHeight = 36, MaxLength = 2048, VerticalContentAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(link, EditorField.L("GitHub 链接", "GitHub URL"));
            link.ToolTip = "https://github.com/<owner>/<repo>/releases/tag/<version>";
            lookupRow.Children.Add(link);
            head.Children.Add(lookupRow);
            Add(layout, head, 0);

            var results = new Grid { Margin = new Thickness(0, 3, 0, 0) };
            results.RowDefinitions.Add(Row(false));
            results.RowDefinitions.Add(Row(true));
            results.RowDefinitions.Add(Row(false));
            var releaseLabel = HomeText("", 15, "Text", true);
            releaseLabel.Margin = new Thickness(0, 0, 0, 10);
            releaseLabel.Visibility = Visibility.Collapsed;
            Add(results, releaseLabel, 0);
            var assets = new ListBox
            {
                Background = Brush("Input"), Foreground = Brush("Text"), BorderBrush = Brush("Rule"),
                Visibility = Visibility.Collapsed, HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(assets, ScrollBarVisibility.Auto);
            AutomationProperties.SetName(assets, EditorField.L("可安装的发布附件", "Installable release attachments"));
            Add(results, assets, 1);
            var status = HomeText(EditorField.L("支持 ZIP、DLL 和 ASI 发布附件。", "Supports ZIP, DLL and ASI release attachments."), 12, "Muted");
            status.Margin = new Thickness(0, 10, 0, 0);
            Add(results, status, 2);
            Add(layout, results, 1);

            var actions = DialogActions(dialog, EditorField.L("关闭", "Close"));
            var install = new Button { Content = EditorField.L("下载并安装…", "Download and install…"), Style = (Style)FindResource("Primary") };
            install.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(install);
            Add(layout, actions, 2);

            var closeButton = (Button)actions.Children[0];
            GithubModRelease release = null;
            CancellationTokenSource operation = null;
            bool committing = false, cancelled = false;
            Action refresh = delegate
            {
                bool idle = operation == null;
                link.IsEnabled = assets.IsEnabled = idle;
                lookup.IsEnabled = idle && link.Text.Trim().Length > 0;
                install.IsEnabled = idle && assets.SelectedItem != null;
                lookup.IsDefault = lookup.IsEnabled && !install.IsEnabled;
                install.IsDefault = install.IsEnabled;
                closeButton.IsEnabled = !committing;
                closeButton.Content = idle ? EditorField.L("关闭", "Close") : EditorField.L("取消", "Cancel");
            };
            Action<string, bool> message = delegate(string text, bool error)
            {
                status.Text = text;
                status.Foreground = Brush(error ? "Error" : "Muted");
            };
            Action resetResults = delegate
            {
                release = null;
                assets.ItemsSource = null;
                assets.Visibility = releaseLabel.Visibility = Visibility.Collapsed;
            };
            dialog.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e)
            {
                if (operation == null) return;
                e.Cancel = true;
                if (committing) return;
                cancelled = true;
                operation.Cancel();
                message(EditorField.L("正在取消…", "Cancelling…"), false);
            };
            link.TextChanged += delegate { resetResults(); refresh(); };
            assets.SelectionChanged += delegate { refresh(); };

            lookup.Click += async delegate
            {
                if (operation != null) return;
                resetResults();
                operation = new CancellationTokenSource(TimeSpan.FromSeconds(35));
                var token = operation.Token;
                cancelled = false;
                refresh();
                message(EditorField.L("正在读取 GitHub 发布…", "Reading GitHub releases…"), false);
                try
                {
                    var source = GithubModSource.ParseLink(link.Text);
                    release = await Task.Run(() => source.Resolve(token));
                    token.ThrowIfCancellationRequested();
                    releaseLabel.Text = release.Repository + "  /  " + release.Tag +
                        (release.Prerelease ? EditorField.L("  ·  预发布", "  ·  Prerelease") : "");
                    assets.ItemsSource = release.Assets;
                    assets.SelectedIndex = release.Assets.Length == 1 ? 0 : -1;
                    assets.Visibility = releaseLabel.Visibility = Visibility.Visible;
                    message(EditorField.L("选择要安装的发布附件。", "Choose a release attachment to install."), false);
                }
                catch (OperationCanceledException)
                {
                    message(cancelled ? EditorField.L("已取消查询。", "Lookup cancelled.") :
                        EditorField.L("查询超时，可以重试。", "The lookup timed out. Try again."), false);
                }
                catch (Exception error) { message(error.Message, true); }
                finally { operation.Dispose(); operation = null; refresh(); }
            };

            install.Click += async delegate
            {
                var asset = assets.SelectedItem as GithubModAsset;
                if (asset == null || operation != null) return;
                if (!File.Exists(game.RuntimePath(false)))
                {
                    message(EditorField.L("请先将启动器配置到含 larp.exe 的 Larp 目录。",
                        "Set up the launcher in a Larp installation containing larp.exe first."), true);
                    return;
                }
                try { RequireIdle(); }
                catch (IOException error) { message(error.Message, true); return; }
                if (!GraphicsActionsReady) return;
                operation = new CancellationTokenSource(TimeSpan.FromMinutes(5));
                var token = operation.Token;
                cancelled = false;
                bool downloading = true;
                refresh();
                message(EditorField.L("正在下载并检查 ", "Downloading and checking ") + asset.Name, false);
                var progress = new Progress<long>(bytes =>
                {
                    if (downloading && !token.IsCancellationRequested)
                        message(EditorField.L("正在下载 ", "Downloading ") + LocalFiles.Size(bytes) + " / " + LocalFiles.Size(asset.Size), false);
                });
                try
                {
                    using (var package = await Task.Run(() => PreparedModPackage.Fetch(asset, progress, token)))
                    {
                        downloading = false;
                        token.ThrowIfCancellationRequested();
                        operation.CancelAfter(Timeout.Infinite);
                        bool? enable = ConfirmPluginFiles(dialog, release.Repository, asset, package);
                        if (!enable.HasValue)
                        {
                            message(EditorField.L("已取消安装。", "Installation cancelled."), false);
                            return;
                        }
                        token.ThrowIfCancellationRequested();
                        RequireIdle();
                        if (!GraphicsActionsReady) return;
                        committing = true;
                        refresh();
                        message(EditorField.L("正在安装插件…", "Installing plugins…"), false);
                        if (enable.Value && package.Plugins.Any(path => new ModEntry { Name = Path.GetFileName(path) }.Trainer))
                            BackupBeforeTrainer(false);
                        var preserved = await Task.Run(() => game.InstallMarketMods(package.Plugins, package.Configs, package.ExtractDirectory, enable.Value));
                        RefreshTrainerControls();
                        string complete = EditorField.L("已安装 ", "Installed ") + String.Join("、", package.Plugins.Select(Path.GetFileName));
                        complete += enable.Value ? EditorField.L("。下次启动时加载。", ". Loads on the next launch.") :
                            EditorField.L("。可在 Mod 中心勾选启用。", ". Enable in the Mod Center.");
                        if (preserved.Length > 0)
                            complete += EditorField.L(" 已保留现有配套文件 ", " Existing companion files kept: ") + preserved.Length;
                        message(complete, false);
                        Say(complete, false);
                    }
                }
                catch (OperationCanceledException)
                {
                    message(cancelled ? EditorField.L("已取消安装。", "Installation cancelled.") :
                        EditorField.L("下载超时，可以重试。", "The download timed out. Try again."), false);
                }
                catch (System.Net.WebException)
                {
                    message(EditorField.L("无法从 GitHub 下载附件，可以重试。", "Could not download the GitHub attachment. Try again."), true);
                }
                catch (Exception error) { message(error.Message, true); }
                finally { downloading = committing = false; operation.Dispose(); operation = null; refresh(); }
            };

            refresh();
            dialog.Loaded += delegate { link.Focus(); };
            dialog.ShowDialog();
        }

        private bool? ConfirmPluginFiles(Window owner, string repository, GithubModAsset asset, PreparedModPackage package)
        {
            string title = EditorField.L("确认安装插件", "Review plugin installation");
            var dialog = SessionDialog(title, 620, 460);
            dialog.Owner = owner;
            var layout = DialogLayout(dialog);
            var head = new StackPanel();
            head.Children.Add(HomeText(title, 20, "Text", true));
            var source = HomeText(repository + "  /  " + asset.Tag + "\n" + asset.Name, 13, "Muted");
            source.Margin = new Thickness(0, 6, 0, 9);
            head.Children.Add(source);
            Add(layout, head, 0);

            var list = new StackPanel();
            list.Children.Add(HomeText(EditorField.L("将安装的插件", "Plugins to install"), 14, "Text", true));
            foreach (string file in package.Plugins) list.Children.Add(HomeText(package.FileLabel(file), 13, "Text"));
            if (package.Configs.Length > 0)
            {
                var files = HomeText(String.Join("\n", package.Configs.Select(package.FileLabel)), 12, "Muted");
                var attachments = Disclosure(EditorField.L("配套文件", "Companion files") + " (" + package.Configs.Length + ")", files);
                attachments.Margin = new Thickness(0, 9, 0, 2);
                attachments.ToolTip = EditorField.L("已有同名配置和资源会保留。", "Existing configuration and resource files are preserved.");
                list.Children.Add(attachments);
            }
            if (package.HasExternalLoader)
            {
                var note = HomeText(EditorField.L("压缩包另含外部加载器文件。此安装仅部署 mods 插件及配套数据。",
                    "This archive also contains external loader files. The market installs only the mods and their companion data."), 12, "AccentInk");
                note.Margin = new Thickness(0, 10, 0, 0);
                list.Children.Add(note);
            }
            var digest = HomeText((package.Download.VerifiedHash
                ? EditorField.L("已核对 GitHub SHA-256", "Matched the GitHub SHA-256")
                : EditorField.L("本地计算 SHA-256", "Locally computed SHA-256")) + "\n" + package.Download.SHA256,
                11, "Muted");
            digest.Margin = new Thickness(0, 10, 0, 4);
            list.Children.Add(digest);
            Add(layout, Scroll(list), 1);

            var footer = new StackPanel();
            var activate = new CheckBox { Content = EditorField.L("安装后启用，下次启动时加载", "Enable after installation and load on next launch"),
                Margin = new Thickness(0, 10, 0, 0) };
            footer.Children.Add(activate);
            var buttons = DialogActions(dialog, UiText.T("取消"));
            var accept = Button(EditorField.L("确认安装", "Install"), () => dialog.DialogResult = true, "Primary");
            accept.Margin = new Thickness(8, 0, 0, 0);
            accept.IsDefault = true;
            buttons.Children.Add(accept);
            footer.Children.Add(buttons);
            Add(layout, footer, 2);
            return dialog.ShowDialog() == true ? activate.IsChecked == true : (bool?)null;
        }
    }
}