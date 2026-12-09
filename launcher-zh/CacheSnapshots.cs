using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace LarpLauncher
{
    internal sealed partial class GameFiles
    {
        internal string SnapshotFolder { get { return Path.Combine(Root, ".larp-launcher", "cache-snapshots"); } }
        private const string CacheFingerprint = "larp-cache.sha256";

        internal string SnapshotName()
        {
            return "larp-cache-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".zip";
        }

        internal void BackupCacheIfEnabled()
        {
            if (DesktopPreferences().GetEntry("backup_cache") != "1" || !Directory.Exists(CachePath)) return;
            if (!LocalFiles.Files(CachePath).Any()) return;
            Directory.CreateDirectory(SnapshotFolder);
            LocalFiles.RequireRegular(SnapshotFolder);
            SaveCacheSnapshot(Path.Combine(SnapshotFolder, SnapshotName()));
        }

        internal void SaveCacheSnapshot(string output)
        {
            output = Path.GetFullPath(output);
            if (output.StartsWith(CachePath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new IOException(EditorField.L("请把快照保存到 cache 目录之外。", "Save the snapshot outside the cache directory."));
            WithSessionConfigLock(() =>
            {
                LocalFiles.RequireRegular(Root);
                var files = LocalFiles.Files(CachePath).ToArray();
                if (files.Length == 0) throw new IOException(EditorField.L("着色器缓存为空。", "The shader cache is empty."));
                string hash = RuntimeUpdate.Fingerprint(RuntimePath(false));
                if (hash == null) throw new IOException(EditorField.L("找不到当前运行库的指纹。", "The runtime fingerprint is unavailable."));
                LocalFiles.WriteNew(output, stream =>
                {
                    using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                    {
                        using (var writer = new StreamWriter(zip.CreateEntry(CacheFingerprint).Open(), Encoding.ASCII)) writer.Write(hash);
                        foreach (var file in files)
                        {
                            string path = RuntimeUpdate.ArchivePath(file.FullName.Substring(CachePath.Length + 1));
                            if (path == null) throw new IOException(EditorField.L("缓存文件名无效。", "A cache filename is invalid."));
                            LocalFiles.RequireRegular(file.FullName);
                            using (var input = File.OpenRead(file.FullName))
                            using (var entry = zip.CreateEntry("cache/" + path, CompressionLevel.Fastest).Open())
                                input.CopyTo(entry);
                        }
                    }
                });
            });
        }

        internal void RestoreCacheSnapshot(string input)
        {
            string cacheRoot = Path.GetFullPath(CachePath) + Path.DirectorySeparatorChar;
            if (Path.GetFullPath(input).StartsWith(cacheRoot, StringComparison.OrdinalIgnoreCase))
                throw new IOException(EditorField.L("请先将快照移到 cache 目录之外。", "Move the snapshot outside the cache directory first."));
            WithSessionConfigLock(() =>
            {
                LocalFiles.RequireRegular(Root);
                if (Directory.Exists(CachePath))
                {
                    LocalFiles.RequireRegular(CachePath);
                    foreach (var file in LocalFiles.Files(CachePath)) LocalFiles.RequireRegular(file.FullName);
                }
                string staging = Path.Combine(Root, ".cache-restore-" + Guid.NewGuid().ToString("N"));
                string previous = staging + "-previous";
                try
                {
                    using (var source = File.OpenRead(input))
                    using (var zip = new ZipArchive(source, ZipArchiveMode.Read))
                    {
                        var marker = zip.GetEntry(CacheFingerprint);
                        if (marker == null || marker.Length != 64) throw new IOException(EditorField.L("快照缺少运行库指纹。", "The snapshot has no runtime fingerprint."));
                        using (var reader = new StreamReader(marker.Open(), Encoding.ASCII))
                        {
                            if (!StableWindows.Eq(RuntimeUpdate.Fingerprint(RuntimePath(false)), reader.ReadToEnd()))
                                throw new IOException(EditorField.L("快照与当前运行库的 SHA-256 不匹配。先切回快照对应版本。", "The snapshot's SHA-256 does not match this runtime. Switch back to the matching runtime first."));
                        }
                        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        long needed = 0;
                        foreach (var entry in zip.Entries.Where(entry => entry != marker))
                        {
                            string path = RuntimeUpdate.ArchivePath(entry.FullName);
                            if (path == null || !path.StartsWith("cache/", StringComparison.Ordinal) || !paths.Add(path))
                                throw new IOException(EditorField.L("缓存快照有无效或重复路径。", "The snapshot contains an invalid or duplicate path."));
                            needed = checked(needed + entry.Length);
                        }
                        if (paths.Count == 0) throw new IOException(EditorField.L("缓存快照为空。", "The cache snapshot is empty."));
                        if (new DriveInfo(Path.GetPathRoot(Root)).AvailableFreeSpace < needed)
                            throw new IOException(EditorField.L("磁盘空间不足，无法解包缓存快照。", "There is not enough disk space to unpack the snapshot."));
                        Directory.CreateDirectory(staging);
                        foreach (var entry in zip.Entries.Where(entry => entry != marker))
                        {
                            string destination = Path.Combine(staging, RuntimeUpdate.ArchivePath(entry.FullName).Substring(6).Replace('/', Path.DirectorySeparatorChar));
                            Directory.CreateDirectory(Path.GetDirectoryName(destination));
                            using (var item = entry.Open())
                            using (var file = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                            {
                                var buffer = new byte[65536];
                                long remaining = entry.Length;
                                int read;
                                while ((read = item.Read(buffer, 0, buffer.Length)) != 0)
                                {
                                    remaining -= read;
                                    if (remaining < 0) throw new IOException(EditorField.L("缓存快照数据超出声明大小。", "Snapshot data exceeds its declared size."));
                                    file.Write(buffer, 0, read);
                                }
                                if (remaining != 0) throw new IOException(EditorField.L("缓存快照内容不完整。", "The snapshot is incomplete."));
                            }
                        }
                    }
                    if (IsGameRunning()) throw new IOException(UiText.T("请先退出游戏。"));
                    if (Directory.Exists(CachePath)) Directory.Move(CachePath, previous);
                    try { Directory.Move(staging, CachePath); }
                    catch
                    {
                        if (Directory.Exists(previous)) Directory.Move(previous, CachePath);
                        throw;
                    }
                    if (Directory.Exists(previous)) LocalFiles.RemoveTree(previous);
                }
                finally { if (Directory.Exists(staging)) LocalFiles.RemoveTree(staging); }
            });
        }
    }

    internal sealed partial class LauncherWindow
    {
        private Button exportCache, restoreCache;

        private void AddCacheSnapshots(WrapPanel tools)
        {
            exportCache = Button(EditorField.L("备份缓存快照", "Back up cache"), ExportCacheSnapshot);
            restoreCache = Button(EditorField.L("恢复缓存快照", "Restore cache"), RestoreCacheSnapshotAction);
            foreach (var button in new[] { exportCache, restoreCache })
            {
                button.Margin = new System.Windows.Thickness(0, 0, 7, 6);
                tools.Children.Add(button);
            }
        }

        private async void ExportCacheSnapshot()
        {
            RequireIdle();
            if (clearingCache || updating) return;
            var picker = new SaveFileDialog {
                InitialDirectory = Directory.Exists(game.SnapshotFolder) ? game.SnapshotFolder : game.Root,
                FileName = game.SnapshotName(), AddExtension = true, Filter = "ZIP (*.zip)|*.zip" };
            if (picker.ShowDialog(this) != true) return;
            await RunCacheOperation(() => game.SaveCacheSnapshot(picker.FileName), EditorField.L("缓存快照已保存。", "Cache snapshot saved."));
        }

        private async void RestoreCacheSnapshotAction()
        {
            RequireIdle();
            if (clearingCache || updating) return;
            var picker = new OpenFileDialog { InitialDirectory = Directory.Exists(game.SnapshotFolder) ? game.SnapshotFolder : game.Root,
                Filter = "ZIP (*.zip)|*.zip", CheckFileExists = true };
            if (picker.ShowDialog(this) != true || !ConfirmAction(EditorField.L("用所选快照替换当前 cache？快照必须和当前运行库匹配。",
                "Replace the current cache with this snapshot? The snapshot must match the current runtime."))) return;
            await RunCacheOperation(() => game.RestoreCacheSnapshot(picker.FileName), EditorField.L("缓存快照已恢复。", "Cache snapshot restored."));
        }

        private async Task RunCacheOperation(Action operation, string success)
        {
            clearingCache = true;
            UpdateControls();
            Say(EditorField.L("正在处理着色器缓存…", "Working on shader cache…"), false);
            try { await Task.Run(operation); Say(success, false); }
            catch (Exception error) { Say(error.Message, true); }
            finally { clearingCache = false; UpdateControls(); MeasureCache(); }
        }
    }
}
