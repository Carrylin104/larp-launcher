using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace LarpLauncher
{
    internal sealed partial class LauncherWindow
    {
        private const string LarpMark = "M 0,0 L 3.5,0 3.5,11 13,11 13,14.5 0,14.5 Z M 7.5,1.5 L 13,1.5 13,5 7.5,5 Z";
        private const string DarnerMark = "M 0,0 L 6,0 C 11,0 14,3 14,7.25 C 14,11.5 11,14.5 6,14.5 L 0,14.5 Z M 3.6,3.4 L 3.6,11.1 6,11.1 C 8.8,11.1 10.4,9.7 10.4,7.25 C 10.4,4.8 8.8,3.4 6,3.4 Z";
        private Button workspaceButton;
        private System.Windows.Shapes.Path workspaceMark;
        private TextBlock workspaceName, workspaceBreadcrumb, workspaceHotkeys, darnerHomeMachine, darnerInstallStatus;
        private bool darnerWorkspace, darnerLoaded, darnerVerified, darnerPresent, darnerMovePending, darnerCleanLaunch;
        private int lastLarpPage = HomeTab, lastDarnerPage = HomeTab;
        private string darnerFolder = "", darnerHome = "", darnerSettingsPath;
        private string darnerSnapshot, darnerCategory = "picture";
        private Dictionary<string, string> darnerSaved = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> darnerChanges = new Dictionary<string, string>(StringComparer.Ordinal);
        private FrameworkElement darnerSettingsControls;
        private TextBlock darnerPresetSummary;
        private Action refreshDarnerChoices;

        private TextBox darnerSearch, darnerLogView;
        private TextBlock[] darnerStats;
        private string darnerViewedLog = "", darnerProfile = SaveLibrary.DefaultId;
        private DateTime darnerLogTime;
        private CancellationTokenSource darnerDownload;
        private Process darnerProcess;
        private bool darnerSession;
        private Button darnerDownloadButton, darnerImportButton, darnerCancelDownload;
        private string DarnerFolderPreference { get { return IOPath("darner-game-folder.txt"); } }
        private string DarnerProfilePreference { get { return IOPath("darner-save-profile.txt"); } }

        private string IOPath(string file) { return System.IO.Path.Combine(game.Root, ".larp-launcher", file); }
        private string DarnerGameRoot { get { return darnerFolder.Length == 0 ? game.Root : darnerFolder; } }

        private Button RuntimeSwitcher()
        {
            var menu = new ContextMenu { Background = Brush("Surface"), Foreground = Brush("Text"), BorderBrush = Brush("Rule") };
            var larp = new MenuItem { Header = "Larp", IsCheckable = true };
            var darner = new MenuItem { Header = "Darner", IsCheckable = true };
            larp.Click += delegate { Try(() => SwitchWorkspace(false)); };
            darner.Click += delegate { Try(() => SwitchWorkspace(true)); };
            menu.Items.Add(larp);
            menu.Items.Add(darner);
            menu.Opened += delegate { larp.IsChecked = !darnerWorkspace; darner.IsChecked = darnerWorkspace; };
            workspaceButton = Button("", delegate { menu.PlacementTarget = workspaceButton; menu.IsOpen = true; }, "SubtleBtn");
            menu.Placement = PlacementMode.Bottom;
            workspaceButton.ContextMenu = menu;
            workspaceButton.Width = workspaceButton.Height = 32;
            workspaceButton.MinWidth = workspaceButton.MinHeight = 32;
            workspaceButton.Padding = new Thickness(0);
            workspaceButton.Background = Brush("BrandMark");
            workspaceButton.Margin = new Thickness(0, 0, 10, 0);
            workspaceButton.ToolTip = EditorField.L("切换运行库", "Switch runtime");
            AutomationProperties.SetAutomationId(workspaceButton, "RuntimeWorkspaceSwitcher");
            workspaceMark = new System.Windows.Shapes.Path { Data = Geometry.Parse(LarpMark), Fill = Brush("OnAccent") };
            workspaceButton.Content = workspaceMark;
            AutomationProperties.SetName(workspaceButton, EditorField.L("切换运行库，当前 Larp", "Switch runtime, current Larp"));
            return workspaceButton;
        }

        private void SwitchWorkspace(bool darner)
        {
            if (darner == darnerWorkspace) return;
            if (saveBusy || clearingCache || updating) throw new IOException(UiText.T("请等待当前处理完成。"));
            if (darner) ReadDarnerWorkspace(!darnerLoaded);
            if (darnerWorkspace) lastDarnerPage = tab;
            else lastLarpPage = tab;
            darnerWorkspace = darner;
            workspaceName.Text = workspaceBreadcrumb.Text = darner ? "Darner" : "Larp";
            workspaceMark.Data = Geometry.Parse(darner ? DarnerMark : LarpMark);
            workspaceHotkeys.Text = darner ? EditorField.L("F1 游戏内设置", "F1 In-game settings") :
                EditorField.L("F9 性能 · F10 画面 · F4 修改器", "F9 Stats · F10 Menu · F4 Mods");
            AutomationProperties.SetName(workspaceButton, EditorField.L("切换运行库，当前 ", "Switch runtime, current ") + workspaceName.Text);
            Say("", false);
            if (!darner) RefreshFolder();
            SelectTab(darner ? lastDarnerPage : lastLarpPage);
        }

        private void FocusWorkspaceSearch()
        {
            if (tab != 1) SelectTab(1);
            var search = darnerWorkspace ? darnerSearch : filter;
            if (search == null) return;
            search.Focus();
            search.SelectAll();
        }

        private void ReadDarnerWorkspace(bool initial)
        {
            if (initial)
            {
                ReadDarnerReleases();
                string preferred = GameFiles.ReadText(DarnerFolderPreference).Trim();
                darnerFolder = new[] { preferred, gameDirectory, game.Root }.FirstOrDefault(QuickInstaller.HasGame) ?? "";
                darnerProfile = GameFiles.ReadText(DarnerProfilePreference).Trim();
                if (!SaveLibrary.IsId(darnerProfile)) darnerProfile = SaveLibrary.DefaultId;
            }
            string exe = System.IO.Path.Combine(DarnerGameRoot, DarnerRuntime.Executable);
            darnerPresent = File.Exists(exe);
            darnerInstalledRelease = MatchDarnerRelease(exe);
            darnerVerified = darnerInstalledRelease != null && (darnerInstalledRelease.Tag == DarnerRuntime.Tag ||
                String.CompareOrdinal(darnerInstalledRelease.Tag.Substring(0, 14), DarnerRuntime.Tag) > 0 &&
                GameFiles.ReadText(DarnerCompatibilityPath).Trim() == darnerInstalledRelease.Package.Hash);
            darnerHome = DarnerRuntime.Home(DarnerGameRoot, out darnerMovePending);
            string path = DarnerRuntime.SettingsPath(darnerHome);
            if (!String.Equals(path, darnerSettingsPath, StringComparison.OrdinalIgnoreCase))
            {
                darnerViewedLog = darnerPerformanceLog = null;
                darnerPerformance = null;
            }
            if (darnerChanges.Count == 0 || initial)
            {
                darnerSettingsPath = path;
                darnerSnapshot = GameFiles.ReadText(path);
                darnerSaved = DarnerRuntime.SettingValues(darnerSnapshot);
            }
            darnerLoaded = true;
        }

        private UIElement DarnerPage(int index)
        {
            darnerSettingsControls = null;
            darnerReleasePicker = null;
            darnerCacheSize = darnerPerformanceSummary = darnerResources = darnerCrashHint = null;
            darnerPresetSummary = null;
            refreshDarnerChoices = null;
            darnerSearch = darnerLogView = null;
            darnerHomeMachine = darnerInstallStatus = null;
            darnerDownloadButton = darnerImportButton = darnerCancelDownload = null;
            if (index == HomeTab) return DarnerHomePage();
            if (index == VersionsTab) return DarnerVersionPage();
            if (index == SavesTab) return DarnerSavesPage();
            if (index == TrainerTab) return DarnerModsPage();
            if (index == 2) return DarnerLogPage();
            return DarnerGraphicsPage(index == 1);
        }

        private StackPanel DarnerSection(string title, string caption = null)
        {
            var panel = new StackPanel();
            panel.Children.Add(HomeText(title, 18, "Text", true));
            if (!String.IsNullOrEmpty(caption))
            {
                var info = HomeText(caption, 12, "Muted");
                info.Margin = new Thickness(0, 5, 0, 8);
                panel.Children.Add(info);
            }
            return panel;
        }

        private Border DarnerCard(Panel panel)
        {
            return Card(panel, new Thickness(15, 12, 15, 12), new Thickness(0, 0, 5, 9));
        }

        private UIElement DarnerHomePage()
        {
            var body = new StackPanel();
            var launchCard = DarnerSection("Darner", DarnerRuntime.Tag);
            var tools = new WrapPanel();
            AddTool(tools, EditorField.L("选择游戏目录", "Choose game folder"), PickDarnerGame);
            AddTool(tools, UiText.T("版本管理"), () => SelectTab(VersionsTab));
            AddTool(tools, UiText.T("日志与目录"), () => SelectTab(2));
            AddTool(tools, EditorField.L("快捷安装到游戏目录", "Quick install to game folder"), OpenQuickInstallManual);
            AddTool(tools, EditorField.L("启动参数", "Launch options"), ShowDarnerLaunchOptions);
            AddTool(tools, EditorField.L("键鼠改键", "Key bindings"), ShowDarnerBindings);
            AddTool(tools, EditorField.L("桌面与自动备份", "Desktop and automatic backups"), ShowDarnerDesktopOptions);
            AddTool(tools, EditorField.L("创建桌面快捷方式", "Create desktop shortcut"), CreateLaunchShortcut);
            AddTool(tools, EditorField.L("设置生效诊断", "Settings diagnostics"), () => ShowTextDialog(UiText.T("设置生效诊断"), DarnerDiagnosis()));
            launchCard.Children.Add(tools);
            body.Children.Add(DarnerCard(launchCard));
            var presets = DarnerSection(UiText.T("画面预设"));
            darnerPresetSummary = HomeText("", 12, "Muted");
            darnerPresetSummary.Margin = new Thickness(0, 5, 0, 8);
            presets.Children.Add(darnerPresetSummary);
            var consoleRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 5) };
            foreach (string mode in new[] { "series-x", "series-s" })
            {
                var button = Button(mode == "series-s" ? "Series S" : "Series X", () =>
                {
                    RequireDarnerSettings();
                    DarnerMenu.Edit(DarnerMenu.Console, mode, DarnerValue, SetDarnerChange);
                    darnerPersonalPreset = null;
                    SelectTab(HomeTab);
                }, DarnerEffective(DarnerMenu.Console) == mode ? "ActiveSegBtn" : "SegBtn");
                button.IsEnabled = CanEditDarner() && !darnerSession;
                button.Margin = new Thickness(0, 0, 5, 0);
                consoleRow.Children.Add(button);
            }
            presets.Children.Add(consoleRow);
            var cards = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, -5, 0) };
            foreach (var preset in DarnerMenu.Presets)
            {
                var card = Button(preset.Name.ToString(), () => PreviewDarnerPreset(preset), "SubtleBtn");
                AutomationProperties.SetAutomationId(card, "DarnerPreset_" + preset.Name.Value);
                card.MinHeight = 40;
                card.Margin = new Thickness(0, 0, 5, 5);
                cards.Children.Add(card);
            }
            var framegen = Button(EditorField.L("调整帧生成", "Frame generation"), () =>
            {
                darnerCategory = "framegen";
                SelectTab(1);
            }, "SubtleBtn");
            framegen.Margin = new Thickness(0, 0, 5, 5);
            var presetTools = new WrapPanel();
            presetTools.Children.Add(framegen);
            presets.Children.Add(cards);
            presets.Children.Add(presetTools);
            darnerSettingsControls = cards;
            body.Children.Add(DarnerCard(presets));
            body.Children.Add(PersonalPresetsCard());

            var machine = DarnerSection(UiText.T("你的机器"));
            darnerHomeMachine = HomeText("", 13, "Muted");
            darnerHomeMachine.Margin = new Thickness(0, 5, 0, 0);
            machine.Children.Add(darnerHomeMachine);
            body.Children.Add(DarnerCard(machine));
            if (!machineStarted) { machineStarted = true; LoadMachine(); }
            return Scroll(body);
        }

        private void PreviewDarnerPreset(DarnerPreset preset)
        {
            RequireDarnerSettings();
            darnerPersonalPreset = null;
            SetDarnerChange(DarnerMenu.Preset, preset.Name.Value);
            foreach (var setting in preset.Settings) SetDarnerChange(setting.Key, setting.Value);
            UpdateDarnerChrome();
            Say(darnerChanges.Count == 0
                ? EditorField.L("当前设置已经一致。", "These settings are already selected.")
                : EditorField.L("已预览「", "Previewing ") + preset.Name.ToString() +
                    EditorField.L("」。保存后在下次启动生效。", ". Save to use it on the next launch."), false);
        }

        private string DarnerSavedValue(string key)
        {
            string value;
            return darnerSaved.TryGetValue(key, out value) ? value : null;
        }

        private string DarnerValue(string key)
        {
            string value;
            return darnerChanges.TryGetValue(key, out value) ? value : DarnerSavedValue(key);
        }

        private string DarnerEffective(string key) { return DarnerMenu.Effective(key, DarnerValue(key)); }

        private void SetDarnerChange(string key, string value)
        {
            if (value == DarnerSavedValue(key)) darnerChanges.Remove(key);
            else darnerChanges[key] = value;
        }

        private DarnerChoice[] DarnerChoices(DarnerField field, bool seriesS)
        {
            var choices = new List<DarnerChoice>();
            choices.Add(seriesS && field.Key == DarnerMenu.Dlss
                ? new DarnerChoice(null, "沿用 Darner 默认", "Darner default")
                : field.DefaultChoice);
            choices.AddRange(field.Choices.Where(choice =>
                !(seriesS && field.Key == DarnerMenu.Dlss && choice.Value == "dlaa")));
            if (field.Key == DarnerMenu.Workers)
                choices.AddRange(Enumerable.Range(1, Environment.ProcessorCount).Select(count =>
                {
                    var number = count.ToString(CultureInfo.InvariantCulture);
                    return new DarnerChoice(number, number, number);
                }));
            if (field.Key == DarnerMenu.Adapter && homeMachine != null)
                choices.AddRange(homeMachine.DarnerAdapters.Select(adapter =>
                    new DarnerChoice(adapter, adapter, adapter)));
            return choices.ToArray();
        }

        private UIElement DarnerGraphicsPage(bool advanced)
        {
            var body = new StackPanel();
            var header = DarnerSection(advanced ? UiText.T("高级画面设置") : UiText.T("画面设置"),
                "Darner " + DarnerRuntime.Tag + " · F1");
            body.Children.Add(DarnerCard(header));
            if (!CanEditDarner()) header.Children.Add(HomeText(DarnerSettingsNotice(), 12, "Muted"));
            var categories = DarnerMenu.Pages.Where(page => advanced || page.Value == "picture" || page.Value == "framegen").ToArray();
            var sections = new StackPanel();
            body.Children.Add(sections);
            var navigation = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
            header.Children.Add(navigation);
            if (advanced)
            {
                var tools = new WrapPanel();
                AddTool(tools, EditorField.L("全部恢复默认", "Restore graphics defaults"), ResetDarnerGraphics);
                header.Children.Add(tools);
            }
            var buttons = new List<Button>();
            string activePage = advanced ? darnerCategory : "picture";
            if (advanced)
            {
                darnerSearch = new TextBox { Margin = new Thickness(0, 0, 0, 5),
                    ToolTip = EditorField.L("在所有 F1 分类中搜索名称或设置键", "Search every F1 group by name or key") };
                AutomationProperties.SetName(darnerSearch, EditorField.L("搜索 Darner 参数", "Search Darner settings"));
                header.Children.Insert(header.Children.IndexOf(navigation), darnerSearch);
            }

            Action populate = delegate
            {
                sections.Children.Clear();
                var syncRows = new List<Action>();
                var search = advanced ? darnerSearch.Text.Trim() : "";
                for (int i = 0; i < buttons.Count; i++)
                    buttons[i].Style = (Style)FindResource(categories[i].Value == activePage && search.Length == 0 ? "ActiveSegBtn" : "SegBtn");

                bool found = false;
                foreach (var category in categories)
                {
                    if (search.Length == 0 && category.Value != activePage) continue;
                    var fields = DarnerMenu.Fields.Where(field => field.Page == category.Value &&
                        (search.Length == 0 || field.Key.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                            field.Chinese.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                            field.English.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0)).ToArray();
                    if (fields.Length == 0) continue;

                    var card = DarnerSection(category.ToString(), search.Length == 0 ? DarnerCategoryNote(category.Value) : null);
                    var rows = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
                    card.Children.Add(rows);
                    foreach (var field in fields) rows.Children.Add(DarnerOptionRow(field, syncRows, search.Length != 0));
                    if (search.Length == 0) AddDarnerCategoryTools(category.Value, card);
                    sections.Children.Add(DarnerCard(card));
                    found = true;
                }
                if (!found) sections.Children.Add(DarnerCard(DarnerSection(EditorField.L("没有匹配的设置", "No matching settings"))));
                darnerSettingsControls = sections;
                refreshDarnerChoices = delegate
                {
                    foreach (var update in syncRows) update();
                };
                refreshDarnerChoices();
                UpdateDarnerChrome();
            };
            foreach (var category in categories)
            {
                var option = Button(category.ToString(), delegate
                {
                    activePage = category.Value;
                    if (advanced) darnerCategory = activePage;
                    if (advanced && darnerSearch.Text.Length != 0) darnerSearch.Clear();
                    else populate();
                }, "SegBtn");
                option.Margin = new Thickness(0, 0, 5, 4);
                buttons.Add(option);
                navigation.Children.Add(option);
            }
            if (advanced) darnerSearch.TextChanged += delegate { populate(); };
            populate();
            return Scroll(body);
        }

        private Grid DarnerOptionRow(DarnerField field, List<Action> syncRows, bool searching)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 5), ToolTip = field.Key };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
            var title = HomeText(field.Label, 13, "Text");
            title.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(title);
            var combo = new ComboBox { MinWidth = 150, MaxDropDownHeight = 330, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetAutomationId(combo, field.Key);
            AutomationProperties.SetName(combo, field.Label);
            Grid.SetColumn(combo, 1);
            row.Children.Add(combo);

            bool syncing = false;
            bool? shownSeriesS = null;
            HomeMachine shownMachine = null;
            syncRows.Add(delegate
            {
                bool seriesS = DarnerEffective(DarnerMenu.Console) == "series-s";
                bool applicable = DarnerMenu.IsVisible(field.Key, seriesS, DarnerEffective(DarnerMenu.RayTracing));
                row.Visibility = applicable || searching ? Visibility.Visible : Visibility.Collapsed;
                row.IsEnabled = applicable;
                row.ToolTip = applicable ? field.Key : EditorField.L("此项需要切换主机模式或光追模式。", "Change console or ray tracing mode to use this option.") + " " + field.Key;
                if (row.Visibility != Visibility.Visible) return;
                string value = DarnerValue(field.Key);
                syncing = true;
                try
                {
                    if (shownSeriesS != seriesS || (field.Key == DarnerMenu.Adapter && shownMachine != homeMachine))
                    {
                        combo.Items.Clear();
                        foreach (var choice in DarnerChoices(field, seriesS)) combo.Items.Add(choice);
                        shownSeriesS = seriesS;
                        shownMachine = homeMachine;
                    }
                    var selected = combo.Items.OfType<DarnerChoice>().FirstOrDefault(choice => choice.Value == value);
                    if (selected == null)
                    {
                        selected = new DarnerChoice(value, "当前值 · " + value, "Current value · " + value);
                        combo.Items.Add(selected);
                    }
                    combo.SelectedItem = selected;
                }
                finally { syncing = false; }
            });
            combo.SelectionChanged += delegate
            {
                var choice = combo.SelectedItem as DarnerChoice;
                if (syncing || choice == null) return;
                darnerPersonalPreset = null;
                DarnerMenu.Edit(field.Key, choice.Value, DarnerValue, SetDarnerChange);
                refreshDarnerChoices();
                UpdateDarnerChrome();
            };
            return row;
        }

        private static string DarnerCategoryNote(string page)
        {
            if (page == "framegen") return EditorField.L(
                "预设保留这里的设置。实际可用倍数由显卡和帧生成后端决定，FSR 3 为 2×。",
                "Presets leave these settings as selected. Available multipliers depend on the GPU and backend. FSR 3 uses 2×.");
            if (page == "picture") return EditorField.L(
                "Series S 的场景分辨率与 DLSS 档位联动。硬件光追需要支持 DXR 1.1 的显卡。",
                "On Series S, scene resolution and DLSS mode are linked. Hardware ray tracing requires DXR 1.1.");
            if (page == "controls") return EditorField.L("按键绑定可在游戏内 F1 → 操作中编辑。", "Edit key bindings in the game's F1 Controls page.");
            if (page == "tools") return EditorField.L("运行库的数据与缓存目录迁移在游戏内 F1 → 工具中完成。", "Move runtime data and shader cache folders in the game's F1 Tools page.");
            if (page == "advanced") return EditorField.L("Darner 将本组标为实验选项。", "Darner marks these options as experimental.");
            return null;
        }

        private void AddDarnerCategoryTools(string page, StackPanel card)
        {
            if (page == "controls")
            {
                var input = new WrapPanel();
                AddTool(input, EditorField.L("键鼠改键", "Key bindings"), ShowDarnerBindings);
                card.Children.Add(input);
            }
            if (page != "tools") return;
            var tools = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
            AddTool(tools, EditorField.L("打开 Darner 数据目录", "Open Darner data folder"), () => Open(darnerHome, true));
            AddTool(tools, UiText.T("存档管理"), () => SelectTab(SavesTab));
            AddDarnerCacheTools(tools);
            card.Children.Add(tools);
        }

        private bool CanEditDarner()
        {
            return darnerVerified && !darnerMovePending && darnerSnapshot != null && !DarnerRuntime.IsLegacy(darnerSnapshot, darnerSaved) && !DarnerRuntime.IsNewer(darnerSaved);
        }

        private string DarnerSettingsNotice()
        {
            if (!darnerVerified) return darnerInstalledRelease == null
                ? EditorField.L("在「版本管理」安装已校验的 Darner 后即可编辑。", "Install a verified Darner release in Versions to edit these settings.")
                : EditorField.L("当前版本未启用此 F1 设置表。请切到 ", "This F1 schema is unavailable on this build. Select ") + DarnerRuntime.Tag +
                    EditorField.L("，或在适用时启用高版本兼容。", " or enable newer-runtime compatibility when available.");
            if (DarnerRuntime.IsNewer(darnerSaved))
                return EditorField.L("此设置来自更新版本的 Darner。", "These settings belong to a newer Darner version.");
            return darnerMovePending ? EditorField.L("先启动 Darner 完成数据目录迁移。", "Start Darner to complete its data folder migration.") :
                EditorField.L("先启动一次新版 Darner 迁移旧设置，再回来编辑。", "Start this release once to migrate older settings, then return to edit them.");
        }

        private void RequireDarnerSettings()
        {
            DarnerRuntime.RequireStopped();
            if (!CanEditDarner()) throw new IOException(DarnerSettingsNotice());
        }

        private void SaveDarnerGraphics()
        {
            if (darnerChanges.Count == 0) return;
            RequireDarnerSettings();
            bool moving;
            string active = DarnerRuntime.SettingsPath(DarnerRuntime.Home(DarnerGameRoot, out moving));
            if (moving || !String.Equals(darnerSettingsPath, active, StringComparison.OrdinalIgnoreCase))
                throw new IOException(EditorField.L("Darner 数据目录已变化，请重新读取。", "The Darner data folder changed. Reload its settings."));
            DarnerRuntime.WithLock(darnerHome, () => DarnerRuntime.SaveSettings(active, darnerSnapshot, darnerChanges));
            darnerChanges.Clear();
            ReadDarnerWorkspace(false);
            SelectTab(tab);
            Say(EditorField.L("Darner 设置已保存，下次启动生效。", "Darner settings saved for the next launch."), false);
        }

        private bool DarnerGraphicsDirty()
        {
            return darnerChanges.Count != 0;
        }

        private void ReloadDarnerPage()
        {
            if (DarnerGraphicsDirty() && MessageBox.Show(this, EditorField.L("放弃未保存的 Darner 修改？", "Discard unsaved Darner changes?"), Title,
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            darnerChanges.Clear();
            darnerPersonalPreset = null;
            ReadDarnerWorkspace(false);
            SelectTab(tab);
            Say(EditorField.L("已重新读取 Darner。", "Darner reloaded."), false);
        }

        private void ShowDarnerChanges()
        {
            var lines = darnerChanges.Select(change => DarnerMenu.Caption(change.Key) + "  " +
                DarnerMenu.Describe(change.Key, DarnerSavedValue(change.Key)) + "  →  " + DarnerMenu.Describe(change.Key, change.Value));
            MessageBox.Show(this, String.Join("\n", lines), EditorField.L("Darner 待保存修改", "Unsaved Darner changes"));
        }

        private UIElement DarnerVersionPage()
        {
            var panel = DarnerSection(UiText.T("版本管理"), EditorField.L(
                "从 Darner 官方目录选择版本，或拖入包含单个 Darner EXE 的 ZIP。安装前会核对 SHA-256。",
                "Choose a Darner release or drop a ZIP containing one Darner EXE. The runtime is checked against its official SHA-256."));
            darnerInstallStatus = HomeText("", 12, "Muted");
            panel.Children.Add(darnerInstallStatus);
            darnerReleasePicker = new ComboBox { Margin = new Thickness(0, 6, 0, 5), MinWidth = 270,
                HorizontalAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetName(darnerReleasePicker, EditorField.L("Darner 官方版本", "Official Darner releases"));
            panel.Children.Add(darnerReleasePicker);
            ReloadDarnerReleasePicker(darnerInstalledRelease == null ? null : darnerInstalledRelease.Tag);
            var prereleases = new CheckBox { Content = EditorField.L("显示预发布版和测试版", "Show previews and test builds"),
                IsChecked = showDarnerPreview, Margin = new Thickness(0, 2, 0, 6) };
            prereleases.Checked += delegate { showDarnerPreview = true; ReloadDarnerReleasePicker(); };
            prereleases.Unchecked += delegate { showDarnerPreview = false; ReloadDarnerReleasePicker(); };
            panel.Children.Add(prereleases);
            var tools = new WrapPanel();
            AddTool(tools, EditorField.L("检查官方版本", "Check official releases"), CheckDarnerReleases);
            darnerDownloadButton = Button(EditorField.L("下载并切换", "Download and switch"), DownloadDarner, "Primary");
            darnerImportButton = Button(EditorField.L("导入 EXE 或 ZIP", "Import EXE or ZIP"), ImportDarner, "SubtleBtn");
            darnerCancelDownload = Button(EditorField.L("取消下载", "Cancel download"), () => { if (darnerDownload != null) darnerDownload.Cancel(); }, "SubtleBtn");
            foreach (var button in new[] { darnerDownloadButton, darnerImportButton, darnerCancelDownload })
            {
                button.Margin = new Thickness(0, 0, 6, 6);
                tools.Children.Add(button);
            }
            AddTool(tools, EditorField.L("恢复上一版", "Restore previous version"), RestoreDarnerVersion);
            AddTool(tools, EditorField.L("高版本兼容模式", "Newer-runtime compatibility"), ToggleDarnerCompatibility);
            AddTool(tools, EditorField.L("检查启动器更新", "Check for launcher updates"), CheckLauncherRelease);
            AddTool(tools, EditorField.L("打开发行页", "Open release page"), () =>
            {
                var selected = darnerReleasePicker.SelectedItem as DarnerRelease ?? DarnerRelease.Pinned;
                Process.Start(new ProcessStartInfo("https://github.com/tyr0nsur/Darner/releases/tag/" + selected.Tag) { UseShellExecute = true });
            });
            AddTool(tools, UiText.T("游戏目录"), () => Open(darnerFolder, true));
            panel.Children.Add(tools);
            return Scroll(DarnerCard(panel));
        }

        private void PickDarnerGame()
        {
            DarnerRuntime.RequireStopped();
            if (darnerDownload != null || clearingCache || saveBusy) return;
            var picker = new OpenFileDialog {
                Title = EditorField.L("选择游戏主程序", "Select the game executable"),
                Filter = DarnerRuntime.GameExecutable + "|" + DarnerRuntime.GameExecutable,
                FileName = DarnerRuntime.GameExecutable, CheckFileExists = true, InitialDirectory = DarnerGameRoot
            };
            if (picker.ShowDialog(this) != true) return;
            string folder = System.IO.Path.GetDirectoryName(picker.FileName);
            if (!QuickInstaller.HasGame(folder)) throw new IOException(EditorField.L("目录缺少游戏主程序。", "The folder lacks the game executable."));
            GameFiles.WriteText(DarnerFolderPreference, GameFiles.ReadText(DarnerFolderPreference), folder);
            darnerFolder = folder;
            ReadDarnerWorkspace(false);
            SelectTab(tab);
        }

        private async void DownloadDarner()
        {
            if (darnerDownload != null) return;
            if (!QuickInstaller.HasGame(darnerFolder)) { Try(PickDarnerGame); return; }
            var release = darnerReleasePicker == null ? DarnerRelease.Pinned : darnerReleasePicker.SelectedItem as DarnerRelease ?? DarnerRelease.Pinned;
            var request = new CancellationTokenSource();
            darnerDownload = request;
            UpdateDarnerChrome();
            try
            {
                string folder = darnerFolder;
                var progress = new Progress<long>(bytes =>
                {
                    if (darnerWorkspace && darnerDownload == request)
                        Say(EditorField.L("下载 Darner ", "Downloading Darner ") + bytes * 100 / release.Package.Size + "%", false);
                });
                string cache = System.IO.Path.Combine(IOPath("darner-downloads"), release.Tag);
                string file = await Task.Run(() => ReleaseCatalog.Download(cache, release.Package, progress, request.Token));
                request.Token.ThrowIfCancellationRequested();
                InstallDarner(file, folder);
            }
            catch (OperationCanceledException) { if (darnerWorkspace) Say(EditorField.L("已取消 Darner 下载。", "Darner download cancelled."), false); }
            catch (Exception ex) { if (darnerWorkspace) Say(ex.Message, true); }
            finally { darnerDownload = null; request.Dispose(); if (darnerWorkspace) SelectTab(tab); UpdateControls(); }
        }

        private void ImportDarner()
        {
            if (!QuickInstaller.HasGame(darnerFolder)) { PickDarnerGame(); return; }
            var picker = new OpenFileDialog { Filter = "Darner (*.exe;*.zip)|*.exe;*.zip", FileName = DarnerRuntime.Executable, CheckFileExists = true };
            if (picker.ShowDialog(this) == true) InstallDarner(picker.FileName, darnerFolder);
        }

        private void InstallDarner(string file, string folder)
        {
            RequireIdle();
            RequireDarnerDataIdle();
            if (clearingCache || saveBusy || updating) throw new IOException(UiText.T("请等待当前处理完成。"));
            string staging = null;
            string old = null;
            try
            {
                if (System.IO.Path.GetExtension(file).Equals(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    string directory = IOPath("darner-import");
                    Directory.CreateDirectory(directory);
                    LocalFiles.RequireRegular(directory);
                    staging = System.IO.Path.Combine(directory, Guid.NewGuid().ToString("N") + ".exe");
                    DarnerRelease.ExtractExecutable(file, staging);
                    file = staging;
                }
                var release = MatchDarnerRelease(file);
                if (release == null)
                    throw new IOException(EditorField.L("文件与已核验的 Darner 发布版不符。可先刷新官方版本目录。",
                        "This file does not match a verified Darner release. Refresh the official release catalog first."));
                DarnerRuntime.WithLock(darnerHome, () =>
                {
                    BackupDarnerCacheIfEnabled();
                    old = DarnerRuntime.Install(file, folder, release.Package);
                });
            }
            finally { if (staging != null && File.Exists(staging)) File.Delete(staging); }
            ReadDarnerWorkspace(false);
            if (!darnerWorkspace) return;
            if (darnerDownload == null) SelectTab(tab);
            Say(old == null ? EditorField.L("Darner 已安装并校验。", "Darner installed and verified.") :
                EditorField.L("已安装。旧版备份在 ", "Installed. Previous build backed up at ") + old, false);
        }


        private void CheckDarnerLaunch() { CheckDarnerLaunch(darnerProfile); }

        private void CheckDarnerLaunch(string profile)
        {
            if (!QuickInstaller.HasGame(darnerFolder)) throw new IOException(UiText.T("请先选择游戏目录。"));
            DarnerRuntime.LaunchInfo(darnerFolder, darnerInstalledRelease == null ? null : darnerInstalledRelease.Package);
            if (!DarnerSaveLibrary().Ready(profile)) throw new IOException(UiText.T("存档档案不存在或不完整。"));
            DarnerLaunchArguments();
            Say(EditorField.L("Darner 程序、游戏目录、启动参数和存档已通过检查。", "Darner, launch options, game folder and saves passed preflight."), false);
        }

        private void LaunchDarner()
        {
            RequireIdle();
            DarnerRuntime.RequireStopped();
            if (updating || darnerDownload != null || clearingCache || saveBusy || archiveDarnerPerformance || finalDarnerRead || darnerSession)
                throw new IOException(UiText.T("请等待当前处理完成。"));
            CheckDarnerLaunch();
            if (DarnerGraphicsDirty()) SaveDarnerGraphics();
            var info = DarnerRuntime.LaunchInfo(darnerFolder, darnerInstalledRelease == null ? null : darnerInstalledRelease.Package);
            if (darnerProfile != SaveLibrary.DefaultId)
            {
                if (darnerMovePending) throw new IOException(EditorField.L("请先用原存档启动，完成 Darner 数据迁移。", "Start with original saves first to complete Darner's data migration."));
                info.EnvironmentVariables["DARNER_DATA_DIR"] = System.IO.Path.GetDirectoryName(DarnerSaveLibrary().TitleDirectory(darnerProfile));
            }
            info.Arguments += DarnerLaunchArguments();
            if (darnerCleanLaunch) info.Arguments += " --set DARNER_MODS=0 --set DARNER_NO_MODS=1";
            BackupDarnerIfEnabled("backup_on_launch");
            if (darnerProcess != null) darnerProcess.Dispose();
            darnerRunPreset = darnerPersonalPreset ?? DarnerMenu.Describe(DarnerMenu.Preset, DarnerValue(DarnerMenu.Preset));
            darnerStartedUtc = DateTime.UtcNow;
            darnerQuietSince = DateTime.MinValue;
            darnerExitCode = null;
            DarnerRuntime.WithLock(darnerHome, () => darnerProcess = Process.Start(info));
            if (darnerProcess == null) throw new IOException(EditorField.L("未能启动 Darner。", "Could not start Darner."));
            darnerSession = true;
            darnerCleanLaunch = false;
            MinimizeForGame(DarnerDesktop().GetEntry("after_launch"));
            Say(EditorField.L("Darner 正在启动。加载进度见「日志与目录」。", "Darner is starting. See Logs for progress."), false);
            if (tab == TrainerTab) SelectTab(tab);
            UpdateDarnerChrome();
        }

        private DateTime darnerQuietSince;
        private int? darnerExitCode;

        private void CloseDarnerWorkspace()
        {
            if (darnerDownload != null) darnerDownload.Cancel();
            if (darnerProcess != null) darnerProcess.Dispose();
        }

        private void TickDarner()
        {
            if (darnerProcess != null && darnerProcess.HasExited)
            {
                if (darnerProcess.ExitCode != 0) darnerExitCode = darnerProcess.ExitCode;
                darnerProcess.Dispose();
                darnerProcess = null;
            }
            if (darnerSession)
            {
                if (darnerProcess != null || DarnerRuntime.IsRunning()) darnerQuietSince = DateTime.MinValue;
                else if (darnerQuietSince == DateTime.MinValue) darnerQuietSince = DateTime.UtcNow;
                else if ((DateTime.UtcNow - darnerQuietSince).TotalSeconds >= 3)
                {
                    darnerSession = false;
                    UpdateDarnerPerformance(true);
                    if (!busy) RestoreAfterGame();
                    ReadDarnerWorkspace(false);
                    if (darnerWorkspace)
                    {
                        SelectTab(tab);
                        string crash = DarnerCapturedCrash();
                        bool failed = darnerExitCode.HasValue;
                        string hint = failed ? SupportReport.CrashHint(crash) : "";
                        Say(failed ? EditorField.L("Darner 异常退出 · ", "Darner exited unexpectedly · ") +
                            darnerExitCode.Value.ToString(CultureInfo.InvariantCulture) + (hint.Length == 0 ? "" : " · " + hint) :
                            EditorField.L("Darner 会话已结束。", "The Darner session ended."), failed);
                    }
                }
            }
            if (darnerWorkspace && tab == 2 && ticks % 2 == 0) RefreshDarnerLog(false);
            if ((darnerSession || darnerWorkspace && tab == 2) && ticks % 4 == 0) UpdateDarnerPerformance();
            if (darnerWorkspace && ticks % 4 == 0) ScanDarnerInbox(false);
            if (darnerWorkspace) UpdateDarnerChrome();
        }

        private UIElement DarnerLogPage()
        {
            var outer = new Grid();
            outer.RowDefinitions.Add(Row(false));
            outer.RowDefinitions.Add(Row(true));
            var top = new StackPanel();
            var grid = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, -8, 2) };
            grid.SizeChanged += delegate { grid.Columns = grid.ActualWidth < 620 ? 2 : 4; };
            string[] labels = { EditorField.L("原生帧率", "Native FPS"), EditorField.L("帧间距", "Frame time"),
                EditorField.L("P99 帧间距", "P99 frame time"), EditorField.L("待编译管线", "Pending pipelines") };
            darnerStats = new TextBlock[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                TextBlock caption, right;
                ProgressBar bar;
                grid.Children.Add(KpiTile(labels[i], out darnerStats[i], out caption, out bar, out right, null));
            }
            top.Children.Add(grid);
            var tools = new WrapPanel();
            AddTool(tools, EditorField.L("刷新日志", "Refresh log"), () => RefreshDarnerLog(true));
            AddTool(tools, UiText.T("完整日志"), () => Open(DarnerRuntime.LatestLog(darnerHome), false));
            AddTool(tools, UiText.T("崩溃记录"), () =>
                Open(System.IO.Path.Combine(DarnerSaveLibrary().TitleDirectory(darnerProfile), "crashes.log"), false));
            AddTool(tools, UiText.T("游戏目录"), () => Open(darnerFolder, true));
            AddTool(tools, EditorField.L("Darner 数据目录", "Darner data folder"), () => Open(darnerHome, true));
            AddDarnerDiagnostics(tools);
            AddDarnerCacheTools(tools);
            top.Children.Add(tools);
            darnerPerformanceSummary = HomeText("", 12, "Muted");
            darnerResources = HomeText("", 12, "Muted");
            darnerCacheSize = HomeText("", 12, "Muted");
            darnerCrashHint = HomeText("", 12, "Error");
            foreach (var details in new[] { darnerPerformanceSummary, darnerResources, darnerCacheSize, darnerCrashHint })
                top.Children.Add(details);
            Add(outer, top, 0);
            darnerLogView = new TextBox { IsReadOnly = true, AcceptsReturn = true, FontFamily = MonoFont,
                VerticalContentAlignment = VerticalAlignment.Top, TextWrapping = TextWrapping.NoWrap,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            AutomationProperties.SetName(darnerLogView, EditorField.L("Darner 最新启动日志", "Latest Darner launch log"));
            Add(outer, darnerLogView, 1);
            RefreshDarnerLog(true);
            UpdateDarnerPerformance();
            ShowDarnerMetrics();
            MeasureDarnerCache();
            return outer;
        }

        private void RefreshDarnerLog(bool force)
        {
            if (darnerLogView == null) return;
            string path = DarnerRuntime.LatestLog(darnerHome) ?? "";
            DateTime stamp = path.Length == 0 ? DateTime.MinValue : File.GetLastWriteTimeUtc(path);
            if (!force && path == darnerViewedLog && stamp == darnerLogTime) return;
            var log = path.Length == 0 ? "" : DarnerRuntime.LogText(path);
            darnerViewedLog = path;
            darnerLogTime = stamp;
            darnerLogView.Text = path.Length == 0 ? EditorField.L("启动 Darner 后，这里会显示日志。", "Launch Darner to see its log here.") :
                System.IO.Path.GetFileName(path) + "\n\n" + (darnerOnlyWarnings ? SupportReport.ReadWarnings(path) : log);
            if (darnerCrashHint != null) darnerCrashHint.Text = SupportReport.CrashHint(log);
            var rate = Regex.Matches(log, @"darner_gpu::host:\s+(\d+(?:\.\d+)?) fps,\s+(\d+(?:\.\d+)?) ms/frame");
            var p99 = Regex.Matches(log, @"darner_gpu::frame_times:.*?\bp99\s+(\d+(?:\.\d+)?)");
            var pipelines = Regex.Matches(log, @"darner_gpu::host:[^\r\n]*?\((\d+) being made\)");
            darnerStats[0].Text = LatestMetric(rate, 1, " FPS");
            darnerStats[1].Text = LatestMetric(rate, 2, " ms");
            darnerStats[2].Text = LatestMetric(p99, 1, " ms");
            darnerStats[3].Text = LatestMetric(pipelines, 1, "");
        }

        private static string LatestMetric(MatchCollection matches, int group, string unit)
        {
            return matches.Count == 0 ? "—" : matches[matches.Count - 1].Groups[group].Value + unit;
        }

        private SaveLibrary DarnerSaveLibrary()
        {
            var active = DarnerRuntime.Saves(DarnerGameRoot, darnerHome);
            if (darnerLibrary == null || !QuickInstaller.SameDirectory(darnerLibrary.Inbox, active.Inbox) ||
                !QuickInstaller.SameDirectory(darnerLibrary.TitleDirectory(SaveLibrary.DefaultId), active.TitleDirectory(SaveLibrary.DefaultId)))
                darnerLibrary = active;
            return darnerLibrary;
        }

        private void RequireDarnerDataIdle()
        {
            DarnerRuntime.RequireStopped();
            bool moving;
            string home = DarnerRuntime.Home(DarnerGameRoot, out moving);
            if (moving || !QuickInstaller.SameDirectory(darnerHome, home))
                throw new IOException(EditorField.L("请先完成 Darner 数据迁移或重新读取目录。", "Finish the Darner data move or reload the folder."));
        }

        private UIElement DarnerSavesPage()
        {
            var panel = DarnerSection(UiText.T("存档管理"),
                EditorField.L("所选档案在下次启动 Darner 时使用。导入和备份会新建档案。", "The selected profile is used next time Darner starts. Imports and backups create separate profiles."));
            SaveLibrary library = DarnerSaveLibrary();
            var picker = new ComboBox { ItemsSource = library.List(), SelectedValuePath = "Id", DisplayMemberPath = "Name",
                SelectedValue = darnerProfile, Margin = new Thickness(0, 0, 0, 6), MaxWidth = 430, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 225 };
            if (picker.SelectedIndex < 0) picker.SelectedIndex = 0;
            AutomationProperties.SetName(picker, UiText.T("存档管理"));
            panel.Children.Add(picker);
            var details = HomeText("", 12, "Muted");
            details.Margin = new Thickness(0, 0, 0, 7);
            panel.Children.Add(details);
            Func<string> selected = () => (string)picker.SelectedValue ?? SaveLibrary.DefaultId;
            Action describe = () =>
            {
                details.Text = (selected() == darnerProfile ? EditorField.L("当前使用", "Active") : EditorField.L("未使用", "Inactive")) +
                    "  ·  " + library.Describe(selected());
            };
            picker.SelectionChanged += delegate { Try(describe); };
            Try(describe);
            var tools = new WrapPanel();
            AddTool(tools, EditorField.L("使用选中档案", "Use selected profile"), () =>
            {
                RequireDarnerDataIdle();
                SelectDarnerProfile(selected());
                describe();
                UpdateDarnerChrome();
                Say(EditorField.L("已选定下次启动使用的档案。", "Selected the profile for the next launch."), false);
            });
            AddTool(tools, EditorField.L("备份当前存档", "Back up current saves"), () =>
            {
                RequireDarnerDataIdle();
                SaveProfile profile = null;
                DarnerRuntime.WithLock(darnerHome, () => profile = library.Backup(library.TitleDirectory(darnerProfile)));
                picker.ItemsSource = library.List();
                picker.SelectedValue = profile.Id;
                Say(EditorField.L("已创建 Darner 存档备份。", "Darner save backup created."), false);
            });
            AddTool(tools, EditorField.L("导入存档 ZIP", "Import save ZIP"), () =>
            {
                var file = new OpenFileDialog { Filter = "ZIP|*.zip", CheckFileExists = true };
                if (file.ShowDialog(this) == true) ImportDarnerSaves(new[] { file.FileName });
            });
            AddTool(tools, UiText.T("导出存档 ZIP"), () =>
            {
                var file = new SaveFileDialog { FileName = LocalFiles.ExportName(((SaveProfile)picker.SelectedItem).Name, "darner-save", ".zip"),
                    Filter = "ZIP|*.zip", AddExtension = true };
                if (file.ShowDialog(this) != true) return;
                RequireDarnerDataIdle();
                library.Export(selected(), file.FileName);
                Say(EditorField.L("Darner 存档已导出。", "Darner saves exported."), false);
            });
            AddTool(tools, UiText.T("存档目录"), () => Open(library.TitleDirectory(selected()), true));
            AddDarnerSaveTools(tools, library, picker, () =>
            {
                string id = selected();
                picker.ItemsSource = library.List();
                picker.SelectedValue = id;
                if (picker.SelectedIndex < 0) picker.SelectedIndex = 0;
                describe();
            });
            panel.Children.Add(HomeText(EditorField.L("Darner 使用共享画质配置。同步可为档案保存快照，之后可单独套用。",
                "Darner uses shared graphics settings. Copy settings to save a snapshot you can apply separately."), 12, "Muted"));
            panel.Children.Add(tools);
            return Scroll(DarnerCard(panel));
        }

        private void ImportDarnerSaves(string[] files)
        {
            RequireDarnerDataIdle();
            SaveLibrary library = DarnerSaveLibrary();
            DarnerRuntime.WithLock(darnerHome, () => { foreach (string file in files) library.Import(file); });
            SelectTab(SavesTab);
            Say(EditorField.L("存档已导入 Darner。", "Saves imported into Darner."), false);
        }

        private UIElement DarnerModsPage()
        {
            var panel = DarnerSection(EditorField.L("Mod 与修改器中心", "Mods and trainers"),
                EditorField.L("导入的 DLL 或 ASI 先进入停用列表，启用后才会在下次启动时加载。", "Imported DLL or ASI plugins start disabled. Enable them to load on the next launch."));
            var modFiles = new GameFiles(darnerHome);
            var on = new CheckBox { Content = EditorField.L("加载 Darner 插件", "Load Darner plugins"), IsChecked = DarnerValue(DarnerMenu.LoadMods) == "1",
                IsEnabled = CanEditDarner(), Margin = new Thickness(0, 3, 0, 6) };
            on.Checked += delegate { SetDarnerChange(DarnerMenu.LoadMods, "1"); UpdateDarnerChrome(); };
            on.Unchecked += delegate { SetDarnerChange(DarnerMenu.LoadMods, "0"); UpdateDarnerChrome(); };
            panel.Children.Add(on);
            darnerSettingsControls = on;
            var clean = new CheckBox { Content = EditorField.L("本次纯净启动（无 Mod）", "Launch once without mods"),
                IsChecked = darnerCleanLaunch, Margin = new Thickness(0, 0, 0, 9) };
            clean.Checked += delegate { darnerCleanLaunch = true; };
            clean.Unchecked += delegate { darnerCleanLaunch = false; };
            panel.Children.Add(clean);
            var tools = new WrapPanel();
            AddTool(tools, EditorField.L("导入插件", "Import plugins"), delegate
            {
                var picker = new OpenFileDialog { Filter = "DLL / ASI|*.dll;*.asi", Multiselect = true, CheckFileExists = true };
                if (picker.ShowDialog(this) == true) ImportDarnerMods(picker.FileNames);
            });
            AddTool(tools, EditorField.L("打开插件目录", "Open plugin folder"), () => Open(System.IO.Path.Combine(darnerHome, "mods"), true));
            var trainer = CurrentTrainerExtras();
            if (File.Exists(trainer.ConfigPath))
            {
                AddTool(tools, EditorField.L("GHST 修改器设置", "GHST trainer settings"), EditTrainer);
                AddTool(tools, EditorField.L("自定义载具列表", "Custom vehicle list"), EditVehicles);
                if (File.Exists(trainer.LogPath)) AddTool(tools, EditorField.L("修改器日志", "Trainer log"), () => Open(trainer.LogPath, false));
            }
            panel.Children.Add(tools);
            var entries = modFiles.ReadMods();
            if (entries.Count(item => item.Active && item.Trainer) > 1)
                panel.Children.Add(HomeText(EditorField.L("启用了多套修改器，检查是否同时使用 F4。", "Several trainers are enabled. Check for overlapping F4 shortcuts."), 12, "Error"));
            foreach (var item in entries)
            {
                var row = new DockPanel();
                var toggle = Button(item.Active ? EditorField.L("停用", "Disable") : EditorField.L("启用", "Enable"), () =>
                {
                    RequireDarnerDataIdle();
                    if (!item.Active && !ConfirmAction(EditorField.L("在下次启动 Darner 时加载此插件？请确认它支持 Darner。",
                        "Load this plugin next time Darner starts? Verify that the plugin supports Darner.") + "\n" + item.Name)) return;
                    if (!item.Active && item.Trainer) BackupDarnerIfEnabled("backup_on_mod");
                    DarnerRuntime.WithLock(darnerHome, () => modFiles.SetMod(item, !item.Active, null));
                    SelectTab(TrainerTab);
                }, "SubtleBtn");
                toggle.IsEnabled = !item.Conflict;
                DockPanel.SetDock(toggle, Dock.Right);
                row.Children.Add(toggle);
                string state = item.Conflict ? EditorField.L(" · 文件冲突", " · File conflict") :
                    item.Active ? EditorField.L(" · 已启用", " · Enabled") : EditorField.L(" · 已停用", " · Disabled");
                row.Children.Add(HomeText(item.Name + state, 12, "Text"));
                row.Margin = new Thickness(0, 0, 0, 5);
                panel.Children.Add(row);
            }
            return Scroll(DarnerCard(panel));
        }

        private void ImportDarnerMods(string[] files)
        {
            RequireDarnerDataIdle();
            DarnerRuntime.WithLock(darnerHome, () => new GameFiles(darnerHome).ImportMods(files));
            SelectTab(TrainerTab);
            Say(EditorField.L("插件已导入，待手动启用。", "Plugins imported. Enable them when needed."), false);
        }

        private bool AcceptsDarnerDrop(string[] files)
        {
            if (files.Length == 0 || darnerMovePending || darnerSession || saveBusy || clearingCache) return false;
            if (tab == TrainerTab) return files.All(GameFiles.ModExtension);
            if (tab == SavesTab) return files.All(SaveLibrary.Accepts);
            return tab == VersionsTab && darnerDownload == null && files.Length == 1 &&
                new[] { ".exe", ".zip" }.Contains(System.IO.Path.GetExtension(files[0]), StringComparer.OrdinalIgnoreCase);
        }

        private void DropDarnerFiles(string[] files)
        {
            if (!AcceptsDarnerDrop(files)) return;
            if (tab == TrainerTab) ImportDarnerMods(files);
            else if (tab == SavesTab) ImportDarnerSaves(files);
            else InstallDarner(files[0], darnerFolder);
        }

        private void UpdateDarnerChrome()
        {
            bool running = DarnerRuntime.IsRunning() || darnerSession;
            bool idle = !running && !busy && !updating && !saveBusy && !clearingCache && darnerDownload == null;
            bool selected = QuickInstaller.HasGame(darnerFolder);
            string installation = darnerInstalledRelease != null ? darnerInstalledRelease.Tag + " " + EditorField.L("已校验", "verified") :
                darnerPresent ? EditorField.L("已检测到其他版本", "Another build is installed") : EditorField.L("未安装 Darner", "Darner missing");
            topRuntimeBadge.Text = installation;
            topRuntimeBadge.Foreground = Brush(darnerInstalledRelease != null ? "Success" : "Muted");
            if (darnerInstallStatus != null)
                darnerInstallStatus.Text = installation + "\nSHA-256 " + (darnerInstalledRelease == null ? "—" : darnerInstalledRelease.Package.Hash);
            if (darnerHomeMachine != null)
                darnerHomeMachine.Text = homeMachine == null ? UiText.T("检测中…") :
                    String.Join("\n", new[] { homeMachine.Gpu, homeMachine.Cpu, homeMachine.Ram, homeMachine.Screen });
            sessionText.Text = running ? UiText.T("●  游戏正在运行或加载") :
                selected && darnerInstalledRelease != null ? UiText.T("●  可启动") : UiText.T("●  请检查游戏目录和版本");
            sessionText.ToolTip = sessionText.Text;
            sessionText.Foreground = Brush(running ? "AccentInk" : "Muted");
            folderText.Text = selected ? darnerFolder : UiText.T("尚未选择游戏目录");
            folderText.ToolTip = folderText.Text;
            launchSave.Text = darnerProfile == SaveLibrary.DefaultId ? UiText.T("本机原存档") :
                EditorField.L("已选 Darner 存档档案", "A Darner save profile is selected");
            dockSeriesBadge.Text = DarnerEffective(DarnerMenu.Console) == "series-s" ? "Series S" :
                DarnerEffective(DarnerMenu.Console) == "series-x" ? "Series X" : "Darner";
            launch.Content = running ? UiText.T("游戏运行中") : EditorField.L("启动 Darner", "Launch Darner");
            launch.IsEnabled = idle && selected && darnerInstalledRelease != null;
            browse.IsEnabled = idle;
            stopGame.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
            stopGame.IsEnabled = running;
            if (darnerSettingsControls != null) darnerSettingsControls.IsEnabled = idle && CanEditDarner();
            if (darnerPresetSummary != null)
                darnerPresetSummary.Text = EditorField.L("当前预设 · ", "Current preset · ") +
                    (darnerPersonalPreset ?? DarnerMenu.Describe(DarnerMenu.Preset, DarnerValue(DarnerMenu.Preset)));
            UpdatePersonalPresetControls();
            save.IsEnabled = idle && CanEditDarner() && darnerChanges.Count != 0;
            bool footer = tab != AppearanceTab;
            changesText.Text = CanEditDarner() ? UiText.T("已读取当前配置") : DarnerSettingsNotice();
            changesText.Visibility = footer && darnerChanges.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            changePreview.Content = darnerChanges.Count.ToString(CultureInfo.InvariantCulture) + UiText.T(" 项未保存");
            changePreview.Visibility = footer && darnerChanges.Count != 0 ? Visibility.Visible : Visibility.Collapsed;
            railBadges[1].Text = DarnerMenu.Fields.Length.ToString(CultureInfo.InvariantCulture);
            railBadges[VersionsTab].Text = darnerInstalledRelease == null ? "—" : darnerInstalledRelease.Tag;
            railBadges[SavesTab].Text = railBadges[TrainerTab].Text = "—";
            if (darnerDownloadButton != null) darnerDownloadButton.IsEnabled = idle;
            if (darnerImportButton != null) darnerImportButton.IsEnabled = idle;
            if (darnerCancelDownload != null) darnerCancelDownload.Visibility = darnerDownload == null ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}
