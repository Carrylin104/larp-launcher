using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

namespace LarpLauncher
{
    internal sealed class ModEntry
    {
        internal string Name, Path;
        internal bool Active, Bundled, Conflict;

        internal bool Trainer
        {
            get { return Name.StartsWith("ghst-trainer", StringComparison.OrdinalIgnoreCase) ||
                Name.Equals("ViceMenu.asi", StringComparison.OrdinalIgnoreCase); }
        }
    }

    internal sealed partial class GameFiles
    {
        private string ModsDirectory(bool active) { return Path.Combine(Root, active ? "mods" : "mods-off"); }

        internal static bool ModExtension(string path)
        {
            string type = Path.GetExtension(path);
            return type.Equals(".dll", StringComparison.OrdinalIgnoreCase) || type.Equals(".asi", StringComparison.OrdinalIgnoreCase);
        }

        internal ModEntry[] ReadMods()
        {
            var items = new List<ModEntry>();
            foreach (bool active in new[] { true, false })
            {
                string folder = ModsDirectory(active);
                if (!Directory.Exists(folder)) continue;
                LocalFiles.RequireRegular(folder);
                foreach (string file in Directory.EnumerateFiles(folder).Where(ModExtension))
                {
                    bool linked = (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0;
                    items.Add(new ModEntry { Name = Path.GetFileName(file), Path = file, Active = active,
                        Conflict = linked, Bundled = !linked && LarpCityExtras.VerifyPlugin(file) });
                }
            }
            foreach (var group in items.GroupBy(item => item.Name, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1))
                foreach (var item in group) item.Conflict = true;
            return items.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ThenByDescending(item => item.Active).ToArray();
        }

        internal void SetMod(ModEntry item, bool active, Action beforeEnable)
        {
            WithSessionConfigLock(() =>
            {
                var current = ReadMods().FirstOrDefault(mod => String.Equals(mod.Path, item.Path, StringComparison.OrdinalIgnoreCase));
                if (current == null || current.Conflict) throw new IOException(EditorField.L("Mod 已移动、重复或包含链接，请刷新列表。", "The mod moved, is duplicated, or is a link. Refresh the list."));
                if (current.Active == active) return;
                if (active && beforeEnable != null) beforeEnable();
                string folder = ModsDirectory(active);
                Directory.CreateDirectory(folder);
                LocalFiles.RequireRegular(folder);
                File.Move(current.Path, Path.Combine(folder, current.Name));
            });
        }

        internal void ImportMods(IEnumerable<string> files)
        {
            InstallMods(files.Select(Path.GetFullPath).ToArray(), new string[0], null, false);
        }

        internal string[] InstallMarketMods(string[] plugins, string[] configs, string extractDirectory, bool enable)
        {
            return InstallMods(plugins, configs, extractDirectory, enable);
        }

        private string[] InstallMods(string[] plugins, string[] configs, string extractDirectory, bool enable)
        {
            var preserved = new List<string>();
            WithSessionConfigLock(() =>
            {
                var known = new HashSet<string>(ReadMods().Select(item => item.Name), StringComparer.OrdinalIgnoreCase);
                var destinations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                string folder = ModsDirectory(enable);
                foreach (string path in plugins)
                {
                    string name = Path.GetFileName(path);
                    if (!ModExtension(path) || !File.Exists(path))
                        throw new IOException(EditorField.L("请选择 DLL 或 ASI 插件。", "Select DLL or ASI plugins."));
                    if (!known.Add(name)) throw new IOException(EditorField.L("已有同名 Mod，未覆盖现有插件。",
                        "A mod with this name already exists. Existing plugins were preserved.") + " " + name);
                    if (extractDirectory != null)
                        PreparedModPackage.ValidatePlugin(path);
                    else
                    {
                        LocalFiles.RequireRegular(path);
                        using (var input = File.OpenRead(path))
                            if (input.ReadByte() != 'M' || input.ReadByte() != 'Z')
                                throw new IOException(EditorField.L("此插件不是 Windows PE 文件。", "This plugin is not a Windows PE file.") + " " + name);
                    }
                    destinations.Add(Path.Combine(folder, name), path);
                }
                foreach (string path in configs)
                {
                    LocalFiles.RequireRegular(path);
                    string prefix = extractDirectory + Path.DirectorySeparatorChar;
                    string name = path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? path.Substring(prefix.Length) : "";
                    if (RuntimeUpdate.ArchivePath(name) == null)
                        throw new IOException(EditorField.L("插件配置的安装路径无效。", "The companion file has an invalid installation path."));
                    string modRoot = ModsDirectory(true);
                    string target = Path.Combine(modRoot, name);
                    for (string parent = Path.GetDirectoryName(target); !String.Equals(parent, modRoot, StringComparison.OrdinalIgnoreCase); parent = Path.GetDirectoryName(parent))
                        if (Directory.Exists(parent)) LocalFiles.RequireRegular(parent);
                    if (File.Exists(target) || Directory.Exists(target))
                    {
                        preserved.Add(name);
                        continue;
                    }
                    destinations.Add(target, path);
                }

                var staging = new Dictionary<string, string>();
                var committed = new List<string>();
                try
                {
                    foreach (var item in destinations)
                    {
                        string targetFolder = Path.GetDirectoryName(item.Key);
                        Directory.CreateDirectory(targetFolder);
                        LocalFiles.RequireRegular(targetFolder);
                        string temp = Path.Combine(targetFolder, Guid.NewGuid().ToString("N") + ".pending");
                        staging.Add(temp, item.Key);
                        File.Copy(item.Value, temp);
                    }
                    if (IsGameRunning()) throw new IOException(UiText.T("游戏正在运行。请关闭游戏后再保存或重新启动。"));
                    foreach (var item in staging)
                    {
                        File.Move(item.Key, item.Value);
                        committed.Add(item.Value);
                    }
                }
                catch
                {
                    foreach (string file in committed) File.Delete(file);
                    throw;
                }
                finally
                {
                    foreach (string temp in staging.Keys) if (File.Exists(temp)) File.Delete(temp);
                }
            });
            return preserved.ToArray();
        }

        internal void EditModFiles(Action operation) { WithSessionConfigLock(operation); }
    }

    internal sealed partial class LauncherWindow
    {
        private bool cleanLaunch;
        private CheckBox cleanLaunchOption;
        private StackPanel modRows;
        private TextBlock modWarning;
        private Button importModsButton;

        private UIElement ModList()
        {
            var body = new StackPanel();
            var heading = new DockPanel { LastChildFill = true };
            var market = Button(EditorField.L("插件市场", "Plugin market"), OpenPluginMarket, "Primary");
            market.Margin = new Thickness(12, 0, 0, 0);
            DockPanel.SetDock(market, Dock.Right);
            heading.Children.Add(market);
            heading.Children.Add(HomeText(EditorField.L("Mod 与修改器中心", "Mods and trainers"), 20, "Text", true));
            body.Children.Add(heading);
            var explanation = HomeText(EditorField.L("拖入 DLL / ASI 导入到 mods-off。勾选的插件将在下次启动时加载。", "Drop DLL or ASI files to import them into mods-off. Checked plugins load on the next launch."), 12, "Muted");
            explanation.Margin = new Thickness(0, 5, 0, 8);
            body.Children.Add(explanation);
            cleanLaunchOption = new CheckBox { Content = EditorField.L("本次纯净启动（无 Mod）", "Launch once without mods"), IsChecked = cleanLaunch,
                Margin = new Thickness(0, 2, 0, 8) };
            cleanLaunchOption.Checked += delegate { cleanLaunch = true; };
            cleanLaunchOption.Unchecked += delegate { cleanLaunch = false; };
            body.Children.Add(cleanLaunchOption);
            modWarning = HomeText("", 12.5, "Error", true);
            modWarning.Margin = new Thickness(0, 2, 0, 6);
            modWarning.Visibility = Visibility.Collapsed;
            body.Children.Add(modWarning);
            modRows = new StackPanel { Margin = new Thickness(0, 4, 0, 8) };
            body.Children.Add(modRows);
            var tools = new WrapPanel();
            importModsButton = Button(EditorField.L("导入插件", "Import plugins"), PickMods, "SubtleBtn");
            importModsButton.Margin = new Thickness(0, 0, 7, 4);
            tools.Children.Add(importModsButton);
            AddTool(tools, EditorField.L("刷新列表", "Refresh list"), FillMods);
            AddTool(tools, EditorField.L("打开 mods 目录", "Open mods folder"), () => Open(Path.Combine(game.Root, "mods"), true));
            body.Children.Add(tools);
            FillMods();
            return Card(body, new Thickness(15, 13, 15, 12), new Thickness(0, 0, 6, 10));
        }

        private void FillMods()
        {
            if (tab != TrainerTab || modRows == null) return;
            modRows.Children.Clear();
            try
            {
                var entries = game.ReadMods();
                bool ghst = entries.Any(item => item.Active && item.Name.StartsWith("ghst-trainer", StringComparison.OrdinalIgnoreCase));
                bool vice = entries.Any(item => item.Active && item.Name.Equals("ViceMenu.asi", StringComparison.OrdinalIgnoreCase));
                bool viceHook = entries.Any(item => item.Active && item.Name.Equals("ViceHook.dll", StringComparison.OrdinalIgnoreCase));
                modWarning.Text = String.Join(Environment.NewLine, new[] {
                    ghst && vice ? EditorField.L("GHST 和 ViceMenu 同时启用，默认都响应 F4。", "GHST and ViceMenu are both enabled and use F4 by default.") : "",
                    vice && !viceHook ? EditorField.L("ViceMenu 已启用，所需的 ViceHook.dll 当前未启用。", "ViceMenu is enabled. Its ViceHook.dll dependency is disabled.") : ""
                }.Where(message => message.Length > 0));
                modWarning.Visibility = modWarning.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                if (entries.Length == 0) modRows.Children.Add(HomeText(EditorField.L("没有导入插件。", "No plugins imported."), 13, "Muted"));
                foreach (var entry in entries)
                {
                    var row = new DockPanel { LastChildFill = true };
                    TextBlock pillLabel;
                    var pill = PillBadge(
                        entry.Conflict ? EditorField.L("重复或链接", "Duplicate or link") :
                        entry.Bundled ? EditorField.L("随附已校验", "Bundled & verified") : EditorField.L("第三方插件", "Third-party"),
                        entry.Conflict ? "Error" : entry.Bundled ? "Success" : "Muted",
                        entry.Bundled ? "Canvas" : "Canvas",
                        entry.Conflict ? "Error" : entry.Bundled ? "Success" : "Rule",
                        out pillLabel);
                    DockPanel.SetDock(pill, Dock.Right);
                    row.Children.Add(pill);
                    var toggle = new CheckBox { IsChecked = entry.Active, Content = entry.Name, IsEnabled = GraphicsActionsReady && !entry.Conflict, VerticalAlignment = VerticalAlignment.Center };
                    toggle.Click += delegate
                    {
                        Try(() =>
                        {
                            bool enable = toggle.IsChecked == true;
                            try
                            {
                                RequireIdle();
                                if (!GraphicsActionsReady) return;
                                if (enable && !entry.Bundled && !ConfirmAction(EditorField.L("启用此第三方插件？启动时会在游戏进程中加载该文件。", "Enable this third-party plugin? It will load into the game process at launch.") + "\n" + entry.Name)) return;
                                if (entry.Bundled) { ToggleTrainer(enable); return; }
                                game.SetMod(entry, enable, entry.Trainer ? (Action)(() => BackupBeforeTrainer(false)) : null);
                                Say(EditorField.L("插件状态已保存。", "Plugin state saved."), false);
                            }
                            finally { RefreshTrainerControls(); UpdateChromeMetadata(); }
                        });
                    };
                    row.Children.Add(toggle);
                    modRows.Children.Add(new Border
                    {
                        Child = row,
                        Background = Brush("Input"),
                        BorderBrush = Brush(entry.Conflict ? "Error" : "Rule"),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(8),
                        Padding = new Thickness(11, 8, 11, 8),
                        Margin = new Thickness(0, 0, 0, 6)
                    });
                }
            }
            catch (Exception error) { modWarning.Text = error.Message; modWarning.Visibility = Visibility.Visible; }
            cleanLaunchOption.IsChecked = cleanLaunch;
            cleanLaunchOption.IsEnabled = !busy;
            importModsButton.IsEnabled = GraphicsActionsReady;
        }

        private void PickMods()
        {
            var chooser = new OpenFileDialog { Filter = "DLL / ASI|*.dll;*.asi", Multiselect = true, CheckFileExists = true };
            if (chooser.ShowDialog(this) == true) ImportModFiles(chooser.FileNames);
        }

        private void ImportModFiles(IEnumerable<string> files)
        {
            RequireIdle();
            if (!GraphicsActionsReady) return;
            game.ImportMods(files);
            RefreshTrainerControls();
            Say(EditorField.L("已导入，插件当前处于关闭状态。", "Imported. The plugins are disabled."), false);
        }

        private static EditorField TrainerText(string key, string label, string pattern = null)
        {
            return new EditorField(key, label, value => value.IndexOfAny(new[] { '#', ';' }) < 0 &&
                (pattern == null || Regex.IsMatch(value, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)));
        }

        private static readonly EditorField[] TrainerFields = {
            new EditorField("aimbot.enabled", EditorField.L("自瞄开关", "Aim assist"), "no|yes"),
            new EditorField("aimbot.range", EditorField.L("自瞄距离 (5–300 米)", "Aim distance (5–300 m)"), 5, 300),
            new EditorField("aimbot.fov", EditorField.L("自瞄视角 (3–90°)", "Aim field of view (3–90°)"), 3, 90),
            new EditorField("aimbot.smooth", EditorField.L("跟枪平滑 (0–10)", "Aim smoothing (0–10)"), 0, 10),
            TrainerText("aimbot.toggle", EditorField.L("自瞄开关热键", "Aim-assist hotkey"), @"\A(?:F(?:[1-9]|1[0-9]|2[0-4])|[A-Z]|none)\z"),
            new EditorField("aimbot.hold", EditorField.L("键鼠自瞄触发键", "Mouse/keyboard activation"), "right|left|shift|none"),
            new EditorField("aimbot.pad", EditorField.L("手柄自瞄触发键", "Controller activation"), "LT|RT|RB|LB|none"),
            TrainerText("trainer.vehicle", EditorField.L("刷车模型或显示名", "Vehicle model or name")),
            TrainerText("trainer.weapons", EditorField.L("发放武器（逗号分隔）", "Weapon pack (comma separated)")),
            new EditorField("trainer.ammo", EditorField.L("附带弹药数", "Ammo per weapon"), 0, Int32.MaxValue, true),
            TrainerText("trainer.nos_key", EditorField.L("氮气键", "Nitrous key"), @"\A(?:shift|ctrl|alt|caps|[A-Z])\z"),
            new EditorField("trainer.mission_patches", EditorField.L("允许跳过任务补丁", "Allow mission-skip patches"), "no|yes"),
            new EditorField("risky.money", EditorField.L("允许金钱修改（先备份）", "Allow money changes (back up first)"), "no|yes")
        };

        private void EditTrainer()
        {
            RequireIdle();
            var path = Extras.ConfigPath;
            LocalFiles.RequireRegular(Path.GetDirectoryName(path));
            LocalFiles.RequireRegular(path);
            var edit = new GameFiles.EditableIni(path);
            Func<IniDocument, EditorField, string, string> access = (doc, field, value) =>
            {
                string[] name = field.Key.Split('.');
                return doc.SectionValue(name[0], name[1], value);
            };
            EditFields(EditorField.L("GHST 修改器设置", "GHST trainer settings"),
                EditorField.L("下次启动游戏时生效。跳过任务补丁可能与其他 Mod 冲突。开启金钱修改前会自动备份当前存档。",
                    "Applies on the next launch. Mission-skip patches may conflict with other mods. Enabling money changes creates a save backup first."),
                TrainerFields, field => access(edit.Document, field, null), values =>
                {
                    RequireIdle();
                    game.EditModFiles(() =>
                    {
                        LocalFiles.RequireRegular(Path.GetDirectoryName(path));
                        LocalFiles.RequireRegular(path);
                        var changed = new IniDocument(edit.Document.Original, true);
                        foreach (var pair in values) if (pair.Value.Length > 0 || access(edit.Document, pair.Key, null) != null)
                            access(changed, pair.Key, pair.Value);
                        if (changed.SectionValue("risky", "money") == "yes" && !String.Equals(edit.Document.SectionValue("risky", "money"), "yes", StringComparison.OrdinalIgnoreCase))
                            BackupBeforeTrainer(true);
                        edit.Write(changed);
                    });
                });
        }

        private void EditVehicles()
        {
            RequireIdle();
            string path = Extras.VehicleListPath;
            LocalFiles.RequireRegular(Path.GetDirectoryName(path));
            if (File.Exists(path)) LocalFiles.RequireRegular(path);
            string original = GameFiles.ReadText(path);
            string initial = File.Exists(path) ? original : GameFiles.ReadText(Extras.VehicleExamplePath);
            var dialog = SessionDialog(EditorField.L("自定义载具列表", "Custom vehicle list"), 720, 600);
            var layout = DialogLayout(dialog);
            Add(layout, HomeText(EditorField.L("自定义载具列表", "Custom vehicle list"), 21, "Text", true), 0);
            var input = new TextBox { Text = initial, AcceptsReturn = true, AcceptsTab = true, MaxLength = 131072,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 8) };
            Add(layout, input, 1);
            var actions = DialogActions(dialog, UiText.T("取消"));
            actions.Children.Add(Button(UiText.T("保存"), () =>
            {
                RequireIdle();
                game.EditModFiles(() =>
                {
                    LocalFiles.RequireRegular(Path.GetDirectoryName(path));
                    if (File.Exists(path)) LocalFiles.RequireRegular(path);
                    GameFiles.WriteText(path, original, input.Text);
                });
                dialog.DialogResult = true;
                Say(EditorField.L("载具列表已保存。", "Vehicle list saved."), false);
            }, "Primary"));
            Add(layout, actions, 2);
            dialog.ShowDialog();
        }
    }
}
