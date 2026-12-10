using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

[assembly: AssemblyFileVersion("0.29.0.0")]
[assembly: AssemblyInformationalVersion("0.29.0+larp1.3.0")]

namespace LarpLauncher
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling", false);
            AppContext.SetSwitch("Switch.System.IO.BlockLongPaths", false);
            try
            {
                if (LauncherUpdater.RunHelper(Assembly.GetExecutingAssembly().Location, args)) return;
                var app = new Application();
                using (var theme = Assembly.GetExecutingAssembly().GetManifestResourceStream("Theme.xaml"))
                    app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(theme));
                int resumeRuntime = args.Contains("--ui-reopen-runtime=0") ? 0 :
                    args.Contains("--ui-reopen-runtime=1") ? 1 : -1;
                bool suppressQuickInstall = args.Contains("--no-quick-install") || resumeRuntime >= 0;
                var launchArgs = args.Where(a => a != "--no-quick-install" && a != "--ui-reopen-runtime=0" && a != "--ui-reopen-runtime=1").ToArray();
                var launchRequest = LaunchRequest.Parse(launchArgs);
                app.Run(new LauncherWindow(AppDomain.CurrentDomain.BaseDirectory, resumeRuntime, launchRequest, suppressQuickInstall || launchRequest != null));
            }
            catch (Exception e)
            {
                MessageBox.Show(e.Message, UiText.T("Larp 启动器"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    internal sealed partial class LauncherWindow : Window
    {
        private static readonly Regex FrameIntervals = new Regex(
            @"times between presents over \d+ frames:.*?median ([0-9.]+), 95th percentile [0-9.]+, 99th ([0-9.]+)");
        private static readonly Regex FrameRate = new Regex(
            @"larp_gpu::host:\s+([0-9.]+) fps, [^\r\n]*?, (\d+) draws/frame;[^\r\n]*?\((\d+) being made\)");
        private readonly GameFiles game;
        private readonly List<GraphicsOption> options = GraphicsOption.ReadCatalog();
        private readonly Dictionary<string, string> pending = new Dictionary<string, string>();
        private readonly Dictionary<int, Button> navigation = new Dictionary<int, Button>();
        private UIElement sidebarLaunchTools;
        private readonly Grid content = new Grid();
        private readonly DispatcherTimer heartbeat;
        private IniDocument baseline;
        private Process launchProcess;
        private DateTimeOffset launchedAt;
        private ComboBox console, runtime, prompts;
        private CheckBox intro;
        private Button browse, launch, save, reread, unlock, applyPrompt, changePreview, resetAdvanced, toggleAdvancedGroups;
        private TextBlock feedback, promptHint, frameReadout;
        private TextBox filter, log;
        private StackPanel advancedOptions;
        private string gameDirectory, frameOverride;
        private string lastLog = "";
        private bool busy, firstCheck = true, queryingDriver, readingPromptStyle;
        private bool builtInLanguage, installedFromPackage, updating;
        private RuntimeUpdate availableUpdate;
        private string installedFingerprint, installedLabel;
        private TextBlock installedRuntime, runtimeDetails, rollbackNotice, updateDetails;
        private Button importUpdate, applyUpdate, restoreUpdate, homeRestoreUpdate;
        private string rollbackFingerprint, rollbackLabel, rollbackError;
        internal const string LauncherVersion = "v0.29.0";
        private const double DefaultWindowWidth = 1400;
        private int tab;
        private TextBlock optionCount;
        private ComboBox searchScope;
        private string rememberedQuery = "";
        private int rememberedScope;
        private readonly HashSet<string> expandedGroups = new HashSet<string>();
        private static readonly string[] SectionLabels = { UiText.T("画面设置"), UiText.T("高级画面设置"), UiText.T("日志与目录"), UiText.T("版本管理"), UiText.T("存档管理"), UiText.T("个性化"), UiText.T("首页"), EditorField.L("Mod 中心", "Mods") };
        private int ticks;

        public LauncherWindow(string root, int resumeRuntime = -1, LaunchRequest request = null, bool suppressQuickInstall = false)
        {
            game = new GameFiles(root);
            profiles = game.Saves.List();
            baseline = game.ReadGraphics();
            gameDirectory = game.GameDirectory();
            frameOverride = game.FrameOverride();
            ReadInstalledRuntime();
            Title = UiText.T("Larp 启动器") + " " + LauncherVersion;
            MinWidth = Math.Min(760, SystemParameters.WorkArea.Width);
            MinHeight = Math.Min(520, SystemParameters.WorkArea.Height);
            Width = Math.Min(DefaultWindowWidth, SystemParameters.WorkArea.Width);
            Height = Math.Min(770, SystemParameters.WorkArea.Height);
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");
            FontSize = 13;
            InitAppearance(root);
            Background = Brush("Canvas");
            Foreground = Brush("Text");
            UseLayoutRounding = true;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Content = Compose();
            ShowScriptControls();
            RestoreDesktop(resumeRuntime);
            ReadHomeChoice();SelectTab(HomeTab);
            Tick();
            heartbeat = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.6) };
            heartbeat.Tick += delegate { Tick(); };
            heartbeat.Start();
            Closed += delegate { heartbeat.Stop(); StopLauncherReleaseChecks(); DisposeTray(); if(directoryCheck!=null)directoryCheck.Cancel(); if(directoryDownloadCts!=null)directoryDownloadCts.Cancel(); };
            ContentRendered += delegate { StartLauncherReleaseChecks(); };
            if (request != null) ContentRendered += delegate
            {
                if (request == null) return;
                var launchRequest = request;
                request = null;
                QuickLaunch(launchRequest);
            };
            else ContentRendered += delegate { MaybePromptQuickInstall(suppressQuickInstall); };
            Closing += BeforeClose;
            PreviewKeyDown += Shortcut;
            AllowDrop = true;
            PreviewDragOver += DragUpdate;
            PreviewDrop += DropUpdate;
        }

        private Brush Brush(string key) { return (Brush)FindResource(key); }

        private TextBlock Text(string copy, double size, string color, bool strong = false)
        {
            return new TextBlock
            {
                Text = copy,
                Foreground = Brush(color),
                FontSize = size,
                FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal
            };
        }

        private Button Button(string copy, Action action, string style = null)
        {
            var button = new Button { Content = copy };
            if (style != null) button.Style = (Style)FindResource(style);
            button.Click += delegate { Try(action); };
            return button;
        }

        private static void Add(Grid grid, UIElement element, int row, int column = 0)
        {
            Grid.SetRow(element, row);
            Grid.SetColumn(element, column);
            grid.Children.Add(element);
        }

        private static RowDefinition Row(bool fill)
        {
            return new RowDefinition { Height = fill ? new GridLength(1, GridUnitType.Star) : GridLength.Auto };
        }

        private Border Rule()
        {
            return new Border { Background = Brush("Rule"), Height = 1 };
        }

        private Border Card(UIElement body, Thickness padding, Thickness margin)
        {
            return new Border
            {
                Child = body, Padding = padding, Margin = margin, Background = Brush("Surface"),
                BorderBrush = Brush("Rule"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10)
            };
        }

        private StackPanel sidebarLaunchHost;

        private Grid Compose()
        {
            InitializeSessionControls();
            var grid = new Grid { Background = Brush("Canvas") };
            TextOptions.SetTextRenderingMode(grid, TextRenderingMode.Grayscale);
            var railColumn = new ColumnDefinition { Width = new GridLength(196) };
            grid.ColumnDefinitions.Add(railColumn);
            grid.SizeChanged += delegate { double w = grid.ActualWidth < 900 ? 174 : 196; if (railColumn.Width.Value != w) railColumn.Width = new GridLength(w); };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            wallLayer = new Border { IsHitTestVisible = false, ClipToBounds = true };
            Add(grid, wallLayer, 0, 1);
            // Behind the original sidebar, not around it: a wallpaper edge is paint, not padding.
            sidePhotoBackdrop=new Border { IsHitTestVisible=false,Focusable=false,Background=Brush("Surface"),
                BorderBrush=Brush("Rule"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),
                Margin=new Thickness(8,8,0,8),Visibility=Visibility.Collapsed };
            Add(grid,sidePhotoBackdrop,0);
            Add(grid, Sidebar(), 0);
            Add(grid, MainArea(), 0, 1);
            PaintWallpaper();
            return grid;
        }

        private void InitializeSessionControls()
        {
            runtime = SmallCombo(UiText.T("运行库启动语言"), new[] { UiText.T("简体中文"), UiText.T("英文") });
            if (!builtInLanguage && !File.Exists(game.RuntimePath(true))) runtime.SelectedIndex = 1;
            console = SmallCombo(UiText.T("主机模式"), new[] { "Xbox Series X", "Xbox Series S" });
            console.SelectionChanged += delegate
            {
                OnManualConsole();
                if (!pickingHome && launch != null) UpdateControls();
            };
            prompts = SmallCombo(UiText.T("按键提示"), new[] { UiText.T("启动时自动识别"), UiText.T("Xbox 手柄"), UiText.T("PlayStation 手柄"), UiText.T("键盘与鼠标") });
            promptHint = Text("", 11.5, "Muted");
            promptHint.TextWrapping = TextWrapping.Wrap;
            applyPrompt = Button(UiText.T("应用预选"), ApplyRememberedPrompt, "SubtleBtn");
            applyPrompt.HorizontalAlignment = HorizontalAlignment.Left;
            applyPrompt.Visibility = Visibility.Collapsed;
            ReadPromptStyle();
            prompts.SelectionChanged += delegate
            {
                if (readingPromptStyle || prompts.SelectedIndex < 0) return;
                try
                {
                    if (game.DetectScript() != detectedScript) {
                        ReadInstalledRuntime();
                        throw new IOException(UiText.T("启动脚本已变化，请重新选择。"));
                    }
                    int choice = prompts.SelectedIndex;
                    if (detectedScript == ScriptKind.Enhanced)
                    {
                        game.SetPromptStyle(choice);
                        game.ClearRememberedPrompt();
                        Say(UiText.T("已写入按键提示，下次启动使用此设置。"), false);
                    }
                    else
                    {
                        game.RememberPrompt(choice);
                        Say(UiText.T("已保存为启动器预选；当前未应用到游戏。"), false);
                    }
                }
                catch (Exception e) { Say(e.Message, true); }
                finally { ReadPromptStyle(); }
            };
            intro = new CheckBox { Content = UiText.T("播放开场动画"), VerticalAlignment = VerticalAlignment.Center };
            RoutedEventHandler introChanged = delegate { if (launch != null) UpdateControls(); };
            intro.Checked += introChanged;
            intro.Unchecked += introChanged;
        }

        private UIElement Sidebar()
        {
            var rail = new Border
            {
                Background = Brush("Surface"),
                BorderBrush = Brush("Rule"),
                BorderThickness = new Thickness(0, 0, 1, 0),
                Padding = new Thickness(15, 21, 15, 17)
            };
            sidePlate = rail;
            var grid = new Grid();
            grid.RowDefinitions.Add(Row(false));
            grid.RowDefinitions.Add(Row(true));
            grid.RowDefinitions.Add(Row(false));
            rail.Child = grid;

            var top = new StackPanel();
            var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 21) };
            brand.Children.Add(new Border
            {
                Width = 32, Height = 32, Background = Brush("BrandMark"), CornerRadius = new CornerRadius(8),
                Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center,
                Child = new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M 0,0 L 3.5,0 3.5,11 13,11 13,14.5 0,14.5 Z M 7.5,1.5 L 13,1.5 13,5 7.5,5 Z"),
                    Fill = Brush("OnAccent"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            });
            var identity = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var name = Text("Larp", 18, "Text", true);
            name.FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");
            identity.Children.Add(name);
            identity.Children.Add(Text(LauncherVersion, 11, "Muted"));
            brand.Children.Add(identity);
            top.Children.Add(brand);

            var quickRow = new DockPanel { LastChildFill = true };
            var quickLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            quickLeft.Children.Add(NavIcon("M 11,11 L 15,15 M 6.5,1 A 5.5,5.5 0 1 0 6.5,12 A 5.5,5.5 0 1 0 6.5,1 Z"));
            quickLeft.Children.Add(new TextBlock { Text = EditorField.L("搜索画面参数…", "Search graphics…"), FontSize = 12, Foreground = Brush("Muted"), VerticalAlignment = VerticalAlignment.Center });
            quickRow.Children.Add(quickLeft);
            var quickSearch = Button("", delegate { SelectTab(1); if (filter != null) { filter.Focus(); filter.SelectAll(); } }, "SubtleBtn");
            quickSearch.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            quickSearch.Padding = new Thickness(9, 5, 7, 5);
            quickSearch.Margin = new Thickness(0, 0, 0, 14);
            quickSearch.Content = quickRow;
            quickSearch.ToolTip = UiText.T("搜索和筛选画面参数 (Ctrl+F)");
            top.Children.Add(quickSearch);
            Add(grid, top, 0);

            string[] icons = {
                "M 2,3 L 14,3 L 14,11 L 2,11 Z M 6,14 L 10,14 M 8,11 L 8,14",
                "M 2,4 L 14,4 M 2,8 L 14,8 M 2,12 L 14,12 M 5,2.5 L 5,5.5 M 10,6.5 L 10,9.5 M 6,10.5 L 6,13.5",
                "M 2,13 L 14,13 M 2,10 L 5.5,6.5 L 8.5,9 L 13.5,3.5",
                "M 13,7.5 A 5.5,5.5 0 1 0 11.5,11.5 M 13,3.5 L 13,7.5 L 9,7.5",
                "M 3,2 L 11,2 L 14,5 L 14,14 L 3,14 Z M 5,2 L 5,6 L 10,6 L 10,2 M 5,10 L 12,10",
                "M 8,2 L 8,4 M 8,12 L 8,14 M 2,8 L 4,8 M 12,8 L 14,8 M 8,5 A 3,3 0 1 0 8,11 A 3,3 0 1 0 8,5 Z",
                "M 2,7.5 L 8,2.5 L 14,7.5 L 14,13.5 L 9.5,13.5 L 9.5,9.5 L 6.5,9.5 L 6.5,13.5 L 2,13.5 Z",
                "M 8,2 L 14,5 L 8,8 L 2,5 Z M 2,8.5 L 8,11.5 L 14,8.5 M 2,12 L 8,15 L 14,12"
            };
            string[] labels = UiText.English
                ? new[] { "Graphics", "Advanced", "Logs & folders", "Versions", "Saves", "Appearance", "Home", "Mods" }
                : SectionLabels;
            foreach (int index in new[] { HomeTab, 0, SavesTab, VersionsTab, TrainerTab, 2, AppearanceTab })
            {
                var item = BuildRailNavItem(index, labels[index], icons[index]);
                AutomationProperties.SetName(item, SectionLabels[index]);
                navigation.Add(index, item);
            }

            var navHost = new StackPanel();
            navPlate = navHost;
            KeyboardNavigation.SetTabNavigation(navHost, KeyboardNavigationMode.Local);
            foreach (var group in new[] { new[] { HomeTab, 0 }, new[] { SavesTab, VersionsTab, TrainerTab }, new[] { 2, AppearanceTab } })
            {
                var navGroup = new StackPanel { Margin = new Thickness(0, 0, 0, 11) };
                foreach (int id in group) navGroup.Children.Add(navigation[id]);
                navHost.Children.Add(navGroup);
            }
            Add(grid, Scroll(RailTrack(navHost)), 1);

            var bottom = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            launchSave = Text("", 11.5, "Muted");
            launchSave.TextTrimming = TextTrimming.CharacterEllipsis;
            launchSave.Margin = new Thickness(2, 0, 2, 10);
            bottom.Children.Add(launchSave);

            var utilRow = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            utilRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            utilRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            utilRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var check = Button(UiText.T("启动前检查"), CheckLaunchAction, "SubtleBtn");
            check.ToolTip = UiText.T("检查游戏目录、启动文件和当前存档，不启动游戏");
            Add(utilRow, check, 0, 0);
            browse = Button(EditorField.L("目录", "Dir"), PickGame, "SubtleBtn");
            browse.ToolTip = UiText.T("选择游戏目录");
            AutomationProperties.SetName(browse, UiText.T("选择游戏目录"));
            Add(utilRow, browse, 0, 2);
            sidebarLaunchTools = utilRow;
            bottom.Children.Add(utilRow);

            stopGame = Button(UiText.T("强制结束游戏进程"), ForceStopGame);
            stopGame.Visibility = Visibility.Collapsed;
            stopGame.Foreground = Brush("Error");
            stopGame.BorderBrush = Brush("Error");
            stopGame.Margin = new Thickness(0, 0, 0, 7);
            bottom.Children.Add(stopGame);

            launch = Button(UiText.T("启动游戏"), PrimaryLaunchAction, "Primary");
            launch.Height = 40;
            launch.FontSize = 13.5;
            sidebarLaunchHost = new StackPanel();
            sidebarLaunchHost.Children.Add(launch);
            bottom.Children.Add(sidebarLaunchHost);
            Add(grid, bottom, 2);
            return rail;
        }

        private void ReadPromptStyle()
        {
            if (prompts == null || promptHint == null || applyPrompt == null) return;
            bool ext = detectedScript == ScriptKind.Enhanced;
            int wanted = game.RememberedPrompt();
            int active = ext ? game.PromptStyle() : 0;
            readingPromptStyle = true;
            try { prompts.SelectedIndex = !ext && wanted >= 0 ? wanted : active; }
            finally { readingPromptStyle = false; }
            bool offer = ext && wanted >= 0 && wanted != active;
            applyPrompt.Visibility = offer ? Visibility.Visible : Visibility.Collapsed;
            if (offer) applyPrompt.Content = UiText.T("应用预选：") + prompts.Items[wanted];
            if (ext)
                promptHint.Text = offer ? UiText.T("现在显示运行库的设置。可单独应用之前的预选。") :
                    active == 0 ? UiText.T("启动时识别输入设备；使用手柄时请先唤醒它。") : UiText.T("下次启动使用这套图标，不改变输入方式。");
            else
                promptHint.Text = StableWindows.Stock(detectedScript) ? UiText.T("仅保存预选。官方标准脚本不支持切换图标。") :
                    detectedScript == ScriptKind.Missing ? UiText.T("仅保存预选。此目录尚无启动脚本。") : UiText.T("仅保存预选。当前脚本未经核验，不修改游戏配置。");
            prompts.ToolTip = promptHint.Text;
            AutomationProperties.SetHelpText(prompts, promptHint.Text);
        }

        private void ApplyRememberedPrompt()
        {
            int wanted = game.RememberedPrompt();
            if (wanted < 0) { ReadPromptStyle(); return; }
            try {
                game.SetPromptStyle(wanted); // rechecks the actual script immediately before writing
                game.ClearRememberedPrompt();
                Say(UiText.T("已应用预选，下次启动生效。"), false);
            } finally { ReadPromptStyle(); }
        }

        private ComboBox SmallCombo(string name, string[] items)
        {
            var control = new ComboBox { ItemsSource = items, SelectedIndex = 0 };
            AutomationProperties.SetName(control, name);
            control.SelectionChanged += delegate { if (launch != null) UpdateControls(); };
            return control;
        }

        private void Field(Panel parent, string caption, UIElement control)
        {
            var label = Text(caption, 13, "Text", true);
            label.Margin = new Thickness(0, 0, 0, 6);
            parent.Children.Add(label);
            parent.Children.Add(control);
            parent.Children.Add(new Border { Height = 12 });
        }

        private UIElement MainArea()
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(Row(false));
            grid.RowDefinitions.Add(Row(true));
            grid.RowDefinitions.Add(Row(false));

            var topBar = new Border
            {
                BorderBrush = Brush("Rule"),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(26, 12, 25, 12)
            };
            topBarPlate = topBar;
            topBar.Child = FusionHeader();
            Add(grid, topBar, 0);

            content.Margin = new Thickness(26, 19, 22, 12);
            Add(grid, FusionBody(), 1);

            var footerWrap = new Border
            {
                BorderBrush = Brush("Rule"),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(25, 10, 22, 11)
            };
            footerOuterPlate = footerWrap;
            var strip = new DockPanel { LastChildFill = true };
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(actions, Dock.Right);
            reread = Button("", ReadSettings, "SubtleBtn");
            reread.Content = UiText.T("重新读取");
            reread.Margin = new Thickness(10, 0, 8, 0);
            reread.ToolTip = UiText.T("重新读取配置 (F5)");
            AutomationProperties.SetName(reread, UiText.T("重新读取"));
            actions.Children.Add(reread);
            save = Button("", SaveConfiguration, "Primary");
            save.MinHeight = 30;
            save.Padding = new Thickness(11, 4, 10, 4);
            save.Content = UiText.T("保存设置");
            save.ToolTip = UiText.T("保存本次画面修改 (Ctrl+S)");
            AutomationProperties.SetName(save, UiText.T("保存设置"));
            actions.Children.Add(save);
            strip.Children.Add(actions);

            var messages = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            footerPlate = messages;
            changePreview = Button("", ShowChanges, "SubtleBtn");
            changePreview.HorizontalAlignment = HorizontalAlignment.Left;
            changePreview.Background = Brush("AccentWash");
            changePreview.BorderBrush = Brush("Accent");
            changePreview.Foreground = Brush("AccentInk");
            changePreview.ToolTip = UiText.T("预览保存前后的值");
            messages.Children.Add(changePreview);
            feedback = Text("", 12, "Muted");
            feedback.TextWrapping = TextWrapping.Wrap;
            feedback.Margin = new Thickness(0, 3, 0, 0);
            feedback.Visibility = Visibility.Collapsed;
            messages.Children.Add(feedback);
            strip.Children.Add(messages);
            footerWrap.Child = strip;
            Add(grid, footerWrap, 2);
            return grid;
        }

        private void SelectTab(int index)
        {
            bool changedPage = tab != index;
            if (tab == AppearanceTab && index != AppearanceTab) RevertAppearance();
            tab = index;
            int navigationPage = index == 1 ? 0 : index;
            foreach (var item in navigation)
            {
                bool active = item.Key == navigationPage;
                item.Value.Style = (Style)FindResource(active ? "ActiveRailNav" : "RailNav");
                AutomationProperties.SetItemStatus(item.Value, active ? UiText.T("当前页") : "");
            }
            MoveRailMarker(changedPage);
            if (pageHeading != null)
                pageHeading.Text = SectionLabels[navigationPage];
            launchSave.Visibility = sidebarLaunchTools.Visibility = index == HomeTab ? Visibility.Collapsed : Visibility.Visible;
            if (index != HomeTab && !sidebarLaunchHost.Children.Contains(launch))
            {
                Detach(launch);
                launch.MinWidth = 0;
                launch.Margin = new Thickness(0);
                sidebarLaunchHost.Children.Add(launch);
            }
            helpSlots.Clear();
            content.Children.Clear();
            unlock = null;
            installedRuntime = null;
            launcherReleaseDetails = null;
            launcherReleaseOpen = launcherReleaseRead = launcherReleaseRefresh = null;
            launcherReleaseInstall = launcherReleaseRestore = null;
            launcherReleaseProgress = null;
            homeRestoreUpdate = null;
            setupGuide = null;
            officialPicker = null;
            savePicker = null;
            directoryList = null;
            directoryInfo = null;
            directoryAssetPicker = null;
            directoryDownloadBtn = directoryInstallBtn = directoryCancelDownloadBtn = directoryOpenDownloadsBtn = directoryOpenPage = null;
            directoryProgress = null;
            directoryDownloadStatus = null;
            kpiFpsVal = kpiFpsSub = kpiP99Val = kpiP99Sub = kpiVramVal = kpiVramSub = kpiVramPct = kpiCacheVal = cacheStatus = null;
            kpiVramBar = null;
            clearCache = null;
            segSeriesX = segSeriesS = null;
            homeHeroSummary = homeSaveSummary = homeGraphicsSummary = homeRuntimeSummary = null;
            homeSessionSummary = null;
            homeSetupAction = null;
            automaticFrameProtection = null;
            frameProtectionText = null;
            dlss5Enabled = null;
            importDlss5 = null;
            dlss5Status = null;
            if (index == HomeTab) content.Children.Add(HomePane());
            else if (index == 0) content.Children.Add(PicturePane());
            else if (index == 1) content.Children.Add(AdvancedPane());
            else if (index == 2) content.Children.Add(LogPane());
            else if (index == VersionsTab) content.Children.Add(UpdatePane());
            else if (index == AppearanceTab) content.Children.Add(AppearancePane());
            else if (index == TrainerTab) content.Children.Add(TrainerPane());
            else content.Children.Add(SavePane());
            if (changedPage && IsLoaded) Reveal(content, .8, 135);
            string saveLabel = index == HomeTab ? UiText.T("保存配置") : UiText.T("保存设置");
            save.Content = saveLabel;
            AutomationProperties.SetName(save, saveLabel);
            save.ToolTip = UiText.T("保存画面和启动偏好 (Ctrl+S)");
            UpdateControls();
            if (index == VersionsTab && !updating && !checkingReleases &&
                (!checkedReleases || (changedPage && officialSnapshot != null && !DirectoryCurrent()))) CheckOfficialReleases();
        }

        private FrameworkElement GraphicsTabs(bool advanced)
        {
            var tabs = new StackPanel { Orientation = Orientation.Horizontal };
            var standard = Button(UiText.T("常用设置"), () => SelectTab(0), advanced ? "SegBtn" : "ActiveSegBtn");
            var expert = Button(EditorField.L("高级设置", "Advanced"), () => SelectTab(1), advanced ? "ActiveSegBtn" : "SegBtn");
            AutomationProperties.SetAutomationId(standard, "GraphicsStandard");
            AutomationProperties.SetAutomationId(expert, "GraphicsAdvanced");
            AutomationProperties.SetItemStatus(advanced ? expert : standard, UiText.T("当前页"));
            tabs.Children.Add(standard);
            tabs.Children.Add(expert);
            return new Border
            {
                Child = tabs, Padding = new Thickness(3), CornerRadius = new CornerRadius(8),
                Background = Brush("Input"), BorderBrush = Brush("Rule"), BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 13)
            };
        }

        private UIElement PicturePane()
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(Row(false));
            grid.RowDefinitions.Add(Row(true));
            var top = new StackPanel();
            var header = new WrapPanel();
            var tabs = GraphicsTabs(false);
            tabs.Margin = new Thickness(0, 0, 12, 9);
            header.Children.Add(tabs);
            var tools = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            AddTool(tools, UiText.T("画面预设"), () => SelectTab(HomeTab));
            AddTool(tools, EditorField.L("显示、HDR 和 F9 浮窗", "Display, HDR and F9 overlay"), () => ShowRuntimeTuning(false));
            AddTool(tools, UiText.T("撤销上次画面保存"), UndoGraphicsAction);
            header.Children.Add(tools);
            top.Children.Add(header);
            AddGraphicsSyncSummary(top);
            Add(grid, top, 0);

            var panel = new StackPanel();
            if (detectedScript == ScriptKind.Enhanced && !String.Equals(frameOverride, "default", StringComparison.OrdinalIgnoreCase))
            {
                unlock = Button(UiText.T("取消启动器帧率覆盖（") + frameOverride + "）", ClearOverride);
                unlock.HorizontalAlignment = HorizontalAlignment.Left;
                unlock.Margin = new Thickness(0, 0, 0, 12);
                panel.Children.Add(unlock);
            }
            AddGroup(panel, UiText.T("分辨率与帧率"),
                new[] { "resolution", "frame_rate", "scaling_mode", "sync_interval" });
            panel.Children.Add(FrameProtectionRow());
            AddGroup(panel, UiText.T("超分辨率与帧生成"),
                new[] { "upscaler", "upscaler_mode", "frame_generation", "frame_generator",
                    "upscaler_sharpening", "reflex" });
            panel.Children.Add(Dlss5Row());
            AddGroup(panel, UiText.T("色彩与细节"),
                new[] { "first_person", "texture_detail", "exposure", "gamma", "taa", "motion_blur", "motion_blur_scale", "motion_blur_limit" });
            Add(grid, Scroll(panel), 1);
            return grid;
        }

        private UIElement AdvancedPane()
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(Row(false));
            grid.RowDefinitions.Add(Row(true));
            var top = new StackPanel();
            top.Children.Add(GraphicsTabs(true));
            AddGraphicsSyncSummary(top);
            var head = new DockPanel { LastChildFill = true };
            optionCount = Text("", 12, "Muted", true);
            optionCount.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(optionCount, Dock.Right);
            head.Children.Add(optionCount);
            head.Children.Add(Text(UiText.T("搜索设置"), 15, "Text", true));
            top.Children.Add(head);
            var row = new Grid { Margin = new Thickness(0,8,0,7) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1,GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            filter = new TextBox { MinHeight = 36, Text = rememberedQuery, VerticalContentAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(filter, UiText.T("搜索设置名称、英文键或可选值"));
            filter.ToolTip = UiText.T("按 Ctrl+F 定位；按 Esc 清空");
            Add(row,filter,0,0);
            var clear = Button(UiText.T("清空"), delegate { filter.Clear(); filter.Focus(); });
            clear.Margin = new Thickness(5,0,8,0);
            Add(row,clear,0,1);
            searchScope = new ComboBox { ItemsSource = new[] { UiText.T("全部设置"), UiText.T("常用画面"), UiText.T("实验选项"), UiText.T("未保存") }, SelectedIndex = rememberedScope, MinWidth = 95 };
            AutomationProperties.SetName(searchScope,UiText.T("搜索范围"));
            Add(row,searchScope,0,2);
            top.Children.Add(row);
            var groupActions = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            toggleAdvancedGroups = Button(UiText.T("全部展开"), ToggleAdvancedGroups);
            toggleAdvancedGroups.Margin = new Thickness(0, 0, 8, 0);
            groupActions.Children.Add(toggleAdvancedGroups);
            resetAdvanced = Button(UiText.T("全部恢复默认"), ResetGraphics);
            groupActions.Children.Add(resetAdvanced);
            top.Children.Add(groupActions);
            Add(grid, Card(top, new Thickness(13,10,13,10), new Thickness(0,0,0,9)), 0);
            advancedOptions = new StackPanel();
            Add(grid, Scroll(advancedOptions), 1);
            filter.TextChanged += delegate { rememberedQuery = filter.Text; FillAdvanced(); };
            searchScope.SelectionChanged += delegate { rememberedScope = searchScope.SelectedIndex; FillAdvanced(); };
            FillAdvanced();
            return grid;
        }

        private void FillAdvanced()
        {
            if (tab != 1 || advancedOptions == null || searchScope == null) return;
            var terms = filter.Text.Trim().Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            int scope = searchScope.SelectedIndex;
            var list = options.Where(o =>
                (scope == 0 || (scope == 1 && o.Section != "untested") || (scope == 2 && o.Section == "untested") || (scope == 3 && pending.ContainsKey(o.Key))) &&
                terms.All(t => Contains(o.Key,t) || Contains(o.Name,t) || Contains(o.Description,t) ||
                    o.Values.Any(v => Contains(v,t) || Contains(Display(v),t)))).ToList();
            helpSlots.Clear();
            advancedOptions.Children.Clear();
            optionCount.Text = list.Count.ToString(CultureInfo.InvariantCulture) + UiText.T(" 项");
            if (list.Count == 0)
            {
                var blank = new StackPanel();
                blank.Children.Add(Text(scope == 3 && terms.Length == 0 ? UiText.T("没有未保存的修改") : UiText.T("没有匹配的设置"), 15, "Text", true));
                var guide = Text(scope == 3 && terms.Length == 0 ? UiText.T("选项改动后会列在这里，保存后列表会清空。") : UiText.T("可改用更短的关键词，或将范围设为全部设置。"), 13, "Muted");
                guide.TextWrapping = TextWrapping.Wrap;
                guide.Margin = new Thickness(0,5,0,0);
                blank.Children.Add(guide);
                advancedOptions.Children.Add(Card(blank, new Thickness(15),new Thickness(0,0,6,0)));
                UpdateGroupToggle();
                return;
            }
            if (expandedGroups.Count == 0 && list.Count > 0)
                expandedGroups.Add(GraphicsCategory(list[0]));
            foreach (var group in list.GroupBy(GraphicsCategory))
            {
                string category = group.Key;
                int changedInGroup = group.Count(o => pending.ContainsKey(o.Key));
                var headerDock = new DockPanel { LastChildFill = true, MinHeight = 27 };
                if (changedInGroup > 0)
                {
                    TextBlock modText;
                    var modPill = PillBadge(changedInGroup.ToString(CultureInfo.InvariantCulture) + " " + EditorField.L("项已修改", "modified"), "AccentInk", "AccentWash", "Accent", out modText);
                    DockPanel.SetDock(modPill, Dock.Right);
                    headerDock.Children.Add(modPill);
                }
                var leftHead = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                leftHead.Children.Add(Text(category, 13.5, "Text", true));
                var countTag = KbdBadge(group.Count().ToString(CultureInfo.InvariantCulture));
                countTag.Margin = new Thickness(8, 0, 0, 0);
                leftHead.Children.Add(countTag);
                headerDock.Children.Add(leftHead);
                var section = new Expander { Header = headerDock, Content = OptionGrid(group), Padding = new Thickness(0, 8, 0, 0), HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    IsExpanded = terms.Length > 0 || scope == 3 || expandedGroups.Contains(category) };
                if (terms.Length == 0 && scope != 3)
                {
                    section.Expanded += delegate { expandedGroups.Add(category); };
                    section.Collapsed += delegate { expandedGroups.Remove(category); };
                }
                section.Expanded += delegate { UpdateGroupToggle(); };
                section.Collapsed += delegate { UpdateGroupToggle(); };
                advancedOptions.Children.Add(Card(section, new Thickness(16, 12, 16, 12), new Thickness(0, 0, 4, 11)));
            }
            UpdateGroupToggle();
        }

        private IEnumerable<Expander> AdvancedGroups()
        {
            return advancedOptions.Children.OfType<Border>().Select(card => card.Child).OfType<Expander>();
        }

        private void UpdateGroupToggle()
        {
            if (tab != 1 || toggleAdvancedGroups == null || advancedOptions == null) return;
            var groups = AdvancedGroups().ToArray();
            toggleAdvancedGroups.IsEnabled = groups.Length != 0;
            toggleAdvancedGroups.Content = UiText.T(groups.All(group => group.IsExpanded) ? "全部收起" : "全部展开");
        }

        private void ToggleAdvancedGroups()
        {
            var groups = AdvancedGroups().ToArray();
            bool open = groups.Any(group => !group.IsExpanded);
            foreach (var group in groups) group.IsExpanded = open;
        }

        private static bool Contains(string value, string query)
        {
            return value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void AddGroup(StackPanel parent, string name, string[] keys)
        {
            var group = new StackPanel();
            var caption = Text(name, 15, "AccentInk", true);
            caption.Margin = new Thickness(0, 0, 0, 10);
            group.Children.Add(caption);
            group.Children.Add(OptionGrid(keys.Select(key => options.First(o => o.Key == key))));
            parent.Children.Add(Card(group, new Thickness(19, 17, 19, 3), new Thickness(0, 0, 4, 14)));
        }

        private Grid OptionGrid(IEnumerable<GraphicsOption> optionsToShow)
        {
            var grid = new Grid();
            var controls = optionsToShow.Select(OptionField).ToArray();
            foreach (var item in controls) grid.Children.Add(item);
            int last = 0;
            double twoColumnWidth = tab == 1 ? 720 : 620;
            Action<double> place = delegate(double width) {
                int cols = width < twoColumnWidth ? 1 : 2;
                if (last == cols) return;
                last = cols;
                grid.ColumnDefinitions.Clear();
                grid.RowDefinitions.Clear();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1,GridUnitType.Star) });
                if (cols == 2)
                {
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1,GridUnitType.Star) });
                }
                for (int i=0; i<controls.Length; i++)
                {
                    if (i % cols == 0) grid.RowDefinitions.Add(Row(false));
                    Grid.SetColumn(controls[i], (i % cols) * 2);
                    Grid.SetRow(controls[i], i / cols);
                }
            };
            place(content.ActualWidth);
            grid.SizeChanged += delegate(object sender, SizeChangedEventArgs e) { place(e.NewSize.Width); };
            return grid;
        }

        private UIElement OptionField(GraphicsOption option)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
            var head = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            var label = Text(option.Name, 12.5, "Text", true);
            label.TextWrapping = TextWrapping.Wrap;
            head.Children.Add(label);
            if (tab == 1)
            {
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
                var keyText = Text(option.Key, 10.5, "Muted");
                keyText.FontFamily = MonoFont;
                keyText.TextTrimming = TextTrimming.CharacterEllipsis;
                keyText.TextAlignment = TextAlignment.Right;
                keyText.VerticalAlignment = VerticalAlignment.Center;
                keyText.Margin = new Thickness(8, 0, 0, 0);
                keyText.ToolTip = option.Key;
                Add(head, keyText, 0, 1);
            }
            panel.Children.Add(head);
            var combo = new ComboBox();
            AutomationProperties.SetName(combo, option.Name);
            AutomationProperties.SetHelpText(combo, option.Description);
            var explanation = Text(option.Description + (option.Effect == "restart" ? UiText.T(" 下次启动时生效。") : ""), 12.5, "Text");
            explanation.TextWrapping = TextWrapping.Wrap;
            explanation.MaxWidth = 350;
            combo.ToolTip = explanation;
            string value;
            bool dirty = pending.TryGetValue(option.Key, out value);
            if (!dirty) value = baseline.Get(option.Key);
            if (dirty) { combo.BorderBrush = Brush("Accent"); combo.Background = Brush("AccentWash"); }
            foreach (string candidate in option.Values)
                combo.Items.Add(new ComboBoxItem { Content = option.Key == "upscaler_mode" ? GraphicsHelp.ModeLabel(candidate,Display(candidate)) : Display(candidate), Tag = candidate });
            combo.SelectedItem = combo.Items.Cast<ComboBoxItem>().FirstOrDefault(item =>
                String.Equals((string)item.Tag, value, StringComparison.OrdinalIgnoreCase));
            if (combo.SelectedItem == null)
            {
                var item = new ComboBoxItem { Content = value + UiText.T("（配置文件值）"), Tag = value };
                combo.Items.Add(item);
                combo.SelectedItem = item;
            }
            combo.SelectionChanged += delegate
            {
                var selected = combo.SelectedItem as ComboBoxItem;
                if (selected == null) return;
                var next = (string)selected.Tag;
                bool changed = !String.Equals(next, baseline.Get(option.Key), StringComparison.OrdinalIgnoreCase);
                if (!changed)
                    pending.Remove(option.Key);
                else if (option.Accepts(next))
                    pending[option.Key] = next;
                combo.BorderBrush = Brush(changed ? "Accent" : "ControlBorder");
                combo.Background = Brush(changed ? "AccentWash" : "Input");
                Say("", false);
                UpdateControls();
                RefreshGraphicsHelp();
                if (tab == 1 && rememberedScope == 3 && !pending.ContainsKey(option.Key)) FillAdvanced();
            };
            panel.Children.Add(combo);
            WireGraphicsHelp(option.Key,panel,combo,explanation);
            return panel;
        }

        private static string Display(string raw)
        {
            switch (raw)
            {
                case "default": return UiText.T("默认");
                case "native": return UiText.T("原生（抗锯齿）");
                case "ultra quality": return UiText.T("超高质量");
                case "dittosr": return "DittoSR";
                case "mvfg": return "MVFG";
                case "ditto": return "Ditto";
                case "3440x1440": return "3440 × 1440";
                case "5120x1440": return "5120 × 1440";
                case "on": return UiText.T("开启");
                case "off": return UiText.T("关闭");
                case "quality": return UiText.T("质量");
                case "balanced": return UiText.T("平衡");
                case "performance": return UiText.T("性能");
                case "ultra performance": return UiText.T("超级性能");
                case "low": return UiText.T("低");
                case "medium": return UiText.T("中");
                case "high": return UiText.T("高");
                case "ultra": return UiText.T("极高");
                case "boost": return UiText.T("增强");
                case "dlss": return "NVIDIA DLSS";
                case "fsr": return "AMD FSR";
                case "full": return UiText.T("完整");
                case "1 level down": return UiText.T("降低一级");
                case "2 levels down": return UiText.T("降低两级");
                case "1920x1080": return "1920 × 1080";
                case "2560x1440": return "2560 × 1440";
                case "3840x2160": return "3840 × 2160";
                case "1664x936": return "1664 × 936";
                case "1280x720": return "1280 × 720";
                default: return raw;
            }
        }

        private static ScrollViewer Scroll(UIElement body)
        {
            return new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
        }

        private UIElement LogPane()
        {
            var outer = new Grid();
            outer.RowDefinitions.Add(Row(false));
            outer.RowDefinitions.Add(Row(true));

            var kpis = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Margin = new Thickness(0, 0, -8, 2) };
            kpis.SizeChanged += delegate
            {
                int cols = kpis.ActualWidth < 620 ? 2 : 4;
                if (kpis.Columns != cols) kpis.Columns = cols;
            };
            ProgressBar dummyBar1, dummyBar2, dummyBar3;
            TextBlock dummyRight1, dummyRight2, dummyRight3;
            kpis.Children.Add(KpiTile(EditorField.L("原生帧率", "Native FPS"), out kpiFpsVal, out kpiFpsSub, out dummyBar1, out dummyRight1, null));
            kpis.Children.Add(KpiTile(EditorField.L("最差 P99 帧时间", "Worst P99"), out kpiP99Val, out kpiP99Sub, out dummyBar2, out dummyRight2, null));
            kpis.Children.Add(KpiTile(EditorField.L("显存与 GPU", "VRAM & GPU"), out kpiVramVal, out kpiVramSub, out kpiVramBar, out kpiVramPct, null));
            clearCache = Button(EditorField.L("清理", "Clear"), ClearCacheAction, "SubtleBtn");
            clearCache.MinHeight = 22;
            clearCache.Padding = new Thickness(7, 1, 7, 1);
            clearCache.FontSize = 11;
            clearCache.ToolTip = UiText.T("一键清理缓存");
            kpis.Children.Add(KpiTile(UiText.T("着色器缓存"), out kpiCacheVal, out cacheStatus, out dummyBar3, out dummyRight3, clearCache));
            cacheStatus.Text = "cache\\";
            Add(outer, kpis, 0);

            var grid = new Grid();
            grid.RowDefinitions.Add(Row(false));
            grid.RowDefinitions.Add(Row(false));
            grid.RowDefinitions.Add(Row(true));

            var tools = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            var diagBtn = Button(UiText.T("设置生效诊断"), ShowSettingsDiagnosis, "Primary");
            diagBtn.MinHeight = 28;
            diagBtn.Padding = new Thickness(10, 4, 10, 4);
            diagBtn.FontSize = 12;
            diagBtn.Margin = new Thickness(0, 0, 7, 6);
            tools.Children.Add(diagBtn);
            AddLogSupport(tools);
            AddTool(tools, UiText.T("检测闪退"), DetectCrash);
            var locations = new WrapPanel();
            AddTool(locations, UiText.T("崩溃记录"), delegate { Open(game.CrashPath, false); });
            AddTool(locations, UiText.T("完整日志"), delegate { Open(game.LogPath, false); });
            AddTool(locations, UiText.T("检查 NVIDIA 配置"), ReadDriver);
            AddTool(locations, UiText.T("存档目录"), delegate { Open(game.SavePath, true); });
            AddTool(locations, UiText.T("缓存目录"), delegate { Open(game.CachePath, true); });
            AddTool(locations, UiText.T("游戏目录"), delegate { Open(gameDirectory, true); });
            var files = Disclosure(EditorField.L("日志文件与目录", "Log files and folders"), locations);
            files.Margin = new Thickness(0, 0, 0, 8);
            logWarnings = new CheckBox { Content = UiText.T("仅看警告和错误"), IsChecked = onlyWarnings, Margin = new Thickness(4, 4, 8, 5), VerticalAlignment = VerticalAlignment.Center };
            logWarnings.Checked += delegate
            {
                onlyWarnings = true;
                lastLog = null;
                log.Text = UiText.T("正在筛选警告和错误…");
                RefreshLog();
            };
            logWarnings.Unchecked += delegate { onlyWarnings = false; lastLog = null; RefreshLog(); };
            tools.Children.Add(logWarnings);
            Add(grid, tools, 0);

            var summary = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
            frameReadout = Text("", 12, "AccentInk", true);
            frameReadout.TextWrapping = TextWrapping.Wrap;
            frameReadout.Margin = new Thickness(0, 0, 0, 2);
            AutomationProperties.SetName(frameReadout, UiText.T("帧时间读数"));
            summary.Children.Add(frameReadout);
            liveTelemetryText = HomeText("", 11.5, "AccentInk");
            liveTelemetryText.Visibility = Visibility.Collapsed;
            summary.Children.Add(liveTelemetryText);
            sessionPerformanceText = HomeText("", 11.5, "Muted");
            summary.Children.Add(sessionPerformanceText);
            crashHint = HomeText("", 12, "Error", true);
            crashHint.Visibility = Visibility.Collapsed;
            crashHint.Margin = new Thickness(0, 4, 0, 2);
            summary.Children.Add(crashHint);
            summary.Children.Add(files);
            Add(grid, summary, 1);

            log = new TextBox
            {
                IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Background = Brush("Canvas"),
                BorderBrush = Brush("Rule"),
                FontFamily = MonoFont, FontSize = 11.5
            };
            AutomationProperties.SetName(log, UiText.T("Larp 运行日志"));
            Add(grid, log, 2);

            Add(outer, Card(grid, new Thickness(13, 11, 13, 12), new Thickness(0)), 1);
            lastLog = null;
            RefreshLog();
            MeasureCache();
            UpdateSessionPerformance();
            return outer;
        }

        private void AddTool(WrapPanel tools, string title, Action action)
        {
            var button = Button(title, action, "SubtleBtn");
            button.Margin = new Thickness(0, 0, 6, 6);
            tools.Children.Add(button);
        }

        private UIElement UpdatePane()
        {
            var panel = new StackPanel();
            var current = new StackPanel();
            current.Children.Add(Text(EditorField.L("已安装的 Larp 运行库", "Installed Larp runtime"), 14, "Text", true));
            installedRuntime = Text("", 24, "Text", true);
            installedRuntime.Margin = new Thickness(0, 4, 0, 0);
            installedRuntime.TextWrapping = TextWrapping.Wrap;
            current.Children.Add(installedRuntime);
            runtimeDetails = Text("", 12, "Muted");
            runtimeDetails.Margin = new Thickness(0, 5, 0, 3);
            runtimeDetails.TextWrapping = TextWrapping.Wrap;
            current.Children.Add(runtimeDetails);
            // Language belongs to the launch runtime; it is no longer a sidebar setting.
            var previousHost = runtime.Parent as Panel;
            if (previousHost != null) previousHost.Children.Remove(runtime);
            runtime.HorizontalAlignment = HorizontalAlignment.Left;
            runtime.MinWidth = 142;
            var languageGroup = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            Field(languageGroup, UiText.T("运行库启动语言"), runtime);
            if (detectedScript == ScriptKind.Enhanced) current.Children.Add(languageGroup);
            rollbackNotice = Text("", 12, "Muted");
            rollbackNotice.Margin = new Thickness(0, 12, 0, 0);
            rollbackNotice.TextWrapping = TextWrapping.Wrap;
            current.Children.Add(rollbackNotice);
            restoreUpdate = Button(EditorField.L("回退上一版", "Roll back runtime"), RestoreUpdate, "SubtleBtn");
            restoreUpdate.HorizontalAlignment = HorizontalAlignment.Left;
            restoreUpdate.Margin = new Thickness(0, 7, 0, 0);
            current.Children.Add(restoreUpdate);
            var launcherTools = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            AddTool(launcherTools, EditorField.L("高版本兼容模式", "Newer-runtime compatibility"), ToggleRuntimeCompatibility);
            current.Children.Add(launcherTools);
            panel.Children.Add(Card(current, new Thickness(16), new Thickness(0, 0, 7, 12)));
            panel.Children.Add(DirectoryPane());
            panel.Children.Add(OfficialPane());
            panel.Children.Add(LauncherReleasePane());

            var source = new StackPanel();
            source.Children.Add(Text(EditorField.L("导入本地运行库更新", "Import a local runtime update"), 17, "Text", true));
            var hint = Text(UiText.T("拖入 Larp 更新 ZIP，或直接选择 larp.exe。ZIP 内的配套文件会随版本同步。"), 13, "Muted");
            hint.Margin = new Thickness(0, 8, 0, 12);
            hint.TextWrapping = TextWrapping.Wrap;
            source.Children.Add(hint);
            importUpdate = Button(UiText.T("选择更新文件"), PickUpdate);
            importUpdate.HorizontalAlignment = HorizontalAlignment.Left;
            source.Children.Add(importUpdate);
            updateDetails = Text("", 13, "Text");
            updateDetails.Margin = new Thickness(0, 13, 0, 0);
            updateDetails.TextWrapping = TextWrapping.Wrap;
            source.Children.Add(updateDetails);
            applyUpdate = Button(UiText.T("安装更新"), InstallUpdate, "Primary");
            applyUpdate.HorizontalAlignment = HorizontalAlignment.Left;
            applyUpdate.Margin = new Thickness(0, 11, 0, 0);
            source.Children.Add(applyUpdate);
            panel.Children.Add(Card(source, new Thickness(19), new Thickness(0, 0, 4, 14)));
            return Scroll(panel);
        }

        private void ReadInstalledRuntime()
        {
            RuntimeUpdate.RecoverPending(game);
            var file = game.RuntimePath(false);
            installedFingerprint = RuntimeUpdate.Fingerprint(file);
            detectedScript=game.DetectScript(installedFingerprint);
            var identity=detectedScript==ScriptKind.OfficialFull?game.VerifiedOfficialIdentity(installedFingerprint):null;
            verifiedRuntimeTag=identity==null?StableWindows.Verified(installedFingerprint):identity.Tag;
            completeRuntimeBase=StableWindows.HasSharedRuntime(game);
            string importedLabel = RuntimeUpdate.ImportedVersion(game, installedFingerprint);
            installedFromPackage = importedLabel != null || verifiedRuntimeTag!=null;
            installedLabel = verifiedRuntimeTag ?? RuntimeUpdate.KnownVersion(installedFingerprint) ?? importedLabel;
            builtInLanguage = !StableWindows.Stock(detectedScript) && (StableWindows.Eq(verifiedRuntimeTag,StableWindows.Current) || RuntimeUpdate.HasBuiltInChinese(file));
            ShowScriptControls();
            ReadRollback();
        }

        private void UpdateVersionControls()
        {
            bool ready = rollbackFingerprint != null && !busy && !BlocksWindowClose;
            if (homeRestoreUpdate != null)
            {
                homeRestoreUpdate.Visibility = rollbackFingerprint == null ? Visibility.Collapsed : Visibility.Visible;
                homeRestoreUpdate.Content = RollbackButtonLabel();
                homeRestoreUpdate.IsEnabled = ready;
            }
            if (installedRuntime == null) return;
            RefreshOfficialControls();
            installedRuntime.Text = installedLabel ?? (installedFingerprint == null ? UiText.T("尚未安装 larp.exe") :
                EditorField.L("未核验的 Larp 版本", "Unverified Larp build"));
            runtimeDetails.Text = (verifiedRuntimeTag != null ? EditorField.L("Windows NVIDIA 官方运行库", "Official Windows NVIDIA runtime") :
                installedFingerprint == null ? "" : EditorField.L("版本指纹未核验", "Runtime fingerprint unverified")) +
                (installedFingerprint == null ? "" : "\n") + StableWindows.Describe(detectedScript);
            runtimeDetails.ToolTip = installedFingerprint == null ? null : "SHA-256 " + installedFingerprint;
            rollbackNotice.Text = rollbackError ?? (rollbackFingerprint == null
                ? EditorField.L("成功更新后会自动保留更新前的运行库。", "Successful updates keep the previous runtime for rollback.")
                : EditorField.L("备份已就绪，可离线切换。", "Backup ready for offline rollback."));
            rollbackNotice.Foreground = Brush(rollbackError == null ? "Muted" : "Error");
            restoreUpdate.Visibility = rollbackFingerprint == null ? Visibility.Collapsed : Visibility.Visible;
            restoreUpdate.Content = RollbackButtonLabel();
            restoreUpdate.IsEnabled = ready;
            importUpdate.IsEnabled = !updating;
            updateDetails.Visibility = (updating && officialDownload == null && directoryDownloadCts == null) || availableUpdate != null ?
                Visibility.Visible : Visibility.Collapsed;
            applyUpdate.Visibility = availableUpdate == null ? Visibility.Collapsed : Visibility.Visible;
            applyUpdate.IsEnabled = availableUpdate != null && !updating && !busy &&
                (availableUpdate.HasAssets || !String.Equals(availableUpdate.SHA256, installedFingerprint, StringComparison.OrdinalIgnoreCase));
            if (availableUpdate == null)
                updateDetails.Text = updating ? UiText.T("正在检测运行程序…") : "";
            else
            {
                bool sameVersion = String.Equals(availableUpdate.SHA256, installedFingerprint, StringComparison.OrdinalIgnoreCase);
                string result = availableUpdate.VerifiedFull
                    ? availableUpdate.Version + EditorField.L(" · 官方完整包 SHA-256 已校验", " · Official full-package SHA-256 verified")
                    : sameVersion ? UiText.T("运行程序与已安装文件相同") : StableWindows.Verified(availableUpdate.SHA256)!=null ? (availableUpdate.Version+UiText.T(" · 官方运行程序指纹一致")) : (availableUpdate.Version==null?UiText.T("版本未核验"):availableUpdate.Version+UiText.T(" · 导入包标签，未核验"));
                applyUpdate.Content = sameVersion ? UiText.T("同步配套文件") : UiText.T("安装更新");
                updateDetails.Text = availableUpdate.SourceName + "\n" + result + "  ·  Windows x64" +
                    (availableUpdate.HasChinese ? UiText.T("  ·  内置简体中文") : "") +
                    (availableUpdate.HasAssets ? UiText.T("\n随包同步 ") + availableUpdate.AssetsDescription : UiText.T("\n仅安装运行程序")) +
                    "\nSHA-256 " + availableUpdate.SHA256;
            }
        }

        private void PickUpdate()
        {
            var dialog = new OpenFileDialog
            {
                Title = UiText.T("选择 Larp 更新文件"), Filter = UiText.T("Larp 更新文件 (*.zip;*.exe)|*.zip;*.exe"), CheckFileExists = true
            };
            if (dialog.ShowDialog(this) == true) InspectUpdate(dialog.FileName);
        }

        private static string[] DroppedFiles(DragEventArgs args)
        {
            return args.Data.GetData(DataFormats.FileDrop) as string[] ?? new string[0];
        }

        private bool SaveDrop(string[] files)
        {
            return files.Length > 0 && (tab == SavesTab || files.Any(Directory.Exists)) && files.All(SaveLibrary.Accepts);
        }

        private void DragUpdate(object sender, DragEventArgs args)
        {
            if (!args.Data.GetDataPresent(DataFormats.FileDrop)) return;
            var files = DroppedFiles(args);
            bool modDrop = tab == TrainerTab && files.Length > 0 && files.All(GameFiles.ModExtension);
            bool allowed = modDrop ? GraphicsActionsReady : SaveDrop(files) ? !saveBusy :
                !updating && files.Length == 1 && RuntimeUpdate.Accepts(files[0]);
            args.Effects = allowed ? DragDropEffects.Copy : DragDropEffects.None;
            args.Handled = true;
        }

        private void DropUpdate(object sender, DragEventArgs args)
        {
            if (!args.Data.GetDataPresent(DataFormats.FileDrop)) return;
            args.Handled = true;
            var files = DroppedFiles(args);
            if (tab == TrainerTab && files.Length > 0 && files.All(GameFiles.ModExtension))
            {
                Try(() => ImportModFiles(files));
                return;
            }
            if (SaveDrop(files))
            {
                if (!saveBusy) ImportSaves(files);
                return;
            }
            if (!updating && files.Length == 1 && RuntimeUpdate.Accepts(files[0])) InspectUpdate(files[0]);
        }

        private async void InspectUpdate(string path)
        {
            if (updating) return;
            updating = true;
            runtimePhase = EditorField.L("读取并核验所选运行库更新包", "Reading and verifying the selected runtime package");
            availableUpdate = null;
            SelectTab(VersionsTab);
            Say("", false);
            try
            {
                var snapshot = DirectoryCurrent() ? officialSnapshot : null;
                availableUpdate = await Task.Run(() => RuntimeUpdate.Read(path, null, name =>
                {
                    var item = snapshot == null ? null : snapshot.Rows.SelectMany(row => row.Downloads)
                        .FirstOrDefault(asset => asset.VerifiedPackage != null && String.Equals(asset.Name, name, StringComparison.OrdinalIgnoreCase));
                    return item == null ? ReleaseCatalog.FetchFullForFile(name) : item.VerifiedPackage;
                }));
                ReadInstalledRuntime();
                if (busy) Say(UiText.T("更新包已识别。退出游戏后即可安装。"), false);
            }
            catch (Exception e) { Say(UiText.T("无法导入更新。") + e.Message, true); }
            finally { updating = false; runtimePhase = null; UpdateControls(); }
        }

        private void ReadRollback()
        {
            rollbackFingerprint = rollbackLabel = rollbackError = null;
            try
            {
                string fingerprint = RuntimeUpdate.RollbackFingerprint(game);
                if (fingerprint != null)
                {
                    rollbackLabel = RuntimeUpdate.KnownVersion(fingerprint) ?? RuntimeUpdate.ImportedVersion(game, fingerprint)
                        ?? "SHA-256 " + fingerprint.Substring(0, 12);
                    rollbackFingerprint = fingerprint;
                }
            }
            catch (IOException e) { rollbackError = e.Message; }
            catch (UnauthorizedAccessException e) { rollbackError = e.Message; }
        }

        private string RollbackButtonLabel()
        {
            if (rollbackFingerprint == null) return EditorField.L("回退上一版", "Roll back runtime");
            if (StableWindows.Eq(rollbackFingerprint, installedFingerprint))
                return EditorField.L("恢复上一套配套文件", "Restore previous runtime files");
            return EditorField.L("回退到 ", "Roll back to ") + rollbackLabel;
        }

        private string RuntimeUpdatedStatus()
        {
            string status = EditorField.L("已安装 ", "Installed ") + (installedLabel ?? EditorField.L("Larp 运行库", "Larp runtime"));
            if (rollbackFingerprint == null) return status;
            return StableWindows.Eq(rollbackFingerprint, installedFingerprint)
                ? status + EditorField.L("。可在首页恢复上一套配套文件。", ". Restore the previous runtime files from Home.")
                : status + EditorField.L("。可在首页回退到 ", ". Roll back from Home to ") + rollbackLabel;
        }

        private async void InstallUpdate()
        {
            if (updating || availableUpdate == null) return;
            var update = availableUpdate;
            var expected = installedFingerprint;
            await ChangeRuntime(() => update.Install(game, expected), RuntimeUpdatedStatus,
                EditorField.L("校验更新包、保留备份并安装运行库", "Verifying package, keeping a backup and installing runtime"));
        }

        private async void RestoreUpdate()
        {
            if (BlocksWindowClose || rollbackFingerprint == null) return;
            try { RequireIdle(); }
            catch (IOException e) { Say(e.Message, true); return; }
            string expectedRuntime = installedFingerprint;
            string expectedBackup = rollbackFingerprint;
            string target = rollbackLabel;
            string question = RollbackButtonLabel() + EditorField.L("？\n将应用备份的运行库和配套文件。",
                "?\nThis applies the backed-up runtime and its companion files.");
            if (MessageBox.Show(this, question, Title, MessageBoxButton.YesNo,
                MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            await ChangeRuntime(() => RuntimeUpdate.Restore(game, expectedRuntime, expectedBackup),
                () => EditorField.L("已切换到 ", "Switched to ") + target,
                EditorField.L("核验备份并切换运行库", "Verifying backup and switching runtime"));
        }

        private async Task ChangeRuntime(Func<bool> change, Func<string> status, string phase)
        {
            try
            {
                RequireIdle();
                updating = true;
                runtimePhase = phase;
                UpdateControls();
                var changed = await Task.Run(() => { game.BackupCacheIfEnabled(); return change(); });
                ReadInstalledRuntime();
                if (changed && detectedScript==ScriptKind.Enhanced && installedFromPackage && !builtInLanguage && !File.Exists(game.RuntimePath(true))) runtime.SelectedIndex = 1;
                availableUpdate = null;
                Say(changed ? status() : UiText.T("这份文件已经安装。"), false);
            }
            catch (Exception e) { Say(e.Message, true); }
            finally { updating = false; runtimePhase = null; UpdateControls(); }
        }

        private static void Open(string path, bool directory)
        {
            if (directory ? !Directory.Exists(path) : !File.Exists(path))
                throw new IOException(directory ? UiText.T("这个目录还未生成。") : UiText.T("运行游戏后才会生成日志。"));
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        private void RefreshLog()
        {
            string text = game.LogTail();
            UpdateLiveTelemetry(text);
            RefreshFrameReadout(text);
            if (onlyWarnings) RefreshWarnings();
            if (text == lastLog) return;
            lastLog = text;
            if (!onlyWarnings)
                log.Text = text.Length == 0 ? UiText.T("启动游戏后，运行日志会出现在这里。") : text;
            DateTimeOffset time;
            string hint = SupportReport.CrashHint(text);
            if (hint.Length == 0 && !busy) hint = SupportReport.CrashHint(game.LatestCrash(out time));
            crashHint.Text = hint;
            crashHint.Visibility = hint.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            log.ScrollToEnd();
        }

        private void RefreshFrameReadout(string text)
        {
            var samples = FrameRate.Matches(text);
            if (samples.Count != 0)
            {
                var latest = samples[samples.Count - 1];
                if (busy && latest.Groups[3].Value != "0")
                {
                    frameReadout.Text = UiText.T("正在准备管线，游戏场景就绪后显示帧时间。");
                    return;
                }
                int draws;
                var intervals = FrameIntervals.Matches(text.Substring(0, latest.Index));
                if (Int32.TryParse(latest.Groups[2].Value, out draws) && draws > 8 && intervals.Count != 0)
                {
                    var frame = intervals[intervals.Count - 1];
                    if (latest.Index - (frame.Index + frame.Length) < 700)
                    {
                        frameReadout.Text = (busy ? UiText.T("当前") : UiText.T("上次")) + UiText.T("原生帧率 ") + latest.Groups[1].Value +
                            UiText.T(" FPS   帧间隔 ") + frame.Groups[1].Value + " ms   P99 " + frame.Groups[2].Value + " ms";
                        if (kpiFpsVal != null && (currentPerformance == null || currentPerformance.Windows == 0))
                        {
                            kpiFpsVal.Text = latest.Groups[1].Value + " FPS";
                            kpiFpsSub.Text = EditorField.L("中位 ", "Med ") + frame.Groups[1].Value + " ms";
                        }
                        return;
                    }
                }
            }
            frameReadout.Text = busy ? UiText.T("进入游戏场景后显示原生帧率和帧时间。") : UiText.T("从启动器启动游戏后采集帧时间。");
        }

        private void DetectCrash()
        {
            DateTimeOffset time;
            var reason = game.LatestCrash(out time);
            if (reason == null)
                Say(UiText.T("Larp 暂无崩溃记录。"), false);
            else
                Say(time.LocalDateTime.ToString("MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + reason + "  " + SupportReport.CrashHint(reason), true);
        }

        private async void ReadDriver()
        {
            if (queryingDriver) return;
            queryingDriver = true;
            Say(UiText.T("正在读取 NVIDIA 配置…"), false);
            try
            {
                if(detectedScript==ScriptKind.Unverified || detectedScript==ScriptKind.Missing)throw new IOException(UiText.T("启动脚本未核验，不会调用运行库进行诊断。"));
                var runtimePath = game.RuntimePath(detectedScript==ScriptKind.Enhanced && WantsChinese && !builtInLanguage);
                if (!File.Exists(runtimePath)) runtimePath = game.RuntimePath(false);
                var result = await Task.Run(delegate
                {
                    using (var proc = Process.Start(new ProcessStartInfo(runtimePath,
                        detectedScript==ScriptKind.Enhanced ? "nv-profile --exe game_scarlett_master.exe --exe larp-zhCN.exe" : "nv-profile")
                    {
                        UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                        WorkingDirectory = game.Root
                    }))
                    {
                        var reading = proc.StandardOutput.ReadToEndAsync();
                        if (!proc.WaitForExit(6000)) throw new IOException(UiText.T("显卡驱动未及时响应。"));
                        if (proc.ExitCode != 0) throw new IOException(UiText.T("无法读取 NVIDIA 配置。请检查显卡驱动。"));
                        return reading.GetAwaiter().GetResult();
                    }
                });
                MessageBox.Show(this, result.Trim(), UiText.T("NVIDIA 驱动配置"), MessageBoxButton.OK, MessageBoxImage.Information);
                Say(UiText.T("已读取 NVIDIA 驱动配置。"), false);
            }
            catch (Exception e) { Say(e.Message, true); }
            finally { queryingDriver = false; }
        }

        private void PickGame()
        {
            var dialog = new OpenFileDialog
            {
                Title = UiText.T("选择 GTA VI 游戏程序"), Filter = UiText.T("GTA VI 游戏程序|game_scarlett_master.exe"),
                FileName = "game_scarlett_master.exe", CheckFileExists = true,
                InitialDirectory = Directory.Exists(gameDirectory) ? gameDirectory : game.Root
            };
            if (dialog.ShowDialog(this) != true) return;
            gameDirectory = game.SetGameDirectory(Path.GetDirectoryName(dialog.FileName));
            lastSetupCheck = null;
            launchFailure = null;
            launchRemedy = LaunchRemedy.None;
            UpdateControls();
            Say(UiText.T("游戏目录已保存。"), false);
        }

        private void ReadSettings()
        {
            if ((pending.Count != 0 || HomeSessionDirty()) && MessageBox.Show(this, UiText.T("放弃未保存的设置并重新读取？"),
                Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            pending.Clear();
            graphicsConflicts.Clear();
            homeDraft = null;
            homeTier = -1;
            sessionPersonalPreset = null;
            ClearHomeFrameDraft();
            ReadHomeChoice();
            baseline = game.ReadGraphics();
            frameOverride = game.FrameOverride();
            gameDirectory = game.GameDirectory();
            ReadInstalledRuntime();
            ReadPromptStyle();
            profiles = game.Saves.List();
            SelectTab(tab);
            Say(UiText.T("已重新读取配置。"), false);
        }

        private void RequireIdle()
        {
            if (HasLaunchProcess() || game.IsGameRunning())
                throw new IOException(UiText.T("游戏正在运行。请关闭游戏后再保存或重新启动。"));
        }

        private void ApplyChanges()
        {
            if (pending.Count == 0)
            {
                homeDraft = null;
                homeTier = -1;
                return;
            }
            RequireIdle();
            game.SaveGraphics(options, baseline, ResolveGraphicsConflicts());
            homeDraft = null;
            homeTier = -1;
            pending.Clear();
            graphicsConflicts.Clear();
            baseline = game.ReadGraphics();
            UpdateControls();
            if (tab == 1 && rememberedScope == 3) FillAdvanced();
            Say(UiText.T("画面设置已保存，下次启动时读取。"), false);
        }

        private void ClearOverride()
        {
            RequireIdle();
            game.ClearFrameOverride();
            ClearHomeFrameDraft();
            frameOverride = game.FrameOverride();
            SelectTab(tab);
            Say(UiText.T("已交由 F10 和画面设置控制帧率。"), false);
        }

        private void Launch()
        {
            if (updating || backingUpSave) return;
            if (clearingCache || saveBusy) throw new IOException(UiText.T("请等待当前处理完成。"));
            if (archivingPerformance || performanceNeedsArchive)
                throw new IOException(UiText.T("正在归档上次帧率，请稍后启动。"));
            RequireIdle();
            var before=detectedScript;
            ReadInstalledRuntime();
            if(before!=detectedScript)throw new IOException(UiText.T("启动脚本已变化。请检查语言及按键选项，再重新启动。"));
            bool chinese = WantsChinese;
            game.CheckBeforeLaunch(gameDirectory, chinese && !builtInLanguage);
            var desktop = game.DesktopPreferences();
            var info = game.LaunchInfo(chinese,console.SelectedIndex==1,intro.IsChecked==true,builtInLanguage,namedHome>=0, cleanLaunch);
            if (namedHome >= 0) CheckHomeSnapshot();
            SaveConfiguration();
            game.SetGameDirectory(gameDirectory);
            if (desktop.GetEntry("backup_on_launch") == "1")
            {
                game.AutomaticBackup(BackupRetention(desktop));
                profiles = game.Saves.List();
            }
            if (currentPerformance != null && !busy) Try(() => SavePerformanceHistory(currentPerformance));
            sessionPresetLabel = namedHome >= 0 ? HomePreset.All[namedHome].Name :
                sessionPersonalPreset != null && sessionPersonalPreset.Values.All(pair => String.Equals(baseline.Get(pair.Key), pair.Value, StringComparison.OrdinalIgnoreCase))
                ? sessionPersonalPreset.Name : UiText.T("手动画质");
            var startTime = DateTimeOffset.UtcNow;
            var protection = game.ReadFrameProtection();
            string protectionScope = protection.Automatic && protection.Next != null ? CurrentProtectionScope() : null;
            var sessionGraphics = game.ReadGraphics();
            var scriptErrors = new ScriptErrors();
            var dlss5 = new Dlss5Plugin(game);
            launchProcess = game.StartWithFrameProtection(protectionScope, startTime.UtcTicks, cardBudget =>
                dlss5.Start(cleanLaunch, () => StartObservedLaunch(cardBudget.HasValue
                    ? game.LaunchInfo(chinese, console.SelectedIndex == 1, intro.IsChecked == true, builtInLanguage,
                        namedHome >= 0, cleanLaunch, cardBudget) : info, scriptErrors)));
            currentPerformance = null;
            StartFusionSession();
            sessionScriptErrors = scriptErrors;
            sessionWasClean = cleanLaunch;
            graphicsAtLaunch = sessionGraphics;
            performanceEpoch++;
            lastPerformanceWrite = default(DateTime);
            launchedAt = startTime;
            liveQueueSince = 0;
            frameMonitor = new FrameTimeProtection();
            cleanLaunch = false;
            busy = true;
            UpdateControls();
            Say(EditorField.L("Larp 正在启动。可在运行面板查看阶段和耗时。", "Larp is starting. Open Activity for the current stage and elapsed time."), false);
            MinimizeForGame(desktop.GetEntry("after_launch"));
        }

        private bool HasLaunchProcess()
        {
            return launchProcess != null && !launchProcess.HasExited;
        }

        private void Tick()
        {
            try
            {
                bool gameRunning = game.IsGameRunning();
                bool running = gameRunning || HasLaunchProcess();
                gameProcessSeen = gameRunning;
                if (launchProcess != null && launchProcess.HasExited)
                {
                    sessionExitCode = launchProcess.ExitCode;
                    launchProcess.Dispose();
                    launchProcess = null;
                }
                if (firstCheck || busy != running)
                {
                    bool initial = firstCheck;
                    bool ended = busy && !running;
                    if (running && !busy && launchProcess == null)
                    {
                        StartFusionSession();
                        launchedAt = DateTimeOffset.UtcNow;
                        sessionWasClean = false;
                        graphicsAtLaunch = baseline;
                        gameProcessSeen = gameRunning;
                    }
                    firstCheck = false;
                    busy = running;
                    UpdateControls();
                    if (ended)
                    {
                        RestoreAfterGame();
                        DescribeExit(sessionExitCode);
                        Try(SyncGraphicsAfterGame);
                        if (tab == 2) MeasureCache();
                    }
                    if (ended || (initial && !running)) UpdateSessionPerformance(true);
                }
                RefreshFusionStatus();
                ticks++;
                if (tab == 2 && ticks % 2 == 0) RefreshLog();
                else if ((busy || monitorOpen) && ticks % 2 == 0) UpdateLiveTelemetry(game.LogTail());
                if (((tab == 2 || monitorOpen) && ticks % 4 == 0) || (busy && ticks % 32 == 0)) UpdateSessionPerformance();
                if (ticks % 4 == 0)
                {
                    ScanSaveInbox(false);
                    if (!busy) RefreshFrameProtection();
                }
            }
            catch (Exception e) { Say(e.Message, true); }
        }

        private void DescribeExit(int? code)
        {
            sessionEnded = true;
            if (sessionClock != null) sessionClock.Stop();
            liveSession = null;
            DateTimeOffset time;
            var reason = game.LatestCrash(out time);
            if (reason != null && code.HasValue && time.ToUnixTimeSeconds() >= launchedAt.ToUnixTimeSeconds())
                launchFailure = reason + UiText.T("。详情见“日志与目录”。");
            else if (code.HasValue && code.Value != 0)
                launchFailure = UiText.T("Larp 异常退出（0x") + code.Value.ToString("X8", CultureInfo.InvariantCulture) + UiText.T("）。详情见“日志与目录”。");
            if (launchFailure != null)
            {
                ClassifySessionFailure();
                if (tab != AppearanceTab) ShowLaunchActivity();
            }
            Say(launchFailure ?? UiText.T("游戏会话已结束，可在“日志与目录”查看记录。"), launchFailure != null);
        }

        private void UpdateControls()
        {
            string saveId = game.SaveProfileId;
            bool validSave = SaveLibrary.IsId(saveId) && game.Saves.Ready(saveId);
            gameReady = GameFiles.ValidGame(gameDirectory);
            runtimeReady = File.Exists(game.ScriptPath) &&
                (StableWindows.Stock(detectedScript) || detectedScript==ScriptKind.Enhanced) && File.Exists(game.RuntimePath(WantsChinese && !builtInLanguage));
            launchReady = validSave && gameReady && runtimeReady;
            browse.IsEnabled = !busy;
            save.IsEnabled = !busy && !updating && !saveBusy && !backingUpSave && (pending.Count > 0 || HomeSessionDirty());
            if (unlock != null) {unlock.IsEnabled = !busy && detectedScript==ScriptKind.Enhanced;if(StableWindows.Stock(detectedScript))unlock.ToolTip=UiText.T("标准脚本只接受 30、40 或 60，不可写入 default。");}
            bool hasChanges = pending.Count > 0 || HomeSessionDirty();
            save.Style = (Style)FindResource(save.IsEnabled ? "Primary" : "SubtleBtn");
            changePreview.Visibility = tab != AppearanceTab && hasChanges ? Visibility.Visible : Visibility.Collapsed;
            if (hasChanges)
            {
                if (pending.Count == 0)
                    changePreview.Content = homeFrameSource != null ? UiText.T("60 FPS 启动上限待保存。") : UiText.T("启动偏好尚未保存");
                else
                {
                    string count = pending.Count.ToString(CultureInfo.InvariantCulture);
                    changePreview.Content = busy ? UiText.T("关闭游戏后可保存 ") + count + UiText.T(" 项修改") : count + UiText.T(" 项未保存");
                }
            }
            RefreshSettingsFooter();
            UpdateVersionControls();
            RefreshSaveControls();
            RefreshHomeState();
            RefreshFrameProtection();
            RefreshDlss5();
            RefreshTrainerControls();
            UpdateSupportControls();
            UpdatePersonalPresetControls();
            RefreshSetupGuide();
            RefreshFusionStatus();
            RefreshLauncherReleaseUi();
            if (tab == 1 && resetAdvanced != null) resetAdvanced.IsEnabled = GraphicsActionsReady;
        }

        private void RefreshSettingsFooter()
        {
            bool hasChanges = pending.Count > 0 || HomeSessionDirty();
            bool settingsActions = tab != AppearanceTab && (tab == 0 || tab == 1 || hasChanges);
            save.Visibility = reread.Visibility = settingsActions ? Visibility.Visible : Visibility.Collapsed;
            footerOuterPlate.Visibility = tab != AppearanceTab &&
                (settingsActions || feedback.Visibility == Visibility.Visible)
                ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Say(string text, bool error)
        {
            feedback.Text = text;
            feedback.Foreground = Brush(error ? "Error" : "Muted");
            feedback.Visibility = String.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
            RefreshSettingsFooter();
        }

        private void Try(Action action)
        {
            try { action(); }
            catch (OperationCanceledException) { }
            catch (Exception e) { Say(e.Message, true); }
        }

        private void Shortcut(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (tab != 1) SelectTab(1);
                filter.Focus();
                filter.SelectAll();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && tab == 1 && filter != null && filter.IsKeyboardFocusWithin && filter.Text.Length > 0)
            {
                filter.Clear();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && monitorOpen)
            {
                ToggleMonitor();
                monitorToggle.Focus();
                e.Handled = true;
            }
            else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
            {
                Try(tab == AppearanceTab ? (Action)CommitAppearance : SaveConfiguration);
                e.Handled = true;
            }
            else if (e.Key == Key.F5)
            {
                Try(tab == AppearanceTab ? (Action)RevertAppearance : tab == 2 ? (Action)RefreshLog : ReadSettings);
                e.Handled = true;
            }
        }


        private bool BlocksWindowClose
        {
            get { return updating || saveBusy || backingUpSave || clearingCache || collectingReport || archivingPerformance || (!busy && performanceNeedsArchive); }
        }

        private void SwitchUiLanguage()
        {
            if (busy || BlocksWindowClose || pending.Count != 0 || HomeSessionDirty() || LookDirty)
            {
                Say(UiText.English ? "Finish the current operation, or save or reload your changes, before switching languages."
                    : "请先等当前操作结束，或保存／重新读取未保存的修改，再切换界面语言。", false);
                return;
            }

            UiText.WriteLanguage(!UiText.English);
            try
            {
                string reopen = detectedScript == ScriptKind.Enhanced && runtime.Items.Count == 2 && runtime.SelectedIndex >= 0
                    ? "--ui-reopen-runtime=" + runtime.SelectedIndex.ToString(CultureInfo.InvariantCulture) : "";
                using (var next = Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, reopen) {
                    UseShellExecute = false, WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory }))
                {
                    if (next == null) throw new IOException(UiText.English ?
                        "Could not restart the launcher." : "无法重新打开启动器。");
                }
            }
            catch
            {
                UiText.WriteLanguage(UiText.English);
                throw;
            }
            Close();
        }

        private void BeforeClose(object sender, CancelEventArgs e)
        {
            if (BlocksWindowClose)
            {
                e.Cancel = true;
                Say(UiText.T("请等待当前处理完成。"), false);
                return;
            }
            if (pending.Count != 0 || HomeSessionDirty())
                e.Cancel = MessageBox.Show(this, UiText.T("有未保存的配置。放弃修改并关闭启动器？"),
                    Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes;
            if (!e.Cancel && currentPerformance != null) Try(() => SavePerformanceHistory(currentPerformance));
            if (!e.Cancel) Try(StoreDesktop);
        }
    }
}
