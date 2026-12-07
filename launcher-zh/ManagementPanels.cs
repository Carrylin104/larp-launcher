using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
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
        private const int VersionsTab = 3, SavesTab = 4;
        private OfficialRelease[] releases = new OfficialRelease[0];
        private string chosenRelease, releaseMessage = "";
        private bool checkedReleases, checkingReleases, releaseError;
        private ComboBox officialPicker;
        private TextBlock officialStatus, officialPackage;
        private ProgressBar officialProgress;
        private Button refreshOfficial, switchOfficial, cancelOfficial;
        private CancellationTokenSource officialDownload;
        private double downloadFraction;
        private bool installingOfficial;

        private SaveProfile[] profiles;
        private ComboBox savePicker;
        private TextBlock launchSave, saveStatus, activeSave;
        private Button useSave, openSave, backupSave, pickSave, scanSave;
        private bool saveBusy, backingUpSave;
        private string saveMessage = "";
        private bool saveMessageError;

        private UIElement OfficialPane()
        {
            var panel = new StackPanel();
            panel.Children.Add(Text("官方 Windows NVIDIA 版本", 16, "AccentInk", true));
            officialPicker = new ComboBox { Margin = new Thickness(0, 10, 0, 0) };
            AutomationProperties.SetName(officialPicker, "选择官方 Larp 版本");
            panel.Children.Add(officialPicker);
            officialPackage = Text("", 13, "Muted");
            officialPackage.TextWrapping = TextWrapping.Wrap;
            officialPackage.Margin = new Thickness(0, 8, 0, 0);
            panel.Children.Add(officialPackage);
            var actions = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            refreshOfficial = Button("检查新版本", CheckOfficialReleases);
            switchOfficial = Button("下载并切换", DownloadOfficialRelease, "Primary");
            cancelOfficial = Button("取消下载", delegate { if (officialDownload != null) officialDownload.Cancel(); });
            foreach (var action in new[] { refreshOfficial, switchOfficial, cancelOfficial })
            {
                action.Margin = new Thickness(0, 0, 8, 6);
                actions.Children.Add(action);
            }
            panel.Children.Add(actions);
            officialProgress = new ProgressBar { Height = 5, Minimum = 0, Maximum = 1, Margin = new Thickness(0, 5, 0, 4) };
            AutomationProperties.SetName(officialProgress, "官方下载进度");
            panel.Children.Add(officialProgress);
            officialStatus = Text("", 13, "Muted");
            officialStatus.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(officialStatus);
            officialPicker.SelectionChanged += delegate
            {
                var selected = officialPicker.SelectedItem as OfficialRelease;
                if (selected != null) chosenRelease = selected.Tag;
                RefreshOfficialControls();
            };
            FillReleaseList();
            return Card(panel, new Thickness(16), new Thickness(0, 0, 7, 12));
        }

        private void FillReleaseList()
        {
            if (officialPicker == null) return;
            officialPicker.ItemsSource = releases;
            if (releases.Length > 0)
                officialPicker.SelectedItem = releases.FirstOrDefault(release => release.Tag == chosenRelease) ?? releases[0];
        }

        private void RefreshOfficialControls()
        {
            if (officialPicker == null) return;
            var selected = officialPicker.SelectedItem as OfficialRelease;
            bool downloading = officialDownload != null;
            officialPicker.IsEnabled = releases.Length > 0 && !updating;
            refreshOfficial.IsEnabled = !checkingReleases && !updating;
            switchOfficial.IsEnabled = selected != null && !busy && !updating;
            cancelOfficial.Visibility = downloading && !installingOfficial ? Visibility.Visible : Visibility.Collapsed;
            cancelOfficial.IsEnabled = downloading && !officialDownload.IsCancellationRequested;
            officialProgress.Visibility = downloading ? Visibility.Visible : Visibility.Collapsed;
            officialProgress.IsIndeterminate = installingOfficial;
            officialProgress.Value = Math.Min(1, downloadFraction);
            if (selected != null)
            {
                string relation = selected.Tag == installedLabel ? "已安装" : selected == releases.FirstOrDefault() ? "最新稳定版" : "历史稳定版";
                var package = selected.PackageFor(installedLabel);
                officialPackage.Text = relation + "    " + (package == selected.Full ? "完整包 " : "更新包 ") +
                    (package.Size / 1048576d).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
                switchOfficial.Content = selected.Tag == installedLabel ? "重新安装" : "下载并切换";
            }
            else officialPackage.Text = checkingReleases ? "正在读取 GitHub 发布列表…" : "选择版本后可下载、校验并安装。";
            officialStatus.Text = releaseMessage;
            officialStatus.Foreground = Brush(releaseError ? "Error" : "Muted");
            officialStatus.Visibility = String.IsNullOrEmpty(releaseMessage) ? Visibility.Collapsed : Visibility.Visible;
        }

        private async void CheckOfficialReleases()
        {
            if (checkingReleases || updating) return;
            checkingReleases = true;
            checkedReleases = true;
            releaseMessage = "";
            RefreshOfficialControls();
            try
            {
                releases = await Task.Run(() => ReleaseCatalog.Fetch(CancellationToken.None));
                FillReleaseList();
                releaseError = false;
                releaseMessage = installedLabel == releases[0].Tag ? "已安装最新稳定版。" :
                    "最新稳定版 " + releases[0].Tag + " 可安装。";
            }
            catch (Exception e)
            {
                releaseError = true;
                releaseMessage = "无法读取 GitHub 发布列表。可以重试，或在下方导入更新包。" +
                    (e is System.Net.WebException ? "" : " " + e.Message);
            }
            finally { checkingReleases = false; RefreshOfficialControls(); }
        }

        private async void DownloadOfficialRelease()
        {
            if (updating || officialPicker == null) return;
            var selected = officialPicker.SelectedItem as OfficialRelease;
            if (selected == null) return;
            try { RequireIdle(); }
            catch (Exception e) { Say(e.Message, true); return; }
            string expected = installedFingerprint;
            var package = selected.PackageFor(installedLabel);
            var token = new CancellationTokenSource();
            officialDownload = token;
            downloadFraction = 0;
            releaseError = false;
            releaseMessage = "正在下载 " + selected.Tag + "…";
            updating = true;
            UpdateControls();
            var progress = new Progress<long>(bytes =>
            {
                if (officialDownload != token || installingOfficial) return;
                downloadFraction = (double)bytes / package.Size;
                releaseMessage = "正在下载 " + selected.Tag + "    " + (downloadFraction * 100).ToString("0", CultureInfo.InvariantCulture) + "%";
                RefreshOfficialControls();
            });
            try
            {
                string path = await Task.Run(() => ReleaseCatalog.Download(Path.Combine(game.Root, "larp-downloads"),
                    package, progress, token.Token));
                token.Token.ThrowIfCancellationRequested();
                installingOfficial = true;
                releaseMessage = "下载包已通过 SHA-256 校验，正在切换版本…";
                RefreshOfficialControls();
                RequireIdle();
                bool changed = await Task.Run(() => RuntimeUpdate.Read(path).Install(game, expected));
                ReadInstalledRuntime();
                if (changed && installedFromPackage && !builtInLanguage) runtime.SelectedIndex = 1;
                availableUpdate = null;
                releaseMessage = changed ? "已安装 " + selected.Tag + "。可通过“恢复上一版”回退。" :
                    selected.Tag + " 和配套文件已安装。";
            }
            catch (OperationCanceledException) { releaseMessage = "下载已取消。"; }
            catch (Exception e)
            {
                releaseError = true;
                releaseMessage = e is System.Net.WebException ? "官方下载连接中断。可重试或导入本地 ZIP。" : e.Message;
            }
            finally
            {
                officialDownload = null;
                installingOfficial = false;
                updating = false;
                token.Dispose();
                UpdateControls();
            }
        }

        private UIElement SavePane()
        {
            var panel = new StackPanel();
            var library = new StackPanel();
            library.Children.Add(Text("启动时使用的存档", 16, "AccentInk", true));
            activeSave = Text("", 13, "Muted");
            activeSave.Margin = new Thickness(0, 8, 0, 0);
            activeSave.TextWrapping = TextWrapping.Wrap;
            library.Children.Add(activeSave);
            savePicker = new ComboBox { Margin = new Thickness(0, 12, 0, 0) };
            AutomationProperties.SetName(savePicker, "选择存档档案");
            library.Children.Add(savePicker);
            var controls = new WrapPanel { Margin = new Thickness(0, 11, 0, 0) };
            useSave = Button("使用选中存档", UseSave, "Primary");
            openSave = Button("打开选中存档", delegate
            {
                var profile = savePicker.SelectedItem as SaveProfile;
                if (profile != null) Open(profile.TitleDirectory, true);
            });
            backupSave = Button("备份当前存档", BackupSave);
            foreach (var button in new[] { useSave, openSave, backupSave })
            {
                button.Margin = new Thickness(0, 0, 8, 6);
                controls.Children.Add(button);
            }
            library.Children.Add(controls);
            panel.Children.Add(Card(library, new Thickness(16), new Thickness(0, 0, 7, 12)));

            var imports = new StackPanel();
            imports.Children.Add(Text("导入别人的存档", 16, "AccentInk", true));
            var hint = Text("把存档文件夹或 ZIP 拖到这里，也可放进导入目录。导入完成后，在上方选择要读取的档案。", 13, "Muted");
            hint.TextWrapping = TextWrapping.Wrap;
            hint.Margin = new Thickness(0, 8, 0, 10);
            imports.Children.Add(hint);
            var actions = new WrapPanel();
            AddTool(actions, "打开自动导入目录", delegate { game.Saves.EnsureInbox(); Open(game.Saves.Inbox, true); });
            pickSave = Button("选择存档 ZIP", PickSaves);
            scanSave = Button("立即扫描", delegate { ScanSaveInbox(true); });
            foreach (var action in new[] { pickSave, scanSave })
            {
                action.Margin = new Thickness(0, 0, 7, 6);
                actions.Children.Add(action);
            }
            imports.Children.Add(actions);
            saveStatus = Text("", 13, "Muted");
            saveStatus.TextWrapping = TextWrapping.Wrap;
            imports.Children.Add(saveStatus);
            panel.Children.Add(Card(imports, new Thickness(16), new Thickness(0, 0, 7, 12)));
            savePicker.SelectionChanged += delegate { RefreshSaveControls(); };
            FillSaveList(null);
            return Scroll(panel);
        }

        private void FillSaveList(string focus)
        {
            if (savePicker == null) return;
            var last = savePicker.SelectedItem as SaveProfile;
            string preferred = focus ?? (last == null ? game.SaveProfileId : last.Id);
            savePicker.ItemsSource = profiles;
            savePicker.SelectedItem = profiles.FirstOrDefault(profile => profile.Id == preferred) ?? profiles[0];
        }

        private void RefreshSaveControls()
        {
            var current = profiles.FirstOrDefault(profile => profile.Id == game.SaveProfileId);
            string profileName = current == null ? "档案不可用" : current.Name;
            launchSave.Text = "存档  " + profileName;
            launchSave.ToolTip = profileName;
            if (savePicker == null) return;
            activeSave.Text = "当前使用  " + profileName;
            var selected = savePicker.SelectedItem as SaveProfile;
            useSave.IsEnabled = !busy && !saveBusy && selected != null && (current == null || selected.Id != current.Id);
            openSave.IsEnabled = selected != null && Directory.Exists(selected.TitleDirectory);
            backupSave.IsEnabled = !busy && !saveBusy && current != null;
            pickSave.IsEnabled = !saveBusy;
            scanSave.IsEnabled = !saveBusy;
            saveStatus.Text = saveMessage;
            saveStatus.Foreground = Brush(saveMessageError ? "Error" : "Muted");
            saveStatus.Visibility = String.IsNullOrEmpty(saveMessage) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void UseSave()
        {
            var profile = savePicker.SelectedItem as SaveProfile;
            if (profile == null) return;
            RequireIdle();
            if (pending.Count != 0) throw new IOException("请先保存画面设置，或重新读取后再切换档案。");
            game.SelectSaveProfile(profile.Id);
            baseline = game.ReadGraphics();
            UpdateControls();
            Say("下次用「" + profile.Name + "」启动。", false);
        }

        private void PickSaves()
        {
            var dialog = new OpenFileDialog
            {
                Title = "选择存档 ZIP", Filter = "存档 ZIP (*.zip)|*.zip", CheckFileExists = true, Multiselect = true
            };
            if (dialog.ShowDialog(this) == true) ImportSaves(dialog.FileNames);
        }

        private async void ImportSaves(string[] paths)
        {
            if (saveBusy) return;
            SelectTab(SavesTab);
            await ProcessSaves(() =>
            {
                var results = new List<string>();
                string last = null;
                bool failed = false;
                foreach (string path in paths)
                {
                    try
                    {
                        var profile = game.Saves.Import(path);
                        last = profile.Id;
                        results.Add("已导入「" + profile.Name + "」");
                    }
                    catch (Exception e)
                    {
                        results.Add(Path.GetFileName(path) + "：" + e.Message);
                        failed = true;
                    }
                }
                return new SaveResult(String.Join("\n", results), last, failed);
            });
        }

        private async void ScanSaveInbox(bool immediate)
        {
            if (saveBusy) return;
            await ProcessSaves(() =>
            {
                var messages = game.Saves.ScanInbox(immediate);
                string message = messages.Length > 0 ? String.Join("\n", messages) : immediate ? "导入目录中没有新存档。" : null;
                return new SaveResult(message, null, messages.Any(text => !text.StartsWith("已导入", StringComparison.Ordinal)));
            }, immediate);
        }

        private async void BackupSave()
        {
            if (saveBusy) return;
            try { RequireIdle(); }
            catch (Exception e) { Say(e.Message, true); return; }
            string source = game.TitleDataPath;
            backingUpSave = true;
            UpdateControls();
            try
            {
                await ProcessSaves(() =>
                {
                    var backup = game.Saves.Backup(source);
                    return new SaveResult("已备份为「" + backup.Name + "」", backup.Id, false);
                });
            }
            finally { backingUpSave = false; UpdateControls(); }
        }

        private async Task ProcessSaves(Func<SaveResult> action, bool showStatus = true)
        {
            saveBusy = true;
            if (showStatus)
            {
                saveMessage = "正在检查存档文件…";
                saveMessageError = false;
                RefreshSaveControls();
            }
            try
            {
                var result = await Task.Run(action);
                if (result.Message != null)
                {
                    profiles = game.Saves.List();
                    FillSaveList(result.Id);
                    saveMessage = result.Message;
                    saveMessageError = result.Error;
                }
            }
            catch (Exception e)
            {
                saveMessage = e.Message;
                saveMessageError = true;
            }
            finally
            {
                saveBusy = false;
                RefreshSaveControls();
            }
        }

        private sealed class SaveResult
        {
            public readonly string Message, Id;
            public readonly bool Error;

            public SaveResult(string message, string id, bool error)
            {
                Message = message;
                Id = id;
                Error = error;
            }
        }
    }
}
