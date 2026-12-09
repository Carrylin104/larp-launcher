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
using System.Windows.Media;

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
        private TextBlock homeRec, homeHeroSummary;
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
            if (!QuickInstaller.IsGameOrLarpDirectory(game.Root))
                body.Children.Add(QuickInstallBanner());
            body.Children.Add(HomeHeroCard());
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

        private Border QuickInstallBanner()
        {
            var dock = new DockPanel { LastChildFill = true };
            var btn = Button(EditorField.L("快捷安装到游戏目录", "Quick install to game folder"), OpenQuickInstallManual, "Primary");
            btn.MinHeight = 30;
            btn.Padding = new Thickness(12, 4, 12, 4);
            btn.FontSize = 12;
            btn.VerticalAlignment = VerticalAlignment.Center;
            btn.Margin = new Thickness(12, 0, 0, 0);
            DockPanel.SetDock(btn, Dock.Right);
            dock.Children.Add(btn);

            var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            copy.Children.Add(HomeText(EditorField.L("当前启动器未位于游戏 / Larp 目录中", "Launcher is not inside a game / Larp folder"), 13, "Text", true));
            var sub = HomeText(EditorField.L("点击右侧按钮可自动定位游戏目录，一键复制启动器与配套脚本并重启。", "Click to auto-detect your game folder, deploy the launcher & adapters, and relaunch."), 11.5, "Muted");
            sub.Margin = new Thickness(0, 2, 0, 0);
            copy.Children.Add(sub);
            dock.Children.Add(copy);

            return new Border
            {
                Child = dock,
                Background = Brush("AccentWash"),
                BorderBrush = Brush("Accent"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 8)
            };
        }

        private Border HomeHeroCard()
        {
            var scene = new Grid { MinHeight = 168 };
            scene.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = new ImageBrush(GalleryAssets.Get("dusk-shore", false))
                {
                    Stretch = Stretch.UniformToFill,
                    AlignmentX = AlignmentX.Right,
                    AlignmentY = AlignmentY.Center
                }
            });
            var night = Color.FromRgb(20, 22, 35);
            var shade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            shade.GradientStops.Add(new GradientStop(night, 0));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(235, night.R, night.G, night.B), 0.40));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(72, night.R, night.G, night.B), 0.83));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(22, night.R, night.G, night.B), 1));
            scene.Children.Add(new Border { Background = shade, CornerRadius = new CornerRadius(14) });

            var copy = new StackPanel { Margin = new Thickness(24, 22, 22, 21), VerticalAlignment = VerticalAlignment.Center };
            var title = HomeText("Grand Theft Auto VI", 34, "Text", true);
            title.Foreground = new SolidColorBrush(Color.FromRgb(249, 243, 246));
            title.FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");
            copy.Children.Add(title);
            homeHeroSummary = HomeText("", 13, "Muted");
            homeHeroSummary.Foreground = new SolidColorBrush(Color.FromRgb(230, 213, 225));
            homeHeroSummary.Margin = new Thickness(0, 4, 0, 15);
            copy.Children.Add(homeHeroSummary);

            var actions = new WrapPanel();
            Detach(launch);
            launch.Width = Double.NaN;
            launch.MinWidth = 120;
            launch.Margin = new Thickness(0, 0, 10, 4);
            actions.Children.Add(launch);
            homeRestoreUpdate = Button(EditorField.L("回退上一版", "Roll back runtime"), RestoreUpdate, "SubtleBtn");
            homeRestoreUpdate.MinHeight = 40;
            homeRestoreUpdate.Padding = new Thickness(13, 5, 13, 5);
            homeRestoreUpdate.Margin = new Thickness(0, 0, 8, 4);
            actions.Children.Add(homeRestoreUpdate);
            copy.Children.Add(actions);
            scene.Children.Add(copy);
            return new Border { Child = scene, Margin = new Thickness(0, 0, 0, 22) };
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
                    var detail = HomeText(preset.Detail, 12, "Muted");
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
            homeHeroSummary.Text = String.Join("  ·  ", new[] {
                seriesS ? "Xbox Series S" : "Xbox Series X", displayResolution,
                EditorField.L("帧生成 ", "Frame generation ") + Display(DraftValue("frame_generation"))
            });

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
