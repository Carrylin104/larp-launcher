using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;

namespace LarpLauncher
{
    internal sealed partial class LauncherWindow
    {
        private string darnerPersonalPreset;
        private string darnerDesktopPath { get { return IOPath("darner-desktop.ini"); } }
        private IniDocument DarnerDesktop() { return new IniDocument(GameFiles.ReadText(darnerDesktopPath), true); }

        private static IEnumerable<DarnerField> DarnerPresetFields()
        {
            return DarnerMenu.Fields.Where(field => field.Key != DarnerMenu.Adapter &&
                field.Key != "DARNER_MENU_LANGUAGE" && (field.Page == "picture" || field.Page == "effects" ||
                field.Page == "lighting" || field.Page == "memory" || field.Page == "framegen" ||
                field.Page == "display" || field.Page == "stats"));
        }

        private PersonalPresets DarnerPresets
        {
            get
            {
                var fields = DarnerPresetFields().ToDictionary(field => field.Key, StringComparer.Ordinal);
                return new PersonalPresets(IOPath("darner-graphics-presets.json"), 2, fields.Count,
                    (key, value) => fields.ContainsKey(key) &&
                        (value == null || fields[key].Choices.Any(choice => choice.Value == value)));
            }
        }

        private Dictionary<string, string> CurrentDarnerPreset()
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var field in DarnerPresetFields())
            {
                string value = DarnerValue(field.Key);
                if (value == null || field.Choices.Any(choice => choice.Value == value)) result.Add(field.Key, value);
            }
            return result;
        }

        private bool StageDarnerPreset(PersonalPreset preset, bool confirm)
        {
            RequireDarnerSettings();
            if (confirm && DarnerGraphicsDirty() && !ConfirmAction(UiText.T("替换现有未保存的画面改动？"))) return false;
            foreach (var pair in preset.Values) SetDarnerChange(pair.Key, pair.Value);
            SetDarnerChange(DarnerMenu.Preset, "custom");
            darnerPersonalPreset = preset.Name;
            if (refreshDarnerChoices != null) refreshDarnerChoices();
            UpdateDarnerChrome();
            Say(UiText.T(DarnerGraphicsDirty() ? "已预览，保存后生效。" : "当前画面设置已相同，无需保存。"), false);
            return true;
        }

        private void ResetDarnerGraphics()
        {
            RequireDarnerSettings();
            if (!ConfirmAction(UiText.T("将启动器中的所有画面选项恢复为默认值？确认后可先预览，再保存。"))) return;
            foreach (var field in DarnerPresetFields()) SetDarnerChange(field.Key, null);
            SetDarnerChange(DarnerMenu.Preset, null);
            darnerPersonalPreset = null;
            if (refreshDarnerChoices != null) refreshDarnerChoices();
            UpdateDarnerChrome();
            Say(UiText.T(DarnerGraphicsDirty() ? "已预览，保存后生效。" : "当前画面设置已相同，无需保存。"), false);
        }

        private void ShowDarnerDesktopOptions()
        {
            var edit = new GameFiles.EditableIni(darnerDesktopPath);
            EditFields(EditorField.L("桌面与自动备份", "Desktop and automatic backups"),
                EditorField.L("Darner 可单独设置窗口行为和备份策略。默认保留最近 5 份自动备份。",
                    "Darner has separate window and backup preferences. The default retention is five."),
                DesktopOptions, field => edit.Document.GetEntry(field.Key), values =>
                {
                    var changed = new IniDocument(edit.Document.Original, true);
                    foreach (var pair in values) changed.Set(null, pair.Key.Key, pair.Value);
                    edit.Write(changed);
                });
        }

        private void QuickLaunchDarner(LaunchRequest request)
        {
            RequireIdle();
            SwitchWorkspace(true);
            CheckDarnerLaunch(request.Profile ?? darnerProfile);
            var custom = request.Personal == null ? null :
                Presets.List().FirstOrDefault(item => item.Name == request.Personal && item.Compatible);
            if (request.Personal != null && custom == null)
                throw new IOException(EditorField.L("快捷方式中的自定义预设不存在或不兼容。", "The shortcut's custom preset is missing or incompatible."));
            if (request.Preset != null)
                PreviewDarnerPreset(DarnerMenu.Presets.First(item => item.Name.Value == request.Preset));
            if (custom != null) StageDarnerPreset(custom, false);
            if (DarnerGraphicsDirty()) SaveDarnerGraphics();
            if (request.Profile != null) SelectDarnerProfile(request.Profile);
            LaunchDarner();
        }
    }
}
