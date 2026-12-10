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

        private bool officialExpanded;

        private UIElement OfficialPane()
        {
            var panel = new StackPanel();
            var sourceHint=Text(UiText.T("此处仅列入通过校验的 Windows NVIDIA 正式发布包。选择目录或检查更新不会下载、切换运行库。"),12,"Muted");sourceHint.TextWrapping=TextWrapping.Wrap;panel.Children.Add(sourceHint);
            officialPicker = new ComboBox { Margin = new Thickness(0, 10, 0, 0) };
            AutomationProperties.SetName(officialPicker, UiText.T("选择官方 Larp 版本"));
            panel.Children.Add(officialPicker);
            officialPackage = Text("", 13, "Muted");
            officialPackage.TextWrapping = TextWrapping.Wrap;
            officialPackage.Margin = new Thickness(0, 8, 0, 0);
            panel.Children.Add(officialPackage);
            var actions = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            // Refresh belongs to the read-only directory above.
            switchOfficial = Button(UiText.T("下载并切换"), DownloadOfficialRelease, "Primary");
            cancelOfficial = Button(UiText.T("取消下载"), delegate { if (officialDownload != null) officialDownload.Cancel(); });
            foreach (var action in new[] { switchOfficial, cancelOfficial })
            {
                action.Margin = new Thickness(0, 0, 8, 6);
                actions.Children.Add(action);
            }
            panel.Children.Add(actions);
            officialProgress = new ProgressBar { Height = 5, Minimum = 0, Maximum = 1, Margin = new Thickness(0, 5, 0, 4) };
            AutomationProperties.SetName(officialProgress, UiText.T("官方下载进度"));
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
            var section = Disclosure(EditorField.L("Windows NVIDIA 稳定包", "Stable Windows NVIDIA packages"), panel);
            section.IsExpanded = officialExpanded || officialDownload != null;
            section.Expanded += (sender, e) => officialExpanded = true;
            section.Collapsed += (sender, e) => officialExpanded = false;
            return Card(section, new Thickness(14, 10, 14, 10), new Thickness(0, 0, 4, 10));
        }

        private void FillReleaseList()
        {
            if (officialPicker == null) return;
            officialPicker.ItemsSource = releases;
            if (releases.Length > 0)
                officialPicker.SelectedItem = releases.FirstOrDefault(release => release.Tag == chosenRelease) ; // checking/browsing never chooses an install target
        }

        private void RefreshOfficialControls()
        {
            RefreshFusionOperation();
            UpdateDirectory();
            if (officialPicker == null) return;
            var selected = officialPicker.SelectedItem as OfficialRelease;
            bool downloading = officialDownload != null;
            officialPicker.IsEnabled = releases.Length > 0 && !updating;
            refreshOfficial.IsEnabled = !checkingReleases && !updating;
            switchOfficial.IsEnabled = DirectoryCurrent() && !checkingReleases && selected != null && !busy && !updating && !StableWindows.Eq(selected.Tag,verifiedRuntimeTag);
            cancelOfficial.Visibility = downloading && !installingOfficial ? Visibility.Visible : Visibility.Collapsed;
            cancelOfficial.IsEnabled = downloading && !officialDownload.IsCancellationRequested;
            officialProgress.Visibility = downloading ? Visibility.Visible : Visibility.Collapsed;
            officialProgress.IsIndeterminate = installingOfficial;
            officialProgress.Value = Math.Min(1, downloadFraction);
            if (selected != null)
            {
                string relation = !DirectoryCurrent()?UiText.T("上次目录记录（需重查后安装）"):StableWindows.Eq(selected.Tag,verifiedRuntimeTag) ? UiText.T("运行程序指纹一致，无需重装") : officialSnapshot!=null && officialSnapshot.Latest!=null && selected.Tag==officialSnapshot.Latest.Tag ? UiText.T("官方稳定版") : UiText.T("正式发布包");
                var package = selected.PackageFor(verifiedRuntimeTag,completeRuntimeBase);
                officialPackage.Text = relation + "    " + (package == selected.Full ? UiText.T("完整包 ") : UiText.T("更新包 ")) +
                    (package.Size / 1048576d).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
                switchOfficial.Content = StableWindows.Eq(selected.Tag,verifiedRuntimeTag) ? UiText.T("已是此版本") : package==selected.Update?UiText.T("下载更新包并切换…"):UiText.T("下载完整包并切换…");
            }
            else officialPackage.Text = checkingReleases ? UiText.T("正在读取 GitHub 发布列表…") : DirectoryCurrent()?UiText.T("上方只查询，不会下载。需要手动安装时，在这里另选一个可校验的稳定包。"): (verifiedRuntimeTag==StableWindows.Current?UiText.T("本机指纹与 v1.2.4 相符；查看上方官方目录以判断是否有更新。"):UiText.T("没有经过在线核验的发布列表，未选择任何下载。"));
            officialStatus.Text = releaseMessage;
            officialStatus.Foreground = Brush(releaseError ? "Error" : "Muted");
            officialStatus.Visibility = String.IsNullOrEmpty(releaseMessage) ? Visibility.Collapsed : Visibility.Visible;
        }

        private async void DownloadOfficialRelease()
        {
            await InstallOfficialRelease(officialPicker == null ? null : officialPicker.SelectedItem as OfficialRelease, false);
        }

        private async Task InstallOfficialRelease(OfficialRelease selected, bool setup)
        {
            if (updating || !DirectoryCurrent() || checkingReleases || selected == null ||
                (!setup && StableWindows.Eq(selected.Tag, verifiedRuntimeTag))) return;
            try { RequireIdle(); }
            catch (Exception e) { Say(e.Message, true); return; }
            string expected = installedFingerprint;
            var package = setup ? selected.Full : selected.PackageFor(verifiedRuntimeTag,completeRuntimeBase);
            bool paired = package.OfficialFullTag != null || StableWindows.Eq(selected.Tag, StableWindows.Tag130);
            string question = EditorField.L("下载并安装官方 Larp ", "Download and install official Larp ") + selected.Tag + "？\n" +
                (paired ? EditorField.L("校验 SHA-256 后成套安装运行库与启动脚本，并保留上一版。",
                    "Verifies SHA-256, installs the matching executable and script, and keeps the previous version.") :
                    EditorField.L("校验 SHA-256 后安装运行库及配套文件，并保留上一版。",
                    "Verifies SHA-256, installs the runtime files, and keeps the previous version."));
            if(MessageBox.Show(this,question,UiText.T("确认切换运行库"),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            var token = new CancellationTokenSource();
            officialDownload = token;
            downloadFraction = 0;
            releaseError = false;
            releaseMessage = UiText.T("正在下载 ") + selected.Tag + "…";
            updating = true;
            UpdateControls();
            var progress = new Progress<long>(bytes =>
            {
                if (officialDownload != token || installingOfficial) return;
                downloadFraction = (double)bytes / package.Size;
                releaseMessage = UiText.T("正在下载 ") + selected.Tag + "    " + (downloadFraction * 100).ToString("0", CultureInfo.InvariantCulture) + "%";
                RefreshOfficialControls();
            });
            try
            {
                string path = await Task.Run(() => ReleaseCatalog.Download(Path.Combine(game.Root, "larp-downloads"),
                    package, progress, token.Token));
                token.Token.ThrowIfCancellationRequested();
                installingOfficial = true;
                releaseMessage = UiText.T("下载包已通过 SHA-256 校验，正在切换版本…");
                RefreshOfficialControls();
                RequireIdle();
                bool changed = await Task.Run(() => RuntimeUpdate.Read(path, package).Install(game, expected));
                ReadInstalledRuntime();
                if (changed && detectedScript==ScriptKind.Enhanced && installedFromPackage && !builtInLanguage && !File.Exists(game.RuntimePath(true))) runtime.SelectedIndex = 1;
                availableUpdate = null;
                releaseMessage = changed ? RuntimeUpdatedStatus() :
                    selected.Tag + UiText.T(" 和配套文件已安装。");
                if (setup) RunSetupPreflight();
            }
            catch (OperationCanceledException) { releaseMessage = UiText.T("下载已取消。"); }
            catch (Exception e)
            {
                releaseError = true;
                releaseMessage = e is System.Net.WebException ? UiText.T("官方下载连接中断。可重试或导入本地 ZIP。") : e.Message;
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
            library.Children.Add(Text(UiText.T("启动时使用的存档"), 16, "AccentInk", true));
            activeSave = Text("", 13, "Muted");
            activeSave.Margin = new Thickness(0, 8, 0, 0);
            activeSave.TextWrapping = TextWrapping.Wrap;
            library.Children.Add(activeSave);
            savePicker = new ComboBox { Margin = new Thickness(0, 12, 0, 0) };
            AutomationProperties.SetName(savePicker, UiText.T("选择存档档案"));
            library.Children.Add(savePicker);
            var controls = new WrapPanel { Margin = new Thickness(0, 11, 0, 0) };
            useSave = Button(UiText.T("使用选中存档"), UseSave, "Primary");
            openSave = Button(UiText.T("打开选中存档"), delegate
            {
                var profile = savePicker.SelectedItem as SaveProfile;
                if (profile != null) Open(profile.TitleDirectory, true);
            });
            backupSave = Button(UiText.T("备份当前存档"), BackupSave);
            foreach (var button in new[] { useSave, openSave, backupSave })
            {
                button.Margin = new Thickness(0, 0, 8, 6);
                controls.Children.Add(button);
            }
            library.Children.Add(controls);
            AddSaveActions(library);
            panel.Children.Add(Card(library, new Thickness(16), new Thickness(0, 0, 7, 12)));

            var bundled = new StackPanel();
            bundled.Children.Add(Text(UiText.T("100%存档"), 16, "AccentInk", true));
            var storySummary = HomeText(UiText.T("原包标注为剧情通关档，包含金钱、车辆和武器。"), 13, "Text");
            storySummary.Margin = new Thickness(0, 7, 0, 5);
            bundled.Children.Add(storySummary);
            var storyInstructions = HomeText(UiText.T("导入后会出现独立档案。在上方选中「100%存档」，再点「使用选中存档」，下次启动游戏就会读取。"), 13, "Muted");
            bundled.Children.Add(storyInstructions);
            var storyBackup = HomeText(UiText.T("切换前可点「备份当前存档」。要恢复之前的进度，选回「本机原存档」或相应的备份档案。"), 13, "Muted");
            storyBackup.Margin = new Thickness(0, 4, 0, 10);
            bundled.Children.Add(storyBackup);
            var importStory = Button(UiText.T("导入100%存档"), delegate
            {
                if (!saveBusy) ImportSaves(new[] { Extras.VerifiedStory() }, UiText.T("100%存档"));
            });
            importStory.HorizontalAlignment = HorizontalAlignment.Left;
            bundled.Children.Add(importStory);
            panel.Children.Add(Card(bundled, new Thickness(16), new Thickness(0, 0, 7, 12)));

            var imports = new StackPanel();
            imports.Children.Add(Text(UiText.T("导入别人的存档"), 16, "AccentInk", true));
            var hint = Text(UiText.T("把存档文件夹或 ZIP 拖到这里，也可放进导入目录。导入完成后，在上方选择要读取的档案。"), 13, "Muted");
            hint.TextWrapping = TextWrapping.Wrap;
            hint.Margin = new Thickness(0, 8, 0, 10);
            imports.Children.Add(hint);
            var actions = new WrapPanel();
            AddTool(actions, UiText.T("打开自动导入目录"), delegate { game.Saves.EnsureInbox(); Open(game.Saves.Inbox, true); });
            pickSave = Button(UiText.T("选择存档 ZIP"), PickSaves);
            scanSave = Button(UiText.T("立即扫描"), delegate { ScanSaveInbox(true); });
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
            savePicker.SelectionChanged += delegate { RefreshSaveControls(); ReadSaveInfo(); };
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
            string profileName = current == null ? UiText.T("档案不可用") : current.Name;
            launchSave.Text = UiText.T("存档  ") + profileName;
            launchSave.ToolTip = profileName;
            if (homeSaveSummary != null)
            {
                homeSaveSummary.Text = profileName;
                homeSaveSummary.ToolTip = profileName;
            }
            if (savePicker == null) return;
            activeSave.Text = UiText.T("当前使用  ") + profileName;
            var selected = savePicker.SelectedItem as SaveProfile;
            useSave.IsEnabled = detectedScript==ScriptKind.Enhanced && !busy && !saveBusy && selected != null && (current == null || selected.Id != current.Id);
            if(detectedScript!=ScriptKind.Enhanced)useSave.ToolTip=UiText.T("分档启动仅由本机增强脚本支持；已有存档不会被修改。");
            openSave.IsEnabled = selected != null && Directory.Exists(selected.TitleDirectory);
            backupSave.IsEnabled = !busy && !saveBusy && current != null;
            pickSave.IsEnabled = !saveBusy;
            scanSave.IsEnabled = !saveBusy;
            saveStatus.Text = saveMessage;
            saveStatus.Foreground = Brush(saveMessageError ? "Error" : "Muted");
            saveStatus.Visibility = String.IsNullOrEmpty(saveMessage) ? Visibility.Collapsed : Visibility.Visible;
            UpdateSaveActions();
        }

        private void UseSave()
        {
            var profile = savePicker.SelectedItem as SaveProfile;
            if (profile == null || saveBusy) return;
            RequireIdle();
            if (pending.Count != 0) throw new IOException(UiText.T("请先保存画面设置，或重新读取后再切换档案。"));
            game.SelectSaveProfile(profile.Id);
            baseline = game.ReadGraphics();
            UpdateControls();
            Say(UiText.T("下次用「") + profile.Name + UiText.T("」启动。"), false);
        }

        private void PickSaves()
        {
            var dialog = new OpenFileDialog
            {
                Title = UiText.T("选择存档 ZIP"), Filter = UiText.T("存档 ZIP (*.zip)|*.zip"), CheckFileExists = true, Multiselect = true
            };
            if (dialog.ShowDialog(this) == true) ImportSaves(dialog.FileNames);
        }

        private async void ImportSaves(string[] paths, string displayName = null)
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
                        var profile = game.Saves.Import(path, displayName);
                        last = profile.Id;
                        results.Add(UiText.T("已导入「") + profile.Name + "」");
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
                string message = messages.Length > 0 ? String.Join("\n", messages) : immediate ? UiText.T("导入目录中没有新存档。") : null;
                return new SaveResult(message, null, messages.Any(text => !text.StartsWith(UiText.T("已导入"), StringComparison.Ordinal)));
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
                    return new SaveResult(UiText.T("已备份为「") + backup.Name + "」", backup.Id, false);
                });
            }
            finally { backingUpSave = false; UpdateControls(); }
        }

        private async Task ProcessSaves(Func<SaveResult> action, bool showStatus = true)
        {
            saveBusy = true;
            if (showStatus)
            {
                saveMessage = UiText.T("正在检查存档文件…");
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
