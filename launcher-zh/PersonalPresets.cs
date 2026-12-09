using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace LarpLauncher
{
    internal sealed class PersonalPreset
    {
        public int Version { get; set; }
        public string Name { get; set; }
        public Dictionary<string, string> Values { get; set; }
        [ScriptIgnore]
        public bool Compatible { get; set; }
        public override string ToString() { return Compatible ? Name : Name + UiText.T("（旧版不兼容）"); }
    }

    internal sealed class PersonalPresets
    {
        private readonly string path;
        private readonly int version, fieldCount;
        private readonly Func<string, string, bool> accepts;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 128 * 1024, RecursionLimit = 12 };

        internal PersonalPresets(string root, IEnumerable<GraphicsOption> catalog)
        {
            path = Path.Combine(root, ".larp-launcher", "graphics-presets.json");
            var options = catalog.ToDictionary(option => option.Key);
            version = 1;
            fieldCount = options.Count;
            accepts = (key, value) => value != null && options.ContainsKey(key) && options[key].Accepts(value);
        }

        internal PersonalPresets(string path, int version, int fieldCount, Func<string, string, bool> accepts)
        {
            this.path = path;
            this.version = version;
            this.fieldCount = fieldCount;
            this.accepts = accepts;
        }

        internal PersonalPreset[] List()
        {
            return ReadRows(Read(path)).ToArray();
        }

        private List<PersonalPreset> ReadRows(string contents)
        {
            if (contents.Length == 0) return new List<PersonalPreset>();
            var data = json.DeserializeObject(contents) as object[];
            if (data == null) throw Invalid();
            var rows = new List<PersonalPreset>();
            foreach (var entry in data)
            {
                if (!(entry is Dictionary<string, object>)) continue;
                try
                {
                    var item = json.ConvertToType<PersonalPreset>(entry);
                    if (item == null) continue;
                    item.Name = CleanName(item.Name);
                    item.Compatible = Supports(item);
                    rows.Add(item);
                }
                catch (IOException) { }
                catch (InvalidOperationException) { }
                catch (ArgumentException) { }
                catch (FormatException) { }
                catch (OverflowException) { }
            }
            return rows;
        }

        private static string Read(string file)
        {
            if (!File.Exists(file)) return "";
            LocalFiles.RequireRegular(file);
            if (new FileInfo(file).Length > 128 * 1024) throw Invalid();
            return GameFiles.ReadText(file);
        }

        internal static string CleanName(string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0 || name.Length > 60 || name.Any(Char.IsControl))
                throw new IOException(UiText.T("请输入 1 到 60 个字符的预设名称。"));
            return name;
        }

        private static IOException Invalid() { return new IOException(UiText.T("预设文件无效或包含当前版本不支持的设置。")); }

        private bool Supports(PersonalPreset preset)
        {
            if (preset == null || preset.Version != version || preset.Values == null || preset.Values.Count == 0 || preset.Values.Count > fieldCount)
                return false;
            return preset.Values.All(item => accepts(item.Key, item.Value));
        }

        private PersonalPreset Validate(PersonalPreset preset)
        {
            if (!Supports(preset)) throw Invalid();
            preset.Name = CleanName(preset.Name);
            preset.Compatible = true;
            return preset;
        }

        internal void Save(PersonalPreset preset, bool replace)
        {
            Validate(preset);
            string original = Read(path);
            var rows = ReadRows(original);
            int index = rows.FindIndex(old => String.Equals(old.Name, preset.Name, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
            {
                if (!replace) throw new IOException(UiText.T("已有同名预设。"));
                rows.RemoveAt(index);
            }
            if (rows.Count(item => item.Compatible) >= 32) throw new IOException(UiText.T("最多保存 32 套自定义预设。可覆盖已有同名预设。"));
            rows.Insert(0, preset);
            GameFiles.WriteText(path, original, json.Serialize(rows));
        }

        internal void Rename(string previousName, string newName) { ChangeName(previousName, CleanName(newName)); }

        internal void Delete(string name) { ChangeName(name, null); }

        private void ChangeName(string name, string replacement)
        {
            string original = Read(path);
            var rows = ReadRows(original);
            var current = rows.FirstOrDefault(item => String.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
            if (current == null) throw new IOException(UiText.T("预设已不存在，请重新读取。"));
            if (replacement == null) rows.Remove(current);
            else
            {
                if (rows.Any(item => !ReferenceEquals(item, current) && String.Equals(item.Name, replacement, StringComparison.OrdinalIgnoreCase)))
                    throw new IOException(UiText.T("已有同名预设。"));
                current.Name = replacement;
            }
            GameFiles.WriteText(path, original, json.Serialize(rows));
        }

        internal PersonalPreset Import(string file) { return Validate(json.Deserialize<PersonalPreset>(Read(file))); }

        internal void Export(PersonalPreset preset, string file)
        {
            var contents = json.Serialize(Validate(preset));
            LocalFiles.WriteNew(file, stream =>
            {
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false))) writer.Write(contents);
            });
        }
    }

    internal sealed partial class LauncherWindow
    {
        private ComboBox personalPicker;
        private Button applyPersonal, exportPersonal, renamePersonal, deletePersonal;
        private PersonalPreset sessionPersonalPreset;
        private bool GraphicsActionsReady { get { return !busy && !updating && !saveBusy && !backingUpSave && !clearingCache; } }
        private PersonalPresets Presets { get { return darnerWorkspace ? DarnerPresets : new PersonalPresets(game.Root, options); } }

        private UIElement PersonalPresetsCard()
        {
            var panel = new StackPanel();
            var head = new DockPanel { LastChildFill = true };
            var hint = HomeText("JSON", 11, "Muted");
            hint.FontFamily = MonoFont;
            DockPanel.SetDock(hint, Dock.Right);
            head.Children.Add(hint);
            head.Children.Add(Text(UiText.T("自定义预设"), 14, "Text", true));
            panel.Children.Add(head);
            personalPicker = new ComboBox { Margin = new Thickness(0, 8, 0, 1) };
            System.Windows.Automation.AutomationProperties.SetName(personalPicker, UiText.T("选择自定义预设"));
            panel.Children.Add(personalPicker);
            var tools = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            var savePersonal = Button(UiText.T("保存当前为预设"), SavePersonalPreset, "SubtleBtn");
            applyPersonal = Button(UiText.T("套用选中预设"), ApplyPersonalPreset, "Primary");
            applyPersonal.MinHeight = 28;
            applyPersonal.Padding = new Thickness(10, 4, 10, 4);
            applyPersonal.FontSize = 12;
            var importPersonal = Button(UiText.T("导入预设"), ImportPersonalPreset, "SubtleBtn");
            exportPersonal = Button(UiText.T("导出选中预设"), ExportPersonalPreset, "SubtleBtn");
            renamePersonal = Button(UiText.T("重命名预设"), RenamePersonalPreset, "SubtleBtn");
            deletePersonal = Button(UiText.T("删除选中预设"), DeletePersonalPreset, "SubtleBtn");
            deletePersonal.Foreground = Brush("Error");
            foreach (var button in new[] { applyPersonal, savePersonal, importPersonal, exportPersonal, renamePersonal, deletePersonal })
            {
                button.Margin = new Thickness(0, 0, 6, 6);
                tools.Children.Add(button);
            }
            personalPicker.SelectionChanged += delegate { UpdatePersonalPresetControls(); };
            panel.Children.Add(tools);
            try { ReloadPersonalPresets(null); }
            catch (Exception e) { panel.Children.Add(HomeText(e.Message, 12, "Error")); }
            return Card(panel, new Thickness(14, 11, 14, 6), new Thickness(0, 0, 0, 8));
        }

        private void UpdatePersonalPresetControls()
        {
            if (tab != HomeTab || personalPicker == null || applyPersonal == null) return;
            var item = personalPicker.SelectedItem as PersonalPreset;
            applyPersonal.IsEnabled = exportPersonal.IsEnabled = GraphicsActionsReady && item != null && item.Compatible;
            if (darnerWorkspace) applyPersonal.IsEnabled = applyPersonal.IsEnabled && CanEditDarner() && !darnerSession;
            renamePersonal.IsEnabled = deletePersonal.IsEnabled = item != null;
        }

        private void ReloadPersonalPresets(string name)
        {
            var items = Presets.List();
            personalPicker.ItemsSource = items;
            personalPicker.SelectedItem = items.FirstOrDefault(item => item.Name == name) ?? items.FirstOrDefault();
            UpdatePersonalPresetControls();
        }

        private string PromptName(string title, string value, int limit)
        {
            var dialog = SessionDialog(title, 500, 290);
            var root = DialogLayout(dialog);
            Add(root, Text(title, 19, "Text", true), 0);
            var entry = new TextBox { Text = value ?? "", MaxLength = limit, MinHeight = 34, Margin = new Thickness(0, 10, 0, 0),
                VerticalAlignment = VerticalAlignment.Top, VerticalContentAlignment = VerticalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(entry, title);
            Add(root, entry, 1);
            var actions = DialogActions(dialog, UiText.T("取消"));
            var accept = Button(UiText.T("保存"), delegate { dialog.DialogResult = true; }, "Primary");
            accept.IsDefault = true;
            accept.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(accept);
            Add(root, actions, 2);
            dialog.Loaded += delegate { entry.Focus(); entry.SelectAll(); };
            return dialog.ShowDialog() == true ? entry.Text : null;
        }

        private void SavePersonalPreset()
        {
            string input = PromptName(UiText.T("预设名称"), null, 60);
            if (input == null) return;
            if (darnerWorkspace)
            {
                SavePersonal(new PersonalPreset { Version = 2, Name = PersonalPresets.CleanName(input), Values = CurrentDarnerPreset() });
                return;
            }
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var option in options)
            {
                string value;
                if (!pending.TryGetValue(option.Key, out value)) value = baseline.Get(option.Key);
                if (option.Accepts(value)) values.Add(option.Key, value);
            }
            SavePersonal(new PersonalPreset { Version = 1, Name = PersonalPresets.CleanName(input), Values = values });
        }

        private void SavePersonal(PersonalPreset preset)
        {
            var store = Presets;
            bool exists = store.List().Any(item => String.Equals(item.Name, preset.Name, StringComparison.OrdinalIgnoreCase));
            if (exists && !ConfirmAction(UiText.T("覆盖同名预设？") + " " + preset.Name)) return;
            store.Save(preset, exists);
            ReloadPersonalPresets(preset.Name);
            Say(UiText.T("自定义预设已保存。"), false);
        }

        private void ApplyPersonalPreset()
        {
            var preset = personalPicker.SelectedItem as PersonalPreset;
            if (preset == null || !preset.Compatible || !GraphicsActionsReady) return;
            if (darnerWorkspace) StageDarnerPreset(preset, true);
            else if (StageGraphics(preset.Values)) sessionPersonalPreset = preset;
        }

        private void ImportPersonalPreset()
        {
            var dialog = new OpenFileDialog { Filter = "JSON (*.json)|*.json", CheckFileExists = true };
            if (dialog.ShowDialog(this) == true) SavePersonal(Presets.Import(dialog.FileName));
        }

        private void ExportPersonalPreset()
        {
            var preset = personalPicker.SelectedItem as PersonalPreset;
            if (preset == null || !preset.Compatible || !GraphicsActionsReady) return;
            var dialog = new SaveFileDialog { Filter = "JSON (*.json)|*.json", AddExtension = true, FileName = LocalFiles.ExportName(preset.Name, darnerWorkspace ? "darner-preset" : "larp-preset", ".json") };
            if (dialog.ShowDialog(this) != true) return;
            Presets.Export(preset, dialog.FileName);
            Say(UiText.T("预设已导出。"), false);
        }

        private void RenamePersonalPreset()
        {
            var preset = personalPicker.SelectedItem as PersonalPreset;
            if (preset == null) return;
            string input = PromptName(UiText.T("重命名预设"), preset.Name, 60);
            if (input == null) return;
            string name = PersonalPresets.CleanName(input);
            Presets.Rename(preset.Name, name);
            if (darnerWorkspace && darnerPersonalPreset == preset.Name) darnerPersonalPreset = name;
            if (!darnerWorkspace && sessionPersonalPreset != null && sessionPersonalPreset.Name == preset.Name) sessionPersonalPreset.Name = name;
            ReloadPersonalPresets(name);
            Say(UiText.T("预设已重命名。"), false);
        }

        private void DeletePersonalPreset()
        {
            var preset = personalPicker.SelectedItem as PersonalPreset;
            if (preset == null || !ConfirmAction(UiText.T("删除选中的自定义预设？") + Environment.NewLine + preset.Name)) return;
            Presets.Delete(preset.Name);
            if (darnerWorkspace && darnerPersonalPreset == preset.Name) darnerPersonalPreset = null;
            if (!darnerWorkspace && sessionPersonalPreset != null && sessionPersonalPreset.Name == preset.Name) sessionPersonalPreset = null;
            ReloadPersonalPresets(null);
            Say(UiText.T("预设已删除。"), false);
        }

        private bool StageGraphics(IDictionary<string, string> values)
        {
            RequireConfigIdle();
            var current = game.ReadGraphics();
            if (current.SourcePath != baseline.SourcePath || current.Original != baseline.Original)
                throw new IOException(UiText.T("画面配置已变化，请在画面设置中重新读取后再选。"));
            var changes = values.Where(pair => !String.Equals(baseline.Get(pair.Key), pair.Value, StringComparison.OrdinalIgnoreCase))
                .ToDictionary(pair => pair.Key, pair => pair.Value);
            if (changes.Count == 0 && pending.Count == 0 && homeFrameSource == null)
            {
                Say(UiText.T("当前画面设置已相同，无需保存。"), false);
                return true;
            }
            if (pending.Count > 0 && !OwnsDraft() && !ConfirmAction(UiText.T("替换现有未保存的画面改动？"))) return false;
            pending.Clear();
            foreach (var pair in changes) pending[pair.Key] = pair.Value;
            homeDraft = new Dictionary<string, string>(pending);
            homeTier = -1;
            namedHome = -1;
            sessionPersonalPreset = null;
            ClearHomeFrameDraft();
            if (tab == 1) FillAdvanced();
            else if (tab == 0) SelectTab(0);
            UpdateControls();
            Say(UiText.T(pending.Count > 0 || HomeSessionDirty() ? "已预览，保存后生效。" : "当前画面设置已相同，无需保存。"), false);
            return true;
        }

        private void ResetGraphics()
        {
            if (!GraphicsActionsReady) return;
            RequireConfigIdle();
            if (pending.Count == 0 && homeFrameSource == null && options.All(option => baseline.Get(option.Key) == "default"))
            {
                Say(UiText.T("画面设置已是默认值，无需保存。"), false);
                return;
            }
            if (!ConfirmAction(UiText.T("将启动器中的所有画面选项恢复为默认值？确认后可先预览，再保存。"))) return;
            StageGraphics(options.ToDictionary(option => option.Key, option => "default"));
        }

        private static string GraphicsCategory(GraphicsOption option)
        {
            string key = option.Key;
            if (key.StartsWith("rt_", StringComparison.Ordinal) || key == "bvh_quality") return UiText.T("光线追踪");
            if (key.Contains("shadow")) return UiText.T("阴影");
            if (key.StartsWith("water", StringComparison.Ordinal)) return UiText.T("水面");
            if (key.StartsWith("volumetrics", StringComparison.Ordinal)) return UiText.T("体积光");
            if (key.Contains("texture") || key.Contains("lod") || key.Contains("tex_") || key.Contains("mip")) return UiText.T("纹理与 LOD");
            return option.Section == "picture" ? UiText.T("显示与帧率") : UiText.T("其他渲染");
        }

        private void ShowChanges()
        {
            var rows = options.Where(option => pending.ContainsKey(option.Key)).Select(option =>
                option.Name + "  [" + option.Key + "]" + Environment.NewLine +
                "  " + Display(baseline.Get(option.Key)) + "  →  " + Display(pending[option.Key])).ToList();
            if (homeFrameTarget != null) rows.Add(UiText.T("启动帧率上限") + "  " + Display(frameOverride) + "  →  " + homeFrameTarget);
            if (console.SelectedIndex != homeSavedDevice)
                rows.Add(UiText.T("主机模式") + "  Series " + (homeSavedDevice == 1 ? "S" : "X") + "  →  Series " + (console.SelectedIndex == 1 ? "S" : "X"));
            if ((intro.IsChecked == true) != homeSavedIntro)
                rows.Add(UiText.T("播放开场动画") + "  " + Display(homeSavedIntro ? "on" : "off") + "  →  " + Display(intro.IsChecked == true ? "on" : "off"));
            if (namedHome != savedNamedHome)
                rows.Add(UiText.T("启动偏好") + "  " + (savedNamedHome >= 0 ? HomePreset.All[savedNamedHome].Name : UiText.T("常规启动")) +
                    "  →  " + (namedHome >= 0 ? HomePreset.All[namedHome].Name : UiText.T("常规启动")));
            ShowTextDialog(UiText.T("待保存修改"), rows.Count == 0 ? UiText.T("没有未保存的修改") : String.Join(Environment.NewLine + Environment.NewLine, rows));
        }

        private void ShowTextDialog(string title, string value)
        {
            var dialog = SessionDialog(title, 780, 550);
            var root = DialogLayout(dialog);
            Add(root, HomeText(title, 20, "Text", true), 0);
            var readout = new TextBox { Text = value, TextWrapping = TextWrapping.Wrap, IsReadOnly = true, AcceptsReturn = true,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 10, 0, 0), Padding = new Thickness(9) };
            Add(root, readout, 1);
            Add(root, DialogActions(dialog, UiText.T("关闭窗口")), 2);
            dialog.ShowDialog();
        }
    }
}
