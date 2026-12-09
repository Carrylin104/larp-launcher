using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace LarpLauncher
{
    internal sealed class QuickInstallCandidate
    {
        internal readonly string Directory;
        internal readonly bool HasGame, HasRuntime;
        internal readonly int Priority;

        internal QuickInstallCandidate(string directory, bool hasGame, bool hasRuntime)
        {
            Directory = directory;
            HasGame = hasGame;
            HasRuntime = hasRuntime;
            Priority = hasGame && hasRuntime ? 0 : hasRuntime ? 1 : 2;
        }

        internal string Badge
        {
            get
            {
                if (HasGame && HasRuntime) return EditorField.L("完整游戏与运行库目录", "Complete GTA VI + Larp folder");
                if (HasRuntime) return EditorField.L("Larp 运行库目录", "Larp runtime folder");
                return EditorField.L("GTA VI 游戏目录", "GTA VI game folder");
            }
        }

        public override string ToString()
        {
            return Directory + "  ·  " + Badge;
        }
    }

    internal sealed class QuickInstallResult
    {
        internal readonly string InstalledExePath, TargetDirectory, ShortcutPath;
        internal readonly string[] CopiedItems;

        internal QuickInstallResult(string installedExePath, string targetDirectory, string[] copiedItems, string shortcutPath)
        {
            InstalledExePath = installedExePath;
            TargetDirectory = targetDirectory;
            CopiedItems = copiedItems;
            ShortcutPath = shortcutPath;
        }
    }

    internal static class QuickInstaller
    {
        private static readonly string[] AdapterFiles = {
            "Larp.Home.v021.Enhanced.ps1",
            "Larp.Home.v021.Stock.ps1"
        };
        private static readonly HashSet<string> SkipNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "Windows", "$Recycle.Bin", "System Volume Information", "ProgramData", "Recovery", "PerfLogs",
            "MSOCache", "Config.Msi", "node_modules", ".git", "AppData"
        };
        private static readonly string[] ScanKeywords = {
            "gta", "larp", "xbox", "cyberleek", "game", "游戏", "scarlett"
        };

        internal static string NormalizeDir(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) return "";
            try { return Path.GetFullPath(path).TrimEnd('\\', '/'); }
            catch (Exception) { return ""; }
        }

        internal static bool SameDirectory(string a, string b)
        {
            string na = NormalizeDir(a), nb = NormalizeDir(b);
            return na.Length > 0 && String.Equals(na, nb, StringComparison.OrdinalIgnoreCase);
        }

        internal static bool HasGame(string dir)
        {
            if (String.IsNullOrWhiteSpace(dir)) return false;
            try { return File.Exists(Path.Combine(dir, "game_scarlett_master.exe")); }
            catch (Exception) { return false; }
        }

        internal static bool HasRuntime(string dir)
        {
            if (String.IsNullOrWhiteSpace(dir)) return false;
            try
            {
                return File.Exists(Path.Combine(dir, "bin", "launch.ps1")) ||
                    File.Exists(Path.Combine(dir, "bin", "larp.exe"));
            }
            catch (Exception) { return false; }
        }

        internal static bool IsGameOrLarpDirectory(string dir)
        {
            return HasGame(dir) || HasRuntime(dir);
        }

        internal static QuickInstallCandidate[] DetectCandidates(string currentDir, string savedGameDir)
        {
            var results = new List<QuickInstallCandidate>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string self = NormalizeDir(currentDir);
            if (self.Length > 0) seen.Add(self);

            var watch = Stopwatch.StartNew();
            Action<string> probe = delegate(string dir)
            {
                string norm = NormalizeDir(dir);
                if (norm.Length == 0 || !seen.Add(norm)) return;
                if (!Directory.Exists(norm) || IsReparse(norm)) return;
                bool g = HasGame(norm), r = HasRuntime(norm);
                if (g || r) results.Add(new QuickInstallCandidate(norm, g, r));
            };

            // 1. Saved game-dir.txt target (highest relevance)
            probe(savedGameDir);

            // 2. Climb up to 2 ancestor levels and check sibling directories
            string cursor = self;
            for (int up = 0; up < 2 && cursor.Length > 0; up++)
            {
                string parent = null;
                try { parent = Path.GetDirectoryName(cursor); } catch (Exception) { parent = null; }
                if (String.IsNullOrEmpty(parent)) break;
                probe(parent);
                foreach (string child in SafeSubdirs(parent))
                {
                    if (watch.ElapsedMilliseconds > 1500) break;
                    probe(child);
                }
                cursor = parent;
            }

            // 3. Scan top-level and keyword-matched folders on ready local fixed drives
            var roots = new List<string>();
            try
            {
                foreach (var drive in DriveInfo.GetDrives())
                {
                    if (drive.DriveType == DriveType.Fixed && drive.IsReady)
                        roots.Add(drive.RootDirectory.FullName);
                }
            }
            catch (Exception) { }
            foreach (var special in new[] {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
            })
            {
                if (!String.IsNullOrEmpty(special) && Directory.Exists(special)) roots.Add(special);
            }

            foreach (string root in roots)
            {
                if (watch.ElapsedMilliseconds > 1500) break;
                foreach (string sub in SafeSubdirs(root))
                {
                    if (watch.ElapsedMilliseconds > 1500) break;
                    probe(sub);
                    string name = Path.GetFileName(sub) ?? "";
                    if (MatchesKeyword(name))
                    {
                        foreach (string nested in SafeSubdirs(sub))
                        {
                            if (watch.ElapsedMilliseconds > 1500) break;
                            probe(nested);
                        }
                    }
                }
            }

            return results.OrderBy(c => c.Priority).ThenBy(c => c.Directory, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        private static bool MatchesKeyword(string name)
        {
            foreach (string key in ScanKeywords)
                if (name.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private static bool IsReparse(string path)
        {
            try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
            catch (Exception) { return true; }
        }

        private static IEnumerable<string> SafeSubdirs(string dir)
        {
            var list = new List<string>();
            try
            {
                if (IsReparse(dir)) return list;
                foreach (string child in Directory.EnumerateDirectories(dir))
                {
                    string name = Path.GetFileName(child);
                    if (String.IsNullOrEmpty(name) || SkipNames.Contains(name) || name.StartsWith(".", StringComparison.Ordinal)) continue;
                    list.Add(child);
                }
            }
            catch (Exception) { }
            return list;
        }

        internal static QuickInstallResult InstallTo(string sourceExePath, string sourceDir, string targetDir, bool copyExtras, bool createDesktopShortcut)
        {
            string srcDir = NormalizeDir(sourceDir);
            string dstDir = NormalizeDir(targetDir);
            if (dstDir.Length == 0 || !Directory.Exists(dstDir))
                throw new IOException(EditorField.L("目标目录不存在。", "The target directory does not exist."));
            LocalFiles.RequireRegular(dstDir);
            if (SameDirectory(srcDir, dstDir))
                throw new IOException(EditorField.L("启动器已经位于该目录中。", "The launcher is already in this directory."));
            if (!IsGameOrLarpDirectory(dstDir))
                throw new IOException(EditorField.L("所选目录中找不到 game_scarlett_master.exe 或 bin\\larp.exe。", "Neither game_scarlett_master.exe nor bin\\larp.exe was found in the selected folder."));
            if (String.IsNullOrEmpty(sourceExePath) || !File.Exists(sourceExePath))
                throw new IOException(EditorField.L("无法定位当前启动器程序文件。", "Could not locate the running launcher executable."));

            var copied = new List<string>();
            string exeName = Path.GetFileName(sourceExePath);
            string destExe = Path.Combine(dstDir, exeName);
            CopyFileAtomic(sourceExePath, destExe, true);
            copied.Add(exeName);

            foreach (string adapter in AdapterFiles)
            {
                string srcAdapter = Path.Combine(srcDir, adapter);
                if (!File.Exists(srcAdapter)) continue;
                string dstAdapter = Path.Combine(dstDir, adapter);
                if (CopyFileAtomic(srcAdapter, dstAdapter, false)) copied.Add(adapter);
            }

            if (copyExtras)
            {
                string srcExtras = Path.Combine(srcDir, "LarpCityExtras");
                if (Directory.Exists(srcExtras) && !IsReparse(srcExtras))
                {
                    int extrasCopied = CopyMissingTree(srcExtras, Path.Combine(dstDir, "LarpCityExtras"));
                    if (extrasCopied > 0) copied.Add("LarpCityExtras (" + extrasCopied + ")");
                }
            }

            // If targetDir itself holds game_scarlett_master.exe and has no game-dir.txt yet, pre-fill it so it's immediately ready to launch!
            string gameDirFile = Path.Combine(dstDir, "game-dir.txt");
            if (HasGame(dstDir) && !File.Exists(gameDirFile))
            {
                LocalFiles.WriteNew(gameDirFile, stream =>
                {
                    byte[] data = new UTF8Encoding(false).GetBytes(dstDir + Environment.NewLine);
                    stream.Write(data, 0, data.Length);
                });
                copied.Add("game-dir.txt");
            }

            string shortcutPath = null;
            if (createDesktopShortcut)
            {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (!String.IsNullOrEmpty(desktop) && Directory.Exists(desktop))
                {
                    shortcutPath = Path.Combine(desktop, LocalFiles.ExportName(Program.DisplayName, "Larp-Darner Dual Runtime", ".lnk"));
                    LauncherWindow.WriteShortcut(shortcutPath, destExe, dstDir, null);
                }
            }

            return new QuickInstallResult(destExe, dstDir, copied.ToArray(), shortcutPath);
        }

        private static bool CopyFileAtomic(string source, string destination, bool isExecutable)
        {
            if (File.Exists(destination))
            {
                LocalFiles.RequireRegular(destination);
                if (String.Equals(RuntimeUpdate.Fingerprint(source), RuntimeUpdate.Fingerprint(destination), StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            string temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.Copy(source, temp, true);
                if (File.Exists(destination)) File.Replace(temp, destination, null);
                else File.Move(temp, destination);
                return true;
            }
            catch (IOException ex)
            {
                if (isExecutable)
                    throw new IOException(EditorField.L("目标目录中的启动器可能正在运行，请先关闭后再安装。", "The launcher in the target folder appears to be running. Close it and try again."), ex);
                throw;
            }
            catch (UnauthorizedAccessException ex)
            {
                if (isExecutable)
                    throw new IOException(EditorField.L("目标目录无写入权限或启动器文件正在占用。", "Access denied writing to the target folder or the launcher is in use."), ex);
                throw;
            }
            finally { if (File.Exists(temp)) try { File.Delete(temp); } catch (Exception) { } }
        }

        private static int CopyMissingTree(string sourceRoot, string targetRoot)
        {
            int count = 0;
            Directory.CreateDirectory(targetRoot);
            LocalFiles.RequireRegular(targetRoot);
            foreach (var file in LocalFiles.Files(sourceRoot))
            {
                string rel = file.FullName.Substring(sourceRoot.Length).TrimStart('\\', '/');
                string dst = Path.Combine(targetRoot, rel);
                if (File.Exists(dst)) continue;
                string parent = Path.GetDirectoryName(dst);
                if (!String.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                CopyFileAtomic(file.FullName, dst, false);
                count++;
            }
            return count;
        }
    }

    internal sealed partial class LauncherWindow
    {
        private bool quickInstallChecked;

        private void MaybePromptQuickInstall(bool suppress)
        {
            if (suppress || quickInstallChecked || QuickInstaller.IsGameOrLarpDirectory(game.Root)) return;
            quickInstallChecked = true;
            var ui = Dispatcher;
            string root = game.Root;
            string saved = darnerWorkspace ? darnerFolder : gameDirectory;
            Task.Run(() => QuickInstaller.DetectCandidates(root, saved)).ContinueWith(task =>
            {
                var found = task.Status == TaskStatus.RanToCompletion ? task.Result : new QuickInstallCandidate[0];
                if (ui.HasShutdownStarted || ui.HasShutdownFinished) return;
                try { ui.BeginInvoke(new Action(delegate { if (IsLoaded) ShowQuickInstallDialog(true, found); })); }
                catch (InvalidOperationException) { }
            });
        }

        private async void OpenQuickInstallManual()
        {
            string root = game.Root;
            string saved = darnerWorkspace ? darnerFolder : gameDirectory;
            var found = await Task.Run(() => QuickInstaller.DetectCandidates(root, saved));
            ShowQuickInstallDialog(false, found);
        }

        private void ShowQuickInstallDialog(bool autoPrompt, QuickInstallCandidate[] detected)
        {
            string title = EditorField.L("快捷安装到游戏目录", "Quick install to game folder");
            var dialog = SessionDialog(title, 620, 424);
            var layout = DialogLayout(dialog);

            var head = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            var badgeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
            var eyebrow = new TextBlock
            {
                Text = EditorField.L("LARP 启动器 · 一键部署", "LARP LAUNCHER · QUICK INSTALL"),
                FontFamily = MonoFont,
                FontSize = 10,
                Foreground = Brush("AccentInk")
            };
            badgeRow.Children.Add(eyebrow);
            head.Children.Add(badgeRow);
            head.Children.Add(HomeText(title, 19, "Text", true));
            string subtitle = autoPrompt
                ? EditorField.L("检测到启动器当前未放在 GTA VI / Larp 目录中。一键安装后会自动复制到游戏目录并立即从新位置启动。",
                    "The launcher is not currently inside a GTA VI / Larp folder. Install it in one click and relaunch from the game folder.")
                : EditorField.L("将当前启动器、配套脚本与扩展资源复制到目标 GTA VI / Larp 游戏目录，并自动从目标目录启动。",
                    "Copy the launcher, adapter scripts, and extras into a GTA VI / Larp folder and relaunch from there.");
            var sub = HomeText(subtitle, 12, "Muted");
            sub.Margin = new Thickness(0, 4, 0, 0);
            head.Children.Add(sub);
            Add(layout, head, 0);

            var body = new StackPanel();
            body.Children.Add(Text(EditorField.L("目标游戏 / Larp 目录", "Target game / Larp folder"), 12.5, "Text", true));

            var candidates = new List<QuickInstallCandidate>(detected ?? new QuickInstallCandidate[0]);
            var targetRow = new Grid { Margin = new Thickness(0, 6, 0, 8) };
            targetRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            targetRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var picker = new ComboBox { VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(picker, EditorField.L("选择目标游戏目录", "Select target game folder"));
            Add(targetRow, picker, 0, 0);

            var previewPath = HomeText("", 11.5, "AccentInk");
            previewPath.FontFamily = MonoFont;
            var previewItems = HomeText("", 11.5, "Muted");
            previewItems.Margin = new Thickness(0, 4, 0, 0);
            var errorLine = HomeText("", 12, "Error", true);
            errorLine.Margin = new Thickness(0, 8, 0, 0);
            errorLine.Visibility = Visibility.Collapsed;

            string selfExe = Assembly.GetExecutingAssembly().Location;
            string selfExeName = String.IsNullOrEmpty(selfExe) ? "Larp-Darner 双运行库版.exe" : Path.GetFileName(selfExe);
            Button installBtn = null;

            Action refreshPicker = delegate
            {
                var selected = picker.SelectedItem as QuickInstallCandidate;
                if (selected == null)
                {
                    previewPath.Text = EditorField.L("尚未定位目录，请点击右侧「浏览定位…」选择 game_scarlett_master.exe 或 larp.exe",
                        "No folder selected yet. Click Browse to locate game_scarlett_master.exe or larp.exe.");
                    previewItems.Text = EditorField.L("当前目录：", "Current folder: ") + game.Root;
                }
                else
                {
                    previewPath.Text = Path.Combine(selected.Directory, selfExeName);
                    var items = new List<string> { selfExeName };
                    if (File.Exists(Path.Combine(game.Root, "Larp.Home.v021.Enhanced.ps1"))) items.Add("Larp.Home.v021.Enhanced.ps1");
                    if (File.Exists(Path.Combine(game.Root, "Larp.Home.v021.Stock.ps1"))) items.Add("Larp.Home.v021.Stock.ps1");
                    if (Directory.Exists(Path.Combine(game.Root, "LarpCityExtras"))) items.Add("LarpCityExtras\\");
                    if (selected.HasGame && !File.Exists(Path.Combine(selected.Directory, "game-dir.txt"))) items.Add("game-dir.txt");
                    previewItems.Text = EditorField.L("将同步：", "Will deploy: ") + String.Join("  ·  ", items);
                }
                if (installBtn != null) installBtn.IsEnabled = selected != null;
            };

            picker.ItemsSource = candidates;
            if (candidates.Count > 0) picker.SelectedIndex = 0;
            picker.SelectionChanged += delegate { errorLine.Visibility = Visibility.Collapsed; refreshPicker(); };

            var browseTarget = Button(EditorField.L("浏览定位…", "Browse…"), delegate
            {
                var chooser = new OpenFileDialog
                {
                    Title = EditorField.L("定位游戏或运行库程序", "Locate game or Larp executable"),
                    Filter = EditorField.L("游戏或运行库程序 (game_scarlett_master.exe;larp.exe;launch.ps1)|game_scarlett_master.exe;larp.exe;launch.ps1",
                        "Game or Larp runtime (game_scarlett_master.exe;larp.exe;launch.ps1)|game_scarlett_master.exe;larp.exe;launch.ps1"),
                    CheckFileExists = true
                };
                if (chooser.ShowDialog(dialog) != true) return;
                string chosenDir = Path.GetDirectoryName(chooser.FileName);
                // If user picked bin\larp.exe or bin\launch.ps1, resolve parent Larp root folder!
                if (String.Equals(Path.GetFileName(chosenDir), "bin", StringComparison.OrdinalIgnoreCase))
                {
                    string parent = Path.GetDirectoryName(chosenDir);
                    if (!String.IsNullOrEmpty(parent)) chosenDir = parent;
                }
                chosenDir = QuickInstaller.NormalizeDir(chosenDir);
                if (QuickInstaller.SameDirectory(chosenDir, game.Root))
                {
                    errorLine.Text = EditorField.L("不能选择当前正在运行的同一目录。", "Cannot select the same folder the launcher is already running from.");
                    errorLine.Visibility = Visibility.Visible;
                    return;
                }
                var existing = candidates.FirstOrDefault(c => QuickInstaller.SameDirectory(c.Directory, chosenDir));
                if (existing == null)
                {
                    existing = new QuickInstallCandidate(chosenDir, QuickInstaller.HasGame(chosenDir), QuickInstaller.HasRuntime(chosenDir));
                    candidates.Insert(0, existing);
                    picker.ItemsSource = null;
                    picker.ItemsSource = candidates;
                }
                picker.SelectedItem = existing;
                errorLine.Visibility = Visibility.Collapsed;
                refreshPicker();
            }, "SubtleBtn");
            browseTarget.Margin = new Thickness(8, 0, 0, 0);
            Add(targetRow, browseTarget, 0, 1);
            body.Children.Add(targetRow);

            var previewStack = new StackPanel();
            previewStack.Children.Add(previewPath);
            previewStack.Children.Add(previewItems);
            var previewCard = new Border
            {
                Child = previewStack,
                Background = Brush("Input"),
                BorderBrush = Brush("Rule"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(11, 9, 11, 9),
                Margin = new Thickness(0, 2, 0, 10)
            };
            body.Children.Add(previewCard);

            var syncExtrasBox = new CheckBox
            {
                Content = EditorField.L("同步 LarpCityExtras 扩展资源（仅补全缺失文件，不覆盖已有修改器配置）", "Sync LarpCityExtras (missing files only; preserves existing configs)"),
                IsChecked = true,
                Margin = new Thickness(0, 0, 0, 7),
                Visibility = Directory.Exists(Path.Combine(game.Root, "LarpCityExtras")) ? Visibility.Visible : Visibility.Collapsed
            };
            body.Children.Add(syncExtrasBox);

            var desktopShortcutBox = new CheckBox
            {
                Content = EditorField.L("同时在桌面创建快捷方式（指向游戏目录中的启动器）", "Also create a Desktop shortcut pointing to the installed launcher"),
                IsChecked = autoPrompt,
                Margin = new Thickness(0, 0, 0, 4)
            };
            body.Children.Add(desktopShortcutBox);
            body.Children.Add(errorLine);
            Add(layout, Scroll(body), 1);

            var actions = DialogActions(dialog, autoPrompt ? EditorField.L("暂不安装，留在当前目录", "Stay here for now") : UiText.T("取消"));
            installBtn = Button(EditorField.L("立即安装并启动", "Install & relaunch"), delegate
            {
                var selected = picker.SelectedItem as QuickInstallCandidate;
                if (selected == null) return;
                errorLine.Visibility = Visibility.Collapsed;
                try
                {
                    if (darnerWorkspace && !QuickInstaller.HasGame(selected.Directory))
                        throw new IOException(EditorField.L("Darner 需要选择实际游戏目录。", "Choose the actual game folder for Darner."));
                    if (darnerWorkspace && (darnerSession || DarnerGraphicsDirty() || BlocksWindowClose))
                        throw new IOException(EditorField.L("请先退出 Darner 并保存启动器改动。", "Exit Darner and save launcher changes first."));
                    var result = QuickInstaller.InstallTo(selfExe, game.Root, selected.Directory, syncExtrasBox.IsChecked == true, desktopShortcutBox.IsChecked == true);
                    if (darnerWorkspace)
                    {
                        foreach (string name in new[] { "darner-releases.json", "darner-desktop.ini", "darner-graphics-presets.json",
                            "darner-save-profile.txt", "darner-launch-options.ini", "darner-compatible-runtime.sha256" })
                        {
                            string source = IOPath(name);
                            string destination = Path.Combine(selected.Directory, ".larp-launcher", name);
                            if (File.Exists(source) && !File.Exists(destination))
                                GameFiles.WriteText(destination, "", GameFiles.ReadText(source));
                        }
                    }
                    using (var next = Process.Start(new ProcessStartInfo(result.InstalledExePath)
                    {
                        UseShellExecute = false,
                        Arguments = darnerWorkspace ? "--workspace=darner" : "",
                        WorkingDirectory = result.TargetDirectory
                    }))
                    {
                        if (next == null) throw new IOException(EditorField.L("已复制到目标目录，但未能自动启动新进程。", "Installed to the target folder, but could not relaunch automatically."));
                    }
                    dialog.DialogResult = true;
                    Close();
                }
                catch (Exception ex)
                {
                    errorLine.Text = ex.Message;
                    errorLine.Visibility = Visibility.Visible;
                }
            }, "Primary");
            installBtn.IsDefault = true;
            installBtn.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(installBtn);
            Add(layout, actions, 2);

            refreshPicker();
            dialog.ShowDialog();
        }
    }
}
