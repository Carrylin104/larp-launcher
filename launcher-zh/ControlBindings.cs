using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace LarpLauncher
{
    internal sealed class ControlBinding
    {
        internal readonly string Key, Label, DefaultValue, ClassicValue;
        internal readonly string[] Names;
        internal readonly bool Single, AddedToClassic;
        internal readonly int Group;

        private ControlBinding(int group, string key, string label, string defaultValue, string classicValue,
            string aliases = "", bool single = false, bool addedToClassic = false, bool aliasesFirst = true)
        {
            Key = key;
            Label = label;
            Group = group;
            DefaultValue = defaultValue;
            ClassicValue = classicValue ?? defaultValue;
            Single = single;
            AddedToClassic = addedToClassic;
            var names = aliases.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            Names = (aliasesFirst ? names.Concat(new[] { key }) : new[] { key }.Concat(names)).ToArray();
        }

        // Larp v1.2.3/v1.2.4 data from docs/controls.example.ini and gameinput/mouse.rs.
        // Labels describe the game's Default pad scheme. Aliases follow the runtime's read order.
        internal static readonly ControlBinding[] All = {
            new ControlBinding(0, "move_up", "前进", "W", "W", "moveup"),
            new ControlBinding(0, "move_down", "后退", "S", "S", "movedown"),
            new ControlBinding(0, "move_left", "向左移动", "A", "A", "moveleft"),
            new ControlBinding(0, "move_right", "向右移动", "D", "D", "moveright"),
            new ControlBinding(0, "walk", "慢走", "none", "G"),
            new ControlBinding(0, "crouch", "奔跑（L3）", "CTRL", "SHIFT", "ls"),
            new ControlBinding(0, "sprint", "跳跃／攀爬（A）", "SHIFT", "SPACE", "a"),
            new ControlBinding(0, "reload", "蹲下／休息（B）", "R", "CTRL", "b"),
            new ControlBinding(0, "enter_vehicle", "互动／上下车（Y）", "F", "F, E", "y"),
            new ControlBinding(0, "interact", "情境操作（方向键右）", "E", "none"),
            new ControlBinding(0, "jump", "近战（X）", "SPACE", "B", "x"),
            new ControlBinding(0, "melee", "近战备用键（X）", "none", null),
            new ControlBinding(0, "aim_key", "瞄准键（LT）", "Z", "Z", "lt", single: true),
            new ControlBinding(0, "shoot_key", "射击键（RT）", "X", "X", "rt", single: true),
            new ControlBinding(0, "weapon_wheel", "武器轮盘（LB）", "TAB", "TAB", "lb"),
            new ControlBinding(0, "cover", "掩护（RB）", "Q", "Q, MOUSE3", "rb"),
            new ControlBinding(0, "look_behind", "向后看（R3）", "C", "C", "rs"),
            new ControlBinding(0, "focus", "专注（L3 + R3）", "CAPSLOCK", "CAPSLOCK"),
            new ControlBinding(1, "confirm", "确认（A）", "ENTER", "ENTER"),
            new ControlBinding(1, "cancel", "返回（B）", "BACKSPACE", "BACKSPACE"),
            new ControlBinding(1, "menu", "菜单", "ESC", "ESC", "start", aliasesFirst: false),
            new ControlBinding(1, "pause", "暂停", "P", "P"),
            new ControlBinding(1, "view", "视图", "V", "V, M", "back select", aliasesFirst: false),
            new ControlBinding(1, "map", "地图键（菜单）", "M", "none"),
            new ControlBinding(1, "dpad_up", "方向键上", "UP", "UP, T", "dpadup"),
            new ControlBinding(1, "dpad_down", "方向键下", "DOWN", "DOWN", "dpaddown"),
            new ControlBinding(1, "dpad_left", "方向键左", "LEFT", "LEFT", "dpadleft"),
            new ControlBinding(1, "dpad_right", "方向键右", "RIGHT", "RIGHT", "dpadright"),
            new ControlBinding(2, "handbrake", "手刹", "SPACE", "SPACE", single: true),
            new ControlBinding(2, "horn", "鸣笛", "none", "G"),
            new ControlBinding(2, "radio_wheel", "电台／车辆菜单", "none", "Q"),
            new ControlBinding(2, "headlights", "车灯", "none", "H"),
            new ControlBinding(2, "flight_throttle_up", "飞行加速／升高", "none", "NUMADD", "flightthrottleup", addedToClassic: true, aliasesFirst: false),
            new ControlBinding(2, "flight_throttle_down", "飞行减速／降低", "none", "NUMSUBTRACT", "flightthrottledown", addedToClassic: true, aliasesFirst: false),
            new ControlBinding(2, "flight_yaw_left", "飞行左偏航", "none", "Q, NUM7", "flightyawleft", addedToClassic: true, aliasesFirst: false),
            new ControlBinding(2, "flight_yaw_right", "飞行右偏航", "none", "E, NUM9", "flightyawright", addedToClassic: true, aliasesFirst: false),
            new ControlBinding(2, "flight_pitch_down", "飞行低头", "none", "W, NUM8", "flightpitchdown", addedToClassic: true, aliasesFirst: false),
            new ControlBinding(2, "flight_pitch_up", "飞行抬头", "none", "S, NUM5", "flightpitchup", addedToClassic: true, aliasesFirst: false),
            new ControlBinding(2, "flight_roll_left", "飞行左滚转", "none", "A, NUM4", "flightrollleft", addedToClassic: true, aliasesFirst: false),
            new ControlBinding(2, "flight_roll_right", "飞行右滚转", "none", "D, NUM6", "flightrollright", addedToClassic: true, aliasesFirst: false),
            new ControlBinding(2, "flight_fire", "飞行开火", "none", "SPACE, NUM0", "flightfire", addedToClassic: true, aliasesFirst: false),
            new ControlBinding(2, "flight_gear", "起落架", "none", "G", "flightgear", addedToClassic: true, aliasesFirst: false),
            new ControlBinding(3, "right_stick_mouse", "鼠标模拟右摇杆", "ALT", "ALT", "rightstickmouse", single: true),
            new ControlBinding(3, "left_stick_drag", "解谜拖动左摇杆", "none", "MOUSE4", addedToClassic: true),
            new ControlBinding(3, "right_stick_drag", "解谜拖动右摇杆", "none", "R, MOUSE5", addedToClassic: true)
        };

        internal string Read(IniDocument file)
        {
            foreach (string name in Names)
            {
                string value = file.GetEntry(name, true);
                if (value == null) continue;
                string[] parts = value.Split(',').Select(ControlKey.TokenOrNull).Where(x => x != null).ToArray();
                if (ControlKey.IsUnbound(value)) return "none";
                if (parts.Length > 0) return Single ? parts[0] : String.Join(", ", parts);
            }
            return DefaultValue;
        }

        internal void Set(IniDocument file, string value)
        {
            string key = Names.FirstOrDefault(name => file.GetEntry(name, true) != null) ?? Key;
            file.Set(null, key, value);
        }
    }

    internal static class ControlKey
    {
        private static readonly Dictionary<string, int> codes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<int, string> labels = new Dictionary<int, string>();

        static ControlKey()
        {
            foreach (char c in "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789") Register(c, c.ToString());
            for (int i = 0; i <= 9; i++) Register(0x60 + i, "NUM" + i + " NUMPAD" + i);
            for (int i = 1; i <= 12; i++) Register(0x6F + i, "F" + i);
            Register(0x01, "MOUSE1 LMB LEFTMOUSE"); Register(0x02, "MOUSE2 RMB RIGHTMOUSE");
            Register(0x04, "MOUSE3 MMB"); Register(0x05, "MOUSE4 XBUTTON1"); Register(0x06, "MOUSE5 XBUTTON2");
            Register(0x20, "SPACE SPACEBAR"); Register(0x09, "TAB"); Register(0x0D, "ENTER RETURN");
            Register(0x1B, "ESC ESCAPE"); Register(0x08, "BACKSPACE BACK"); Register(0x14, "CAPSLOCK CAPS");
            Register(0x10, "SHIFT"); Register(0x11, "CTRL CONTROL"); Register(0x12, "ALT MENU");
            Register(0xA0, "LSHIFT LEFT_SHIFT LEFTSHIFT"); Register(0xA1, "RSHIFT RIGHT_SHIFT RIGHTSHIFT");
            Register(0xA2, "LCTRL LCONTROL LEFT_CTRL LEFTCTRL"); Register(0xA3, "RCTRL RCONTROL RIGHT_CTRL RIGHTCTRL");
            Register(0xA4, "LALT LMENU LEFT_ALT LEFTALT"); Register(0xA5, "RALT RMENU RIGHT_ALT RIGHTALT");
            Register(0x25, "LEFT ARROW_LEFT"); Register(0x26, "UP ARROW_UP");
            Register(0x27, "RIGHT ARROW_RIGHT"); Register(0x28, "DOWN ARROW_DOWN");
            Register(0x2D, "INSERT INS"); Register(0x2E, "DELETE DEL"); Register(0x24, "HOME");
            Register(0x23, "END"); Register(0x21, "PAGEUP PGUP"); Register(0x22, "PAGEDOWN PGDN");
            Register(0x6A, "NUMMULTIPLY NUMPADMULTIPLY NUM*"); Register(0x6B, "NUMADD NUMPADADD NUMPLUS NUM+");
            Register(0x6D, "NUMSUBTRACT NUMPADSUBTRACT NUMMINUS NUM-"); Register(0x6E, "NUMDECIMAL NUMPADDECIMAL NUM.");
            Register(0x6F, "NUMDIVIDE NUMPADDIVIDE NUM/");
            Register(0xBD, "MINUS -"); Register(0xBB, "EQUALS PLUS ="); Register(0xBC, "COMMA");
            Register(0xBE, "PERIOD DOT ."); Register(0xBF, "SLASH /"); Register(0xBA, "SEMICOLON");
            Register(0xDB, "LBRACKET ["); Register(0xDD, "RBRACKET ]"); Register(0xDC, @"BACKSLASH \");
            Register(0xC0, "GRAVE TILDE " + (char)96); Register(0xDE, "QUOTE '");
        }

        private static void Register(int code, string names)
        {
            string[] tokens = names.Split(' ');
            labels.Add(code, tokens[0]);
            foreach (string token in tokens) codes.Add(token, code);
        }

        internal static string FromVirtualKey(int code)
        {
            string label;
            if (code < 1 || code > 254) return null;
            return labels.TryGetValue(code, out label) ? label : "0x" + code.ToString("X2", CultureInfo.InvariantCulture);
        }

        internal static string TokenOrNull(string token)
        {
            token = token.Trim();
            int code;
            if (codes.TryGetValue(token, out code)) return FromVirtualKey(code);
            if (token.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
                Int32.TryParse(token.Substring(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out code))
                return FromVirtualKey(code);
            return null;
        }

        internal static bool IsUnbound(string value)
        {
            return String.Equals(value, "none", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(value, "unbound", StringComparison.OrdinalIgnoreCase);
        }

        internal static string ParseEdit(string text, ControlBinding binding)
        {
            if (IsUnbound(text.Trim())) return "none";
            string[] tokens = text.Split(',').Select(TokenOrNull).ToArray();
            if (tokens.Any(x => x == null) || (binding.Single && tokens.Length != 1))
                throw new IOException(UiText.T(binding.Label) + " (" + binding.Key + ")\n" +
                    UiText.T(binding.Single ? "请输入一个有效按键，或输入 none 解绑。" : "请输入有效按键，用逗号分隔，或输入 none 解绑。"));
            return String.Join(", ", tokens.Distinct());
        }
    }

    internal sealed class ControlsEdit
    {
        internal static readonly EditorField[] Tuning = {
            new EditorField("enabled", EditorField.L("键鼠输入（1 开 / 0 关）", "Mouse and keyboard (1 on / 0 off)"), "0|1"),
            new EditorField("sensitivity", EditorField.L("视角灵敏度", "Look sensitivity"), 0.01, 100),
            new EditorField("ads_sensitivity", EditorField.L("瞄准灵敏度倍率 (0.1–2.0)", "Aim sensitivity multiplier (0.1–2.0)"), 0.1, 2),
            new EditorField("invert_y", EditorField.L("反转 Y 轴", "Invert Y axis"), "0|1"),
            new EditorField("wheel_invert", EditorField.L("反转滚轮", "Invert wheel"), "0|1"),
            new EditorField("vehicle_auto_center", EditorField.L("载具镜头自动回正", "Auto-center vehicle camera"), "0|1|auto"),
            new EditorField("keyboard_driving", EditorField.L("WASD 驾驶", "WASD driving"), "0|1"),
            new EditorField("lmb_melee", EditorField.L("徒手左键出拳", "Unarmed melee with left mouse button"), "0|1"),
            new EditorField("flight_mouse", EditorField.L("鼠标控制飞行", "Mouse flight controls"), "0|1"),
            new EditorField("walk_scale", EditorField.L("慢走速度倍率 (0.1–0.95)", "Walk speed scale (0.1–0.95)"), 0.1, 0.95),
            new EditorField("stick_drag_range", EditorField.L("解谜鼠标拖动范围 (50–5000)", "Puzzle drag range (50–5000)"), 50, 5000, true)
        };

        internal readonly string Version;
        internal readonly GameFiles.EditableIni File;
        internal readonly Dictionary<ControlBinding, string> Values = new Dictionary<ControlBinding, string>();
        private readonly bool classic, stable124, v130;
        internal readonly bool Disabled;

        internal ControlsEdit(GameFiles.EditableIni file, string version)
        {
            File = file;
            Version = version;
            v130 = version == StableWindows.Tag130 || version == StableWindows.Tag131Rc3;
            stable124 = v130 || version.StartsWith(StableWindows.Current, StringComparison.Ordinal);
            var doc = file.Document;
            string profile = (doc.GetEntry("profile", true) ?? "").ToLowerInvariant();
            string enabled = (doc.GetEntry("enabled", true) ?? "").ToLowerInvariant();
            Disabled = enabled == "0" || enabled == "off" || enabled == "false";
            bool mayBeClassic = profile != "modern" && profile != "default" && profile != "custom";
            bool noBindings = ControlBinding.All.All(b => b.Names.All(n => doc.GetEntry(n, true) == null));
            int current=stable124?0:2;
            bool matchesCurrent = mayBeClassic && MatchesClassic(doc,current,v130);
            bool matchesOlder = stable124 && mayBeClassic && (Enumerable.Range(1,3).Any(i=>MatchesClassic(doc,i,v130)) || (v130 && Enumerable.Range(0,4).Any(i=>MatchesClassic(doc,i,false))));
            classic = matchesCurrent || matchesOlder || (stable124 && mayBeClassic && noBindings);
            bool materializeClassic = stable124 && classic && !matchesCurrent;
            foreach (var binding in ControlBinding.All)
            {
                bool inherits = classic && binding.AddedToClassic && binding.Names.All(n => doc.GetEntry(n,true)==null);
                Values.Add(binding, materializeClassic || inherits ? ClassicValue(binding, stable124 ? 0 : 2,v130) : binding.Read(doc));
            }
        }

        private static string ClassicValue(ControlBinding binding, int layout,bool v130)
        {
            if (v130) switch(binding.Key){
                case "flight_throttle_up": return "W, NUMADD";
                case "flight_throttle_down": return "S, NUMSUBTRACT";
                case "flight_yaw_left": return "A, NUM7";
                case "flight_yaw_right": return "D, NUM9";
                case "flight_pitch_down": return "NUM8, I";
                case "flight_pitch_up": return "NUM5, K";
                case "flight_roll_left": return "NUM4, J";
                case "flight_roll_right": return "NUM6, L";
            }
            if (layout > 0 && binding.Key == "right_stick_drag") return "MOUSE5";
            if (layout >= 2 && binding.Key == "cover") return "Q";
            if (layout == 2 && binding.Key == "jump") return "MOUSE3, B";
            if (layout == 3 && binding.Key == "jump") return "none";
            if (layout == 3 && binding.Key == "melee") return "MOUSE3, B";
            return binding.ClassicValue;
        }

        private static bool MatchesClassic(IniDocument doc, int layout,bool v130)
        {
            return ControlBinding.All.All(b => (b.AddedToClassic && b.Names.All(n => doc.GetEntry(n,true)==null)) ||
                b.Read(doc) == ClassicValue(b, layout,v130));
        }

        internal string PresetValue(ControlBinding binding, string profile)
        {
            return profile == "classic" ? ClassicValue(binding, stable124 ? 0 : 2,v130) : binding.DefaultValue;
        }

        internal IniDocument BuildChanges(Dictionary<ControlBinding, string> changes,
            Dictionary<EditorField, string> tuning = null, string profile = null, bool reset = false)
        {
            var doc = new IniDocument(File.Document.Original, true);
            if (profile != null)
            {
                foreach (var key in ControlBinding.All.SelectMany(binding => binding.Names)) doc.Remove(key);
                doc.Set(null, "profile", profile);
                if (reset) foreach (var field in Tuning) doc.Remove(field.Key);
            }
            if (profile == "classic" && changes.Count != 0)
            {
                foreach (var binding in ControlBinding.All) binding.Set(doc, PresetValue(binding, profile));
                if (doc.GetEntry("keyboard_driving", true) == null) doc.Set(null, "keyboard_driving", "1");
            }
            else if (profile == null && classic && changes.Count != 0)
            {
                foreach (var binding in ControlBinding.All)
                {
                    if (Values[binding] != binding.Read(File.Document)) binding.Set(doc, Values[binding]);
                }
                // The default of keyboard_driving depends on the profile in v1.2.4.
                if (stable124 && doc.GetEntry("keyboard_driving", true) == null)
                    doc.Set(null, "keyboard_driving", "1");
            }
            foreach (var pair in changes) pair.Key.Set(doc, pair.Value);
            if (changes.Count != 0) doc.Set(null, "profile", "custom");
            if (tuning != null)
                foreach (var pair in tuning)
                {
                    if (String.IsNullOrEmpty(pair.Value)) doc.Remove(pair.Key.Key);
                    else doc.Set(null, pair.Key.Key, pair.Key.Validate(pair.Value));
                }
            return doc;
        }
    }

    internal sealed partial class GameFiles
    {
        private string ControlsVersion(bool separateChineseRuntime)
        {
            ScriptKind script = DetectScript();
            string hash = RuntimeUpdate.Fingerprint(RuntimePath(separateChineseRuntime));
            var version = StableWindows.Verified(hash);
            if (version == null && CompatibilityAllowed(hash)) version = StableWindows.Current + "|" + hash;
            if (version == null || (!StableWindows.Stock(script) && script != ScriptKind.Enhanced))
                throw new IOException(EditorField.L("无法识别按键布局。请核对版本和启动脚本。", "Cannot identify the controls layout. Check the runtime and launch script."));
            return version;
        }

        private EditableIni ActiveControls(string version)
        {
            // The supported launch scripts clear LARP_* and start in Root.
            string rootFile = Path.Combine(Root, "controls.ini");
            var root = new EditableIni(rootFile);
            if (root.Bytes != null) return root;
            var candidates = new List<string> { Path.Combine(Root, "data", "7952987A", "controls.ini"), Path.Combine(Root, "bin", "controls.ini") };
            if (version==StableWindows.Tag130 || version==StableWindows.Tag131Rc3 || version.StartsWith(StableWindows.Current, StringComparison.Ordinal)) candidates.Add(Path.Combine(TitleDataPath, "controls.ini"));
            foreach (string path in candidates)
            {
                var file = new EditableIni(path);
                if (file.Bytes != null) return file;
            }
            return root;
        }

        internal ControlsEdit LoadControlsEdit(bool separateChineseRuntime)
        {
            string version = ControlsVersion(separateChineseRuntime);
            return new ControlsEdit(ActiveControls(version), version);
        }

        internal bool SaveControlsEdit(ControlsEdit edit, Dictionary<ControlBinding, string> changes, bool separateChineseRuntime,
            Dictionary<EditorField, string> tuning = null, string profile = null, bool reset = false)
        {
            if (changes.Count == 0 && (tuning == null || tuning.Count == 0) && profile == null) return false;
            WithSessionConfigLock(delegate
            {
                if (ControlsVersion(separateChineseRuntime) != edit.Version ||
                    !String.Equals(ActiveControls(edit.Version).Path, edit.File.Path, StringComparison.OrdinalIgnoreCase))
                    throw new IOException(UiText.T("运行库或生效的键位文件已变化。请重新打开改键窗口。"));
                edit.File.Write(edit.BuildChanges(changes, tuning, profile, reset));
            });
            return true;
        }
    }
}
