using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;

namespace LarpLauncher
{
    internal sealed class DarnerChoice
    {
        internal readonly string Value, Chinese, English;
        internal DarnerChoice(string value, string chinese, string english)
        {
            Value = value;
            Chinese = chinese;
            English = english;
        }

        public override string ToString() { return EditorField.L(Chinese, English); }
    }

    internal sealed class DarnerField
    {
        internal readonly string Page, Key, Chinese, English, ReleaseDefault;
        internal readonly DarnerChoice[] Choices;

        internal DarnerField(string[] row)
        {
            Page = row[0];
            Key = row[1];
            Chinese = row[2];
            English = row[3];
            ReleaseDefault = row[4].Length == 0 ? null : row[4];
            Choices = Enumerable.Range(0, (row.Length - 5) / 3).Select(i =>
            {
                int column = i * 3 + 5;
                return new DarnerChoice(row[column], row[column + 1], row[column + 2]);
            }).ToArray();
            if (row.Length < 8 || (row.Length - 5) % 3 != 0 || Choices.Select(choice => choice.Value).Distinct().Count() != Choices.Length)
                throw new InvalidDataException(Key);
        }

        internal string Label { get { return EditorField.L(Chinese, English); } }

        internal DarnerChoice DefaultChoice
        {
            get
            {
                const string chinese = "沿用 Darner 默认";
                const string english = "Darner default";
                var initial = Choices.FirstOrDefault(choice => choice.Value == ReleaseDefault);
                return initial == null ? new DarnerChoice(null, chinese, english) :
                    new DarnerChoice(null, chinese + " · " + initial.Chinese, english + " · " + initial.English);
            }
        }

        internal string LabelOf(string value)
        {
            if (value == null) return DefaultChoice.ToString();
            var choice = Choices.FirstOrDefault(option => option.Value == value);
            return choice == null ? value : choice.ToString();
        }
    }

    internal sealed class DarnerPreset
    {
        internal readonly DarnerChoice Name;
        internal readonly KeyValuePair<string, string>[] Settings;

        internal DarnerPreset(string[] row)
        {
            Name = new DarnerChoice(row[0], row[1], row[2]);
            Settings = Enumerable.Range(0, (row.Length - 3) / 2)
                .Select(i => new KeyValuePair<string, string>(row[i * 2 + 3], row[i * 2 + 4])).ToArray();
        }
    }

    internal static class DarnerMenu
    {
        internal const string Console = "DARNER_MENU_CONSOLE";
        internal const string Preset = "DARNER_MENU_PRESET";
        internal const string XResolution = "DARNER_MENU_RES";
        internal const string SResolution = "DARNER_MENU_S_RES";
        internal const string SOutput = "DARNER_MENU_S_OUT";
        internal const string Aspect = "DARNER_ASPECT";
        internal const string Dlss = "DARNER_MENU_DLSS";
        internal const string RayTracing = "DARNER_MENU_RT";
        internal const string Adapter = "DARNER_ADAPTER";
        internal const string Workers = "DARNER_PRELOAD_JOBS";
        internal const string LoadMods = "DARNER_MODS";

        internal static readonly DarnerField[] Fields;
        internal static readonly DarnerChoice[] Pages;
        internal static readonly DarnerPreset[] Presets;
        private static readonly Dictionary<string, DarnerField> ByKey;
        private static readonly HashSet<string> PresetKeys;
        private static readonly Dictionary<string, string> SeriesSModes = new Dictionary<string, string>
        {
            { "720", "quality" }, { "626", "balanced" }, { "540", "performance" }, { "360", "ultraperformance" }
        };

        static DarnerMenu()
        {
            var pages = new List<DarnerChoice>();
            var presets = new List<DarnerPreset>();
            var fields = new List<DarnerField>();
            using (var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("darner-f1.tsv")))
            {
                string section = null;
                for (string line = reader.ReadLine(); line != null; line = reader.ReadLine())
                {
                    if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                    if (line.StartsWith("[", StringComparison.Ordinal)) { section = line; continue; }
                    var row = line.Split('\t');
                    if (section == "[pages]") pages.Add(new DarnerChoice(row[0], row[1], row[2]));
                    else if (section == "[presets]") presets.Add(new DarnerPreset(row));
                    else if (section == "[settings]") fields.Add(new DarnerField(row));
                    else throw new InvalidDataException(line);
                }
            }
            Fields = fields.ToArray();
            Pages = pages.ToArray();
            Presets = presets.ToArray();
            ByKey = Fields.ToDictionary(field => field.Key, StringComparer.Ordinal);
            PresetKeys = new HashSet<string>(Presets.SelectMany(preset => preset.Settings).Select(setting => setting.Key));
        }

        internal static string Describe(string key, string value)
        {
            if (key == Preset)
            {
                var preset = Presets.FirstOrDefault(item => item.Name.Value == (value ?? "custom"));
                if (preset == null) return value;
                string name = preset.Name.ToString();
                return value == null ? EditorField.L("默认 · ", "Default · ") + name : name;
            }
            if (key == LoadMods)
                return value == "1" ? EditorField.L("开", "On") : EditorField.L("关", "Off");
            return ByKey[key].LabelOf(value);
        }

        internal static string Caption(string key)
        {
            if (key == Preset) return UiText.T("画面预设");
            if (key == LoadMods) return EditorField.L("加载插件", "Load plugins");
            return ByKey[key].Label;
        }

        internal static string Effective(string key, string saved)
        {
            DarnerField field;
            return saved ?? (ByKey.TryGetValue(key, out field) ? field.ReleaseDefault : null);
        }

        internal static bool IsVisible(string key, bool seriesS, string rayTracing)
        {
            if (key == XResolution || key == Aspect) return !seriesS;
            if (key == SResolution || key == SOutput) return seriesS;
            if (key == "DARNER_HW_RT_HOST" || key == "DARNER_HW_RT_POSITIONS" || key == "DARNER_HW_RT_COMPACT")
                return rayTracing == "hardware";
            return true;
        }

        internal static void Edit(string key, string value, Func<string, string> getValue, Action<string, string> setValue)
        {
            if (getValue(key) == value) return;
            setValue(key, value);
            if (PresetKeys.Contains(key)) setValue(Preset, "custom");
            if (key != Console && key != SResolution && key != Dlss) return;
            if (Effective(Console, getValue(Console)) != "series-s") return;

            if (key == Dlss && value == null)
            {
                setValue(SResolution, null);
                return;
            }

            string dlss = Effective(Dlss, getValue(Dlss));
            string resolution = getValue(SResolution);
            if (dlss == "dlaa")
            {
                setValue(Dlss, "quality");
                setValue(SResolution, "720");
            }
            else if (key == Dlss)
            {
                string matching = SeriesSModes.FirstOrDefault(mode => mode.Value == dlss).Key;
                setValue(SResolution, matching ?? "720");
            }
            else if (key == SResolution)
            {
                string matching;
                if (!(dlss == "off" && resolution == "720") && resolution != null && SeriesSModes.TryGetValue(resolution, out matching))
                    setValue(Dlss, matching);
            }
        }

        internal static string Validate(string key, string value)
        {
            if (value == null) return null;
            if (key == Preset && Presets.Any(preset => preset.Name.Value == value)) return value;
            if (key == LoadMods && (value == "0" || value == "1")) return value;
            DarnerField field;
            if (ByKey.TryGetValue(key, out field) && field.Choices.Any(choice => choice.Value == value)) return value;
            if (key == Adapter && !String.IsNullOrWhiteSpace(value) && value.IndexOfAny(new[] { '\r', '\n', '\0' }) < 0) return value;
            int workers;
            if (key == Workers && Int32.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out workers)
                && workers > 0 && workers <= Environment.ProcessorCount) return value;
            throw new InvalidDataException(EditorField.L("Darner 选项无效。", "Invalid Darner option.") + " " + key);
        }
    }
}
