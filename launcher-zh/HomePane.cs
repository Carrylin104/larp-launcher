using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LarpLauncher
{
    internal sealed partial class LauncherWindow
    {
        private const int HomeTab = 6;
        private readonly Button[] homeCards = new Button[HomePreset.All.Length];
        private readonly TextBlock[] homeCardState = new TextBlock[HomePreset.All.Length];
        private readonly TextBlock[] homeFrameHints = new TextBlock[HomePreset.All.Length];
        private readonly TextBlock[] homeValues = new TextBlock[4];
        private Button segSeriesX, segSeriesS;
        private TextBlock homeRec, homeHeroSummary, homeSaveSummary, homeGraphicsSummary, homeRuntimeSummary;
        private Border homeSessionSummary;
        private Button homeSetupAction;

        private sealed class ThemeStyle
        {
            internal string Art = "dusk-shore";
            internal string DisplayTitle = "Grand Theft Auto VI";
            internal string DisplayFont = "Segoe UI Variable Display, Segoe UI";
            internal FontWeight DisplayWeight = FontWeights.SemiBold;
            internal Brush HeroFill;
            internal Color Scrim = Html("141623");
            internal Color TitleInk = Html("F9F3F6");
            internal Color DetailInk = Html("E6D5E1");
            internal double ButtonCorner = 7, PrimaryCorner = 7, HeroCorner = 14;
            internal bool Paper, MonochromePhoto, OutlinePrimary;
        }

        private static readonly ThemeStyle ClassicThemeStyle = new ThemeStyle();
        // Adapt the corresponding awesome-design-md brand studies to the launcher shell.
        private static readonly Dictionary<string, ThemeStyle> ThemeStyles = new Dictionary<string, ThemeStyle>
        {
            { "playstation", new ThemeStyle { Art = "abyss-glow", Scrim = Html("10243C"), TitleInk = Colors.White,
                DetailInk = Html("BDCEE6"), DisplayWeight = FontWeights.Normal, ButtonCorner = 10, PrimaryCorner = 24, HeroCorner = 16 } },
            { "ferrari", new ThemeStyle { Scrim = Html("181818"), TitleInk = Colors.White, DetailInk = Html("DFD5D4"),
                DisplayFont = "Bahnschrift, Segoe UI", ButtonCorner = 0, PrimaryCorner = 0, HeroCorner = 0 } },
            { "wired", new ThemeStyle { Art = "quiet-blueprint", Scrim = Colors.White, TitleInk = Colors.Black,
                DetailInk = Html("454545"), DisplayFont = "Georgia, Segoe UI", DisplayWeight = FontWeights.Normal,
                ButtonCorner = 0, PrimaryCorner = 0, HeroCorner = 0, Paper = true } },
            { "deepseek", new ThemeStyle { DisplayFont = "Montserrat, Segoe UI Variable Display, Segoe UI",
                DisplayWeight = FontWeights.Normal, TitleInk = Html("152443"), DetailInk = Html("38516E"),
                ButtonCorner = 16, PrimaryCorner = 24, HeroCorner = 24, HeroFill = HeroColorField("EBF2F9",
                    HeroGlow("BECFEA", 0.88, 0.22, 0.63, 1.08), HeroGlow("FFFFFF", 0.86, 0.92, 0.41, 0.65)) } },
            { "stripe", new ThemeStyle { DisplayWeight = FontWeights.Light, TitleInk = Html("0D253D"), DetailInk = Html("273951"),
                ButtonCorner = 10, PrimaryCorner = 24, HeroCorner = 8, HeroFill = HeroColorField("F6F9FC",
                    HeroGlow("A6A4FC", 0.70, 0.17, 0.30, 1.15), HeroGlow("FFBAA4", 1.00, 0.13, 0.29, 1.04),
                    HeroGlow("F5ABD5", 0.87, 0.89, 0.32, 0.77)) } },
            { "spacex", new ThemeStyle { DisplayTitle = "GRAND THEFT AUTO VI", DisplayFont = "Bahnschrift SemiCondensed, Arial Narrow, Segoe UI",
                DisplayWeight = FontWeights.Bold, TitleInk = Colors.White, DetailInk = Html("F0F0FA"),
                ButtonCorner = 4, PrimaryCorner = 32, HeroCorner = 4, MonochromePhoto = true, OutlinePrimary = true } },
            { "binance", new ThemeStyle { DisplayWeight = FontWeights.Bold, TitleInk = Html("EAECEF"), DetailInk = Html("BFC6CF"),
                ButtonCorner = 6, PrimaryCorner = 6, HeroCorner = 8,
                HeroFill = HeroColorField("181A20", HeroGlow("68551E", 0.88, 0.47, 0.52, 1.26)) } },
            { "apple", new ThemeStyle { Scrim = Html("F5F5F7"), TitleInk = Html("1D1D1F"), DetailInk = Html("404046"),
                DisplayFont = "SF Pro Display, Segoe UI Variable Display, Segoe UI",
                ButtonCorner = 11, PrimaryCorner = 24, HeroCorner = 0, Paper = true } },
            { "1win", new ThemeStyle { DisplayFont = "Inter, Segoe UI Variable Display, Segoe UI",
                DisplayWeight = FontWeights.ExtraBold, TitleInk = Html("F0F2F5"), DetailInk = Html("CAD5E4"),
                ButtonCorner = 10, PrimaryCorner = 10, HeroCorner = 16, HeroFill = HeroColorField("20242A",
                    HeroGlow("1570D9", 0.91, 0.20, 0.46, 1.15), HeroGlow("137445", 1.00, 1.03, 0.41, 0.82)) } }
        };

        private static Brush HeroColorField(string background, params RadialGradientBrush[] glows)
        {
            var extent = new RectangleGeometry(new Rect(0, 0, 1, 1));
            var layers = new DrawingGroup();
            layers.Children.Add(new GeometryDrawing(new SolidColorBrush(Html(background)), null, extent));
            foreach (var glow in glows) layers.Children.Add(new GeometryDrawing(glow, null, extent));
            var brush = new DrawingBrush(layers) { Stretch = Stretch.Fill };
            brush.Freeze();
            return brush;
        }

        private static RadialGradientBrush HeroGlow(string color, double x, double y, double radiusX, double radiusY)
        {
            var tone = Html(color);
            var center = new Point(x, y);
            return new RadialGradientBrush(tone, Color.FromArgb(0, tone.R, tone.G, tone.B))
            {
                Center = center, GradientOrigin = center, RadiusX = radiusX, RadiusY = radiusY
            };
        }

        private static ThemeStyle GetThemeStyle(string id)
        {
            ThemeStyle style;
            return ThemeStyles.TryGetValue(id, out style) ? style : ClassicThemeStyle;
        }

        private HomeMachine homeMachine;
        private bool machineStarted;
        private Dictionary<string, string> homeDraft;
        private ISet<string> homeMultiFrameBackends;
        private int homeTier = -1;
        private readonly HashSet<string> expandedHomeSections = new HashSet<string>();

        private bool OwnsDraft()
        {
            return homeDraft != null && pending.Count == homeDraft.Count &&
                pending.All(pair => homeDraft.ContainsKey(pair.Key) && homeDraft[pair.Key] == pair.Value);
        }

        private void ApplyHomeCard(int index)
        {
            if (index < 0 || index >= HomePreset.All.Length) return;
            RequireIdle();
            if (updating || saveBusy || backingUpSave) throw new IOException(UiText.T("启动器正忙，请稍后套用。"));
            if (pending.Count > 0 && !OwnsDraft())
                throw new IOException(UiText.T("画面页还有其他未保存修改，请先保存或重新读取。"));
            var current = game.ReadGraphics();
            if (current.SourcePath != baseline.SourcePath || current.Original != baseline.Original)
                throw new IOException(UiText.T("画面配置已变化，请在画面设置中重新读取后再选。"));
            var preset = HomePreset.All[index];
            var changes = preset.Changes(baseline, options, homeMultiFrameBackends);
            if (preset.IsUltimate && !ConfirmUltimate()) return;
            LaunchOptionEdit frame = null;
            if (preset.FrameRate != null)
            {
                frame = game.LoadLaunchOptionEdit(UsesSeparateChineseRuntime);
                if (frame.File.Document.GetEntry("frame_rate") == preset.FrameRate) frame = null;
            }

            pending.Clear();
            foreach (var pair in changes) pending.Add(pair.Key, pair.Value);
            homeDraft = changes;
            sessionPersonalPreset = null;
            homeTier = index;
            homeFrameSource = frame;
            homeFrameTarget = frame == null ? null : preset.FrameRate;
            pickingHome = true;
            try
            {
                console.SelectedIndex = preset.SeriesS ? 1 : 0;
                namedHome = index;
            }
            finally { pickingHome = false; }
            UpdateControls();
            Say(UiText.T("已选") + " " + preset.Name + (UiText.English ? ". " : "。 ") + changes.Count + " " + UiText.T("项画面改动待保存。") +
                (frame == null ? "" : " " + UiText.T("60 FPS 启动上限待保存。")), false);
        }

        private void LoadMachine()
        {
            var ui = Dispatcher;
            Task.Run((Func<HomeMachine>)HomeMachine.Read).ContinueWith(task =>
            {
                var result = task.Status == TaskStatus.RanToCompletion ? task.Result : new HomeMachine();
                if (ui.HasShutdownStarted || ui.HasShutdownFinished) return;
                try { ui.BeginInvoke(new Action(delegate { homeMachine = result; RefreshHomeState(); })); }
                catch (InvalidOperationException) { }
            });
        }

        private TextBlock HomeText(string value, double size, string color, bool strong = false)
        {
            var label = Text(value, size, color, strong);
            label.TextWrapping = TextWrapping.Wrap;
            label.VerticalAlignment = VerticalAlignment.Center;
            return label;
        }

        private UIElement HomePane()
        {
            homeMultiFrameBackends = game.ReadMultiFrameBackends();
            var body = new StackPanel { Margin = new Thickness(0, 0, 4, 12), MaxWidth = 1160 };
            body.Children.Add(HomeHeroCard());
            setupGuide = BuildSetupGuide();
            body.Children.Add(setupGuide);
            homeSessionSummary = HomeSessionSummary();
            body.Children.Add(homeSessionSummary);
            body.Children.Add(HomePresetCard());
            body.Children.Add(HomeSection("launch", EditorField.L("启动设置", "Launch settings"), HomeLaunchSettings()));
            body.Children.Add(HomeSection("presets", UiText.T("自定义预设"), PersonalPresetsPanel()));
            body.Children.Add(HomeSection("hardware", EditorField.L("本机硬件", "System hardware"), HomeHardwarePanel()));

            if (!machineStarted) { machineStarted = true; LoadMachine(); }
            return Scroll(body);
        }

        private Border HomeSection(string key, string title, UIElement body)
        {
            var section = Disclosure(title, body);
            section.IsExpanded = expandedHomeSections.Contains(key);
            section.Expanded += (sender, e) => expandedHomeSections.Add(key);
            section.Collapsed += (sender, e) => expandedHomeSections.Remove(key);
            return Card(section, new Thickness(12, 7, 12, 7), new Thickness(0, 0, 0, 8));
        }

        private Expander Disclosure(string title, UIElement body)
        {
            var section = new Expander
            {
                Header = Text(title, 14, "Text", true),
                Content = body,
                Padding = new Thickness(20, 10, 4, 6)
            };
            AutomationProperties.SetName(section, title);
            return section;
        }

        private static void AddHomeHeroBackdrop(Grid scene, ThemeStyle design, CornerRadius corner)
        {
            if (design.HeroFill != null)
            {
                scene.Children.Add(new Border { Background = design.HeroFill, CornerRadius = corner });
                return;
            }
            var artwork = GalleryAssets.Get(design.Art, false);
            if (design.MonochromePhoto)
            {
                artwork = new FormatConvertedBitmap((BitmapSource)artwork, PixelFormats.Gray8, null, 0);
                scene.Background = Brushes.Black;
            }
            scene.Children.Add(new Border
            {
                CornerRadius = corner,
                Background = new ImageBrush(artwork)
                {
                    Stretch = Stretch.UniformToFill,
                    AlignmentX = AlignmentX.Right,
                    AlignmentY = AlignmentY.Center,
                    Opacity = design.MonochromePhoto ? 0.74 : 1
                }
            });
            if (design.MonochromePhoto) return;
            var tone = design.Scrim;
            var shade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            shade.GradientStops.Add(new GradientStop(tone, 0));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(235, tone.R, tone.G, tone.B), design.Paper ? 0.54 : 0.40));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(72, tone.R, tone.G, tone.B), 0.83));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(22, tone.R, tone.G, tone.B), 1));
            scene.Children.Add(new Border { Background = shade, CornerRadius = corner });
        }

        private Border HomeHeroCard()
        {
            var design = GetThemeStyle(ThemeIds[draftTheme]);
            var scene = new Grid { MinHeight = 177, ClipToBounds = true };
            AddHomeHeroBackdrop(scene, design, new CornerRadius(design.HeroCorner));
            var copy = new StackPanel { Margin = new Thickness(28, 21, 27, 23), MaxWidth = 580,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            var title = HomeText(design.DisplayTitle, 36, "Text", true);
            title.Foreground = new SolidColorBrush(design.TitleInk);
            title.FontFamily = new FontFamily(design.DisplayFont);
            title.FontWeight = design.DisplayWeight;
            copy.Children.Add(title);
            homeHeroSummary = HomeText("", 13, "Muted");
            homeHeroSummary.Foreground = new SolidColorBrush(design.DetailInk);
            homeHeroSummary.Margin = new Thickness(0, 5, 0, 0);
            copy.Children.Add(homeHeroSummary);

            var actions = new WrapPanel { Margin = new Thickness(0, 15, 0, 0) };
            Detach(launch);
            launch.Width = Double.NaN;
            launch.MinWidth = 140;
            launch.Margin = new Thickness(0, 0, 10, 3);
            actions.Children.Add(launch);
            homeSetupAction = Button(EditorField.L("启动准备", "Launch setup"), ToggleHomeSetup, "SubtleBtn");
            homeSetupAction.MinHeight = 40;
            homeSetupAction.Padding = new Thickness(13, 4, 13, 4);
            homeSetupAction.Margin = new Thickness(0, 0, 0, 3);
            actions.Children.Add(homeSetupAction);
            copy.Children.Add(actions);
            scene.Children.Add(copy);
            var banner = new Border { Child = scene, Margin = new Thickness(0, 0, 0, 14) };
            AutomationProperties.SetAutomationId(banner, "HomeLaunchBanner");
            return banner;
        }

        private Border HomeSessionSummary()
        {
            var cells = new UniformGrid { Columns = 3 };
            cells.SizeChanged += delegate
            {
                int columns = cells.ActualWidth < 610 ? 1 : 3;
                if (cells.Columns != columns) cells.Columns = columns;
            };
            cells.Children.Add(HomeSummaryLink(EditorField.L("当前存档", "Active save"),
                "HomeActiveSave", SavesTab, out homeSaveSummary));
            cells.Children.Add(HomeSummaryLink(UiText.T("画面设置"),
                "HomeGraphicsSummary", 0, out homeGraphicsSummary));
            cells.Children.Add(HomeSummaryLink(EditorField.L("Larp 运行库", "Larp runtime"),
                "HomeRuntimeSummary", VersionsTab, out homeRuntimeSummary));
            return Card(cells, new Thickness(5), new Thickness(0, 0, 0, 21));
        }

        private Button HomeSummaryLink(string title, string id, int destination, out TextBlock value)
        {
            var tile = new StackPanel();
            tile.Children.Add(Text(title, 12, "Muted"));
            value = Text("", 14, "Text", true);
            value.Margin = new Thickness(0, 4, 0, 0);
            value.TextTrimming = TextTrimming.CharacterEllipsis;
            tile.Children.Add(value);
            var content = new DockPanel { LastChildFill = true };
            var next = NavIcon("M 6,4 L 10,8 L 6,12");
            next.Margin = new Thickness(9, 0, 0, 0);
            DockPanel.SetDock(next, Dock.Right);
            content.Children.Add(next);
            content.Children.Add(tile);
            var button = Button("", () => SelectTab(destination), "Nav");
            button.Content = content;
            button.MinHeight = 52;
            button.Padding = new Thickness(14, 6, 14, 6);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            AutomationProperties.SetName(button, title);
            AutomationProperties.SetAutomationId(button, id);
            button.SetBinding(AutomationProperties.HelpTextProperty, new Binding("Text") { Source = value });
            return button;
        }

        private UIElement HomeLaunchSettings()
        {
            var stack = new StackPanel();
            var row = new WrapPanel();
            var promptCaption = HomeText(UiText.T("按键提示"), 13, "Text", true);
            promptCaption.Margin = new Thickness(0, 0, 10, 6);
            row.Children.Add(promptCaption);
            Detach(prompts);
            prompts.MinWidth = 152;
            prompts.Margin = new Thickness(0, 0, 10, 6);
            row.Children.Add(prompts);
            Detach(applyPrompt);
            applyPrompt.Margin = new Thickness(0, 0, 10, 6);
            row.Children.Add(applyPrompt);
            Detach(intro);
            intro.Margin = new Thickness(0, 5, 0, 6);
            row.Children.Add(intro);
            stack.Children.Add(row);
            Detach(promptHint);
            promptHint.Margin = new Thickness(0, 2, 0, 14);
            stack.Children.Add(promptHint);

            var tools = new WrapPanel();
            AddTool(tools, UiText.T("启动参数"), ShowLaunchOptionEditor);
            AddTool(tools, EditorField.L("输入与手柄设置", "Input and controller settings"), ShowControlsEditor);
            AddTool(tools, EditorField.L("显示、HDR 和 F9 浮窗", "Display, HDR and F9 overlay"), () => ShowRuntimeTuning(false));
            AddTool(tools, EditorField.L("桌面与自动备份", "Desktop and automatic backups"), ShowDesktopOptions);
            AddTool(tools, EditorField.L("创建桌面快捷方式", "Create desktop shortcut"), CreateLaunchShortcut);
            AddTool(tools, EditorField.L("快捷安装到游戏目录", "Quick install to game folder"), OpenQuickInstallManual);
            homeRestoreUpdate = Button(EditorField.L("回退上一版", "Roll back runtime"), RestoreUpdate, "SubtleBtn");
            homeRestoreUpdate.Margin = new Thickness(0, 0, 6, 6);
            tools.Children.Add(homeRestoreUpdate);
            stack.Children.Add(tools);
            var hotkeys = HomeText(EditorField.L("游戏内快捷键  F9 性能 / F10 画面 / F4 修改器",
                "In-game shortcuts   F9 Performance / F10 Display / F4 Trainer"), 12, "Muted");
            hotkeys.Margin = new Thickness(0, 8, 0, 0);
            stack.Children.Add(hotkeys);
            return stack;
        }

        private UIElement HomeHardwarePanel()
        {
            var list = new Grid();
            list.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
            list.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            string[] labels = { UiText.T("显卡"), UiText.T("处理器"), UiText.T("内存"), UiText.T("显示") };
            for (int i = 0; i < labels.Length; i++)
            {
                list.RowDefinitions.Add(Row(false));
                var label = HomeText(labels[i], 12, "Muted");
                label.Margin = new Thickness(0, 0, 10, 7);
                Add(list, label, i, 0);
                homeValues[i] = HomeText(UiText.T("检测中…"), 13, "Text");
                homeValues[i].Margin = new Thickness(0, 0, 0, 7);
                Add(list, homeValues[i], i, 1);
            }
            return list;
        }

        private UIElement HomePresetCard()
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 18) };
            var head = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 12) };
            var segment = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            segSeriesX = Button("Series X", delegate { console.SelectedIndex = 0; }, "SegBtn");
            segSeriesS = Button("Series S", delegate { console.SelectedIndex = 1; }, "SegBtn");
            segment.Children.Add(segSeriesX);
            segment.Children.Add(segSeriesS);
            var switcher = new Border
            {
                Child = segment, Padding = new Thickness(3), Background = Brush("Input"),
                BorderBrush = Brush("Rule"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0)
            };
            DockPanel.SetDock(switcher, Dock.Right);
            head.Children.Add(switcher);
            head.Children.Add(HomeText(UiText.T("画面预设"), 20, "Text", true));
            panel.Children.Add(head);

            var cards = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, -10, 0) };
            panel.Children.Add(cards);
            cards.SizeChanged += delegate
            {
                int columns = cards.ActualWidth < 480 ? 1 : 2;
                if (cards.Columns != columns) cards.Columns = columns;
            };
            for (int i = 0; i < HomePreset.All.Length; i++)
            {
                int index = i;
                var preset = HomePreset.All[i];
                var button = Button("", delegate { ApplyHomeCard(index); });
                homeCards[i] = button;
                button.Padding = preset.IsUltimate ? new Thickness(15, 10, 15, 10) : new Thickness(15, 12, 15, 12);
                button.Margin = preset.IsUltimate ? new Thickness(0, 0, 0, 6) : new Thickness(0, 0, 10, 9);
                button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                button.VerticalContentAlignment = VerticalAlignment.Top;

                var tile = new StackPanel();
                var heading = new DockPanel { LastChildFill = true };
                homeCardState[i] = HomeText("", 11.5, "AccentInk", true);
                homeCardState[i].Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(homeCardState[i], Dock.Right);
                heading.Children.Add(homeCardState[i]);
                heading.Children.Add(HomeText(preset.Mode, 15, "Text", true));
                tile.Children.Add(heading);

                if (!preset.IsUltimate)
                {
                    var detail = HomeText(preset.FrameRate == null
                        ? EditorField.L("保留更多水面、阴影和光照细节", "Keep more detail in water, shadows, and lighting")
                        : EditorField.L("适当降低特效，给帧率留出余量", "Reduce some effects to leave room for higher frame rates"), 12, "Muted");
                    detail.Margin = new Thickness(0, 4, 0, 0);
                    tile.Children.Add(detail);
                }
                homeFrameHints[i] = HomeText("", 12, "Muted");
                homeFrameHints[i].Margin = new Thickness(0, 4, 0, 0);
                tile.Children.Add(homeFrameHints[i]);
                button.Content = tile;
                AutomationProperties.SetName(button, preset.Name);
                if (preset.IsUltimate) panel.Children.Add(button);
                else cards.Children.Add(button);
            }

            var below = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 2, 0, 0) };
            disableHomeStart = Button(UiText.T("切回常规启动"), ClearNamedHome, "SubtleBtn");
            disableHomeStart.ToolTip = UiText.T("已保存的帧率上限可在启动参数里修改。");
            disableHomeStart.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(disableHomeStart, Dock.Right);
            below.Children.Add(disableHomeStart);
            homeRec = HomeText("", 12, "Muted");
            below.Children.Add(homeRec);
            panel.Children.Add(below);
            return panel;
        }

        private void RefreshHomeState()
        {
            if (tab != HomeTab || homeHeroSummary == null) return;
            bool seriesS = console.SelectedIndex == 1;
            bool idle = !busy && !updating && !saveBusy && !backingUpSave;
            segSeriesX.Style = (Style)FindResource(seriesS ? "SegBtn" : "ActiveSegBtn");
            segSeriesS.Style = (Style)FindResource(seriesS ? "ActiveSegBtn" : "SegBtn");
            segSeriesX.IsEnabled = segSeriesS.IsEnabled = idle;

            string resolution = DraftValue("resolution");
            string displayResolution = resolution == "default" ? EditorField.L("默认分辨率", "Default resolution") : Display(resolution);
            homeSessionSummary.Visibility = gameReady && runtimeReady ? Visibility.Visible : Visibility.Collapsed;
            string generation = Display(DraftValue("frame_generation")).Replace('x', '×');
            homeGraphicsSummary.Text = displayResolution + "  /  " + EditorField.L("帧生成 ", "Frame generation ") + generation;
            homeRuntimeSummary.Text = installedLabel ?? StableWindows.Describe(detectedScript);
            homeGraphicsSummary.ToolTip = homeGraphicsSummary.Text;
            homeRuntimeSummary.ToolTip = homeRuntimeSummary.Text;

            var machine = homeMachine;
            int suggest = machine == null ? -1 : machine.Suggest();
            if (machine != null)
            {
                string[] values = { machine.Gpu, machine.Cpu, machine.Ram, machine.Screen };
                for (int i = 0; i < homeValues.Length; i++)
                    homeValues[i].Text = values[i];
            }
            homeRec.Visibility = suggest >= 0 && HomePreset.All[suggest].SeriesS != seriesS ? Visibility.Visible : Visibility.Collapsed;
            if (suggest >= 0)
                homeRec.Text = EditorField.L("硬件推荐 ", "Recommended for this PC: ") + HomePreset.All[suggest].Name;
            int active = OwnsDraft() ? homeTier : -1;
            if (active < 0 && namedHome >= 0 && pending.Count == 0 && HomePreset.All[namedHome].Matches(baseline, frameOverride, homeMultiFrameBackends))
                active = namedHome;
            disableHomeStart.Visibility = namedHome >= 0 ? Visibility.Visible : Visibility.Collapsed;
            disableHomeStart.IsEnabled = namedHome >= 0 && idle;
            for (int i = 0; i < homeCards.Length; i++)
            {
                Button button = homeCards[i];
                HomePreset preset = HomePreset.All[i];
                bool chosen = active == i && preset.SeriesS == seriesS;
                button.Visibility = preset.IsUltimate || preset.SeriesS == seriesS ? Visibility.Visible : Visibility.Collapsed;
                string frameHint = preset.IsUltimate
                    ? EditorField.L("Series X · 4K · DLSS 帧生成 4×", "Series X · 4K · DLSS frame generation 4×")
                    : UiText.T("推荐帧生成") + " " + preset.FrameGeneration(baseline, homeMultiFrameBackends).Replace('x', '×');
                homeFrameHints[i].Text = frameHint + (preset.FrameRate == null ? "" :
                    EditorField.L("  /  上限 ", "  /  Cap ") + preset.FrameRate + " FPS");
                homeFrameHints[i].Foreground = Brush(chosen ? "AccentInk" : "Muted");
                button.ToolTip = preset.Detail + "\n" + frameHint + "\n" + preset.FrameHint;
                AutomationProperties.SetHelpText(button, (string)button.ToolTip);
                button.IsEnabled = idle && (pending.Count == 0 || OwnsDraft());
                button.Background = Brush(chosen ? "AccentWash" : "Surface");
                button.BorderBrush = Brush(chosen ? "Accent" : "Rule");
                string state = chosen ? UiText.T("已选") : namedHome == i ? UiText.T("主机模式已选") : suggest == i ? UiText.T("推荐") : "";
                homeCardState[i].Text = state;
                homeCardState[i].Visibility = state.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                homeCardState[i].Foreground = Brush(!chosen && namedHome != i && suggest == i ? "Success" : "AccentInk");
                AutomationProperties.SetItemStatus(button, state);
            }
        }
    }
}
