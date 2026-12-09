using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace LarpLauncher
{
    internal static class DarnerBindings
    {
        private static readonly string[,] Rows =
        {
            { "Sensitivity", "视角灵敏度", "Look sensitivity", "0.135" },
            { "MoveUp", "前进", "Move forward", "W" }, { "MoveDown", "后退", "Move back", "S" },
            { "MoveLeft", "左移", "Move left", "A" }, { "MoveRight", "右移", "Move right", "D" },
            { "RT", "右扳机／攻击", "Right trigger / attack", "Mouse1" }, { "LT", "左扳机／瞄准", "Left trigger / aim", "Mouse2" },
            { "A", "A／确认", "A / Confirm", "Shift, Enter" }, { "B", "B／返回", "B / Back", "R, Backspace" },
            { "X", "X／跳跃", "X / Jump", "Space" }, { "Y", "Y／互动", "Y / Interact", "F" },
            { "LB", "左肩键", "Left bumper", "Tab" }, { "RB", "右肩键", "Right bumper", "Q" },
            { "LS", "按下左摇杆", "Left stick click", "Ctrl" }, { "RS", "按下右摇杆", "Right stick click", "Mouse3" },
            { "Menu", "菜单", "Menu", "Esc" }, { "View", "视图", "View", "V" },
            { "DpadUp", "十字键上", "D-pad up", "Up" }, { "DpadDown", "十字键下", "D-pad down", "Down" },
            { "DpadLeft", "十字键左", "D-pad left", "Left" }, { "DpadRight", "十字键右", "D-pad right", "Right" },
            { "LookUp", "镜头向上", "Look up", "" }, { "LookDown", "镜头向下", "Look down", "" },
            { "LookLeft", "镜头向左", "Look left", "" }, { "LookRight", "镜头向右", "Look right", "" },
            { "DriverHandbrake", "驾驶手刹", "Driver handbrake", "Space" }
        };
        private static readonly Dictionary<string, int> Named = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { "Mouse1", 1 }, { "Mouse2", 2 }, { "Mouse3", 4 }, { "Mouse4", 5 }, { "Mouse5", 6 },
            { "WheelUp", 14 }, { "WheelDown", 15 }, { "Backspace", 8 }, { "Tab", 9 }, { "Enter", 13 },
            { "Shift", 16 }, { "Ctrl", 17 }, { "Alt", 18 }, { "Esc", 27 }, { "Space", 32 },
            { "Left", 37 }, { "Up", 38 }, { "Right", 39 }, { "Down", 40 }, { "LShift", 160 }, { "RShift", 161 },
            { "LCtrl", 162 }, { "LControl", 162 }, { "RCtrl", 163 }, { "RControl", 163 },
            { "LAlt", 164 }, { "LMenu", 164 }, { "RAlt", 165 }, { "RMenu", 165 }
        };

        internal static IEnumerable<string> Keys { get { return Enumerable.Range(0, Rows.GetLength(0)).Select(i => Rows[i, 0]); } }
        internal static string Default(string key) { return Rows[Index(key), 3]; }
        internal static string Label(string key) { int i = Index(key); return EditorField.L(Rows[i, 1], Rows[i, 2]); }
        private static int Index(string key) { return Array.FindIndex(Keys.ToArray(), value => value == key); }

        internal static int Code(string value)
        {
            string key = value.Trim().ToUpperInvariant();
            if (key.Length == 1 && ((key[0] >= 'A' && key[0] <= 'Z') || (key[0] >= '0' && key[0] <= '9'))) return key[0];
            int number;
            if (Named.TryGetValue(key, out number)) return number;
            if (key.StartsWith("0X", StringComparison.Ordinal) && Int32.TryParse(key.Substring(2), NumberStyles.HexNumber,
                CultureInfo.InvariantCulture, out number) && number > 0 && number < 255) return number;
            return -1;
        }

        internal static string Apply(string original, Dictionary<string, string> values)
        {
            var next = new IniDocument(original, true);
            foreach (var pair in values)
            {
                string value = pair.Value.Trim();
                next.Remove(pair.Key);
                if (value.Length == 0) continue;
                float sensitivity;
                var codes = value.Split(',').Select(Code).ToArray();
                bool valid = pair.Key == "Sensitivity"
                    ? Single.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out sensitivity) &&
                        sensitivity > 0 && !Single.IsInfinity(sensitivity)
                    : pair.Key == "DriverHandbrake"
                        ? codes.Length == 1 && codes[0] >= 8 && !new[] { 14, 15, 16, 17, 160, 161, 162, 163 }.Contains(codes[0])
                        : codes.All(code => code > 0);
                if (!valid) throw new IOException(Label(pair.Key) + EditorField.L("的输入无效。", " has an invalid binding."));
                next.Set(null, pair.Key, value);
            }
            return next.Text();
        }

        internal static string Conflict(Dictionary<string, string> values)
        {
            var codes = values.Where(value => value.Key != "Sensitivity" && value.Key != "DriverHandbrake")
                .SelectMany(value => value.Value.Split(',').Select(key => new { Code = Code(key), Bind = value.Key }))
                .Where(row => row.Code > 0).GroupBy(row => row.Code);
            return String.Join(" · ", codes.Where(group => group.Key >= 112 && group.Key <= 114 ||
                group.Select(row => row.Bind).Distinct().Count() > 1)
                .Select(group => String.Join(" / ", group.Select(row => Label(row.Bind)).Distinct()) +
                    (group.Key >= 112 && group.Key <= 114 ? " · F" + (group.Key - 111) : "")));
        }
    }

    internal sealed partial class LauncherWindow
    {
        private static EditorField[] DarnerLaunchFields()
        {
            return new[]
            {
                new EditorField("DARNER_FIRST_PERSON", EditorField.L("第一人称视角", "First-person view"), "0|1"),
                new EditorField("DARNER_BINDINGS_ONLY", EditorField.L("仅使用自定义键位", "Use custom bindings only"), "0|1"),
                new EditorField("DARNER_KEYBOARD_DRIVING", EditorField.L("键盘驾驶", "Keyboard driving"), "0|1"),
                new EditorField("DARNER_KEY_TAPS", EditorField.L("保留短按直到游戏读取", "Latch short key taps"), "0|1"),
                new EditorField("DARNER_UPDATE_CHECK", EditorField.L("运行库自行检查更新", "Runtime update check"), "0|1"),
                new EditorField("DARNER_FIRST_START_PRELOAD", EditorField.L("新版本启动预编译", "Preload shaders on first start"), "0|1"),
                new EditorField("DARNER_VRAM_BUDGET_MB", EditorField.L("显存预算（MB）", "VRAM budget (MB)"), 1, Int32.MaxValue, true)
            };
        }

        private string DarnerLaunchPath { get { return IOPath("darner-launch-options.ini"); } }

        private void ShowDarnerLaunchOptions()
        {
            RequireDarnerDataIdle();
            var edit = new GameFiles.EditableIni(DarnerLaunchPath);
            EditFields(EditorField.L("启动参数", "Launch options"),
                EditorField.L("非空项通过 Darner 原生 --set 传入。帧率上限、分辨率和帧生成在画面设置中调整。",
                    "Filled fields are passed with Darner's --set. Adjust FPS cap, resolution and frame generation in Graphics."),
                DarnerLaunchFields(), field => edit.Document.GetEntry(field.Key), values =>
                {
                    RequireDarnerDataIdle();
                    var changed = new IniDocument(edit.Document.Original, true);
                    foreach (var value in values)
                    {
                        if (value.Value.Length == 0) changed.Remove(value.Key.Key);
                        else changed.Set(null, value.Key.Key, value.Value);
                    }
                    edit.Write(changed);
                });
        }

        private string DarnerLaunchArguments()
        {
            var config = new IniDocument(GameFiles.ReadText(DarnerLaunchPath), true);
            return String.Concat(DarnerLaunchFields().Select(field =>
            {
                var value = field.Validate(config.GetEntry(field.Key));
                return value.Length == 0 ? "" : " --set " + LaunchRequest.WindowsQuote(field.Key + "=" + value);
            }));
        }

        private string DarnerBindingsPath()
        {
            string selected = DarnerSavedValue("DARNER_MNK_BINDINGS");
            return String.IsNullOrWhiteSpace(selected) ? Path.Combine(darnerHome, "bindings.ini") :
                Path.GetFullPath(Path.Combine(DarnerGameRoot, selected));
        }

        private void ShowDarnerBindings()
        {
            RequireDarnerSettings();
            RequireDarnerDataIdle();
            string path = DarnerBindingsPath();
            if (File.Exists(path)) LocalFiles.RequireRegular(path);
            string original = GameFiles.ReadText(path);
            var config = new IniDocument(original, true);
            string title = EditorField.L("输入与手柄设置", "Input and controller");
            var dialog = SessionDialog(title, 740, 690);
            var layout = DialogLayout(dialog);
            var top = new StackPanel();
            top.Children.Add(HomeText(title, 20, "Text", true));
            top.Children.Add(HomeText(EditorField.L("逗号分隔多个按键。点击录入后按键，留空解除绑定。手柄、提示和镜头选项在高级设置的「操作」。",
                "Separate alternative keys with commas. Press a key after clicking Record. Clear a field to unbind it. Controller and camera options are under Advanced → Controls."), 12, "Muted"));
            var search = new TextBox { Margin = new Thickness(0, 5, 0, 4), ToolTip = EditorField.L("搜索键位", "Search bindings") };
            top.Children.Add(search);
            var rows = new StackPanel();
            var edits = new Dictionary<string, TextBox>(StringComparer.Ordinal);
            var layoutTools = new WrapPanel();
            AddTool(layoutTools, EditorField.L("恢复 Darner 默认", "Restore Darner defaults"), () =>
            {
                foreach (var item in edits) item.Value.Text = DarnerBindings.Default(item.Key);
            });
            AddTool(layoutTools, EditorField.L("经典方向键布局", "Classic arrow layout"), () =>
            {
                foreach (var item in edits) item.Value.Text = DarnerBindings.Default(item.Key);
                edits["MoveUp"].Text = "Up"; edits["MoveDown"].Text = "Down";
                edits["MoveLeft"].Text = "Left"; edits["MoveRight"].Text = "Right";
                edits["DpadUp"].Text = "W"; edits["DpadDown"].Text = "S";
                edits["DpadLeft"].Text = "A"; edits["DpadRight"].Text = "D";
            });
            var enabled = new CheckBox { Content = EditorField.L("启用 Darner 键鼠操作", "Enable Darner mouse and keyboard"),
                IsChecked = DarnerValue("DARNER_MNK") == "1", Margin = new Thickness(5, 5, 5, 4) };
            layoutTools.Children.Add(enabled);
            top.Children.Add(layoutTools);
            Add(layout, top, 0);
            var warning = HomeText("", 12, "Muted");
            Func<Dictionary<string, string>> values = () => edits.ToDictionary(item => item.Key, item => item.Value.Text);
            TextBox recording = null;
            foreach (string key in DarnerBindings.Keys)
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 8, 5) };
                var editor = new TextBox
                {
                    Text = original.Length == 0 ? DarnerBindings.Default(key) : config.GetEntry(key) ?? "",
                    MaxLength = 240, MinWidth = 220
                };
                if (key != "Sensitivity")
                {
                    var record = Button(EditorField.L("录入", "Record"), () => { recording = editor; editor.Focus(); editor.SelectAll(); }, "SubtleBtn");
                    DockPanel.SetDock(record, Dock.Right);
                    row.Children.Add(record);
                }
                var label = HomeText(DarnerBindings.Label(key), 13, "Text");
                label.Width = 165;
                row.Children.Add(label);
                row.Children.Add(editor);
                rows.Children.Add(row);
                edits.Add(key, editor);
                editor.TextChanged += delegate
                {
                    string conflict = DarnerBindings.Conflict(values());
                    warning.Text = conflict.Length == 0 ? "" : EditorField.L("按键重叠或与 F1/F2/F3 冲突 · ", "Overlaps or F1/F2/F3 conflict · ") + conflict;
                };
            }
            search.TextChanged += delegate
            {
                string query = search.Text.Trim();
                int i = 0;
                foreach (string key in DarnerBindings.Keys)
                    rows.Children[i++].Visibility = key.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        DarnerBindings.Label(key).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ? Visibility.Visible : Visibility.Collapsed;
            };
            dialog.PreviewKeyDown += (sender, args) =>
            {
                if (recording == null || !recording.IsKeyboardFocused) return;
                int vk = KeyInterop.VirtualKeyFromKey(args.Key == Key.System ? args.SystemKey : args.Key);
                if (vk > 0 && vk < 255) recording.Text = "0x" + vk.ToString("X2", CultureInfo.InvariantCulture);
                recording = null;
                args.Handled = true;
            };
            Add(layout, Scroll(rows), 1);
            var footer = new StackPanel();
            footer.Children.Add(warning);
            var result = HomeText("", 12, "Error");
            footer.Children.Add(result);
            var buttons = DialogActions(dialog, UiText.T("取消"));
            buttons.Children.Add(Button(UiText.T("保存"), () =>
            {
                try
                {
                    RequireDarnerSettings();
                    RequireDarnerDataIdle();
                    if (!QuickInstaller.SameDirectory(path, DarnerBindingsPath()))
                        throw new IOException(EditorField.L("键位文件路径已变化。", "The bindings file path changed."));
                    string next = DarnerBindings.Apply(original, values());
                    GameFiles.WriteText(path, original, next);
                    if (enabled.IsChecked == true || DarnerValue("DARNER_MNK") == "1")
                        SetDarnerChange("DARNER_MNK", enabled.IsChecked == true ? "1" : "");
                    UpdateDarnerChrome();
                    dialog.DialogResult = true;
                }
                catch (Exception error) { result.Text = error.Message; }
            }, "Primary"));
            footer.Children.Add(buttons);
            Add(layout, footer, 2);
            if (dialog.ShowDialog() == true)
                Say(EditorField.L("键位已保存。键鼠开关如有修改，请点底栏保存。", "Bindings saved. Save any mouse and keyboard toggle changes from the footer."), false);
        }
    }
}
