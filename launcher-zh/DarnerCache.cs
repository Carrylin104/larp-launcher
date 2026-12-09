using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Controls;
using Microsoft.Win32;

namespace LarpLauncher
{
    internal sealed class DarnerCache
    {
        private static readonly string[] Parts = { "shaders", "pipelines" };
        private const string Translator = "translator.txt";
        private const string Fingerprint = "darner-cache.sha256";
        internal readonly string Root;
        private readonly string digest;

        internal DarnerCache(string root, string digest)
        {
            Root = Path.GetFullPath(root);
            this.digest = digest;
        }

        internal IEnumerable<FileInfo> Files()
        {
            if (Directory.Exists(Root)) LocalFiles.RequireRegular(Root);
            return Parts.SelectMany(part => LocalFiles.Files(Path.Combine(Root, part)));
        }

        internal long Size() { return Files().Sum(file => file.Length); }

        internal void Export(string output)
        {
            if (digest == null) throw new IOException(EditorField.L("无法校验当前 Darner 运行库。", "The current Darner runtime cannot be verified."));
            if (DarnerRuntime.IsWithin(output, Root)) throw new IOException(EditorField.L("请将快照保存到缓存目录之外。", "Save the snapshot outside the cache folder."));
            var files = Files().ToList();
            string translator = Path.Combine(Root, Translator);
            if (files.Count > 0 && File.Exists(translator)) files.Add(new FileInfo(translator));
            if (files.Count == 0) throw new IOException(EditorField.L("着色器缓存为空。", "Shader cache is empty."));
            LocalFiles.WriteNew(output, stream =>
            {
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                {
                    using (var writer = new StreamWriter(zip.CreateEntry(Fingerprint).Open(), Encoding.ASCII)) writer.Write(digest);
                    foreach (var file in files)
                    {
                        string relative = RuntimeUpdate.ArchivePath(file.FullName.Substring(Root.Length + 1));
                        if (relative == null) throw new IOException(EditorField.L("缓存路径无效。", "Invalid cache path."));
                        LocalFiles.RequireRegular(file.FullName);
                        using (var source = file.OpenRead())
                        using (var entry = zip.CreateEntry(relative, CompressionLevel.Fastest).Open())
                            source.CopyTo(entry);
                    }
                }
            });
        }

        internal void Clear() { Replace(null); }

        internal void Restore(string input)
        {
            if (digest == null || DarnerRuntime.IsWithin(input, Root))
                throw new IOException(EditorField.L("请确认运行库已安装，并将快照放到缓存目录之外。", "Install the runtime and keep the snapshot outside the cache folder."));
            Replace(input);
        }

        private void Replace(string snapshot)
        {
            DarnerRuntime.RequireStopped();
            if (snapshot == null && !Directory.Exists(Root)) return;
            Files().Count();
            Directory.CreateDirectory(Root);
            LocalFiles.RequireRegular(Root);
            string transaction = Path.Combine(Root, ".darner-cache-" + Guid.NewGuid().ToString("N"));
            string next = Path.Combine(transaction, "new"), old = Path.Combine(transaction, "old");
            var moved = new List<string>();
            var applied = new List<string>();
            bool canRemove = true;
            try
            {
                Directory.CreateDirectory(next);
                Directory.CreateDirectory(old);
                if (snapshot != null) Unpack(snapshot, next);
                DarnerRuntime.RequireStopped();
                var parts = snapshot != null && File.Exists(Path.Combine(next, Translator)) ? Parts.Concat(new[] { Translator }) : Parts;
                foreach (string part in parts)
                {
                    string path = Path.Combine(Root, part);
                    if (Directory.Exists(path) || File.Exists(path))
                    {
                        LocalFiles.RequireRegular(path);
                        MovePart(path, Path.Combine(old, part), part);
                        moved.Add(part);
                    }
                    string source = Path.Combine(next, part);
                    if (Directory.Exists(source) || File.Exists(source))
                    {
                        MovePart(source, path, part);
                        applied.Add(part);
                    }
                }
            }
            catch
            {
                canRemove = false;
                foreach (string part in applied) MovePart(Path.Combine(Root, part), Path.Combine(next, part), part);
                foreach (string part in moved) MovePart(Path.Combine(old, part), Path.Combine(Root, part), part);
                canRemove = true;
                throw;
            }
            finally
            {
                if (canRemove && Directory.Exists(transaction)) LocalFiles.RemoveTree(transaction);
            }
        }

        private static void MovePart(string from, string to, string part)
        {
            if (part == Translator) File.Move(from, to);
            else Directory.Move(from, to);
        }

        private void Unpack(string snapshot, string stage)
        {
            LocalFiles.RequireRegular(snapshot);
            using (var source = File.OpenRead(snapshot))
            using (var zip = new ZipArchive(source, ZipArchiveMode.Read))
            {
                var marker = zip.GetEntry(Fingerprint);
                if (marker == null || marker.Length != 64)
                    throw new IOException(EditorField.L("快照缺少 Darner 运行库指纹。", "Missing Darner runtime fingerprint."));
                using (var reader = new StreamReader(marker.Open(), Encoding.ASCII))
                    if (!String.Equals(reader.ReadToEnd(), digest, StringComparison.OrdinalIgnoreCase))
                        throw new IOException(EditorField.L("快照与当前 Darner 的 SHA-256 不匹配。", "The snapshot does not match this Darner SHA-256."));
                var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                long free = new DriveInfo(Path.GetPathRoot(stage)).AvailableFreeSpace;
                foreach (var entry in zip.Entries.Where(entry => entry != marker))
                {
                    string path = RuntimeUpdate.ArchivePath(entry.FullName);
                    if (path == null || !(path == Translator || Parts.Any(part => path.StartsWith(part + "/", StringComparison.Ordinal))) || !paths.Add(path))
                        throw new IOException(EditorField.L("快照含无效或重复的缓存路径。", "The snapshot contains an invalid or duplicate cache path."));
                    if (path == Translator && entry.Length > 4096) throw new InvalidDataException(path);
                    free -= entry.Length;
                    if (free < 0) throw new IOException(EditorField.L("磁盘空间不足。", "Insufficient disk space."));
                    string output = Path.Combine(stage, path.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(output));
                    using (var input = entry.Open())
                    using (var file = new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        var buffer = new byte[65536];
                        long remaining = entry.Length;
                        for (int size = input.Read(buffer, 0, buffer.Length); size > 0; size = input.Read(buffer, 0, buffer.Length))
                        {
                            remaining -= size;
                            if (remaining < 0) throw new InvalidDataException(path);
                            file.Write(buffer, 0, size);
                        }
                        if (remaining != 0) throw new InvalidDataException(path);
                    }
                }
                if (!paths.Any(path => path != Translator)) throw new IOException(EditorField.L("着色器快照为空。", "The shader snapshot is empty."));
            }
        }
    }

    internal sealed partial class LauncherWindow
    {
        private TextBlock darnerCacheSize;
        private bool measuringDarnerCache;

        private DarnerCache CurrentDarnerCache(bool fingerprint)
        {
            string path = DarnerRuntime.Cache(DarnerGameRoot, darnerHome);
            string executable = Path.Combine(DarnerGameRoot, DarnerRuntime.Executable);
            return new DarnerCache(path, fingerprint ? RuntimeUpdate.Fingerprint(executable) : null);
        }

        private async void MeasureDarnerCache()
        {
            if (darnerCacheSize == null || measuringDarnerCache || clearingCache) return;
            var target = darnerCacheSize;
            measuringDarnerCache = true;
            try
            {
                var cache = CurrentDarnerCache(false);
                long size = await Task.Run(() => cache.Size());
                target.Text = EditorField.L("着色器缓存 · ", "Shader cache · ") + LocalFiles.Size(size);
            }
            catch (Exception error) { target.Text = error.Message; }
            finally { measuringDarnerCache = false; }
        }

        private string DarnerSnapshotName()
        {
            return "darner-cache-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".zip";
        }

        private void BackupDarnerCacheIfEnabled()
        {
            if (DarnerDesktop().GetEntry("backup_cache") != "1") return;
            var cache = CurrentDarnerCache(true);
            if (cache.Size() == 0) return;
            string root = IOPath("darner-cache-snapshots");
            Directory.CreateDirectory(root);
            LocalFiles.RequireRegular(root);
            cache.Export(Path.Combine(root, DarnerSnapshotName()));
        }

        private void AddDarnerCacheTools(WrapPanel tools)
        {
            AddTool(tools, EditorField.L("刷新缓存大小", "Refresh cache size"), MeasureDarnerCache);
            AddTool(tools, EditorField.L("清理着色器缓存", "Clear shader cache"), async () =>
            {
                if (!ConfirmAction(EditorField.L("清理 Darner 着色器与管线缓存？下次进游戏会重新编译管线。",
                    "Clear Darner shader and pipeline cache? The next launch will compile pipelines again."))) return;
                await RunDarnerCacheOperation(cache => { BackupDarnerCacheIfEnabled(); cache.Clear(); });
            });
            AddTool(tools, EditorField.L("备份缓存快照", "Back up cache"), async () =>
            {
                var picker = new SaveFileDialog { Filter = "ZIP|*.zip", FileName = DarnerSnapshotName(), AddExtension = true };
                if (picker.ShowDialog(this) == true) await RunDarnerCacheOperation(cache => cache.Export(picker.FileName));
            });
            AddTool(tools, EditorField.L("恢复缓存快照", "Restore cache"), async () =>
            {
                var picker = new OpenFileDialog { Filter = "ZIP|*.zip", CheckFileExists = true };
                if (picker.ShowDialog(this) == true && ConfirmAction(EditorField.L("将快照恢复到 Darner 缓存？", "Restore this Darner cache snapshot?")))
                    await RunDarnerCacheOperation(cache => cache.Restore(picker.FileName));
            });
        }

        private async Task RunDarnerCacheOperation(Action<DarnerCache> operation)
        {
            if (clearingCache) return;
            try
            {
                RequireDarnerDataIdle();
                var cache = CurrentDarnerCache(true);
                clearingCache = true;
                UpdateDarnerChrome();
                string home = darnerHome;
                await Task.Run(() => DarnerRuntime.WithLock(home, () => operation(cache)));
                Say(EditorField.L("Darner 缓存操作已完成。", "Darner cache operation completed."), false);
            }
            catch (Exception error) { Say(error.Message, true); }
            finally { clearingCache = false; UpdateControls(); MeasureDarnerCache(); }
        }
    }
}
