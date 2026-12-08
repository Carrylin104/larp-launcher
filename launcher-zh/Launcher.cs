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
        private static void Main(string[] args)
        {
            AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling", false);
            AppContext.SetSwitch("Switch.System.IO.BlockLongPaths", false);
            try
            {
                var app = new Application();
                using (var theme = Assembly.GetExecutingAssembly().GetManifestResourceStream("Theme.xaml"))
                    app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(theme));
                int resumeRuntime = args.Length == 1 && args[0] == "--ui-reopen-runtime=0" ? 0 :
                    args.Length == 1 && args[0] == "--ui-reopen-runtime=1" ? 1 : -1;
                app.Run(new LauncherWindow(AppDomain.CurrentDomain.BaseDirectory, resumeRuntime));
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
        private readonly List<Button> navigation = new List<Button>();
        private readonly Grid content = new Grid();
        private readonly DispatcherTimer heartbeat;
        private IniDocument baseline;
        private Process launchProcess;
        private DateTimeOffset launchedAt;
        private ComboBox console, runtime, prompts;
        private CheckBox intro;
        private Button browse, launch, save, reread, unlock, applyPrompt;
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
        private TextBlock optionCount;
        private ComboBox searchScope;
        private string rememberedQuery = "";
        private int rememberedScope;
        private static readonly string[] SectionLabels = { UiText.T("画面设置"), UiText.T("高级画面设置"), UiText.T("日志与目录"), UiText.T("版本管理"), UiText.T("存档管理"), UiText.T("个性化"), UiText.T("首页") };
        private int ticks;

        public LauncherWindow(string root, int resumeRuntime = -1)
        {
            game = new GameFiles(root);
            profiles = game.Saves.List();
            baseline = game.ReadGraphics();
            gameDirectory = game.GameDirectory();
            frameOverride = game.FrameOverride();
            ReadInstalledRuntime();
            Title = UiText.T("Larp 启动器");
            MinWidth = Math.Min(760, SystemParameters.WorkArea.Width);
            MinHeight = Math.Min(520, SystemParameters.WorkArea.Height);
            Width = Math.Min(1130, SystemParameters.WorkArea.Width);
            Height = Math.Min(770, SystemParameters.WorkArea.Height);
            FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            FontSize = 13;
            InitAppearance(root);
            Background = Brush("Canvas");
            Foreground = Brush("Text");
            UseLayoutRounding = true;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Content = Compose();
            ShowScriptControls();
            if (detectedScript == ScriptKind.Enhanced && runtime.Items.Count == 2 && (resumeRuntime == 0 || resumeRuntime == 1))
                runtime.SelectedIndex = resumeRuntime;
            ReadHomeChoice();SelectTab(HomeTab);
            Tick();
            heartbeat = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.6) };
            heartbeat.Tick += delegate { Tick(); };
            heartbeat.Start();
            Closed += delegate { heartbeat.Stop(); if(directoryCheck!=null)directoryCheck.Cancel(); };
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
            var railColumn = new ColumnDefinition { Width = new GridLength(222) };
            grid.ColumnDefinitions.Add(railColumn);
            grid.SizeChanged += delegate { double w = grid.ActualWidth < 920 ? 200 : 222; if (railColumn.Width.Value != w) railColumn.Width = new GridLength(w); };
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

        private UIElement Sidebar()
        {
            var rail = new Border
            {
                Background = Brush("Surface"),
                BorderBrush = Brush("Rule"),
                BorderThickness = new Thickness(0, 0, 1, 0),
                Padding = new Thickness(16, 19, 16, 15)
            };
            sidePlate=rail;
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
            identity.Children.Add(Text(UiText.T("GTA VI 启动器"), 12, "Muted"));
            brand.Children.Add(identity);
            fields.Children.Add(brand);
            var divider = Rule();
            divider.Margin = new Thickness(0, 0, 0, 19);
            fields.Children.Add(divider);

            runtime = SmallCombo(UiText.T("运行库启动语言"), new[] { UiText.T("简体中文"), UiText.T("英文") });
            if (installedFromPackage && !builtInLanguage && !File.Exists(game.RuntimePath(true))) runtime.SelectedIndex = 1;
            console = SmallCombo(UiText.T("主机模式"), new[] { "Xbox Series X", "Xbox Series S" });
            Field(fields, UiText.T("主机模式"), console);console.SelectionChanged+=delegate{OnManualConsole();};
            prompts = SmallCombo(UiText.T("按键提示"), new[] { UiText.T("启动时自动识别"), UiText.T("Xbox 手柄"), UiText.T("PlayStation 手柄"), UiText.T("键盘与鼠标") });
            Field(fields, UiText.T("按键提示"), prompts);
            promptHint = Text("", 12, "Muted");
            promptHint.TextWrapping = TextWrapping.Wrap;
            promptHint.Margin = new Thickness(0, -6, 4, 4);
            fields.Children.Add(promptHint);
            applyPrompt = Button(UiText.T("应用预选"), ApplyRememberedPrompt);
            applyPrompt.Margin = new Thickness(0, 4, 0, 6);
            applyPrompt.HorizontalAlignment = HorizontalAlignment.Left;
            applyPrompt.Visibility = Visibility.Collapsed;
            fields.Children.Add(applyPrompt);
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
            intro = new CheckBox { Content = UiText.T("播放开场动画"), Margin = new Thickness(1, 10, 0, 14) };
            fields.Children.Add(intro);RoutedEventHandler introChanged=delegate{if(launch!=null)UpdateControls();};intro.Checked+=introChanged;intro.Unchecked+=introChanged;

            var location = new StackPanel();
            location.Children.Add(Text(UiText.T("游戏目录"), 13, "Text", true));
            folderText = Text("", 12, "Muted");
            folderText.Margin = new Thickness(0, 6, 0, 10);
            folderText.TextTrimming = TextTrimming.CharacterEllipsis;
            location.Children.Add(folderText);
            browse = Button(UiText.T("选择游戏目录"), PickGame);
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
            launch = Button(UiText.T("启动游戏"), Launch, "Primary");
            launch.Height = 46;
            launch.FontSize = 15;
            var check = Button(UiText.T("启动前检查"), CheckLaunchAction);
            check.ToolTip = UiText.T("检查游戏目录、启动文件和当前存档，不启动游戏");
            check.Margin = new Thickness(0, 0, 0, 7);
            bottom.Children.Add(check);
            bottom.Children.Add(launch);
            Add(grid, bottom, 1);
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
                promptHint.Text = detectedScript == ScriptKind.Stock124 ? UiText.T("仅保存预选。官方标准脚本不支持切换图标。") :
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
            var grid = new Grid { Margin = new Thickness(18, 8, 18, 15) };
            grid.RowDefinitions.Add(Row(false));
            grid.RowDefinitions.Add(Row(true));
            grid.RowDefinitions.Add(Row(false));

            var header = new Grid { HorizontalAlignment = HorizontalAlignment.Right, MaxWidth = 930 };
            var nav=new Grid { Margin=new Thickness(0), VerticalAlignment=VerticalAlignment.Center };
            foreach(double width in (UiText.English ? new[]{.62,1.21,1.28,1.16,1.15,1.10,.96} : new[]{.63,1.04,1.50,1.15,1.04,1.04,.82}))nav.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(width,GridUnitType.Star)});
            KeyboardNavigation.SetTabNavigation(nav,KeyboardNavigationMode.Local);
            navPlate=nav;
            for (int i = 0; i < SectionLabels.Length; i++)
            {
                int index = i;
                var item = Button(SectionLabels[i], delegate { SelectTab(index); }, "Nav");
                item.FontSize = UiText.English ? 13 : 15;
                item.Padding = new Thickness(3, 3, 3, 3);
                item.Content = new TextBlock { Text = SectionLabels[i], TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
                if (index == 1)
                {
                    item.ToolTip = UiText.T("搜索和筛选画面参数 (Ctrl+F)");
                    item.SizeChanged += delegate {
                        bool compact = item.ActualWidth < 90;
                        item.FontSize = UiText.English ? 13 : 15;
                        item.Padding = new Thickness(compact ? 1 : 3, 3, compact ? 1 : 3, 3);
                    };
                }
                AutomationProperties.SetName(item, SectionLabels[i]); AutomationProperties.SetAutomationId(item, "LauncherTab" + i.ToString(CultureInfo.InvariantCulture));
                navigation.Add(item);
                int visual=index==HomeTab?0:index+1;Grid.SetColumn(item,visual);KeyboardNavigation.SetTabIndex(item,visual);
                if(index==HomeTab)nav.Children.Insert(0,item);else nav.Children.Add(item);
            }
            Add(header, nav, 0);
            Add(grid, header, 0);

            content.Margin = new Thickness(0, 7, 0, 12);
            Add(grid, content, 1);

            var footer = new StackPanel();
            // A local plate protects status text, not the entire footer.
            footer.Children.Add(Rule());
            var strip = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 14, 0, 0) };
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(actions, Dock.Right);
            reread = Button(UiText.T("重新读取"), ReadSettings);
            reread.Margin = new Thickness(10, 0, 8, 0);
            actions.Children.Add(reread);
            save = Button(UiText.T("保存设置"), delegate{if(tab==HomeTab)SaveHome();else ApplyChanges();}, "Primary");
            save.ToolTip = UiText.T("保存本次画面修改 (Ctrl+S)");
            reread.ToolTip = UiText.T("重新读取配置 (F5)");
            actions.Children.Add(save);
            strip.Children.Add(actions);
            var messages = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            footerPlate=messages; changesText = Text("", 13, "Muted", true);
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
            if (tab == AppearanceTab && index != AppearanceTab) RevertAppearance();
            tab = index;
            for (int i = 0; i < navigation.Count; i++)
                {
                navigation[i].Style = (Style)FindResource(i == index ? "ActiveNav" : "Nav");
                AutomationProperties.SetItemStatus(navigation[i], i == index ? UiText.T("当前页") : "");
            }
            helpSlots.Clear();
            content.Children.Clear();
            unlock = null;
            installedRuntime = null;
            officialPicker = null;
            savePicker = null;
            if (index == HomeTab) content.Children.Add(HomePane());
            else if (index == 0) content.Children.Add(PicturePane());
            else if (index == 1) content.Children.Add(AdvancedPane());
            else if (index == 2) content.Children.Add(LogPane());
            else if (index == VersionsTab) content.Children.Add(UpdatePane());
            else if (index == AppearanceTab) content.Children.Add(AppearancePane());
            else content.Children.Add(SavePane());
            save.Content=index==HomeTab?UiText.T("保存配置"):UiText.T("保存设置");save.ToolTip=index==HomeTab?UiText.T("保存画面和左侧启动偏好 (Ctrl+S)"):UiText.T("保存本次画面修改 (Ctrl+S)");
            var footerMode = index == AppearanceTab ? Visibility.Collapsed : Visibility.Visible;
            save.Visibility = reread.Visibility = changesText.Visibility = footerMode;
            UpdateControls();
            if (index == VersionsTab && !checkedReleases && !updating) CheckOfficialReleases();
        }

        private UIElement PicturePane()
        {
            var panel = new StackPanel();
            panel.Children.Add(PresetPane());
            var notice = Text(UiText.T("常用设置"), 16, "Text", true);
            pictureLabel=notice; RefreshPhotoChrome();
            notice.Margin = new Thickness(0, 1, 0, 8);
            panel.Children.Add(notice);

            if (!String.Equals(frameOverride, "default", StringComparison.OrdinalIgnoreCase))
            {
                unlock = Button(UiText.T("取消启动器帧率覆盖（") + frameOverride + "）", ClearOverride);
                unlock.HorizontalAlignment = HorizontalAlignment.Left;
                unlock.Margin = new Thickness(0, 0, 0, 12);
                panel.Children.Add(unlock);
            }
            AddGroup(panel, UiText.T("分辨率与帧率"),
                new[] { "resolution", "frame_rate", "scaling_mode", "sync_interval" });
            AddGroup(panel, UiText.T("超分辨率与帧生成"),
                new[] { "upscaler", "upscaler_mode", "frame_generation", "frame_generator",
                    "upscaler_sharpening", "reflex" });
            AddGroup(panel, UiText.T("色彩与细节"),
                new[] { "texture_detail", "exposure", "gamma", "taa", "motion_blur", "motion_blur_scale", "motion_blur_limit" });
            return Scroll(panel);
        }

        private UIElement AdvancedPane()
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(Row(false));
            grid.RowDefinitions.Add(Row(true));
            var top = new StackPanel();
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
            var help = Text(UiText.T("可搜中文名、英文键或可选值，例如「帧率」或 DLSS。"), 12, "Muted");
            help.TextWrapping = TextWrapping.Wrap;
            top.Children.Add(help);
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
                return;
            }
            advancedOptions.Children.Add(Card(OptionGrid(list), new Thickness(13,13,13,1), new Thickness(0,0,7,0)));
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
            var controls = optionsToShow.Select(OptionField).ToArray();
            foreach (var item in controls) grid.Children.Add(item);
            int last = 0;
            Action<double> place = delegate(double width) {
                int cols = width < 505 ? 1 : 2;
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
            place(Math.Max(0,this.Width - 305));
            grid.SizeChanged += delegate(object sender, SizeChangedEventArgs e) { place(e.NewSize.Width); };
            return grid;
        }

        private UIElement OptionField(GraphicsOption option)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            var label = Text(option.Name, 13, "Text", true);
            label.Margin = new Thickness(0, 0, 0, 5);
            label.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(label);
            var combo = new ComboBox();
            AutomationProperties.SetName(combo, option.Name);
            AutomationProperties.SetHelpText(combo, option.Description);
            var explanation = Text(option.Description + (option.Effect == "restart" ? UiText.T(" 下次启动时生效。") : ""), 13, "Text");
            explanation.TextWrapping = TextWrapping.Wrap;
            explanation.MaxWidth = 350;
            combo.ToolTip = explanation;
            string value;
            if (!pending.TryGetValue(option.Key, out value)) value = baseline.Get(option.Key);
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
                if (String.Equals(next, baseline.Get(option.Key), StringComparison.OrdinalIgnoreCase))
                    pending.Remove(option.Key);
                else if (option.Accepts(next))
                    pending[option.Key] = next;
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
            var grid = new Grid();
            grid.RowDefinitions.Add(Row(false));
            grid.RowDefinitions.Add(Row(false));
            grid.RowDefinitions.Add(Row(true));
            var heading = Text(UiText.T("游戏日志"), 16, "AccentInk", true);
            heading.Margin = new Thickness(0, 0, 0, 9);
            Add(grid, heading, 0);
            var tools = new WrapPanel { Margin = new Thickness(0, 0, 0, 9) };
            AddTool(tools, UiText.T("检测闪退"), DetectCrash);
            AddTool(tools, UiText.T("崩溃记录"), delegate { Open(game.CrashPath, false); });
            AddTool(tools, UiText.T("完整日志"), delegate { Open(game.LogPath, false); });
            AddTool(tools, UiText.T("存档目录"), delegate { Open(game.SavePath, true); });
            AddTool(tools, UiText.T("缓存目录"), delegate { Open(game.CachePath, true); });
            AddTool(tools, UiText.T("游戏目录"), delegate { Open(gameDirectory, true); });
            AddTool(tools, UiText.T("检查 NVIDIA 配置"), ReadDriver);
            Add(grid, tools, 1);
            log = new TextBox
            {
                IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"), FontSize = 12
            };
            AutomationProperties.SetName(log, UiText.T("Larp 运行日志"));
            var diagnostics = new Grid();
            diagnostics.RowDefinitions.Add(Row(false));
            diagnostics.RowDefinitions.Add(Row(true));
            frameReadout = Text("", 13, "AccentInk", true);
            frameReadout.TextWrapping = TextWrapping.Wrap;
            frameReadout.Margin = new Thickness(1, 2, 1, 10);
            AutomationProperties.SetName(frameReadout, UiText.T("帧时间读数"));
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
            current.Children.Add(Text(UiText.T("已安装的运行库"), 16, "AccentInk", true));
            installedRuntime = Text("", 13, "Muted");
            installedRuntime.Margin = new Thickness(0, 8, 0, 0);
            installedRuntime.TextWrapping = TextWrapping.Wrap;
            current.Children.Add(installedRuntime);
            // Language belongs to the launch runtime; it is no longer a sidebar setting.
            var previousHost = runtime.Parent as Panel;
            if (previousHost != null) previousHost.Children.Remove(runtime);
            runtime.HorizontalAlignment = HorizontalAlignment.Left;
            runtime.MinWidth = 142;
            var languageGroup = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            Field(languageGroup, UiText.T("运行库启动语言"), runtime);
            if (detectedScript == ScriptKind.Enhanced) current.Children.Add(languageGroup);
            restoreUpdate = Button(UiText.T("恢复上一版"), RestoreUpdate);
            restoreUpdate.HorizontalAlignment = HorizontalAlignment.Left;
            restoreUpdate.Margin = new Thickness(0, 13, 0, 0);
            current.Children.Add(restoreUpdate);
            panel.Children.Add(Card(current, new Thickness(16), new Thickness(0, 0, 7, 12)));
            panel.Children.Add(DirectoryPane());
            panel.Children.Add(OfficialPane());

            var source = new StackPanel();
            source.Children.Add(Text(UiText.T("导入更新包"), 16, "AccentInk", true));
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
            panel.Children.Add(Card(source, new Thickness(16), new Thickness(0, 0, 7, 12)));
            return Scroll(panel);
        }

        private void ReadInstalledRuntime()
        {
            RuntimeUpdate.RecoverPending(game);
            var file = game.RuntimePath(false);
            installedFingerprint = RuntimeUpdate.Fingerprint(file);
            verifiedRuntimeTag=StableWindows.Verified(installedFingerprint);
            detectedScript=game.DetectScript();completeRuntimeBase=StableWindows.HasSharedRuntime(game);
            string importedLabel = RuntimeUpdate.ImportedVersion(game, installedFingerprint);
            installedFromPackage = importedLabel != null || verifiedRuntimeTag!=null;
            installedLabel = RuntimeUpdate.KnownVersion(installedFingerprint) ?? importedLabel;
            builtInLanguage = detectedScript!=ScriptKind.Stock124 && (StableWindows.Eq(verifiedRuntimeTag,StableWindows.Current) || RuntimeUpdate.HasBuiltInChinese(file));
            ShowScriptControls();
        }

        private void UpdateVersionControls()
        {
            if (installedRuntime == null) return;
            RefreshOfficialControls();
            installedRuntime.Text = (installedFingerprint == null ? UiText.T("尚未安装 larp.exe") :
                (verifiedRuntimeTag!=null ? verifiedRuntimeTag+UiText.T(" · 官方 Windows NVIDIA 运行程序指纹一致") :
                  installedLabel!=null ? installedLabel+UiText.T(" · 本地标签，未与当前官方稳定版核对") : UiText.T("未知运行程序，未认定为官方稳定版")) +
                  "  ·  SHA-256 " + installedFingerprint.Substring(0,12))+UiText.T("\n启动入口：")+StableWindows.Describe(detectedScript);
            restoreUpdate.IsEnabled = !busy && !updating && File.Exists(game.RuntimeBackupPath);
            importUpdate.IsEnabled = !updating;
            updateDetails.Visibility = (updating && officialDownload == null) || availableUpdate != null ?
                Visibility.Visible : Visibility.Collapsed;
            applyUpdate.Visibility = availableUpdate == null ? Visibility.Collapsed : Visibility.Visible;
            applyUpdate.IsEnabled = availableUpdate != null && !updating && !busy &&
                (availableUpdate.HasAssets || !String.Equals(availableUpdate.SHA256, installedFingerprint, StringComparison.OrdinalIgnoreCase));
            if (availableUpdate == null)
                updateDetails.Text = updating ? UiText.T("正在检测运行程序…") : "";
            else
            {
                bool sameVersion = String.Equals(availableUpdate.SHA256, installedFingerprint, StringComparison.OrdinalIgnoreCase);
                string result = sameVersion ? UiText.T("运行程序与已安装文件相同") : StableWindows.Verified(availableUpdate.SHA256)!=null ? (availableUpdate.Version+UiText.T(" · 官方运行程序指纹一致")) : (availableUpdate.Version==null?UiText.T("版本未核验"):availableUpdate.Version+UiText.T(" · 导入包标签，未核验"));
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
                if (busy) Say(UiText.T("更新包已识别。退出游戏后即可安装。"), false);
            }
            catch (Exception e) { Say(UiText.T("无法导入更新。") + e.Message, true); }
            finally { updating = false; UpdateControls(); }
        }

        private async void InstallUpdate()
        {
            if (updating || availableUpdate == null) return;
            var update = availableUpdate;
            var expected = installedFingerprint;
            await ChangeRuntime(() => update.Install(game, expected), UiText.T("运行库已更新。原版本可通过“恢复上一版”取回。"));
        }

        private async void RestoreUpdate()
        {
            if (updating) return;
            if (MessageBox.Show(this, UiText.T("恢复更新前的 Larp 运行库及已备份的配套文件？"), Title, MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            await ChangeRuntime(() => RuntimeUpdate.Restore(game), UiText.T("已恢复上一版运行库。"));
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
                if (changed && detectedScript==ScriptKind.Enhanced && installedFromPackage && !builtInLanguage && !File.Exists(game.RuntimePath(true))) runtime.SelectedIndex = 1;
                availableUpdate = null;
                Say(changed ? status : UiText.T("这份文件已经安装。"), false);
            }
            catch (Exception e) { Say(e.Message, true); }
            finally { updating = false; UpdateControls(); }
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
            RefreshFrameReadout(text);
            if (text == lastLog) return;
            lastLog = text;
            log.Text = text.Length == 0 ? UiText.T("启动游戏后，运行日志会出现在这里。") : text;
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
                Say(time.LocalDateTime.ToString("MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + reason, true);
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

        private void RefreshFolder()
        {
            folderText.Text = GameFiles.ValidGame(gameDirectory) ? gameDirectory : UiText.T("尚未选择游戏目录");
            folderText.ToolTip = gameDirectory;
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
            RefreshFolder();
            UpdateControls();
            Say(UiText.T("游戏目录已保存。"), false);
        }

        private void ReadSettings()
        {
            if ((pending.Count != 0 || HomeSessionDirty()) && MessageBox.Show(this, UiText.T("放弃未保存的设置并重新读取？"),
                Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            pending.Clear();homeDraft=null;homeTier=-1;ReadHomeChoice();
            baseline = game.ReadGraphics();
            frameOverride = game.FrameOverride();
            gameDirectory = game.GameDirectory();
            ReadInstalledRuntime();
            ReadPromptStyle();
            profiles = game.Saves.List();
            RefreshFolder();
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
            if (pending.Count == 0 && !(homeTier>=0 && OwnsDraft())) return;
            RequireIdle();
            if(homeTier>=0 && OwnsDraft())GraphicsPresets.Apply(game,HomeTier[homeTier],baseline,options);else game.SaveGraphics(options, baseline, pending);
            homeDraft=null;homeTier=-1;
            pending.Clear();
            baseline = game.ReadGraphics();
            UpdateControls();
            if (tab == 1 && rememberedScope == 3) FillAdvanced();
            Say(UiText.T("画面设置已保存，下次启动时读取。"), false);
        }

        private void ClearOverride()
        {
            RequireIdle();
            game.ClearFrameOverride();
            frameOverride = game.FrameOverride();
            SelectTab(tab);
            Say(UiText.T("已交由 F10 和画面设置控制帧率。"), false);
        }

        private void Launch()
        {
            if (updating || backingUpSave) return;
            RequireIdle();
            var before=detectedScript;
            ReadInstalledRuntime();
            if(before!=detectedScript)throw new IOException(UiText.T("启动脚本已变化。请检查语言及按键选项，再重新启动。"));
            bool chinese = WantsChinese;
            game.CheckBeforeLaunch(gameDirectory, chinese && !builtInLanguage);
            var info = game.LaunchInfo(chinese,console.SelectedIndex==1,intro.IsChecked==true,builtInLanguage,namedHome>=0);
            if(namedHome>=0 || savedNamedHome>=0){CheckHomeSnapshot();SaveHome();}else ApplyChanges();
            game.SetGameDirectory(gameDirectory);
            launchedAt = DateTimeOffset.UtcNow;
            launchProcess = Process.Start(info);
            busy = true;
            UpdateControls();
            Say(UiText.T("Larp 正在启动。可在“日志与目录”查看加载进度。"), false);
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
                Say(reason + UiText.T("。详情见“日志与目录”。"), true);
            else if (code.HasValue && code.Value != 0)
                Say(UiText.T("Larp 异常退出（0x") + code.Value.ToString("X8", CultureInfo.InvariantCulture) + UiText.T("）。详情见“日志与目录”。"), true);
            else
                Say(UiText.T("游戏会话已结束，可在“日志与目录”查看记录。"), false);
        }

        private void UpdateControls()
        {
            string saveId = game.SaveProfileId;
            bool validSave = SaveLibrary.IsId(saveId) && game.Saves.Ready(saveId);
            bool ready = validSave && GameFiles.ValidGame(gameDirectory) && File.Exists(game.ScriptPath) &&
                (detectedScript==ScriptKind.Stock124 || detectedScript==ScriptKind.Enhanced) && File.Exists(game.RuntimePath(WantsChinese && !builtInLanguage));
            sessionText.Text = busy ? UiText.T("●  游戏正在运行或加载") : ready ? UiText.T("●  可启动") :
                validSave ? UiText.T("●  请检查游戏目录和版本") : UiText.T("●  请重新选择存档");
            sessionText.Foreground = Brush(busy ? "AccentInk" : ready ? "Success" : "Muted");
            launch.Content = busy ? UiText.T("游戏运行中") : UiText.T("启动游戏");
            launch.IsEnabled = !updating && !backingUpSave && !busy && ready;
            browse.IsEnabled = !busy;
            save.IsEnabled = !busy && pending.Count > 0;
            if (unlock != null) {unlock.IsEnabled = !busy && detectedScript==ScriptKind.Enhanced;if(detectedScript==ScriptKind.Stock124)unlock.ToolTip=UiText.T("标准脚本只接受 30、40 或 60，不可写入 default。");}
            if (busy && pending.Count > 0) changesText.Text = UiText.T("关闭游戏后可保存 ") + pending.Count.ToString(CultureInfo.InvariantCulture) + UiText.T(" 项修改");
            else changesText.Text = pending.Count == 0 ? UiText.T("已读取当前配置") : pending.Count.ToString(CultureInfo.InvariantCulture) + UiText.T(" 项未保存");
            UpdateVersionControls();
            RefreshSaveControls();
            RefreshTierState();RefreshHomeState();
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
            else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
            {
                Try(tab == HomeTab ? (Action)SaveHome : tab == AppearanceTab ? (Action)CommitAppearance : ApplyChanges);
                e.Handled = true;
            }
            else if (e.Key == Key.F5)
            {
                Try(tab == AppearanceTab ? (Action)RevertAppearance : tab == 2 ? (Action)RefreshLog : ReadSettings);
                e.Handled = true;
            }
        }


        private void SwitchUiLanguage()
        {
            if (busy || updating || saveBusy || backingUpSave || pending.Count != 0 || HomeSessionDirty() || LookDirty)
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
            if (updating || saveBusy)
            {
                e.Cancel = true;
                Say(updating ? UiText.T("请等待当前更新操作完成。") : UiText.T("请等待存档处理完成。"), false);
                return;
            }
            if (pending.Count == 0 && !HomeSessionDirty()) return;
            e.Cancel = MessageBox.Show(this, UiText.T("有未保存的配置。放弃修改并关闭启动器？"),
                Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes;
        }
    }
}
