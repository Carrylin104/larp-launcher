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

namespace LarpLauncher
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling", false);
            AppContext.SetSwitch("Switch.System.IO.BlockLongPaths", false);
            try
            {
                var app = new Application();
                using (var theme = Assembly.GetExecutingAssembly().GetManifestResourceStream("Theme.xaml"))
                    app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(theme));
                app.Run(new LauncherWindow(AppDomain.CurrentDomain.BaseDirectory));
            }
            catch (Exception e)
            {
                MessageBox.Show(e.Message, "Larp 启动器", MessageBoxButton.OK, MessageBoxImage.Error);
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
        private readonly List<Button> navigation = new List<Button>();
        private readonly Grid content = new Grid();
        private readonly DispatcherTimer heartbeat;
        private IniDocument baseline;
        private Process launchProcess;
        private DateTimeOffset launchedAt;
        private ComboBox console, runtime, prompts;
        private CheckBox intro;
        private Button browse, launch, save, reread, unlock;
        private TextBlock folderText, sessionText, feedback, changesText, promptHint, frameReadout;
        private TextBox filter, log;
        private StackPanel advancedOptions;
        private string gameDirectory, frameOverride;
        private string lastLog = "";
        private bool busy, firstCheck = true, queryingDriver, readingPromptStyle;
        private bool builtInLanguage, installedFromPackage, updating;
        private RuntimeUpdate availableUpdate;
        private string installedFingerprint, installedLabel;
        private TextBlock installedRuntime, updateDetails;
        private Button importUpdate, applyUpdate, restoreUpdate;
        private int tab;
        private int ticks;

        public LauncherWindow(string root)
        {
            game = new GameFiles(root);
            profiles = game.Saves.List();
            baseline = game.ReadGraphics();
            gameDirectory = game.GameDirectory();
            frameOverride = game.FrameOverride();
            ReadInstalledRuntime();
            Title = "Larp 启动器";
            Width = 1160;
            Height = 780;
            MinWidth = 870;
            MinHeight = 630;
            FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            FontSize = 13;
            Background = Brush("Canvas");
            Foreground = Brush("Text");
            UseLayoutRounding = true;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Content = Compose();
            SelectTab(0);
            Tick();
            heartbeat = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.6) };
            heartbeat.Tick += delegate { Tick(); };
            heartbeat.Start();
            Closed += delegate { heartbeat.Stop(); };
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

        private Grid Compose()
        {
            var grid = new Grid { Background = Brush("Canvas") };
            TextOptions.SetTextRenderingMode(grid, TextRenderingMode.Grayscale);
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(254) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Add(grid, Sidebar(), 0);
            Add(grid, MainArea(), 0, 1);
            return grid;
        }

        private UIElement Sidebar()
        {
            var rail = new Border
            {
                Background = Brush("Surface"),
                BorderBrush = Brush("Rule"),
                BorderThickness = new Thickness(0, 0, 1, 0),
                Padding = new Thickness(21, 25, 21, 20)
            };
            var grid = new Grid();
            grid.RowDefinitions.Add(Row(true));
            grid.RowDefinitions.Add(Row(false));
            rail.Child = grid;

            var fields = new StackPanel();
            var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 21) };
            brand.Children.Add(new Border
            {
                Width = 40, Height = 40, Background = Brush("BrandMark"), CornerRadius = new CornerRadius(10),
                Margin = new Thickness(0, 0, 11, 0), VerticalAlignment = VerticalAlignment.Center,
                Child = new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M 0,0 L 4,0 4,13 15,13 15,17 0,17 Z M 9,2 L 15,2 15,6 9,6 Z"),
                    Fill = Brush("OnAccent"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            });
            var identity = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var name = Text("Larp", 24, "Text", true);
            name.FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");
            identity.Children.Add(name);
            identity.Children.Add(Text("可视化启动器", 12, "Muted"));
            brand.Children.Add(identity);
            fields.Children.Add(brand);
            var divider = Rule();
            divider.Margin = new Thickness(0, 0, 0, 19);
            fields.Children.Add(divider);

            runtime = SmallCombo("Larp 界面语言", new[] { "简体中文", "英文" });
            if (installedFromPackage && !builtInLanguage) runtime.SelectedIndex = 1;
            console = SmallCombo("主机模式", new[] { "Xbox Series X", "Xbox Series S" });
            Field(fields, "Larp 界面语言", runtime);
            Field(fields, "主机模式", console);
            prompts = SmallCombo("按键提示", new[] { "启动时自动识别", "Xbox 手柄", "PlayStation 手柄", "键盘与鼠标" });
            prompts.SelectedIndex = game.PromptStyle();
            Field(fields, "按键提示", prompts);
            promptHint = Text("", 12, "Muted");
            promptHint.TextWrapping = TextWrapping.Wrap;
            promptHint.Margin = new Thickness(0, -6, 4, 4);
            fields.Children.Add(promptHint);
            DescribePromptStyle();
            prompts.SelectionChanged += delegate
            {
                if (readingPromptStyle || prompts.SelectedIndex < 0) return;
                try
                {
                    game.SetPromptStyle(prompts.SelectedIndex);
                    DescribePromptStyle();
                    Say("按键提示已保存，下次启动时生效。", false);
                }
                catch (Exception e)
                {
                    ReadPromptStyle();
                    Say("无法保存按键提示。" + e.Message, true);
                }
            };
            intro = new CheckBox { Content = "播放开场动画", Margin = new Thickness(1, 10, 0, 14) };
            fields.Children.Add(intro);

            var location = new StackPanel();
            location.Children.Add(Text("游戏目录", 13, "Text", true));
            folderText = Text("", 12, "Muted");
            folderText.Margin = new Thickness(0, 6, 0, 10);
            folderText.TextTrimming = TextTrimming.CharacterEllipsis;
            location.Children.Add(folderText);
            browse = Button("选择游戏目录", PickGame);
            browse.HorizontalAlignment = HorizontalAlignment.Stretch;
            location.Children.Add(browse);
            var directoryCard = Card(location, new Thickness(11), new Thickness(0, 4, 0, 0));
            directoryCard.Background = Brush("Canvas");
            fields.Children.Add(directoryCard);
            RefreshFolder();
            Add(grid, Scroll(fields), 0);

            var bottom = new StackPanel();
            var separator = Rule();
            separator.Margin = new Thickness(0, 10, 0, 12);
            bottom.Children.Add(separator);
            launchSave = Text("", 12, "Muted");
            launchSave.TextTrimming = TextTrimming.CharacterEllipsis;
            launchSave.Margin = new Thickness(1, 0, 0, 7);
            bottom.Children.Add(launchSave);
            sessionText = Text("", 12, "Success", true);
            sessionText.Margin = new Thickness(1, 0, 0, 10);
            bottom.Children.Add(sessionText);
            launch = Button("启动游戏", Launch, "Primary");
            launch.Height = 46;
            launch.FontSize = 15;
            bottom.Children.Add(launch);
            Add(grid, bottom, 1);
            return rail;
        }

        private void ReadPromptStyle()
        {
            readingPromptStyle = true;
            try { prompts.SelectedIndex = game.PromptStyle(); }
            finally { readingPromptStyle = false; }
            DescribePromptStyle();
        }

        private void DescribePromptStyle()
        {
            promptHint.Text = prompts.SelectedIndex == 0 ? "开游戏前先唤醒手柄。本次图标在启动时选定。" :
                "从下次启动起显示这套图标，键鼠和手柄仍可操作。";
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
            var grid = new Grid { Margin = new Thickness(25, 22, 24, 19) };
            grid.RowDefinitions.Add(Row(false));
            grid.RowDefinitions.Add(Row(true));
            grid.RowDefinitions.Add(Row(false));

            var header = new Grid { MinHeight = 88, ClipToBounds = true };
            header.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 99,0 L 278,0 181,88 2,88 Z M 299,0 L 334,0 237,88 202,88 Z"),
                Fill = Brush("BannerRibbons"), Stretch = Stretch.Fill, Width = 350, Opacity = 0.62,
                HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 13, 0), IsHitTestVisible = false
            });
            var headerContent = new DockPanel { Margin = new Thickness(19, 12, 15, 12), LastChildFill = true };
            var navigationRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            string[] tabsLabels = { "画面设置", "高级选项", "日志与目录", "版本管理", "存档管理" };
            for (int i = 0; i < tabsLabels.Length; i++)
            {
                int index = i;
                var item = Button(tabsLabels[i], delegate { SelectTab(index); }, "Nav");
                navigation.Add(item);
                navigationRow.Children.Add(item);
            }
            navigationRow.Margin = new Thickness(-4, 0, 0, 0);
            var tabs = new Border
            {
                Child = navigationRow, Padding = new Thickness(4), VerticalAlignment = VerticalAlignment.Center,
                Background = Brush("AccentWash"), CornerRadius = new CornerRadius(9)
            };
            DockPanel.SetDock(tabs, Dock.Right);
            headerContent.Children.Add(tabs);
            var heading = Text("控制台", 27, "Text", true);
            heading.VerticalAlignment = VerticalAlignment.Center;
            headerContent.Children.Add(heading);
            header.Children.Add(headerContent);
            var banner = Card(header, new Thickness(0), new Thickness(0));
            banner.Background = Brush("Banner");
            Add(grid, banner, 0);
            content.Margin = new Thickness(0, 15, 0, 12);
            Add(grid, content, 1);

            var footer = new StackPanel();
            footer.Children.Add(Rule());
            var strip = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 14, 0, 0) };
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(actions, Dock.Right);
            reread = Button("重新读取", ReadSettings);
            reread.Margin = new Thickness(10, 0, 8, 0);
            actions.Children.Add(reread);
            save = Button("保存设置", ApplyChanges, "Primary");
            actions.Children.Add(save);
            strip.Children.Add(actions);
            var messages = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            changesText = Text("", 13, "Muted", true);
            messages.Children.Add(changesText);
            feedback = Text("", 12, "Muted");
            feedback.TextWrapping = TextWrapping.Wrap;
            feedback.Margin = new Thickness(0, 3, 0, 0);
            feedback.Visibility = Visibility.Collapsed;
            messages.Children.Add(feedback);
            strip.Children.Add(messages);
            footer.Children.Add(strip);
            Add(grid, footer, 2);
            return grid;
        }

        private void SelectTab(int index)
        {
            tab = index;
            for (int i = 0; i < navigation.Count; i++)
                navigation[i].Style = (Style)FindResource(i == index ? "ActiveNav" : "Nav");
            content.Children.Clear();
            unlock = null;
            installedRuntime = null;
            officialPicker = null;
            savePicker = null;
            if (index == 0) content.Children.Add(PicturePane());
            else if (index == 1) content.Children.Add(AdvancedPane());
            else if (index == 2) content.Children.Add(LogPane());
            else if (index == VersionsTab) content.Children.Add(UpdatePane());
            else content.Children.Add(SavePane());
            UpdateControls();
            if (index == VersionsTab && !checkedReleases && !updating) CheckOfficialReleases();
        }

        private UIElement PicturePane()
        {
            var panel = new StackPanel();
            var notice = Text("启动前设置画质。游戏中也可按 F10 调整。", 13, "Muted");
            notice.Margin = new Thickness(1, 0, 0, 11);
            panel.Children.Add(notice);
            if (!String.Equals(frameOverride, "default", StringComparison.OrdinalIgnoreCase))
            {
                unlock = Button("取消启动器帧率覆盖（" + frameOverride + "）", ClearOverride);
                unlock.HorizontalAlignment = HorizontalAlignment.Left;
                unlock.Margin = new Thickness(0, 0, 0, 12);
                panel.Children.Add(unlock);
            }
            AddGroup(panel, "分辨率与帧率",
                new[] { "resolution", "frame_rate", "scaling_mode", "sync_interval" });
            AddGroup(panel, "超分辨率与帧生成",
                new[] { "upscaler", "upscaler_mode", "frame_generation", "frame_generator",
                    "upscaler_sharpening", "reflex" });
            AddGroup(panel, "色彩与细节",
                new[] { "texture_detail", "exposure", "gamma", "taa", "motion_blur", "motion_blur_scale", "motion_blur_limit" });
            return Scroll(panel);
        }

        private UIElement AdvancedPane()
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(Row(false));
            grid.RowDefinitions.Add(Row(true));
            var top = new StackPanel();
            top.Children.Add(Text("实验选项的效果因游戏版本和显卡而异。", 13, "Muted"));
            var searchLabel = Text("搜索画质选项", 12, "Text", true);
            searchLabel.Margin = new Thickness(0, 10, 0, 5);
            top.Children.Add(searchLabel);
            filter = new TextBox { MinHeight = 38, MaxWidth = 430, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 250 };
            AutomationProperties.SetName(filter, "搜索高级画质选项");
            filter.TextChanged += delegate { FillAdvanced(); };
            top.Children.Add(filter);
            Add(grid, Card(top, new Thickness(15, 12, 15, 13), new Thickness(0, 0, 0, 12)), 0);
            advancedOptions = new StackPanel();
            Add(grid, Scroll(advancedOptions), 1);
            FillAdvanced();
            return grid;
        }

        private void FillAdvanced()
        {
            if (advancedOptions == null) return;
            var term = filter.Text.Trim();
            var list = options.Where(o => o.Section == "untested" &&
                (term.Length == 0 || Contains(o.Key, term) || Contains(o.Name, term) || Contains(o.Description, term))).ToList();
            advancedOptions.Children.Clear();
            if (list.Count == 0)
            {
                advancedOptions.Children.Add(Text("没有找到匹配的选项。", 13, "Muted"));
                return;
            }
            advancedOptions.Children.Add(Card(OptionGrid(list), new Thickness(15, 13, 15, 1), new Thickness(0, 0, 7, 0)));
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
            parent.Children.Add(Card(group, new Thickness(15, 12, 15, 1), new Thickness(0, 0, 7, 10)));
        }

        private Grid OptionGrid(IEnumerable<GraphicsOption> optionsToShow)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            int i = 0;
            foreach (var option in optionsToShow)
            {
                if (i % 2 == 0) grid.RowDefinitions.Add(Row(false));
                Add(grid, OptionField(option), i / 2, (i % 2) * 2);
                i++;
            }
            return grid;
        }

        private UIElement OptionField(GraphicsOption option)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            var label = Text(option.Name, 13, "Text", true);
            label.Margin = new Thickness(0, 0, 0, 5);
            panel.Children.Add(label);
            var combo = new ComboBox();
            AutomationProperties.SetName(combo, option.Name);
            AutomationProperties.SetHelpText(combo, option.Description);
            var explanation = Text(option.Description + (option.Effect == "restart" ? " 下次启动时生效。" : ""), 13, "Text");
            explanation.TextWrapping = TextWrapping.Wrap;
            explanation.MaxWidth = 350;
            combo.ToolTip = explanation;
            string value;
            if (!pending.TryGetValue(option.Key, out value)) value = baseline.Get(option.Key);
            foreach (string candidate in option.Values)
                combo.Items.Add(new ComboBoxItem { Content = Display(candidate), Tag = candidate });
            combo.SelectedItem = combo.Items.Cast<ComboBoxItem>().FirstOrDefault(item =>
                String.Equals((string)item.Tag, value, StringComparison.OrdinalIgnoreCase));
            if (combo.SelectedItem == null)
            {
                var item = new ComboBoxItem { Content = value + "（配置文件值）", Tag = value };
                combo.Items.Add(item);
                combo.SelectedItem = item;
            }
            combo.SelectionChanged += delegate
            {
                var selected = combo.SelectedItem as ComboBoxItem;
                if (selected == null) return;
                var next = (string)selected.Tag;
                if (String.Equals(next, baseline.Get(option.Key), StringComparison.OrdinalIgnoreCase))
                    pending.Remove(option.Key);
                else if (option.Accepts(next))
                    pending[option.Key] = next;
                Say("", false);
                UpdateControls();
            };
            panel.Children.Add(combo);
            return panel;
        }

        private static string Display(string raw)
        {
            switch (raw)
            {
                case "default": return "默认";
                case "on": return "开启";
                case "off": return "关闭";
                case "quality": return "质量";
                case "balanced": return "平衡";
                case "performance": return "性能";
                case "ultra performance": return "超级性能";
                case "low": return "低";
                case "medium": return "中";
                case "high": return "高";
                case "ultra": return "极高";
                case "boost": return "增强";
                case "dlss": return "NVIDIA DLSS";
                case "fsr": return "AMD FSR";
                case "full": return "完整";
                case "1 level down": return "降低一级";
                case "2 levels down": return "降低两级";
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
            var grid = new Grid();
            grid.RowDefinitions.Add(Row(false));
            grid.RowDefinitions.Add(Row(false));
            grid.RowDefinitions.Add(Row(true));
            var heading = Text("游戏日志", 16, "AccentInk", true);
            heading.Margin = new Thickness(0, 0, 0, 9);
            Add(grid, heading, 0);
            var tools = new WrapPanel { Margin = new Thickness(0, 0, 0, 9) };
            AddTool(tools, "检测闪退", DetectCrash);
            AddTool(tools, "崩溃记录", delegate { Open(game.CrashPath, false); });
            AddTool(tools, "完整日志", delegate { Open(game.LogPath, false); });
            AddTool(tools, "存档目录", delegate { Open(game.SavePath, true); });
            AddTool(tools, "缓存目录", delegate { Open(game.CachePath, true); });
            AddTool(tools, "游戏目录", delegate { Open(gameDirectory, true); });
            AddTool(tools, "检查 NVIDIA 配置", ReadDriver);
            Add(grid, tools, 1);
            log = new TextBox
            {
                IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"), FontSize = 12
            };
            AutomationProperties.SetName(log, "Larp 运行日志");
            var diagnostics = new Grid();
            diagnostics.RowDefinitions.Add(Row(false));
            diagnostics.RowDefinitions.Add(Row(true));
            frameReadout = Text("", 13, "AccentInk", true);
            frameReadout.TextWrapping = TextWrapping.Wrap;
            frameReadout.Margin = new Thickness(1, 2, 1, 10);
            AutomationProperties.SetName(frameReadout, "帧时间读数");
            Add(diagnostics, frameReadout, 0);
            Add(diagnostics, log, 1);
            Add(grid, diagnostics, 2);
            lastLog = null;
            RefreshLog();
            return Card(grid, new Thickness(15), new Thickness(0));
        }

        private void AddTool(WrapPanel tools, string title, Action action)
        {
            var button = Button(title, action);
            button.Margin = new Thickness(0, 0, 7, 6);
            tools.Children.Add(button);
        }

        private UIElement UpdatePane()
        {
            var panel = new StackPanel();
            var current = new StackPanel();
            current.Children.Add(Text("已安装的运行库", 16, "AccentInk", true));
            installedRuntime = Text("", 13, "Muted");
            installedRuntime.Margin = new Thickness(0, 8, 0, 0);
            installedRuntime.TextWrapping = TextWrapping.Wrap;
            current.Children.Add(installedRuntime);
            restoreUpdate = Button("恢复上一版", RestoreUpdate);
            restoreUpdate.HorizontalAlignment = HorizontalAlignment.Left;
            restoreUpdate.Margin = new Thickness(0, 13, 0, 0);
            current.Children.Add(restoreUpdate);
            panel.Children.Add(Card(current, new Thickness(16), new Thickness(0, 0, 7, 12)));
            panel.Children.Add(OfficialPane());

            var source = new StackPanel();
            source.Children.Add(Text("导入更新包", 16, "AccentInk", true));
            var hint = Text("拖入 Larp 更新 ZIP，或直接选择 larp.exe。ZIP 内的配套文件会随版本同步。", 13, "Muted");
            hint.Margin = new Thickness(0, 8, 0, 12);
            hint.TextWrapping = TextWrapping.Wrap;
            source.Children.Add(hint);
            importUpdate = Button("选择更新文件", PickUpdate);
            importUpdate.HorizontalAlignment = HorizontalAlignment.Left;
            source.Children.Add(importUpdate);
            updateDetails = Text("", 13, "Text");
            updateDetails.Margin = new Thickness(0, 13, 0, 0);
            updateDetails.TextWrapping = TextWrapping.Wrap;
            source.Children.Add(updateDetails);
            applyUpdate = Button("安装更新", InstallUpdate, "Primary");
            applyUpdate.HorizontalAlignment = HorizontalAlignment.Left;
            applyUpdate.Margin = new Thickness(0, 11, 0, 0);
            source.Children.Add(applyUpdate);
            panel.Children.Add(Card(source, new Thickness(16), new Thickness(0, 0, 7, 12)));
            return Scroll(panel);
        }

        private void ReadInstalledRuntime()
        {
            RuntimeUpdate.RecoverPending(game);
            var file = game.RuntimePath(false);
            installedFingerprint = RuntimeUpdate.Fingerprint(file);
            string importedLabel = RuntimeUpdate.ImportedVersion(game, installedFingerprint);
            installedFromPackage = importedLabel != null;
            installedLabel = RuntimeUpdate.KnownVersion(installedFingerprint) ?? importedLabel;
            builtInLanguage = RuntimeUpdate.HasBuiltInChinese(file);
        }

        private void UpdateVersionControls()
        {
            if (installedRuntime == null) return;
            RefreshOfficialControls();
            installedRuntime.Text = installedFingerprint == null ? "尚未安装 larp.exe" :
                (installedLabel ?? "版本号未确认") + "  ·  SHA-256 " + installedFingerprint.Substring(0, 12);
            restoreUpdate.IsEnabled = !busy && !updating && File.Exists(game.RuntimeBackupPath);
            importUpdate.IsEnabled = !updating;
            updateDetails.Visibility = (updating && officialDownload == null) || availableUpdate != null ?
                Visibility.Visible : Visibility.Collapsed;
            applyUpdate.Visibility = availableUpdate == null ? Visibility.Collapsed : Visibility.Visible;
            applyUpdate.IsEnabled = availableUpdate != null && !updating && !busy &&
                (availableUpdate.HasAssets || !String.Equals(availableUpdate.SHA256, installedFingerprint, StringComparison.OrdinalIgnoreCase));
            if (availableUpdate == null)
                updateDetails.Text = updating ? "正在检测运行程序…" : "";
            else
            {
                bool sameVersion = String.Equals(availableUpdate.SHA256, installedFingerprint, StringComparison.OrdinalIgnoreCase);
                string result = sameVersion ? "运行程序与已安装版本相同" : (availableUpdate.Version ?? "版本号未确认");
                applyUpdate.Content = sameVersion ? "同步配套文件" : "安装更新";
                updateDetails.Text = availableUpdate.SourceName + "\n" + result + "  ·  Windows x64" +
                    (availableUpdate.HasChinese ? "  ·  内置简体中文" : "") +
                    (availableUpdate.HasAssets ? "\n随包同步 " + availableUpdate.AssetsDescription : "\n仅安装运行程序") +
                    "\nSHA-256 " + availableUpdate.SHA256;
            }
        }

        private void PickUpdate()
        {
            var dialog = new OpenFileDialog
            {
                Title = "选择 Larp 更新文件", Filter = "Larp 更新文件 (*.zip;*.exe)|*.zip;*.exe", CheckFileExists = true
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
            bool allowed = SaveDrop(files) ? !saveBusy :
                !updating && files.Length == 1 && RuntimeUpdate.Accepts(files[0]);
            args.Effects = allowed ? DragDropEffects.Copy : DragDropEffects.None;
            args.Handled = true;
        }

        private void DropUpdate(object sender, DragEventArgs args)
        {
            if (!args.Data.GetDataPresent(DataFormats.FileDrop)) return;
            args.Handled = true;
            var files = DroppedFiles(args);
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
            availableUpdate = null;
            SelectTab(VersionsTab);
            Say("", false);
            try
            {
                availableUpdate = await Task.Run(() => RuntimeUpdate.Read(path));
                ReadInstalledRuntime();
                if (busy) Say("更新包已识别。退出游戏后即可安装。", false);
            }
            catch (Exception e) { Say("无法导入更新。" + e.Message, true); }
            finally { updating = false; UpdateControls(); }
        }

        private async void InstallUpdate()
        {
            if (updating || availableUpdate == null) return;
            var update = availableUpdate;
            var expected = installedFingerprint;
            await ChangeRuntime(() => update.Install(game, expected), "运行库已更新。原版本可通过“恢复上一版”取回。");
        }

        private async void RestoreUpdate()
        {
            if (updating) return;
            if (MessageBox.Show(this, "恢复更新前的 Larp 运行库及已备份的配套文件？", Title, MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            await ChangeRuntime(() => RuntimeUpdate.Restore(game), "已恢复上一版运行库。");
        }

        private async Task ChangeRuntime(Func<bool> change, string status)
        {
            try
            {
                RequireIdle();
                updating = true;
                UpdateControls();
                var changed = await Task.Run(change);
                ReadInstalledRuntime();
                if (changed && installedFromPackage && !builtInLanguage) runtime.SelectedIndex = 1;
                availableUpdate = null;
                Say(changed ? status : "这份文件已经安装。", false);
            }
            catch (Exception e) { Say(e.Message, true); }
            finally { updating = false; UpdateControls(); }
        }

        private static void Open(string path, bool directory)
        {
            if (directory ? !Directory.Exists(path) : !File.Exists(path))
                throw new IOException(directory ? "这个目录还未生成。" : "运行游戏后才会生成日志。");
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        private void RefreshLog()
        {
            string text = game.LogTail();
            RefreshFrameReadout(text);
            if (text == lastLog) return;
            lastLog = text;
            log.Text = text.Length == 0 ? "启动游戏后，运行日志会出现在这里。" : text;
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
                    frameReadout.Text = "正在准备管线，游戏场景就绪后显示帧时间。";
                    return;
                }
                int draws;
                var intervals = FrameIntervals.Matches(text.Substring(0, latest.Index));
                if (Int32.TryParse(latest.Groups[2].Value, out draws) && draws > 8 && intervals.Count != 0)
                {
                    var frame = intervals[intervals.Count - 1];
                    if (latest.Index - (frame.Index + frame.Length) < 700)
                    {
                        frameReadout.Text = (busy ? "当前" : "上次") + "原生帧率 " + latest.Groups[1].Value +
                            " FPS   帧间隔 " + frame.Groups[1].Value + " ms   P99 " + frame.Groups[2].Value + " ms";
                        return;
                    }
                }
            }
            frameReadout.Text = busy ? "进入游戏场景后显示原生帧率和帧时间。" : "从启动器启动游戏后采集帧时间。";
        }

        private void DetectCrash()
        {
            DateTimeOffset time;
            var reason = game.LatestCrash(out time);
            if (reason == null)
                Say("Larp 暂无崩溃记录。", false);
            else
                Say(time.LocalDateTime.ToString("MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + reason, true);
        }

        private async void ReadDriver()
        {
            if (queryingDriver) return;
            queryingDriver = true;
            Say("正在读取 NVIDIA 配置…", false);
            try
            {
                var runtimePath = game.RuntimePath(!builtInLanguage);
                if (!File.Exists(runtimePath)) runtimePath = game.RuntimePath(false);
                var result = await Task.Run(delegate
                {
                    using (var proc = Process.Start(new ProcessStartInfo(runtimePath,
                        "nv-profile --exe game_scarlett_master.exe --exe larp-zhCN.exe")
                    {
                        UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                        WorkingDirectory = game.Root
                    }))
                    {
                        var reading = proc.StandardOutput.ReadToEndAsync();
                        if (!proc.WaitForExit(6000)) throw new IOException("显卡驱动未及时响应。");
                        if (proc.ExitCode != 0) throw new IOException("无法读取 NVIDIA 配置。请检查显卡驱动。");
                        return reading.GetAwaiter().GetResult();
                    }
                });
                MessageBox.Show(this, result.Trim(), "NVIDIA 驱动配置", MessageBoxButton.OK, MessageBoxImage.Information);
                Say("已读取 NVIDIA 驱动配置。", false);
            }
            catch (Exception e) { Say(e.Message, true); }
            finally { queryingDriver = false; }
        }

        private void RefreshFolder()
        {
            folderText.Text = GameFiles.ValidGame(gameDirectory) ? gameDirectory : "尚未选择游戏目录";
            folderText.ToolTip = gameDirectory;
        }

        private void PickGame()
        {
            var dialog = new OpenFileDialog
            {
                Title = "选择 游戏程序", Filter = "游戏程序|game_scarlett_master.exe",
                FileName = "game_scarlett_master.exe", CheckFileExists = true,
                InitialDirectory = Directory.Exists(gameDirectory) ? gameDirectory : game.Root
            };
            if (dialog.ShowDialog(this) != true) return;
            gameDirectory = game.SetGameDirectory(Path.GetDirectoryName(dialog.FileName));
            RefreshFolder();
            UpdateControls();
            Say("游戏目录已保存。", false);
        }

        private void ReadSettings()
        {
            if (pending.Count != 0 && MessageBox.Show(this, "放弃未保存的设置并重新读取？",
                Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            pending.Clear();
            baseline = game.ReadGraphics();
            frameOverride = game.FrameOverride();
            gameDirectory = game.GameDirectory();
            ReadInstalledRuntime();
            ReadPromptStyle();
            profiles = game.Saves.List();
            RefreshFolder();
            SelectTab(tab);
            Say("已重新读取配置。", false);
        }

        private void RequireIdle()
        {
            if (HasLaunchProcess() || game.IsGameRunning())
                throw new IOException("游戏正在运行。请关闭游戏后再保存或重新启动。");
        }

        private void ApplyChanges()
        {
            if (pending.Count == 0) return;
            RequireIdle();
            game.SaveGraphics(options, baseline, pending);
            pending.Clear();
            baseline = game.ReadGraphics();
            UpdateControls();
            Say("画面设置已保存，下次启动时读取。", false);
        }

        private void ClearOverride()
        {
            RequireIdle();
            game.ClearFrameOverride();
            frameOverride = game.FrameOverride();
            SelectTab(tab);
            Say("已交由 F10 和画面设置控制帧率。", false);
        }

        private void Launch()
        {
            if (updating || backingUpSave) return;
            RequireIdle();
            if (!GameFiles.ValidGame(gameDirectory)) throw new IOException("请先选择 游戏目录。");
            if (!SaveLibrary.IsId(game.SaveProfileId) || !game.Saves.Ready(game.SaveProfileId))
                throw new IOException("当前存档档案已不存在，请在“存档管理”重新选择。");
            bool chinese = runtime.SelectedIndex == 0;
            ReadInstalledRuntime();
            if (!File.Exists(game.RuntimePath(chinese && !builtInLanguage)) || !File.Exists(game.ScriptPath))
                throw new IOException("找不到所选 Larp 版本或启动脚本。");
            ApplyChanges();
            game.SetGameDirectory(gameDirectory);
            var info = game.LaunchInfo(chinese, console.SelectedIndex == 1, intro.IsChecked == true, builtInLanguage);
            launchedAt = DateTimeOffset.UtcNow;
            launchProcess = Process.Start(info);
            busy = true;
            UpdateControls();
            Say("Larp 正在启动。可在“日志与目录”查看加载进度。", false);
        }

        private bool HasLaunchProcess()
        {
            return launchProcess != null && !launchProcess.HasExited;
        }

        private void Tick()
        {
            try
            {
                bool running = game.IsGameRunning() || HasLaunchProcess();
                int? exitCode = null;
                if (launchProcess != null && launchProcess.HasExited)
                {
                    exitCode = launchProcess.ExitCode;
                    launchProcess.Dispose();
                    launchProcess = null;
                }
                if (firstCheck || busy != running)
                {
                    bool ended = busy && !running;
                    firstCheck = false;
                    busy = running;
                    UpdateControls();
                    if (ended) DescribeExit(exitCode);
                }
                ticks++;
                if (tab == 2 && ticks % 2 == 0) RefreshLog();
                if (ticks % 4 == 0) ScanSaveInbox(false);
            }
            catch (Exception e) { Say(e.Message, true); }
        }

        private void DescribeExit(int? code)
        {
            DateTimeOffset time;
            var reason = game.LatestCrash(out time);
            if (reason != null && code.HasValue && time.ToUnixTimeSeconds() >= launchedAt.ToUnixTimeSeconds())
                Say(reason + "。详情见“日志与目录”。", true);
            else if (code.HasValue && code.Value != 0)
                Say("Larp 异常退出（0x" + code.Value.ToString("X8", CultureInfo.InvariantCulture) + "）。详情见“日志与目录”。", true);
            else
                Say("游戏会话已结束，可在“日志与目录”查看记录。", false);
        }

        private void UpdateControls()
        {
            string saveId = game.SaveProfileId;
            bool validSave = SaveLibrary.IsId(saveId) && game.Saves.Ready(saveId);
            bool ready = validSave && GameFiles.ValidGame(gameDirectory) && File.Exists(game.ScriptPath) &&
                File.Exists(game.RuntimePath(runtime.SelectedIndex == 0 && !builtInLanguage));
            sessionText.Text = busy ? "●  游戏正在运行或加载" : ready ? "●  可启动" :
                validSave ? "●  请检查游戏目录和版本" : "●  请重新选择存档";
            sessionText.Foreground = Brush(busy ? "AccentInk" : ready ? "Success" : "Muted");
            launch.Content = busy ? "游戏运行中" : "启动游戏";
            launch.IsEnabled = !updating && !backingUpSave && !busy && ready;
            browse.IsEnabled = !busy;
            save.IsEnabled = !busy && pending.Count > 0;
            if (unlock != null) unlock.IsEnabled = !busy;
            if (busy && pending.Count > 0) changesText.Text = "关闭游戏后可保存 " + pending.Count.ToString(CultureInfo.InvariantCulture) + " 项修改";
            else changesText.Text = pending.Count == 0 ? "已读取当前配置" : pending.Count.ToString(CultureInfo.InvariantCulture) + " 项未保存";
            UpdateVersionControls();
            RefreshSaveControls();
        }

        private void Say(string text, bool error)
        {
            feedback.Text = text;
            feedback.Foreground = Brush(error ? "Error" : "Muted");
            feedback.Visibility = String.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void Try(Action action)
        {
            try { action(); }
            catch (Exception e) { Say(e.Message, true); }
        }

        private void Shortcut(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
            {
                Try(ApplyChanges);
                e.Handled = true;
            }
            else if (e.Key == Key.F5)
            {
                Try(tab == 2 ? (Action)RefreshLog : ReadSettings);
                e.Handled = true;
            }
        }

        private void BeforeClose(object sender, CancelEventArgs e)
        {
            if (updating || saveBusy)
            {
                e.Cancel = true;
                Say(updating ? "请等待当前更新操作完成。" : "请等待存档处理完成。", false);
                return;
            }
            if (pending.Count == 0) return;
            e.Cancel = MessageBox.Show(this, "有未保存的画面设置。放弃修改并关闭启动器？",
                Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes;
        }
    }
}
