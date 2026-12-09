using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace LarpLauncher
{
    internal sealed partial class SaveLibrary
    {
        private string CheckedTitle(string id)
        {
            if (!Ready(id)) throw new IOException(UiText.T("存档档案不存在或不完整。"));
            string title = TitleDirectory(id);
            if (Directory.Exists(root)) LocalFiles.RequireRegular(root);
            if (Directory.Exists(title))
            {
                LocalFiles.RequireRegular(Path.GetDirectoryName(title));
                LocalFiles.RequireRegular(title);
            }
            return title;
        }

        internal void Rename(string id, string name)
        {
            if (id == DefaultId) throw new IOException(UiText.T("本机原存档的名称固定。"));
            CheckedTitle(id);
            name = (name ?? "").Trim();
            if (name.Length == 0 || name.Length > 100 || name.Any(Char.IsControl))
                throw new IOException(UiText.T("请输入 1 到 100 个字符的档案名称。"));
            string file = Path.Combine(Profiles, id, "name.txt");
            LocalFiles.RequireRegular(file);
            GameFiles.WriteText(file, GameFiles.ReadText(file), name, Utf8);
        }

        internal void Delete(string id, Func<string> activeProfile)
        {
            if (id == DefaultId || id == activeProfile())
                throw new IOException(UiText.T("本机原存档和当前使用的档案不可删除。"));
            CheckedTitle(id);
            string directory = Path.Combine(Profiles, id);
            // Validate every descendant, including files outside the save payload, before removing the entry.
            foreach (var file in LocalFiles.Files(directory)) LocalFiles.RequireRegular(file.FullName);
            if (id == activeProfile()) throw new IOException(UiText.T("本机原存档和当前使用的档案不可删除。"));
            string retired = Path.Combine(Profiles, ".deleted-" + Guid.NewGuid().ToString("N"));
            Directory.Move(directory, retired);
            try { LocalFiles.RemoveTree(retired); }
            catch (Exception error)
            {
                throw new IOException(UiText.T("档案已移出列表，但部分文件仍被占用。") + " " + Path.GetFileName(retired), error);
            }
        }

        internal string Describe(string id)
        {
            string title = CheckedTitle(id);
            var saves = LocalFiles.Files(Path.Combine(title, "saves")).ToArray();
            string storagePath = Path.Combine(title, "storage");
            var storage = LocalFiles.Files(storagePath).ToArray();
            var files = saves.Concat(storage).ToArray();
            string updated = files.Length == 0 ? "—" : files.Max(file => file.LastWriteTime).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            string note = storage.Length > 0 ? UiText.T("含 storage 数据") :
                Directory.Exists(storagePath) ? UiText.T("storage 为空") : UiText.T("无 storage 目录");
            return UiText.T("最后更新") + " " + updated + "  ·  " + LocalFiles.Size(files.Sum(file => file.Length)) + "  ·  " + note;
        }

        internal void Export(string id, string output)
        {
            string title = CheckedTitle(id);
            string saveDir = Path.Combine(title, "saves"), storageDir = Path.Combine(title, "storage");
            string outputPath = Path.GetFullPath(output);
            if (!Same(Path.GetExtension(outputPath), ".zip") ||
                outputPath.StartsWith(title + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new IOException(UiText.T("请把 ZIP 保存到存档目录之外。"));

            var files = LocalFiles.Files(saveDir).Select(file => ExportFile(saveDir, "saves/", file))
                .Concat(LocalFiles.Files(storageDir).Select(file => ExportFile(storageDir, "storage/", file))).ToArray();
            bool hasStorage;
            var payload = ValidatedPayload(files, out hasStorage);
            LocalFiles.WriteNew(outputPath, target =>
            {
                using (var zip = new ZipArchive(target, ZipArchiveMode.Create, true))
                foreach (var item in payload)
                {
                    using (var input = item.Open())
                    using (var entry = zip.CreateEntry(item.Path, CompressionLevel.Optimal).Open()) input.CopyTo(entry);
                }
            });
        }

        private static SourceFile ExportFile(string parent, string prefix, FileInfo file)
        {
            string relative = file.FullName.Substring(parent.Length + 1).Replace(Path.DirectorySeparatorChar, '/');
            return new SourceFile(RuntimeUpdate.ArchivePath(prefix + relative), file.Length, () =>
            {
                LocalFiles.RequireRegular(file.FullName);
                return file.OpenRead();
            });
        }
    }

    internal sealed partial class GameFiles
    {
        internal sealed class GraphicsSyncResult
        {
            internal string Message;
            internal bool Error;
        }

        private void WithSaveSelectionLock(Action operation)
        {
            string dir = Path.Combine(Root, ".larp-launcher");
            Directory.CreateDirectory(dir);
            LocalFiles.RequireRegular(dir);
            string path = Path.Combine(dir, "save-selection.lock");
            if (File.Exists(path)) LocalFiles.RequireRegular(path);
            FileStream held;
            try { held = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) { throw new IOException(UiText.T("另一项操作正在使用存档，或存档配置目录不可写。请稍后重试。")); }
            using (held) operation();
        }

        internal void DeleteSaveProfile(string id)
        {
            WithSaveSelectionLock(() =>
            {
                if (IsGameRunning()) throw new IOException(UiText.T("请先退出游戏。"));
                Saves.Delete(id, () => SaveProfileId);
            });
        }

        internal GraphicsSyncResult SyncGraphicsProfiles(string expectedSource, IEnumerable<SaveProfile> profiles)
        {
            var result = new GraphicsSyncResult();
            var rows = new List<string>();
            WithSaveSelectionLock(() =>
            {
                if (IsGameRunning()) throw new IOException(UiText.T("请先退出游戏。"));
                string source = TitleDataPath, input = Path.Combine(source, "settings.ini");
                if (!String.Equals(input, expectedSource, StringComparison.OrdinalIgnoreCase))
                    throw new IOException(UiText.T("已切换存档，请重新读取画面设置后再同步。"));
                LocalFiles.RequireRegular(Root);
                CheckSettingsLocation(source, input);
                // Without settings.ini the runtime uses its defaults. An empty file preserves
                // those defaults at the destination and can roll back through SaveRecoverable.
                string values = ReadText(input);
                foreach (var profile in profiles)
                {
                    if (profile.Id == SaveProfileId) continue;
                    try
                    {
                        if (!Saves.Ready(profile.Id)) throw new IOException(UiText.T("存档档案不存在或不完整。"));
                        string file = Path.Combine(profile.TitleDirectory, "settings.ini");
                        WithGraphicsLock(profile.Id, () =>
                        {
                            CheckSettingsLocation(profile.TitleDirectory, file);
                            SaveRecoverable(file, profile.Id, ReadText(file), values);
                        });
                        rows.Add(profile.Name + "  " + UiText.T("已同步"));
                    }
                    catch (IOException e) { result.Error = true; rows.Add(profile.Name + "  " + e.Message); }
                    catch (UnauthorizedAccessException e) { result.Error = true; rows.Add(profile.Name + "  " + e.Message); }
                }
            });
            result.Message = String.Join(Environment.NewLine, rows);
            return result;
        }

        private static void CheckSettingsLocation(string title, string file)
        {
            string parent = Path.GetDirectoryName(title);
            if (Directory.Exists(parent)) LocalFiles.RequireRegular(parent);
            if (Directory.Exists(title)) LocalFiles.RequireRegular(title);
            if (File.Exists(file) || Directory.Exists(file)) LocalFiles.RequireRegular(file);
        }
    }

    internal sealed partial class LauncherWindow
    {
        private Button renameSave, deleteSave, exportSave, syncSelectedSave, syncAllSaves;
        private TextBlock profileInfo;
        private SaveProfile SelectedSave { get { return savePicker == null ? null : savePicker.SelectedItem as SaveProfile; } }

        private void AddSaveActions(StackPanel library)
        {
            profileInfo = HomeText("", 12, "Muted");
            profileInfo.Margin = new Thickness(0, 6, 0, 6);
            library.Children.Add(profileInfo);
            var actions = new WrapPanel();
            renameSave = Button(UiText.T("重命名"), RenameSelectedSave);
            deleteSave = Button(UiText.T("删除档案"), DeleteSelectedSave);
            exportSave = Button(UiText.T("导出存档 ZIP"), ExportSelectedSave);
            syncSelectedSave = Button(UiText.T("同步画面到选中档案"), delegate { SyncSelectedGraphics(false); });
            syncAllSaves = Button(UiText.T("同步画面到全部档案"), delegate { SyncSelectedGraphics(true); });
            ToolTipService.SetShowOnDisabled(syncSelectedSave, true);
            ToolTipService.SetShowOnDisabled(syncAllSaves, true);
            foreach (var button in new[] { renameSave, deleteSave, exportSave, syncSelectedSave, syncAllSaves })
            {
                button.Margin = new Thickness(0, 0, 8, 6);
                actions.Children.Add(button);
            }
            library.Children.Add(actions);
        }

        private void UpdateSaveActions()
        {
            if (profileInfo == null || savePicker == null) return;
            var selected = SelectedSave;
            bool active = selected != null && selected.Id == game.SaveProfileId;
            bool owned = selected != null && selected.Id != SaveLibrary.DefaultId;
            renameSave.IsEnabled = owned && !saveBusy;
            deleteSave.IsEnabled = owned && !active && !busy && !saveBusy;
            exportSave.IsEnabled = selected != null && !saveBusy && (!active || !busy);
            syncSelectedSave.IsEnabled = selected != null && !active && !busy && !saveBusy && pending.Count == 0;
            syncAllSaves.IsEnabled = profiles.Length > 1 && !busy && !saveBusy && pending.Count == 0;
            syncSelectedSave.ToolTip = syncAllSaves.ToolTip = pending.Count > 0 ? UiText.T("请先保存或放弃未保存的画面修改。") : null;
        }

        private async void ReadSaveInfo()
        {
            var selected = SelectedSave;
            var label = profileInfo;
            if (label == null) return;
            label.Text = selected == null ? "" : UiText.T("正在读取档案信息…");
            if (selected == null) return;
            try
            {
                string text = await Task.Run(() => game.Saves.Describe(selected.Id));
                if (ReferenceEquals(label, profileInfo) && SelectedSave == selected) label.Text = text;
            }
            catch (Exception e) { if (SelectedSave == selected) label.Text = e.Message; }
        }

        private void RenameSelectedSave()
        {
            var selected = SelectedSave;
            if (selected == null) return;
            string name = PromptName(UiText.T("重命名档案"), selected.Name, 100);
            if (name == null) return;
            game.Saves.Rename(selected.Id, name);
            profiles = game.Saves.List();
            FillSaveList(selected.Id);
            Say(UiText.T("档案已重命名。"), false);
        }

        private async void DeleteSelectedSave()
        {
            var selected = SelectedSave;
            if (selected == null || saveBusy) return;
            try { RequireIdle(); }
            catch (Exception e) { Say(e.Message, true); return; }
            if (!ConfirmAction(UiText.T("永久删除选中的存档档案？") + Environment.NewLine + selected.Name)) return;
            await ProcessSaves(() =>
            {
                try { game.DeleteSaveProfile(selected.Id); return new SaveResult(UiText.T("档案已删除。"), game.SaveProfileId, false); }
                catch (IOException e) { return new SaveResult(e.Message, game.SaveProfileId, true); }
            });
        }

        private async void ExportSelectedSave()
        {
            var selected = SelectedSave;
            if (selected == null || saveBusy) return;
            var dialog = new SaveFileDialog { FileName = LocalFiles.ExportName(selected.Name, "larp-save", ".zip"), Filter = "ZIP (*.zip)|*.zip", AddExtension = true };
            if (dialog.ShowDialog(this) != true) return;
            await ProcessSaves(() =>
            {
                if (game.SaveProfileId == selected.Id && game.IsGameRunning())
                    throw new IOException(UiText.T("导出正在使用的存档前，请先退出游戏。"));
                game.Saves.Export(selected.Id, dialog.FileName);
                return new SaveResult(UiText.T("存档 ZIP 已导出。"), selected.Id, false);
            });
        }

        private async void SyncSelectedGraphics(bool all)
        {
            if (saveBusy || pending.Count > 0) return;
            var selected = SelectedSave;
            var targets = (all ? profiles : new[] { selected }).Where(profile => profile != null && profile.Id != game.SaveProfileId).ToArray();
            if (targets.Length == 0) return;
            string input = baseline.SourcePath;
            if (!ConfirmAction(UiText.T("用当前档案的画面设置覆盖以下档案的 settings.ini？") +
                Environment.NewLine + String.Join(Environment.NewLine, targets.Select(profile => profile.Name)))) return;
            await ProcessSaves(() =>
            {
                var result = game.SyncGraphicsProfiles(input, targets);
                return new SaveResult(result.Message, selected == null ? null : selected.Id, result.Error);
            });
        }
    }
}
