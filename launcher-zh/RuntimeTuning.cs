using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

namespace LarpLauncher
{
    internal sealed class EditorField
    {
        internal readonly string Key, Label;
        internal readonly string[] Choices;
        private readonly Func<string, bool> accepts;

        internal static string L(string zh, string en) { return UiText.English ? en : zh; }

        internal EditorField(string key, string label, string choices)
        {
            Key = key; Label = label; Choices = choices.Split('|');
            accepts = value => Choices.Contains(value, StringComparer.OrdinalIgnoreCase);
        }

        internal EditorField(string key, string label, Func<string, bool> accepts)
        {
            Key = key; Label = label; this.accepts = accepts;
        }

        internal EditorField(string key, string label, double minimum, double maximum, bool integer = false)
            : this(key, label, value =>
            {
                long whole;
                if (integer) return Int64.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out whole) &&
                    whole >= minimum && whole <= maximum;
                double number;
                return Double.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out number) && number >= minimum && number <= maximum;
            }) { }

        internal string Validate(string value)
        {
            value = (value ?? "").Trim();
            if (value.Length == 0) return "";
            if (value.Length > 500 || value.Any(Char.IsControl) || !accepts(value))
                throw new IOException(Label + " (" + Key + ") " + L("的值无效。", "has an invalid value."));
            return Choices == null ? value : Choices.First(choice => String.Equals(choice, value, StringComparison.OrdinalIgnoreCase));
        }

        internal string ChoiceLabel(string value)
        {
            if (value == "") return L("沿用默认", "Use default");
            if (value == "yes" || value == "on" || (value == "1" && Choices.SequenceEqual(new[] { "0", "1" }))) return L("开启", "On");
            if (value == "no" || value == "off" || (value == "0" && Choices.SequenceEqual(new[] { "0", "1" }))) return L("关闭", "Off");
            if (Key == "LARP_PERF_OVERLAY")
                return value == "0" ? L("关闭", "Off") : value == "mini" ? L("小面板", "Small") : L("标准面板", "Medium");
            if (value == "windowed") return L("窗口", "Windowed");
            if (value == "borderless") return L("无边框全屏", "Borderless fullscreen");
            if (value == "direct") return L("直接鼠标镜头", "Direct mouse camera");
            if (value == "stick") return L("模拟右摇杆", "Right-stick emulation");
            if (value == "centered") return L("居中区域", "Centered");
            if (value == "screen edges") return L("屏幕边缘", "Screen edges");
            if (value == "top-left") return L("左上角", "Top left");
            if (value == "top-right") return L("右上角", "Top right");
            if (value == "bottom-left") return L("左下角", "Bottom left");
            if (value == "bottom-right") return L("右下角", "Bottom right");
            if (value == "minimize") return L("最小化到任务栏", "Minimize to taskbar");
            if (value == "tray") return L("最小化到托盘", "Minimize to tray");
            if (value == "keep") return L("保持窗口", "Keep window visible");
            return value;
        }
    }

    internal static class RuntimeTuning
    {
        internal static readonly EditorField[] Video = {
            new EditorField("LARP_DISPLAY_MODE", EditorField.L("启动显示模式", "Startup display mode"), "windowed|borderless"),
            new EditorField("LARP_HDR", "HDR10", "0|1"),
            new EditorField("LARP_HDR_PAPER_WHITE", EditorField.L("纸白亮度 (80–500 nits)", "Paper white (80–500 nits)"), 80, 500, true),
            new EditorField("LARP_HDR_MAX_NITS", EditorField.L("峰值亮度 (200–10000 nits)", "Peak brightness (200–10000 nits)"), 200, 10000, true),
            new EditorField("LARP_DLSS_PRESET", EditorField.L("DLSS 模型预设", "DLSS model preset"), "K|M"),
            new EditorField("LARP_MFG_UNLOCKER", EditorField.L("DLSS 帧生成解锁", "DLSS frame generation unlocker"), "0|1"),
            new EditorField("LARP_HUD_SCALE", EditorField.L("超宽屏雷达缩放", "Ultrawide radar scale"), "50%|75%|100%|125%|150%"),
            new EditorField("LARP_HUD_PLACEMENT", EditorField.L("超宽屏雷达位置", "Ultrawide radar position"), "centered|screen edges"),
            new EditorField("LARP_PERF_OVERLAY", EditorField.L("启动时显示 F9 面板（0 关闭 / 1 标准）", "Show F9 panel at startup (0 off / 1 medium)"), "0|mini|1"),
            new EditorField("LARP_PANEL_CORNER", EditorField.L("F9 面板位置", "F9 panel corner"), "top-left|top-right|bottom-left|bottom-right"),
            new EditorField("LARP_PANEL_SCALE", EditorField.L("F9 面板缩放 (%)", "F9 panel scale (%)"), "50|60|70|80|90|100|110|120|130|140|150"),
            new EditorField("LARP_PANEL_OPACITY", EditorField.L("F9 面板背景不透明度 (%)", "F9 panel background opacity (%)"), "0|25|50|75|100")
        };

        internal static readonly EditorField[] Controller = {
            new EditorField("LARP_MOUSE_CAMERA", EditorField.L("鼠标镜头", "Mouse camera"), "direct|stick"),
            new EditorField("LARP_DS_TRIGGERS", EditorField.L("DualSense 自适应扳机", "DualSense adaptive triggers"), "0|1"),
            new EditorField("LARP_DS_TRIGGER_STRENGTH", EditorField.L("扳机阻力", "Trigger strength"), "off|weak|medium|strong"),
            new EditorField("LARP_DS_HAPTICS", EditorField.L("DualSense 触觉反馈", "DualSense haptics"), "0|1"),
            new EditorField("LARP_HAPTICS_GAIN_DB", EditorField.L("触觉增益 (0–14 dB)", "Haptic gain (0–14 dB)"), 0, 14),
            new EditorField("LARP_DS_LIGHTBAR", EditorField.L("灯条颜色（如 #00AAFF）", "Light bar color (e.g. #00AAFF)"),
                value => Regex.IsMatch(value, @"\A(?:#[a-fA-F0-9]{6}|off|blue|red|amber|magenta|white)\z")),
            new EditorField("LARP_DS_TOUCHPAD", EditorField.L("触控板模式", "Touchpad mode"), "off|auto|map|split")
        };

        // INI comments use #. Encode the light-bar color (and any future value) as plain data.
        internal static string Encode(string value) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(value)); }

        internal static string Read(GameFiles.EditableIni edit, EditorField field)
        {
            string encoded = edit.Document.GetEntry(field.Key);
            return String.IsNullOrEmpty(encoded) ? "" : field.Validate(Encoding.UTF8.GetString(Convert.FromBase64String(encoded)));
        }

        internal static string QuotePowerShell(string value) { return "'" + value.Replace("'", "''") + "'"; }

        internal static string LaunchCommand(string script, string scriptFolder, IDictionary<string, string> overrides,
            string arguments, int? cardBudget = null, bool forceSeriesX = false, bool afterUserSettings = false)
        {
            string start = afterUserSettings ? "$args_ = @('run'," : "$logs = Join-Path $here 'logs'";
            if (script.IndexOf(start, StringComparison.Ordinal) < 0 || script.IndexOf(start, StringComparison.Ordinal) != script.LastIndexOf(start, StringComparison.Ordinal))
                throw new IOException(EditorField.L("启动脚本缺少已知的设置入口。", "The script has no recognized settings insertion point."));
            var assignments = overrides.Select(pair => "$env:" + pair.Key + " = " + QuotePowerShell(pair.Value));
            script = script.Replace("$PSScriptRoot", QuotePowerShell(scriptFolder));
            if (cardBudget.HasValue || forceSeriesX)
            {
                const string boundary = "$args_ += '--'";
                int insertAt = script.IndexOf(boundary, StringComparison.Ordinal);
                if (insertAt < 0 || insertAt != script.LastIndexOf(boundary, StringComparison.Ordinal))
                    throw new IOException(EditorField.L("无法识别显存预算参数的插入位置。", "No recognized position for the VRAM budget argument."));
                string addition = forceSeriesX ? "$args_ += @('--console', 'series-x')\r\n" : "";
                if (cardBudget.HasValue)
                    addition += "$args_ += @('--card-budget', '" +
                        cardBudget.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + "')\r\n";
                script = script.Insert(insertAt, addition);
            }
            return "& {\r\n" + script.Replace(start, String.Join("\r\n", assignments) + "\r\n" + start) + "\r\n} " + arguments;
        }
    }

    internal sealed partial class GameFiles
    {
        internal EditableIni TuningEdit()
        {
            return new EditableIni(Path.Combine(Root, ".larp-launcher", "runtime-tuning.ini"));
        }

        internal void SaveTuning(EditableIni edit, IDictionary<EditorField, string> values)
        {
            var changed = new IniDocument(edit.Document.Original, true);
            foreach (var pair in values) changed.Set(null, pair.Key.Key, RuntimeTuning.Encode(pair.Key.Validate(pair.Value)));
            WithSessionConfigLock(() => edit.Write(changed));
        }

        private string TunedStartArguments(string path, ScriptKind kind, bool adapter, string arguments, bool noMods, int? cardBudget, bool forceSeriesX)
        {
            var edit = TuningEdit();
            var overrides = RuntimeTuning.Video.Concat(RuntimeTuning.Controller)
                .Select(field => new { field.Key, Value = RuntimeTuning.Read(edit, field) })
                .Where(pair => pair.Value.Length != 0).ToDictionary(pair => pair.Key, pair => pair.Value);
            if (noMods) overrides.Add("LARP_NO_MODS", "1");
            if (overrides.Count == 0 && !cardBudget.HasValue && !forceSeriesX) return "-File \"" + path + "\"" + arguments;

            byte[] bytes = File.ReadAllBytes(path);
            var identity = kind == ScriptKind.OfficialFull ? VerifiedOfficialIdentity(RuntimeUpdate.Fingerprint(RuntimePath(false))) : null;
            string expected = adapter ? (kind == ScriptKind.Enhanced ? HomeEnhancedHash : kind == ScriptKind.Stock130 ? Home130Hash : HomeStockHash) :
                identity != null ? identity.ScriptHash : StableWindows.ScriptDigest(kind);
            using (var sha = System.Security.Cryptography.SHA256.Create())
                if (!StableWindows.Eq(BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", ""), expected))
                    throw new IOException(EditorField.L("启动脚本已更改，请重新读取。", "The launch script changed. Reload before launching."));
            string command;
            using (var reader = new StreamReader(new MemoryStream(bytes)))
                command = RuntimeTuning.LaunchCommand(reader.ReadToEnd(), Path.GetDirectoryName(path), overrides,
                    arguments, cardBudget, forceSeriesX, StableWindows.UsesOfficialScript(kind));
            return "-EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(command));
        }
    }

    internal sealed partial class LauncherWindow
    {
        private void BuildEditorFields(Panel panel, IEnumerable<EditorField> fields, Func<EditorField, string> read,
            Dictionary<EditorField, Func<string>> writers)
        {
            foreach (var field in fields)
            {
                var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
                string value = read(field) ?? "";
                var label = HomeText(field.Label, 13, "Text");
                label.Margin = new Thickness(0, 4, 10, 4);
                label.ToolTip = field.Key;
                Add(row, label, 0);
                Control input;
                if (field.Choices == null)
                {
                    var box = new TextBox { Text = value, MaxLength = 500, VerticalContentAlignment = VerticalAlignment.Center };
                    writers.Add(field, () => box.Text);
                    input = box;
                }
                else
                {
                    var choices = new[] { "" }.Concat(field.Choices).Concat(value.Length > 0 && !field.Choices.Contains(value) ? new[] { value } : new string[0])
                        .Select(choice => new KeyValuePair<string, string>(choice, field.ChoiceLabel(choice))).ToArray();
                    var box = new ComboBox { ItemsSource = choices, SelectedValuePath = "Key", DisplayMemberPath = "Value", SelectedValue = value };
                    writers.Add(field, () => (string)box.SelectedValue ?? "");
                    input = box;
                }
                input.ToolTip = field.Key;
                System.Windows.Automation.AutomationProperties.SetLabeledBy(input, label);
                Add(row, input, 0, 1);
                panel.Children.Add(row);
            }
        }

        private void EditFields(string title, string hint, IEnumerable<EditorField> fields,
            Func<EditorField, string> read, Action<Dictionary<EditorField, string>> saveFields, Window owner = null)
        {
            var dialog = SessionDialog(title, 690, 670);
            if (owner != null) dialog.Owner = owner;
            var layout = DialogLayout(dialog);
            var top = new StackPanel { Margin = new Thickness(0, 0, 0, 9) };
            top.Children.Add(HomeText(title, 21, "Text", true));
            top.Children.Add(HomeText(hint, 13, "Muted"));
            Add(layout, top, 0);
            var body = new StackPanel { Margin = new Thickness(0, 0, 10, 3) };
            var readers = new Dictionary<EditorField, Func<string>>();
            BuildEditorFields(body, fields, read, readers);
            Add(layout, Scroll(body), 1);
            var footer = new StackPanel();
            var result = HomeText("", 12, "Error");
            footer.Children.Add(result);
            var actions = DialogActions(dialog, UiText.T("取消"));
            var commit = Button(UiText.T("保存"), () =>
            {
                try
                {
                    var values = readers.ToDictionary(pair => pair.Key, pair => pair.Key.Validate(pair.Value()));
                    saveFields(values);
                    dialog.DialogResult = true;
                }
                catch (Exception error) { result.Text = error.Message; }
            }, "Primary");
            commit.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(commit);
            footer.Children.Add(actions);
            Add(layout, footer, 2);
            if (dialog.ShowDialog() == true) Say(EditorField.L("已保存，下次启动时读取。", "Saved for the next launch."), false);
        }

        private void ShowRuntimeTuning(bool controller, Window owner = null)
        {
            var edit = game.TuningEdit();
            EditFields(controller ? "DualSense" : EditorField.L("显示、HDR 和 F9 浮窗", "Display, HDR and F9 overlay"),
                controller ? EditorField.L("留空沿用运行库或脚本默认值。", "Leave fields blank to use runtime or script defaults.") :
                EditorField.L("留空沿用默认值。无边框即全屏覆盖。HDR 需先开启 Windows HDR。DLSS 解锁受显卡和驱动支持限制。", "Blank fields use defaults. Borderless fills the screen. HDR requires Windows HDR. DLSS unlocking depends on GPU and driver support."),
                controller ? RuntimeTuning.Controller : RuntimeTuning.Video, field => RuntimeTuning.Read(edit, field), values =>
                {
                    RequireConfigIdle();
                    game.SaveTuning(edit, values);
                }, owner);
        }
    }
}
