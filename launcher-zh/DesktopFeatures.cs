using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace LarpLauncher
{
    internal sealed class LaunchRequest
    {
        internal string Profile, Preset, Personal;
        internal bool Darner;

        internal static LaunchRequest Parse(string[] args)
        {
            if (!args.Contains("--launch")) return null;
            var result = new LaunchRequest();
            foreach (string arg in args)
            {
                if (arg == "--launch") continue;
                if (arg == "--runtime=darner" && !result.Darner) { result.Darner = true; continue; }
                if (arg.StartsWith("--save=", StringComparison.Ordinal) && result.Profile == null)
                    result.Profile = arg.Substring(7);
                else if (arg.StartsWith("--preset=", StringComparison.Ordinal) && result.Preset == null)
                    result.Preset = arg.Substring(9);
                else if (arg.StartsWith("--custom-preset=", StringComparison.Ordinal) && result.Personal == null)
                    result.Personal = PersonalPresets.CleanName(arg.Substring(16));
                else throw new IOException(EditorField.L("不支持该启动参数。", "Unsupported launch argument.") + " " + arg);
            }
            if ((result.Profile != null && !SaveLibrary.IsId(result.Profile)) ||
                (result.Preset != null && !(result.Darner ? DarnerMenu.Presets.Any(item => item.Name.Value == result.Preset) : HomePreset.All.Any(item => item.Id == result.Preset))) ||
                (result.Preset != null && result.Personal != null))
                throw new IOException(EditorField.L("指定的存档或画面预设无效。", "Invalid save or graphics preset."));
            return result;
        }

        internal string Arguments()
        {
            return "--launch" + (Darner ? " --runtime=darner" : "") + (Profile == null ? "" : " --save=" + Profile) + (Preset == null ? "" : " --preset=" + Preset) +
                (Personal == null ? "" : " " + WindowsQuote("--custom-preset=" + Personal));
        }

        internal static string WindowsQuote(string value)
        {
            value = System.Text.RegularExpressions.Regex.Replace(value, @"(\\*)""", match => match.Groups[1].Value + match.Groups[1].Value + "\\\"");
            value = System.Text.RegularExpressions.Regex.Replace(value, @"\\+$", match => match.Value + match.Value);
            return "\"" + value + "\"";
        }
    }

    internal sealed partial class SaveLibrary
    {
        private const string AutoBackupMark = ".auto-backup";

        internal void RotateAutomaticBackups(string active, int limit)
        {
            string title = TitleDirectory(active);
            if (!LocalFiles.Files(Path.Combine(title, "saves")).Any()) return;
            string name = EditorField.L("自动备份 ", "Auto backup ") + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            Publish(FolderFiles(title), name, title, true);
            var automatic = List().Where(profile => profile.Id != DefaultId)
                .Select(profile => new { Profile = profile, Marker = Path.Combine(Profiles, profile.Id, AutoBackupMark) })
                .Where(item => File.Exists(item.Marker) && Unlinked(item.Marker))
                .OrderByDescending(item => File.GetLastWriteTimeUtc(item.Marker)).ThenByDescending(item => item.Profile.Id)
                .Skip(limit).Where(item => item.Profile.Id != active).ToArray();
            foreach (var old in automatic) Delete(old.Profile.Id, () => active);
        }
    }

    internal sealed partial class GameFiles
    {
        internal string DesktopPreferencesPath { get { return Path.Combine(Root, ".larp-launcher", "desktop.ini"); } }
        internal IniDocument DesktopPreferences() { return new IniDocument(ReadText(DesktopPreferencesPath), true); }
        private string CompatibilityPath { get { return Path.Combine(Root, ".larp-launcher", "compatible-runtime.sha256"); } }

        internal bool CompatibilityAllowed(string hash)
        {
            return !String.IsNullOrEmpty(hash) && StableWindows.Eq(ReadText(CompatibilityPath).Trim(), hash);
        }

        internal void SetCompatibility(string hash)
        {
            WithSessionConfigLock(() => WriteText(CompatibilityPath, ReadText(CompatibilityPath), hash ?? ""));
        }

        internal void AutomaticBackup(int limit)
        {
            WithSaveSelectionLock(() =>
            {
                if (IsGameRunning()) throw new IOException(UiText.T("请先退出游戏。"));
                Saves.RotateAutomaticBackups(SaveProfileId, limit);
            });
        }
    }

    internal sealed partial class LauncherWindow
    {
        private static readonly EditorField[] DesktopOptions = {
            new EditorField("after_launch", EditorField.L("启动后窗口行为", "Window behavior after launch"), "keep|minimize|tray"),
            new EditorField("backup_on_launch", EditorField.L("每次启动前自动备份（1 开 / 0 关）", "Back up before each launch (1 on / 0 off)"), "0|1"),
            new EditorField("backup_on_mod", EditorField.L("启用修改器前自动备份（1 开 / 0 关）", "Back up before enabling trainers (1 on / 0 off)"), "0|1"),
            new EditorField("backup_cache", EditorField.L("清理或更新前备份缓存（1 开 / 0 关）", "Back up shader cache before clearing or updating (1 on / 0 off)"), "0|1"),
            new EditorField("backup_keep", EditorField.L("保留最近 N 份自动备份 (1–100)", "Keep N automatic backups (1–100)"), 1, 100, true)
        };

        private System.Windows.Forms.NotifyIcon trayIcon;
        private System.Drawing.Icon windowIcon;
        private bool autoMinimized, autoHidden;
        private WindowState stateBeforeGame;

        private void ShowDesktopOptions()
        {
            var edit = new GameFiles.EditableIni(game.DesktopPreferencesPath);
            EditFields(EditorField.L("桌面与自动备份", "Desktop and automatic backups"),
                EditorField.L("留空时保持窗口并关闭自动备份。默认保留最近 5 份自动备份。", "Blank fields keep the window visible and disable automatic backups. The default retention is five."),
                DesktopOptions, field => edit.Document.GetEntry(field.Key), values =>
                {
                    var changed = new IniDocument(edit.Document.Original, true);
                    foreach (var pair in values) changed.Set(null, pair.Key.Key, pair.Value);
                    edit.Write(changed);
                });
        }

        private int BackupRetention(IniDocument prefs)
        {
            int keep;
            return Int32.TryParse(prefs.GetEntry("backup_keep"), out keep) && keep >= 1 && keep <= 100 ? keep : 5;
        }

        private void BackupBeforeTrainer(bool required)
        {
            var prefs = game.DesktopPreferences();
            if (required || prefs.GetEntry("backup_on_mod") == "1")
            {
                game.AutomaticBackup(BackupRetention(prefs));
                profiles = game.Saves.List();
            }
        }

        private void ToggleRuntimeCompatibility()
        {
            RequireIdle();
            if (updating || detectedScript == ScriptKind.Unverified || detectedScript == ScriptKind.Missing)
                throw new IOException(EditorField.L("请先安装已核验的启动脚本。", "Install a recognized launch script first."));
            string hash = RuntimeUpdate.Fingerprint(game.RuntimePath(UsesSeparateChineseRuntime));
            if (hash == null) throw new IOException(EditorField.L("找不到运行库。", "Runtime executable not found."));
            if (game.CompatibilityAllowed(hash))
            {
                game.SetCompatibility(null);
                Say(EditorField.L("高版本兼容模式已关闭。", "Newer-runtime compatibility is off."), false);
                return;
            }
            if (!ConfirmAction(EditorField.L("试用首页预设和键鼠编辑？新版选项可能有变动。确认仅适用于当前 SHA-256。",
                "Try home presets and input editing with this build? Options may change. Confirmation applies to the current SHA-256."))) return;
            game.SetCompatibility(hash);
            Say(EditorField.L("已为当前运行库启用高版本兼容模式。", "Newer-runtime compatibility enabled for this executable."), false);
        }

        private void RestoreDesktop(int resumeRuntime)
        {
            var prefs = game.DesktopPreferences();
            double x, y, width, height;
            var area = SystemParameters.WorkArea;
            if (DesktopNumber(prefs, "width", out width) && DesktopNumber(prefs, "height", out height))
            {
                Width = Math.Max(MinWidth, Math.Min(width, area.Width));
                Height = Math.Max(MinHeight, Math.Min(height, area.Height));
                if (DesktopNumber(prefs, "left", out x) && DesktopNumber(prefs, "top", out y))
                {
                    var previous = new Rect(x, y, Width, Height);
                    previous.Intersect(new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                        SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight));
                    if (!previous.IsEmpty && previous.Width >= 100 && previous.Height >= 70)
                    {
                        WindowStartupLocation = WindowStartupLocation.Manual;
                        Left = x; Top = y;
                    }
                }
            }
            if (prefs.GetEntry("maximized") == "1") WindowState = WindowState.Maximized;
            string language = prefs.GetEntry("runtime_language");
            int index = resumeRuntime >= 0 ? resumeRuntime : language == "zh-CN" ? 0 : language == "en" ? 1 : -1;
            if (index == 0 && !builtInLanguage && !File.Exists(game.RuntimePath(true))) index = 1;
            if (detectedScript == ScriptKind.Enhanced && runtime.Items.Count == 2 && index >= 0) runtime.SelectedIndex = index;
        }

        private static bool DesktopNumber(IniDocument prefs, string key, out double value)
        {
            return Double.TryParse(prefs.GetEntry(key), NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
                !Double.IsInfinity(value) && !Double.IsNaN(value);
        }

        private void StoreDesktop()
        {
            var edit = new GameFiles.EditableIni(game.DesktopPreferencesPath);
            var doc = new IniDocument(edit.Document.Original, true);
            var bounds = RestoreBounds;
            if (!bounds.IsEmpty && bounds.Width > 0 && bounds.Height > 0)
            {
                doc.Set(null, "width", bounds.Width.ToString(CultureInfo.InvariantCulture));
                doc.Set(null, "height", bounds.Height.ToString(CultureInfo.InvariantCulture));
                doc.Set(null, "left", bounds.Left.ToString(CultureInfo.InvariantCulture));
                doc.Set(null, "top", bounds.Top.ToString(CultureInfo.InvariantCulture));
                doc.Set(null, "maximized", WindowState == WindowState.Maximized ? "1" : "0");
            }
            if (detectedScript == ScriptKind.Enhanced && runtime.Items.Count == 2)
                doc.Set(null, "runtime_language", WantsChinese ? "zh-CN" : "en");
            doc.Set(null, "workspace", darnerWorkspace ? "darner" : "larp");
            edit.Write(doc);
        }

        private void MinimizeForGame(string behavior)
        {
            if (behavior == "minimize")
            {
                stateBeforeGame = WindowState;
                WindowState = WindowState.Minimized;
                autoMinimized = true;
            }
            else if (behavior == "tray")
            {
                if (trayIcon == null)
                {
                    trayIcon = new System.Windows.Forms.NotifyIcon { Text = "Larp Launcher" };
                    windowIcon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
                    trayIcon.Icon = windowIcon ?? System.Drawing.SystemIcons.Application;
                    trayIcon.MouseClick += delegate { Dispatcher.BeginInvoke(new Action(RestoreAfterGame)); };
                }
                trayIcon.Visible = true;
                autoHidden = true;
                Hide();
            }
        }

        private void RestoreAfterGame()
        {
            if (!autoMinimized && !autoHidden) return;
            if (autoHidden) { Show(); trayIcon.Visible = false; }
            if (autoMinimized && WindowState == WindowState.Minimized) WindowState = stateBeforeGame;
            autoMinimized = autoHidden = false;
            Activate();
        }

        private void DisposeTray()
        {
            if (trayIcon != null) { trayIcon.Visible = false; trayIcon.Dispose(); }
            if (windowIcon != null) windowIcon.Dispose();
        }

        private void CreateLaunchShortcut()
        {
            string title = EditorField.L("创建桌面快捷方式", "Create desktop shortcut");
            var dialog = SessionDialog(title, 630, 475);
            var layout = DialogLayout(dialog);
            Add(layout, HomeText(title, 21, "Text", true), 0);
            var body = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            var saves = (darnerWorkspace ? DarnerSaveLibrary() : game.Saves).List();
            var saveChoice = new ComboBox { ItemsSource = new[] { EditorField.L("沿用当前档案", "Use active save") }
                .Concat(saves.Select(profile => profile.Name)).ToArray(), SelectedIndex = 0 };
            var personal = Presets.List().Where(preset => preset.Compatible).ToArray();
            string[] presetIds = darnerWorkspace ? DarnerMenu.Presets.Select(preset => preset.Name.Value).ToArray() :
                HomePreset.All.Select(preset => preset.Id).ToArray();
            var presetNames = darnerWorkspace ? DarnerMenu.Presets.Select(preset => preset.Name.ToString()) : HomePreset.All.Select(preset => preset.Name);
            var presetChoice = new ComboBox { ItemsSource = new[] { EditorField.L("沿用当前画质", "Use current graphics") }
                .Concat(presetNames).Concat(personal.Select(preset => preset.Name)).ToArray(), SelectedIndex = 0 };
            Field(body, EditorField.L("存档档案", "Save profile"), saveChoice);
            Field(body, EditorField.L("画面预设", "Graphics preset"), presetChoice);
            body.Children.Add(HomeText(EditorField.L("快捷方式会套用所选档案和预设，再启动游戏。", "The shortcut applies the selected profile and preset, then starts the game."), 12, "Muted"));
            Add(layout, body, 1);
            var actions = DialogActions(dialog, UiText.T("取消"));
            actions.Children.Add(Button(EditorField.L("创建", "Create"), () =>
            {
                var request = new LaunchRequest { Darner = darnerWorkspace };
                if (saveChoice.SelectedIndex > 0) request.Profile = saves[saveChoice.SelectedIndex - 1].Id;
                int index = presetChoice.SelectedIndex - 1;
                if (index >= 0 && index < presetIds.Length) request.Preset = presetIds[index];
                if (index >= presetIds.Length) request.Personal = personal[index - presetIds.Length].Name;
                string suggested = (darnerWorkspace ? "Darner" : "Larp") + (saveChoice.SelectedIndex > 0 ? " - " + saveChoice.SelectedItem : "") +
                    (index >= 0 ? " - " + presetChoice.SelectedItem : "");
                var chooser = new Microsoft.Win32.SaveFileDialog
                {
                    InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    FileName = LocalFiles.ExportName(suggested, "Larp", ".lnk"), Filter = "Windows (*.lnk)|*.lnk", AddExtension = true
                };
                if (chooser.ShowDialog(dialog) != true) return;
                WriteShortcut(chooser.FileName, Assembly.GetExecutingAssembly().Location, game.Root, request);
                dialog.DialogResult = true;
                Say(EditorField.L("桌面快捷方式已创建。", "Desktop shortcut created."), false);
            }, "Primary"));
            Add(layout, actions, 2);
            dialog.ShowDialog();
        }

        internal static void WriteShortcut(string path, string target, string root, LaunchRequest request)
        {
            dynamic shell = null, link = null;
            try
            {
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
                link = shell.CreateShortcut(path);
                link.TargetPath = target; link.WorkingDirectory = root; link.Arguments = request == null ? "" : request.Arguments();
                link.Save();
            }
            finally
            {
                if (link != null) Marshal.FinalReleaseComObject(link);
                if (shell != null) Marshal.FinalReleaseComObject(shell);
            }
        }

        private async void QuickLaunch(LaunchRequest request)
        {
            try
            {
                RequireIdle();
                if (request.Darner) { QuickLaunchDarner(request); return; }
                int wait = 0;
                while ((archivingPerformance || performanceNeedsArchive) && wait++ < 40) await Task.Delay(125);
                int index = Array.FindIndex(HomePreset.All, preset => preset.Id == request.Preset);
                PersonalPreset custom = request.Personal == null ? null : Presets.List().FirstOrDefault(item => item.Name == request.Personal && item.Compatible);
                if (request.Personal != null && custom == null)
                    throw new IOException(EditorField.L("快捷方式中的自定义预设不存在或不兼容。", "The shortcut's custom preset is missing or incompatible."));
                if (index >= 0) game.HomeAdapter(detectedScript, UsesSeparateChineseRuntime);
                if (request.Profile != null && request.Profile != game.SaveProfileId)
                {
                    game.SelectSaveProfile(request.Profile);
                    baseline = game.ReadGraphics();
                    frameOverride = game.FrameOverride();
                }
                if (index >= 0)
                {
                    ApplyHomeCard(index);
                    if (namedHome != index || homeTier != index) return;
                }
                if (custom != null)
                {
                    if (!StageGraphics(custom.Values)) return;
                    namedHome = -1;
                    homeTier = -1;
                    sessionPersonalPreset = custom;
                    UpdateControls();
                }
                Launch();
            }
            catch (Exception error) { Say(error.Message, true); }
        }
    }
}
