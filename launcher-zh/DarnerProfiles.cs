using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Controls;

namespace LarpLauncher
{
    internal sealed partial class LauncherWindow
    {
        private SaveLibrary darnerLibrary;

        private void SelectDarnerProfile(string id)
        {
            RequireDarnerDataIdle();
            if (!DarnerSaveLibrary().Ready(id)) throw new IOException(UiText.T("存档档案不存在或不完整。"));
            DarnerRuntime.WithLock(darnerHome, () =>
                GameFiles.WriteText(DarnerProfilePreference, GameFiles.ReadText(DarnerProfilePreference), id));
            darnerProfile = id;
        }

        private string DarnerProfileGraphicsFile(string id)
        {
            if (!SaveLibrary.IsId(id)) throw new IOException(UiText.T("存档档案编号无效。"));
            return Path.Combine(Path.GetDirectoryName(DarnerSaveLibrary().Inbox), "graphics", id + ".json");
        }

        private void SyncDarnerProfileGraphics(bool all, string chosen)
        {
            RequireDarnerSettings();
            RequireDarnerDataIdle();
            if (DarnerGraphicsDirty()) throw new IOException(EditorField.L("请先保存当前画面设置。", "Save the current graphics settings first."));
            if (!ConfirmAction(EditorField.L("将当前 Darner 画面设置复制到指定档案？", "Copy the current Darner graphics to the selected profiles?"))) return;
            var saves = DarnerSaveLibrary();
            var ids = all ? saves.List().Select(item => item.Id).ToArray() : new[] { chosen };
            string content = new JavaScriptSerializer().Serialize(CurrentDarnerPreset());
            int copied = 0;
            var errors = new List<string>();
            DarnerRuntime.WithLock(darnerHome, () =>
            {
                if (GameFiles.ReadText(darnerSettingsPath) != darnerSnapshot)
                    throw new IOException(UiText.T("配置文件刚被其他程序修改。请重新读取后再保存。"));
                foreach (string id in ids)
                {
                    try
                    {
                        if (!saves.Ready(id)) throw new IOException(UiText.T("存档档案不存在或不完整。"));
                        string path = DarnerProfileGraphicsFile(id);
                        if (File.Exists(path)) LocalFiles.RequireRegular(path);
                        GameFiles.WriteText(path, GameFiles.ReadText(path), content);
                        copied++;
                    }
                    catch (IOException error) { errors.Add(error.Message); }
                    catch (UnauthorizedAccessException error) { errors.Add(error.Message); }
                }
            });
            Say(EditorField.L("已同步画质档案数 · ", "Graphics copied to profiles · ") + copied +
                (errors.Count == 0 ? "" : " · " + String.Join(" · ", errors.Distinct())), errors.Count != 0);
        }

        private void ApplyDarnerProfileGraphics(string id)
        {
            RequireDarnerSettings();
            string path = DarnerProfileGraphicsFile(id);
            if (!File.Exists(path)) throw new IOException(EditorField.L("此档案尚未保存画质快照。", "This profile has no graphics snapshot."));
            LocalFiles.RequireRegular(path);
            if (new FileInfo(path).Length > 128 * 1024) throw new InvalidDataException(path);
            var values = new JavaScriptSerializer().Deserialize<Dictionary<string, string>>(GameFiles.ReadText(path));
            var allowed = new HashSet<string>(DarnerPresetFields().Select(field => field.Key), StringComparer.Ordinal);
            if (values == null || values.Count == 0 || values.Keys.Any(key => !allowed.Contains(key)))
                throw new IOException(EditorField.L("此档案的画质设置不兼容。", "This profile's graphics snapshot is incompatible."));
            foreach (var item in values) DarnerMenu.Validate(item.Key, item.Value);
            StageDarnerPreset(new PersonalPreset { Name = EditorField.L("档案画质", "Profile graphics"), Values = values }, true);
        }

        private async void ScanDarnerInbox(bool immediate)
        {
            if (saveBusy || darnerSession || clearingCache || darnerDownload != null || darnerMovePending) return;
            try
            {
                var library = DarnerSaveLibrary();
                if (!immediate && !Directory.Exists(library.Inbox)) return;
                RequireDarnerDataIdle();
                string home = darnerHome;
                saveBusy = true;
                string[] messages = null;
                await Task.Run(() => DarnerRuntime.WithLock(home, () => messages = library.ScanInbox(immediate)));
                if (!darnerWorkspace) return;
                if (messages.Length > 0)
                {
                    if (tab == SavesTab) SelectTab(SavesTab);
                    Say(String.Join(" · ", messages), false);
                }
                else if (immediate) Say(EditorField.L("暂未找到新存档。", "No new saves were found."), false);
            }
            catch (Exception error) { if (immediate) Say(error.Message, true); }
            finally { saveBusy = false; if (darnerWorkspace) UpdateDarnerChrome(); }
        }

        private void AddDarnerSaveTools(WrapPanel tools, SaveLibrary library, ComboBox picker, Action reload)
        {
            AddTool(tools, UiText.T("打开自动导入目录"), () => { library.EnsureInbox(); Open(library.Inbox, true); });
            AddTool(tools, UiText.T("立即扫描"), () => ScanDarnerInbox(true));
            AddTool(tools, EditorField.L("导入 100% 存档", "Import 100% story save"), () =>
            {
                RequireDarnerDataIdle();
                DarnerRuntime.WithLock(darnerHome, () => library.Import(Extras.VerifiedStory(), UiText.T("100%存档")));
                reload();
                Say(EditorField.L("100% 存档已导入，请在列表中选用。", "100% story save imported. Select it in the list to use it."), false);
            });
            AddTool(tools, EditorField.L("改名", "Rename"), () =>
            {
                var profile = picker.SelectedItem as SaveProfile;
                if (profile == null || profile.Id == SaveLibrary.DefaultId) return;
                string newName = PromptName(EditorField.L("重命名档案", "Rename save profile"), profile.Name, 100);
                if (newName == null) return;
                RequireDarnerDataIdle();
                DarnerRuntime.WithLock(darnerHome, () => library.Rename(profile.Id, newName));
                reload();
                Say(EditorField.L("档案已重命名。", "Save profile renamed."), false);
            });
            AddTool(tools, EditorField.L("删除档案", "Delete profile"), () =>
            {
                var profile = picker.SelectedItem as SaveProfile;
                if (profile == null) return;
                RequireDarnerDataIdle();
                if (profile.Id == SaveLibrary.DefaultId || profile.Id == darnerProfile)
                    throw new IOException(UiText.T("本机原存档和当前使用的档案不可删除。"));
                if (!ConfirmAction(EditorField.L("删除选中的 Darner 存档档案？", "Delete the selected Darner save profile?") + "\n" + profile.Name)) return;
                DarnerRuntime.WithLock(darnerHome, () => library.Delete(profile.Id, () =>
                {
                    string saved = GameFiles.ReadText(DarnerProfilePreference).Trim();
                    return SaveLibrary.IsId(saved) ? saved : darnerProfile;
                }));
                string graphics = DarnerProfileGraphicsFile(profile.Id);
                if (File.Exists(graphics)) { LocalFiles.RequireRegular(graphics); File.Delete(graphics); }
                reload();
                Say(EditorField.L("档案已删除。", "Save profile deleted."), false);
            });
            AddTool(tools, EditorField.L("同步画质到选中档案", "Copy graphics to selected profile"),
                () => SyncDarnerProfileGraphics(false, (string)picker.SelectedValue));
            AddTool(tools, EditorField.L("同步画质到全部档案", "Copy graphics to all profiles"),
                () => SyncDarnerProfileGraphics(true, SaveLibrary.DefaultId));
            AddTool(tools, EditorField.L("套用档案画质", "Apply profile graphics"),
                () => ApplyDarnerProfileGraphics((string)picker.SelectedValue));
        }

        private void BackupDarnerIfEnabled(string key)
        {
            var settings = DarnerDesktop();
            if (settings.GetEntry(key) != "1") return;
            DarnerRuntime.WithLock(darnerHome, () => DarnerSaveLibrary().RotateAutomaticBackups(darnerProfile, BackupRetention(settings)));
        }
    }
}
