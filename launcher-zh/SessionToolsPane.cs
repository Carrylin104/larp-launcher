using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace LarpLauncher
{
    internal sealed partial class LauncherWindow
    {
        private bool UsesSeparateChineseRuntime { get { return WantsChinese && !builtInLanguage; } }

        private Window SessionDialog(string title, double width, double height)
        {
            var workArea = SystemParameters.WorkArea;
            var dialog = new Window
            {
                Owner = this, Title = title,
                Width = Math.Min(width, workArea.Width - 24), Height = Math.Min(height, workArea.Height - 32),
                MinWidth = Math.Min(360, workArea.Width - 24), MinHeight = Math.Min(280, workArea.Height - 32),
                ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = Brush("Canvas"), Foreground = Brush("Text"),
                FontFamily = FontFamily, FontSize = FontSize, UseLayoutRounding = true
            };
            dialog.Resources.MergedDictionaries.Add(Resources);
            dialog.SourceInitialized += delegate { ApplyWindowChrome(dialog); };
            return dialog;
        }

        private static Grid DialogLayout(Window dialog)
        {
            var root = new Grid { Margin = new Thickness(18, 16, 18, 13) };
            root.RowDefinitions.Add(Row(false));
            root.RowDefinitions.Add(Row(true));
            root.RowDefinitions.Add(Row(false));
            dialog.Content = root;
            return root;
        }

        private StackPanel DialogActions(Window dialog, string closeLabel)
        {
            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0)
            };
            var close = Button(closeLabel, delegate { dialog.Close(); });
            close.IsCancel = true;
            actions.Children.Add(close);
            return actions;
        }

        private void RequireConfigIdle()
        {
            RequireIdle();
            if (updating || saveBusy || backingUpSave)
                throw new IOException(UiText.T("启动器正忙，请稍后保存。"));
            if (game.DetectScript() != detectedScript)
                throw new IOException(UiText.T("启动脚本已变化。请重新读取配置，再打开编辑窗口。"));
        }

        private void ShowLaunchOptionEditor()
        {
            bool separate = UsesSeparateChineseRuntime;
            LaunchOptionEdit edit = game.LoadLaunchOptionEdit(separate);
            var dialog = BuildLaunchOptionDialog(edit, separate);
            if (dialog.ShowDialog() == true)
            {
                ClearHomeFrameDraft();
                frameOverride = game.FrameOverride();
                if (tab == 0 || tab == 1) SelectTab(tab);
                else UpdateControls();
                Say(UiText.T("启动参数已保存，下次从此启动器启动时读取。"), false);
            }
        }

        private Window BuildLaunchOptionDialog(LaunchOptionEdit edit, bool separate)
        {
            var dialog = SessionDialog(UiText.T("启动参数"), 600, 435);
            var root = DialogLayout(dialog);
            var heading = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            heading.Children.Add(Text(UiText.T("启动参数"), 21, "Text", true));
            heading.Children.Add(HomeText(edit.File.Path, 12, "Muted"));
            Add(root, heading, 0);

            var body = new StackPanel { Margin = new Thickness(0, 0, 4, 0) };
            var frameLabel = Text(UiText.T("启动帧率上限"), 14, "Text", true);
            body.Children.Add(frameLabel);
            var rates = GameFiles.LaunchFrameRates(edit.Script);
            var frame = new ComboBox { Margin = new Thickness(0, 5, 0, 6), MaxWidth = 300, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 180 };
            foreach (string value in rates) frame.Items.Add(value == "default" ? UiText.T("由 F10 / 画面配置控制") : value + " FPS");
            frame.SelectedIndex = Array.IndexOf(rates, homeFrameTarget ?? edit.FrameRate);
            AutomationProperties.SetLabeledBy(frame, frameLabel);
            body.Children.Add(frame);
            string frameHint = edit.Script == ScriptKind.Stock124
                ? UiText.T("当前标准脚本启动时会指定帧率上限。")
                : UiText.T("选择数值后，启动时会用它覆盖 F10 的帧率上限。");
            body.Children.Add(HomeText(frameHint, 12, "Muted"));

            var budgetLabel = Text(UiText.T("流送预算（MB）"), 14, "Text", true);
            budgetLabel.Margin = new Thickness(0, 14, 0, 0);
            body.Children.Add(budgetLabel);
            var budget = new TextBox { Text = edit.StreamBudget, Width = 180, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 5, 0, 6) };
            AutomationProperties.SetLabeledBy(budget, budgetLabel);
            body.Children.Add(budget);
            string range = "1–" + GameFiles.LaunchBudgetLimit(edit.Stable124).ToString(CultureInfo.InvariantCulture);
            body.Children.Add(HomeText(UiText.T("填 default 使用默认预算，或填写范围内的整数") + "  " + range + " MB", 12, "Muted"));
            if (homeFrameSource != null)
                body.Children.Add(HomeText(UiText.T("正在编辑预设的启动帧率上限。保存后采用这里选择的值。"), 12, "Muted"));

            var error = HomeText("", 12, "Error");
            error.Margin = new Thickness(0, 10, 0, 0);
            if (frame.SelectedIndex < 0) error.Text = UiText.T("现有帧率值有误，请重新选择。") + "  " + edit.FrameRate;
            body.Children.Add(error);
            Add(root, Scroll(body), 1);

            var actions = DialogActions(dialog, UiText.T("取消"));
            var commit = Button(UiText.T("保存启动参数"), delegate
            {
                try
                {
                    RequireConfigIdle();
                    string chosen = frame.SelectedIndex < 0 ? null : rates[frame.SelectedIndex];
                    game.SaveLaunchOptionEdit(edit, chosen, budget.Text, separate);
                    dialog.DialogResult = true;
                }
                catch (Exception e) { error.Text = e.Message; }
            }, "Primary");
            commit.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(commit);
            Add(root, actions, 2);
            return dialog;
        }

        private void ShowControlsEditor()
        {
            bool separate = UsesSeparateChineseRuntime;
            ControlsEdit edit = game.LoadControlsEdit(separate);
            if (BuildControlsDialog(edit, separate).ShowDialog() == true)
                Say(UiText.T("键位已保存，下次启动游戏时读取。"), false);
        }

        private Window BuildControlsDialog(ControlsEdit edit, bool separate)
        {
            string titleText = EditorField.L("输入与手柄设置", "Input and controller settings");
            var dialog = SessionDialog(titleText, 780, 700);
            var root = DialogLayout(dialog);
            var heading = new StackPanel { Margin = new Thickness(0, 0, 0, 11) };
            heading.Children.Add(Text(titleText, 21, "Text", true));
            heading.Children.Add(HomeText(edit.File.Path, 12, "Muted"));
            var hint = HomeText(UiText.T("按键可直接录入，也可输入 W, UP 等备选键。输入 none 解绑。动作名称按游戏默认手柄布局显示。"), 12, "Muted");
            hint.Margin = new Thickness(0, 6, 0, 0);
            heading.Children.Add(hint);
            var tools = new WrapPanel { Margin = new Thickness(0, 8, 0, 1) };
            heading.Children.Add(tools);
            var find = new TextBox { MinWidth = 155, Margin = new Thickness(0, 0, 8, 5) };
            AutomationProperties.SetName(find, EditorField.L("搜索键位", "Search bindings"));
            heading.Children.Add(HomeText(EditorField.L("搜索键位", "Search bindings"), 12, "Muted"));
            heading.Children.Add(find);
            Add(root, heading, 0);

            var inputs = new Dictionary<ControlBinding, TextBox>();
            var rows = new Dictionary<ControlBinding, UIElement>();
            var body = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
            var feel = new StackPanel();
            feel.Children.Add(HomeText(EditorField.L("键鼠手感与驾驶", "Mouse feel and driving"), 15, "AccentInk", true));
            body.Children.Add(feel);
            var tuning = new Dictionary<EditorField, Func<string>>();
            var currentTuning = ControlsEdit.Tuning.ToDictionary(field => field,
                field => edit.File.Document.GetEntry(field.Key, true) ?? "");
            Action<bool> renderTuning = useDefaults =>
            {
                while (feel.Children.Count > 1) feel.Children.RemoveAt(1);
                tuning.Clear();
                BuildEditorFields(feel, ControlsEdit.Tuning, field => useDefaults ? "" : currentTuning[field], tuning);
            };
            renderTuning(false);
            string selectedProfile = null;
            bool reset = false;
            Action<string, bool> applyProfile = (name, defaults) =>
            {
                selectedProfile = name;
                reset |= defaults;
                if (defaults) renderTuning(true);
                foreach (var pair in inputs) pair.Value.Text = edit.PresetValue(pair.Key, name);
            };
            AddTool(tools, "Modern PC", () => applyProfile("modern", false));
            AddTool(tools, "Classic PC", () => applyProfile("classic", false));
            AddTool(tools, UiText.T("全部恢复默认"), () => applyProfile("modern", true));
            AddTool(tools, EditorField.L("镜头与 DualSense", "Mouse camera and DualSense"), () => ShowRuntimeTuning(true, dialog));
            string[] groupNames = { UiText.T("步行与战斗"), UiText.T("菜单与方向键"), UiText.T("驾驶与飞行"), UiText.T("镜头与解谜") };
            var status = HomeText("", 12, "Muted");
            TextBox recording = null;
            Action<string> finish = delegate(string token)
            {
                var input = recording;
                recording = null;
                status.Text = "";
                if (token != null) input.Text = token;
                input.Focus();
                input.SelectAll();
            };
            dialog.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (recording == null) return;
                e.Handled = true;
                Key key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key == Key.Escape) { finish(null); return; }
                string token = ControlKey.FromVirtualKey(KeyInterop.VirtualKeyFromKey(key));
                if (token != null) finish(token);
            };
            dialog.PreviewMouseDown += delegate(object sender, MouseButtonEventArgs e)
            {
                if (recording == null) return;
                e.Handled = true;
                int code = 0;
                switch (e.ChangedButton)
                {
                    case MouseButton.Left: code = 1; break;
                    case MouseButton.Right: code = 2; break;
                    case MouseButton.Middle: code = 4; break;
                    case MouseButton.XButton1: code = 5; break;
                    case MouseButton.XButton2: code = 6; break;
                }
                string token = ControlKey.FromVirtualKey(code);
                if (token != null) finish(token);
            };

            foreach (var group in ControlBinding.All.GroupBy(binding => binding.Group))
            {
                var title = Text(groupNames[group.Key], 15, "AccentInk", true);
                title.Margin = new Thickness(0, 7, 0, 5);
                var section = new StackPanel();
                body.Children.Add(section);
                section.Children.Add(title);
                section.Children.Add(Rule());
                foreach (ControlBinding binding in group)
                {
                    var row = new Grid { Margin = new Thickness(0, 4, 0, 1) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(11, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(9, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var label = HomeText(UiText.T(binding.Label), 13, "Text");
                    label.ToolTip = binding.Key;
                    label.Margin = new Thickness(0, 0, 8, 0);
                    Add(row, label, 0);
                    var input = new TextBox { Text = edit.Values[binding], ToolTip = binding.Key, VerticalContentAlignment = VerticalAlignment.Center };
                    AutomationProperties.SetLabeledBy(input, label);
                    if (binding.Single) AutomationProperties.SetHelpText(input, UiText.T("此项接受一个按键。"));
                    Add(row, input, 0, 1);
                    var record = Button(UiText.T("录入"), delegate
                    {
                        recording = input;
                        status.Foreground = Brush("AccentInk");
                        status.Text = UiText.T("按一下键盘或鼠标按键。按 Esc 退出录入。");
                    });
                    record.Margin = new Thickness(7, 0, 0, 0);
                    record.Padding = new Thickness(10, 6, 10, 6);
                    AutomationProperties.SetName(record, UiText.T("录入") + " " + label.Text);
                    Add(row, record, 0, 2);
                    section.Children.Add(row);
                    inputs.Add(binding, input);
                    rows.Add(binding, row);
                }
            }
            find.TextChanged += delegate
            {
                string query = find.Text.Trim();
                foreach (var pair in rows)
                    pair.Value.Visibility = (pair.Key.Key + " " + UiText.T(pair.Key.Label) + " " + inputs[pair.Key].Text)
                        .IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ? Visibility.Visible : Visibility.Collapsed;
                feel.Visibility = query.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                foreach (var section in body.Children.OfType<StackPanel>().Where(panel => panel != feel))
                    section.Visibility = section.Children.OfType<Grid>().Any(row => row.Visibility == Visibility.Visible) ?
                        Visibility.Visible : Visibility.Collapsed;
            };
            Action conflicts = () =>
            {
                var assigned = inputs.SelectMany(pair => pair.Value.Text.Split(',').Select(ControlKey.TokenOrNull)
                    .Where(token => token != null).Distinct().Select(token => new { Token = token, Box = pair.Value }))
                    .GroupBy(pair => pair.Token);
                var marked = new HashSet<TextBox>(assigned.Where(group => group.Count() > 1 || group.Key == "F4" || group.Key == "F9" || group.Key == "F10")
                    .SelectMany(group => group.Select(pair => pair.Box)));
                foreach (var input in inputs.Values)
                {
                    input.Foreground = Brush(marked.Contains(input) ? "Error" : "Text");
                    if (marked.Contains(input)) input.ToolTip = EditorField.L("按键重复，或与 F4 / F9 / F10 冲突。部分按键只在各自场景使用。", "Duplicate binding or F4 / F9 / F10 conflict. Some bindings are context-specific.");
                    else input.ToolTip = inputs.First(pair => pair.Value == input).Key.Key;
                }
            };
            foreach (var input in inputs.Values) input.TextChanged += delegate { conflicts(); };
            conflicts();
            Add(root, Scroll(body), 1);

            var footer = new StackPanel();
            status.Margin = new Thickness(0, 7, 0, 0);
            footer.Children.Add(status);
            var actions = DialogActions(dialog, UiText.T("取消"));
            var commit = Button(UiText.T("保存键位"), delegate
            {
                TextBox current = null;
                try
                {
                    RequireConfigIdle();
                    var changes = new Dictionary<ControlBinding, string>();
                    foreach (ControlBinding binding in ControlBinding.All)
                    {
                        current = inputs[binding];
                        string prior = selectedProfile == null ? edit.Values[binding] : edit.PresetValue(binding, selectedProfile);
                        if (String.Equals(current.Text.Trim(), prior, StringComparison.OrdinalIgnoreCase)) continue;
                        string value = ControlKey.ParseEdit(current.Text, binding);
                        if (value != prior) changes.Add(binding, value);
                    }
                    current = null;
                    var values = tuning.Where(pair => reset || pair.Value() != currentTuning[pair.Key])
                        .ToDictionary(pair => pair.Key, pair => pair.Key.Validate(pair.Value()));
                    dialog.DialogResult = game.SaveControlsEdit(edit, changes, separate, values, selectedProfile, reset);
                }
                catch (Exception e)
                {
                    status.Foreground = Brush("Error");
                    status.Text = e.Message;
                    if (current != null) { current.BringIntoView(); current.Focus(); current.SelectAll(); }
                }
            }, "Primary");
            commit.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(commit);
            footer.Children.Add(actions);
            Add(root, footer, 2);
            return dialog;
        }

        private void ShowSettingsDiagnosis()
        {
            BuildSettingsDiagnosisDialog().ShowDialog();
        }

        private Window BuildSettingsDiagnosisDialog()
        {
            var dialog = SessionDialog(UiText.T("设置生效诊断"), 830, 595);
            var root = DialogLayout(dialog);
            var heading = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            heading.Children.Add(Text(UiText.T("设置生效诊断"), 21, "Text", true));
            heading.Children.Add(HomeText(UiText.T("这里显示最近一次启动的记录。运行中通过 F10 调整的设置，以各项实际写入日志的记录为准。"), 12, "Muted"));
            Add(root, heading, 0);

            var details = new TextBox
            {
                AcceptsReturn = true, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Padding = new Thickness(10),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"), FontSize = 13
            };
            AutomationProperties.SetName(details, UiText.T("设置生效诊断"));
            Action refresh = delegate
            {
                try { details.Text = game.ReadSettingsDiagnosis(); }
                catch (Exception e) { details.Text = UiText.T("读取诊断失败") + Environment.NewLine + e.Message; }
                details.ScrollToHome();
            };
            Add(root, details, 1);

            var actions = DialogActions(dialog, UiText.T("关闭窗口"));
            var reload = Button(UiText.T("刷新诊断"), refresh);
            reload.Margin = new Thickness(0, 0, 8, 0);
            actions.Children.Insert(0, reload);
            Add(root, actions, 2);
            refresh();
            return dialog;
        }
    }
}
