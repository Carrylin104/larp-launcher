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

namespace LarpLauncher
{
    internal sealed partial class LauncherWindow
    {
        private const int HomeTab = 6;
        private readonly Button[] homeCards = new Button[HomePreset.All.Length];
        private readonly TextBlock[] homeCardState = new TextBlock[HomePreset.All.Length];
        private readonly Border[] homeCardStateBadge = new Border[HomePreset.All.Length];
        private readonly TextBlock[] homeFrameHints = new TextBlock[HomePreset.All.Length];
        private readonly TextBlock[] homeValues = new TextBlock[4];
        private Button segSeriesX, segSeriesS;
        private TextBlock homeRec, homeVersion, homeHeroSummary;
        private HomeMachine homeMachine;
        private bool machineStarted;
        private Dictionary<string, string> homeDraft;
        private ISet<string> homeMultiFrameBackends;
        private int homeTier = -1;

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
                try
                {
                    ui.BeginInvoke(new Action(delegate
                    {
                        homeMachine = result;
                        if (darnerWorkspace)
                        {
                            if (refreshDarnerChoices != null) refreshDarnerChoices();
                            UpdateDarnerChrome();
                        }
                        else RefreshHomeState();
                    }));
                }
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
            var body = new StackPanel { Margin = new Thickness(0, 0, 5, 0) };
            if (!QuickInstaller.IsGameOrLarpDirectory(game.Root))
                body.Children.Add(QuickInstallBanner());
            body.Children.Add(HomeHeroCard());
            body.Children.Add(HomePresetCard());

            var bottomRow = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            var personalCard = PersonalPresetsCard();
            var machineCard = MachineCard();
            bottomRow.Children.Add(personalCard);
            bottomRow.Children.Add(machineCard);
            int lastCols = 0;
            Action<double> placeBottom = delegate(double width)
            {
                int cols = width < 640 ? 1 : 2;
                if (lastCols == cols) return;
                lastCols = cols;
                bottomRow.ColumnDefinitions.Clear();
                bottomRow.RowDefinitions.Clear();
                bottomRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                if (cols == 2)
                {
                    bottomRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
                    bottomRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    bottomRow.RowDefinitions.Add(Row(false));
                    Grid.SetRow(personalCard, 0); Grid.SetColumn(personalCard, 0);
                    Grid.SetRow(machineCard, 0); Grid.SetColumn(machineCard, 2);
                }
                else
                {
                    bottomRow.RowDefinitions.Add(Row(false));
                    bottomRow.RowDefinitions.Add(Row(false));
                    Grid.SetRow(personalCard, 0); Grid.SetColumn(personalCard, 0);
                    Grid.SetRow(machineCard, 1); Grid.SetColumn(machineCard, 0);
                }
            };
            placeBottom(Math.Max(0, Width - 280));
            bottomRow.SizeChanged += delegate(object s, SizeChangedEventArgs e) { placeBottom(e.NewSize.Width); };
            body.Children.Add(bottomRow);

            if (!machineStarted) { machineStarted = true; LoadMachine(); }
            return Scroll(body);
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
            var stack = new StackPanel();
            var top = new DockPanel { LastChildFill = true };

            var segWrap = new Border
            {
                Background = Brush("Canvas"),
                BorderBrush = Brush("Rule"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(3),
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(12, 0, 0, 0)
            };
            var segPanel = new StackPanel { Orientation = Orientation.Horizontal };
            segSeriesX = Button("Xbox Series X", delegate { console.SelectedIndex = 0; }, "SegBtn");
            segSeriesS = Button("Xbox Series S", delegate { console.SelectedIndex = 1; }, "SegBtn");
            segPanel.Children.Add(segSeriesX);
            segPanel.Children.Add(segSeriesS);
            segWrap.Child = segPanel;
            DockPanel.SetDock(segWrap, Dock.Right);
            top.Children.Add(segWrap);

            var titleCol = new StackPanel();
            var eyebrow = new TextBlock
            {
                Text = EditorField.L("XBOX SERIES 兼容层 · 启动概览", "XBOX SERIES LAYER · LAUNCH OVERVIEW"),
                FontFamily = MonoFont,
                FontSize = 10,
                Foreground = Brush("AccentInk"),
                Margin = new Thickness(0, 0, 0, 2)
            };
            titleCol.Children.Add(eyebrow);
            var h1 = Text("Grand Theft Auto VI", 18, "Text", true);
            h1.FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable Display, Segoe UI");
            titleCol.Children.Add(h1);
            homeHeroSummary = HomeText("", 12, "Muted");
            homeHeroSummary.Margin = new Thickness(0, 2, 0, 0);
            titleCol.Children.Add(homeHeroSummary);
            top.Children.Add(titleCol);
            stack.Children.Add(top);

            var sep1 = Rule();
            sep1.Margin = new Thickness(0, 8, 0, 7);
            stack.Children.Add(sep1);

            var tools = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            AddTool(tools, UiText.T("启动参数"), ShowLaunchOptionEditor);
            AddTool(tools, EditorField.L("输入与手柄设置", "Input and controller settings"), ShowControlsEditor);
            AddTool(tools, EditorField.L("显示、HDR 和 F9 浮窗", "Display, HDR and F9 overlay"), () => ShowRuntimeTuning(false));
            AddTool(tools, EditorField.L("桌面与自动备份", "Desktop and automatic backups"), ShowDesktopOptions);
            AddTool(tools, EditorField.L("创建桌面快捷方式", "Create desktop shortcut"), CreateLaunchShortcut);
            AddTool(tools, EditorField.L("快捷安装到游戏目录", "Quick install to game folder"), OpenQuickInstallManual);
            stack.Children.Add(tools);

            var controlsRow = new WrapPanel { Margin = new Thickness(0, 2, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var promptCaption = Text(UiText.T("按键提示"), 12, "Muted", true);
            promptCaption.VerticalAlignment = VerticalAlignment.Center;
            promptCaption.Margin = new Thickness(0, 0, 7, 4);
            controlsRow.Children.Add(promptCaption);

            Detach(prompts);
            prompts.MinWidth = 152;
            prompts.MinHeight = 28;
            prompts.Margin = new Thickness(0, 0, 8, 4);
            controlsRow.Children.Add(prompts);

            Detach(applyPrompt);
            applyPrompt.Margin = new Thickness(0, 0, 8, 4);
            controlsRow.Children.Add(applyPrompt);

            Detach(intro);
            intro.Margin = new Thickness(4, 2, 10, 4);
            controlsRow.Children.Add(intro);
            stack.Children.Add(controlsRow);

            Detach(promptHint);
            promptHint.Margin = new Thickness(0, 2, 0, 0);
            stack.Children.Add(promptHint);

            var card = new Border
            {
                Child = stack,
                Background = Brush("Surface"),
                BorderBrush = Brush("ControlBorder"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(15, 10, 15, 9),
                Margin = new Thickness(0, 0, 0, 8)
            };
            return card;
        }

        private Border MachineCard()
        {
            var panel = new StackPanel();
            var heading = new DockPanel();
            var local = HomeText(UiText.T("本机检测 · 不联网"), 11, "Muted");
            DockPanel.SetDock(local, Dock.Right);
            heading.Children.Add(local);
            heading.Children.Add(HomeText(UiText.T("你的机器"), 14, "Text", true));
            panel.Children.Add(heading);

            var tiles = new UniformGrid { Columns = 2, Margin = new Thickness(0, 8, -6, 0) };
            string[] labels = { UiText.T("显卡"), UiText.T("处理器"), UiText.T("内存"), UiText.T("显示") };
            int[] order = { 0, 3, 1, 2 };
            foreach (int idx in order)
            {
                var tileBody = new StackPanel();
                tileBody.Children.Add(Text(labels[idx], 10.5, "Muted"));
                homeValues[idx] = Text(UiText.T("检测中…"), 12, "Text", true);
                homeValues[idx].TextTrimming = TextTrimming.CharacterEllipsis;
                homeValues[idx].Margin = new Thickness(0, 2, 0, 0);
                tileBody.Children.Add(homeValues[idx]);
                var tile = new Border
                {
                    Child = tileBody,
                    Background = Brush("Input"),
                    BorderBrush = Brush("Rule"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(9, 6, 9, 6),
                    Margin = new Thickness(0, 0, 6, 6)
                };
                tiles.Children.Add(tile);
            }
            panel.Children.Add(tiles);

            homeVersion = HomeText("", 11, "Muted");
            homeVersion.FontFamily = MonoFont;
            homeVersion.Margin = new Thickness(0, 2, 0, 0);
            panel.Children.Add(homeVersion);
            return Card(panel, new Thickness(14, 11, 14, 10), new Thickness(0, 0, 0, 8));
        }

        private Border HomePresetCard()
        {
            var panel = new StackPanel();
            var head = new DockPanel { LastChildFill = true };
            disableHomeStart = Button(UiText.T("切回常规启动"), ClearNamedHome, "SubtleBtn");
            disableHomeStart.ToolTip = UiText.T("已保存的帧率上限可在启动参数里修改。");
            DockPanel.SetDock(disableHomeStart, Dock.Right);
            head.Children.Add(disableHomeStart);
            var titleStack = new StackPanel();
            titleStack.Children.Add(HomeText(UiText.T("画面预设"), 14, "Text", true));
            homeRec = HomeText("", 12, "AccentInk", true);
            homeRec.Margin = new Thickness(0, 2, 0, 0);
            titleStack.Children.Add(homeRec);
            head.Children.Add(titleStack);
            panel.Children.Add(head);

            var cards = new UniformGrid { Columns = 2, Margin = new Thickness(0, 9, -7, 0) };
            panel.Children.Add(cards);
            cards.SizeChanged += delegate
            {
                int columns = cards.ActualWidth < 430 ? 1 : 2;
                if (cards.Columns != columns) cards.Columns = columns;
            };
            for (int i = 0; i < HomePreset.All.Length; i++)
            {
                int index = i;
                var preset = HomePreset.All[i];
                var button = Button("", delegate { ApplyHomeCard(index); });
                homeCards[i] = button;
                button.Padding = new Thickness(11, 7, 11, 6);
                button.Margin = new Thickness(0, 0, 7, 6);
                button.HorizontalContentAlignment = HorizontalAlignment.Stretch;

                var tile = new StackPanel();
                var title = new DockPanel { LastChildFill = true };
                homeCardStateBadge[i] = PillBadge("", "AccentInk", "AccentWash", "Accent", out homeCardState[i]);
                homeCardStateBadge[i].Margin = new Thickness(6, 0, 0, 0);
                homeCardStateBadge[i].Visibility = Visibility.Collapsed;
                DockPanel.SetDock(homeCardStateBadge[i], Dock.Right);
                title.Children.Add(homeCardStateBadge[i]);
                title.Children.Add(HomeText(preset.Name, 13, "Text", true));
                tile.Children.Add(title);

                var detail = HomeText(preset.Detail, 11.5, "Muted");
                detail.Margin = new Thickness(0, 3, 0, 6);
                tile.Children.Add(detail);

                var specs = new WrapPanel();
                TextBlock seriesChipText, capChipText;
                specs.Children.Add(SpecChip(preset.SeriesS ? "Series S" : "Series X", out seriesChipText));
                specs.Children.Add(SpecChip("", out homeFrameHints[i]));
                specs.Children.Add(SpecChip(preset.FrameHint, out capChipText));
                tile.Children.Add(specs);

                button.Content = tile;
                button.ToolTip = preset.Detail + "\n" + preset.FrameHint;
                AutomationProperties.SetName(button, preset.Name);
                AutomationProperties.SetHelpText(button, (string)button.ToolTip);
                if (preset.IsUltimate)
                {
                    button.Margin = new Thickness(0, 0, 0, 0);
                    panel.Children.Add(button);
                }
                else cards.Children.Add(button);
            }
            return Card(panel, new Thickness(14, 10, 14, 9), new Thickness(0, 0, 0, 8));
        }

        private void RefreshHomeState()
        {
            if (darnerWorkspace) return;
            if (segSeriesX != null && segSeriesS != null)
            {
                bool s = console.SelectedIndex == 1;
                segSeriesX.Style = (Style)FindResource(s ? "SegBtn" : "ActiveSegBtn");
                segSeriesS.Style = (Style)FindResource(s ? "ActiveSegBtn" : "SegBtn");
                segSeriesX.IsEnabled = segSeriesS.IsEnabled = !busy;
            }
            if (homeHeroSummary != null)
            {
                string res = Display(DraftValue("resolution"));
                string upscaler = Display(DraftValue("upscaler"));
                string mode = Display(DraftValue("upscaler_mode"));
                string fg = Display(DraftValue("frame_generation"));
                string defVal = Display("default");
                string resPart = res == defVal ? EditorField.L("分辨率 默认", "Res Default") : res;
                string upPart = upscaler == defVal && mode == defVal
                    ? EditorField.L("超分 默认", "Upscaler Default")
                    : mode == defVal ? upscaler : upscaler + " " + mode;
                string series = console.SelectedIndex == 1 ? "Series S" : "Series X";
                string introLabel = intro.IsChecked == true ? EditorField.L("播放开场", "With intro") : EditorField.L("跳过开场", "Skip intro");
                homeHeroSummary.Text = String.Join("  ·  ", new[] { series, resPart, upPart, EditorField.L("帧生成 ", "FG ") + fg, introLabel });
            }
            if (tab != HomeTab || homeVersion == null) return;
            var machine = homeMachine;
            int suggest = machine == null ? -1 : machine.Suggest();
            if (machine != null)
            {
                string[] values = { machine.Gpu, machine.Cpu, machine.Ram, machine.Screen };
                for (int i = 0; i < homeValues.Length; i++)
                {
                    homeValues[i].Text = values[i];
                    homeValues[i].ToolTip = values[i];
                }
            }
            homeVersion.Text = verifiedRuntimeTag != null ? UiText.T("运行库：") + verifiedRuntimeTag :
                installedFingerprint == null ? UiText.T("运行库：未检测到") : UiText.T("运行库：版本未核验");
            homeRec.Text = suggest < 0 ? machine == null ? UiText.T("正在读取硬件信息…") : UiText.T("暂不推荐档位") :
                UiText.T("根据屏幕宽度和显存推荐") + "  " + HomePreset.All[suggest].Name;
            int active = OwnsDraft() ? homeTier : -1;
            if (active < 0 && namedHome >= 0 && pending.Count == 0 && HomePreset.All[namedHome].Matches(baseline, frameOverride, homeMultiFrameBackends))
                active = namedHome;
            bool idle = !busy && !updating && !saveBusy && !backingUpSave;
            disableHomeStart.IsEnabled = namedHome >= 0 && idle;
            for (int i = 0; i < homeCards.Length; i++)
            {
                Button button = homeCards[i];
                HomePreset preset = HomePreset.All[i];
                bool chosen = active == i && preset.SeriesS == (console.SelectedIndex == 1);
                homeFrameHints[i].Text = preset.IsUltimate ? UiText.T("DLSS 帧生成 4×") :
                    UiText.T("推荐帧生成") + " " + preset.FrameGeneration(baseline, homeMultiFrameBackends).Replace('x', '×');
                homeFrameHints[i].Foreground = Brush(chosen ? "AccentInk" : "Muted");
                button.ToolTip = preset.Detail + "\n" + homeFrameHints[i].Text + "\n" + preset.FrameHint;
                AutomationProperties.SetHelpText(button, (string)button.ToolTip);
                button.IsEnabled = idle && (pending.Count == 0 || OwnsDraft());
                button.Background = Brush(chosen ? "AccentWash" : "Input");
                button.BorderBrush = Brush(chosen ? "Accent" : "Rule");
                button.BorderThickness = new Thickness(1);
                string badgeText = chosen ? UiText.T("已选") : namedHome == i ? UiText.T("主机模式已选") : suggest == i ? UiText.T("推荐") : "";
                homeCardState[i].Text = badgeText;
                homeCardStateBadge[i].Visibility = String.IsNullOrEmpty(badgeText) ? Visibility.Collapsed : Visibility.Visible;
                bool isRec = !chosen && namedHome != i && suggest == i;
                homeCardState[i].Foreground = Brush(isRec ? "Success" : "AccentInk");
                homeCardStateBadge[i].BorderBrush = Brush(isRec ? "Success" : "Accent");
                AutomationProperties.SetItemStatus(button, badgeText);
            }
        }
    }
}
