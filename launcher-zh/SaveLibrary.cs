using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace LarpLauncher
{
    internal sealed class SaveProfile
    {
        public readonly string Id, Name, TitleDirectory;

        public SaveProfile(string id, string name, string titleDirectory)
        {
            Id = id;
            Name = name;
            TitleDirectory = titleDirectory;
        }

        public override string ToString() { return Name; }
    }

    internal sealed partial class SaveLibrary
    {
        internal const string DefaultId = "default";
        internal const string ProfilesFolder = "save-profiles";
        internal const string TitleId = "7952987A";
        private const string UserId = "0009000000000001";
        private const long MaxPayload = 512L * 1024 * 1024;
        private const int MaxFiles = 12000;
        private const string TitleScid = "00000000-0000-0000-0000-00007952987a";
        private static readonly Regex IdFormat = new Regex(@"^[a-f0-9]{32}$", RegexOptions.CultureInvariant);
        private static readonly Regex ContainerFile = new Regex(@"^[^/]+~[0-9a-f]{16}/v[0-9]+/(?:manifest|[0-9]+)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly string ProviderPath = UserId + "/" + TitleScid + "/";
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly string[] IgnoredDirectories = { "ttdb", "cache", "bin", "temp", "mods", ProfilesFolder, "save-inbox" };
        private static readonly string[] StorageDirectories = { "settings", "cloudcache", "cloudpers" };
        private static readonly string[] BlockedStorageExtensions = { ".exe", ".dll", ".bat", ".cmd", ".ps1", ".lnk",
            ".msi", ".vbs", ".js", ".asi", ".scr", ".com" };
        private readonly string root, dataRoot;
        private readonly Dictionary<string, string> observed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> processed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public SaveLibrary(string root, string dataRoot = null)
        {
            this.root = root;
            this.dataRoot = dataRoot ?? Path.Combine(root, "data");
        }

        public string Inbox { get { return Path.Combine(root, "save-inbox"); } }
        private string Profiles { get { return Path.Combine(root, ProfilesFolder); } }

        public static bool IsId(string id) { return id == DefaultId || (id != null && IdFormat.IsMatch(id)); }
        public static bool Accepts(string path)
        {
            return Directory.Exists(path) || (File.Exists(path) && Same(Path.GetExtension(path), ".zip"));
        }

        public string TitleDirectory(string id)
        {
            if (!IsId(id)) throw new IOException(UiText.T("存档档案编号无效。"));
            return id == DefaultId ? Path.Combine(dataRoot, TitleId) :
                Path.Combine(Profiles, id, "data", TitleId);
        }

        public bool Ready(string id)
        {
            if (id == DefaultId) return true;
            string title = TitleDirectory(id);
            string profile = Path.Combine(Profiles, id);
            return Directory.Exists(Profiles) && Unlinked(Profiles) && Directory.Exists(profile) && Unlinked(profile) &&
                Directory.Exists(Path.Combine(profile, "data")) && Unlinked(Path.Combine(profile, "data")) &&
                Directory.Exists(title) && Unlinked(title) && File.Exists(Path.Combine(profile, "name.txt")) && Unlinked(Path.Combine(profile, "name.txt")) &&
                Directory.Exists(Path.Combine(title, "saves")) && Unlinked(Path.Combine(title, "saves")) &&
                Directory.Exists(Path.Combine(title, "storage")) && Unlinked(Path.Combine(title, "storage"));
        }

        public SaveProfile[] List()
        {
            var result = new List<SaveProfile> { new SaveProfile(DefaultId, UiText.T("本机原存档"), TitleDirectory(DefaultId)) };
            if (!Directory.Exists(Profiles) || !Unlinked(Profiles)) return result.ToArray();
            foreach (var directory in new DirectoryInfo(Profiles).EnumerateDirectories().OrderByDescending(info => info.CreationTimeUtc))
            {
                if (!IdFormat.IsMatch(directory.Name) || !Ready(directory.Name)) continue;
                string name = GameFiles.ReadText(Path.Combine(directory.FullName, "name.txt")).Trim();
                if (!String.IsNullOrEmpty(name)) result.Add(new SaveProfile(directory.Name, name, TitleDirectory(directory.Name)));
            }
            return result.ToArray();
        }

        public void EnsureInbox()
        {
            Directory.CreateDirectory(Inbox);
            if (!Unlinked(Inbox)) throw new IOException(UiText.T("存档导入目录含链接。"));
        }

        public string[] ScanInbox(bool immediate)
        {
            EnsureInbox();
            var messages = new List<string>();
            var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in Directory.EnumerateFileSystemEntries(Inbox))
            {
                if (!Accepts(path) || !Unlinked(path)) continue;
                present.Add(path);
                string stamp;
                try { stamp = Stamp(path); }
                catch (IOException) { continue; }
                string oldStamp;
                bool stable = observed.TryGetValue(path, out oldStamp) && stamp == oldStamp;
                observed[path] = stamp;
                if (!immediate && (!stable || (processed.TryGetValue(path, out oldStamp) && stamp == oldStamp))) continue;
                try
                {
                    var profile = Import(path);
                    processed[path] = stamp;
                    messages.Add(UiText.T("已导入「") + profile.Name + "」");
                }
                catch (Exception ex)
                {
                    if (!(ex is IOException) && !(ex is InvalidDataException) && !(ex is UnauthorizedAccessException)) throw;
                    try
                    {
                        if (stamp != Stamp(path)) continue;
                    }
                    catch (IOException) { continue; }
                    processed[path] = stamp;
                    messages.Add(Path.GetFileName(path) + "：" + ex.Message);
                }
            }
            foreach (var path in observed.Keys.Where(path => !present.Contains(path)).ToArray()) observed.Remove(path);
            foreach (var path in processed.Keys.Where(path => !present.Contains(path)).ToArray()) processed.Remove(path);
            return messages.ToArray();
        }

        public SaveProfile Backup(string titleDirectory)
        {
            string name = "备份 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            return Publish(FolderFiles(titleDirectory), name, titleDirectory);
        }

        public SaveProfile Import(string input, string displayName = null)
        {
            string path = Path.GetFullPath(input).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!Accepts(path) || !Unlinked(path)) throw new IOException(UiText.T("请选择普通存档文件夹或 ZIP。"));
            string name = displayName ?? (Directory.Exists(path) ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path));
            name = Regex.Replace(name, @"[\r\n\t]+", " ").Trim();
            if (name.Length > 100) name = name.Substring(0, 100);
            if (name.Length == 0) name = "导入的存档";
            if (Directory.Exists(path))
                return Publish(FolderFiles(path), name, null);
            using (var file = File.OpenRead(path))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Read))
            {
                if (zip.Entries.Count > MaxFiles) throw new IOException(UiText.T("存档 ZIP 包含过多文件。"));
                return Publish(zip.Entries.Select(entry =>
                    new SourceFile(RuntimeUpdate.ArchivePath(entry.FullName), entry.Length, entry.Open)).ToArray(), name, null);
            }
        }

        private static SourceFile[] FolderFiles(string path)
        {
            var files = new List<SourceFile>();
            string prefix = Same(Path.GetFileName(path), UserId) ? UserId + "/" : "";
            AddFolder(path, prefix, 0, files);
            return files.ToArray();
        }

        private static void AddFolder(string directory, string prefix, int depth, List<SourceFile> files)
        {
            if (depth > 16) return;
            foreach (var info in new DirectoryInfo(directory).EnumerateFileSystemInfos())
            {
                if ((info.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                string entry = RuntimeUpdate.ArchivePath(prefix + info.Name);
                if (entry == null) continue;
                var file = info as FileInfo;
                if (file == null)
                {
                    if (!IgnoredDirectories.Contains(info.Name, StringComparer.OrdinalIgnoreCase))
                        AddFolder(info.FullName, entry + "/", depth + 1, files);
                }
                else
                {
                    if (files.Count >= MaxFiles) throw new IOException(UiText.T("存档目录包含过多文件。请选择包含 saves 的子目录。"));
                    files.Add(new SourceFile(entry, file.Length, () => File.OpenRead(file.FullName), file.LastWriteTimeUtc));
                }
            }
        }

        private static string Stamp(string path)
        {
            if (File.Exists(path))
            {
                var file = new FileInfo(path);
                return file.Length.ToString(CultureInfo.InvariantCulture) + ":" + file.LastWriteTimeUtc.Ticks;
            }
            return String.Join("\n", FolderFiles(path).OrderBy(file => file.Path, StringComparer.OrdinalIgnoreCase)
                .Select(file => file.Path + ":" + file.Length + ":" + file.Modified.Ticks));
        }

        private static List<SourceFile> ValidatedPayload(SourceFile[] entries, out bool hasStorage)
        {
            var saveRoots = entries.Where(file => file.Path != null && (file.Path.StartsWith(ProviderPath, StringComparison.OrdinalIgnoreCase) ||
                file.Path.IndexOf("/" + ProviderPath, StringComparison.OrdinalIgnoreCase) >= 0))
                .Select(file => file.Path.Substring(0, file.Path.IndexOf(ProviderPath, StringComparison.OrdinalIgnoreCase)))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (saveRoots.Length == 0) throw new IOException(UiText.T("找不到这款游戏的 Xbox 存档容器。"));
            if (saveRoots.Length != 1) throw new IOException(UiText.T("同一个导入包内有多套存档，请分别导入。"));
            string saveRoot = saveRoots[0] + ProviderPath;
            var versions = entries.Where(file => file.Path != null && file.Path.StartsWith(saveRoot, StringComparison.OrdinalIgnoreCase))
                .Select(file => file.At(file.Path.Substring(saveRoot.Length)))
                .Where(file => ContainerFile.IsMatch(file.Path))
                .GroupBy(file => file.Path.Substring(0, file.Path.LastIndexOf('/')), StringComparer.OrdinalIgnoreCase);
            var payload = new List<SourceFile>();
            bool hasProgress = false;
            foreach (var version in versions)
            {
                var files = version.ToArray();
                string manifestPath = version.Key + "/manifest";
                var manifests = files.Where(file => Same(file.Path, manifestPath)).ToArray();
                if (manifests.Length != 1) continue;
                int count = BlobCount(manifests[0]);
                if (count <= 0) continue;
                var blobs = files.Where(file => !Same(file.Path, manifestPath)).ToArray();
                if (count != blobs.Length || !Enumerable.Range(0, count).All(i => blobs.Any(file =>
                    Same(file.Path, version.Key + "/" + i.ToString(CultureInfo.InvariantCulture))))) continue;
                if (version.Key.StartsWith("SARC", StringComparison.OrdinalIgnoreCase))
                    hasProgress = hasProgress || blobs.Any(file => file.Length > 0);
                payload.AddRange(files.Select(file => file.At("saves/" + ProviderPath + file.Path)));
            }
            if (!hasProgress) throw new IOException(UiText.T("存档里没有完整的剧情进度容器（SARC）。"));

            string parent = saveRoots[0];
            if (parent.EndsWith("saves/", StringComparison.OrdinalIgnoreCase) &&
                (parent.Length == 6 || parent[parent.Length - 7] == '/')) parent = parent.Substring(0, parent.Length - 6);
            string storage = parent + "storage/";
            var storageFiles = entries.Where(file => file.Path != null && file.Path.StartsWith(storage, StringComparison.OrdinalIgnoreCase))
                .Select(file => file.At(file.Path.Substring(storage.Length)))
                .Where(file => StorageDirectories.Contains(file.Path.Split('/')[0], StringComparer.OrdinalIgnoreCase) &&
                    !BlockedStorageExtensions.Contains(Path.GetExtension(file.Path), StringComparer.OrdinalIgnoreCase)).ToArray();
            hasStorage = storageFiles.Length > 0;
            payload.AddRange(storageFiles.Select(file => file.At("storage/" + file.Path)));
            if (payload.Select(file => file.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() != payload.Count)
                throw new IOException(UiText.T("存档包里有重复的容器文件。"));
            if (payload.Count > MaxFiles || payload.Any(file => file.Length < 0 || file.Length > MaxPayload) ||
                payload.Sum(file => file.Length) > MaxPayload)
                throw new IOException(UiText.T("存档包超出可导入的大小。"));
            return payload;
        }

        private SaveProfile Publish(SourceFile[] entries, string name, string backupSource, bool automatic = false)
        {
            bool hasStorage;
            var payload = ValidatedPayload(entries, out hasStorage);
            Directory.CreateDirectory(Profiles);
            if (!Unlinked(Profiles)) throw new IOException(UiText.T("存档库目录含链接。"));
            string staging = Path.Combine(Profiles, ".import-" + Guid.NewGuid().ToString("N"));
            string title = Path.Combine(staging, "data", TitleId);
            try
            {
                string payloadId = CopyPayload(payload, title);
                string id = backupSource == null ? payloadId : Guid.NewGuid().ToString("N");
                if (Ready(id)) return ReadProfile(id);
                string target = Path.Combine(Profiles, id);
                string storagePath = Path.Combine(title, "storage");
                foreach (string folder in StorageDirectories) Directory.CreateDirectory(Path.Combine(storagePath, folder));
                if (!hasStorage)
                {
                    string local = Path.Combine(TitleDirectory(DefaultId), "storage", "settings", "settings.xml");
                    if (File.Exists(local) && Unlinked(local))
                        File.Copy(local, Path.Combine(storagePath, "settings", "settings.xml"));
                }
                string originalSettings = Path.Combine(backupSource ?? TitleDirectory(DefaultId), "settings.ini");
                if (File.Exists(originalSettings) && Unlinked(originalSettings))
                    File.WriteAllText(Path.Combine(title, "settings.ini"), GameFiles.ReadText(originalSettings), Utf8);
                File.WriteAllText(Path.Combine(staging, "name.txt"), name, Utf8);
                if (automatic) File.WriteAllText(Path.Combine(staging, AutoBackupMark), "", Utf8);
                try { Directory.Move(staging, target); }
                catch (IOException) { if (!Ready(id)) throw; }
                return ReadProfile(id);
            }
            finally { if (Directory.Exists(staging)) Directory.Delete(staging, true); }
        }

        private static int BlobCount(SourceFile manifest)
        {
            if (manifest.Length < 12 || manifest.Length > 64 * 1024) return 0;
            try
            {
                using (var stream = manifest.Open())
                using (var reader = new BinaryReader(stream, Utf8))
                {
                    long remaining = manifest.Length;
                    int strings = 0;
                    while (remaining > 0)
                    {
                        if (remaining < 4 || strings > 1026) return 0;
                        int size = reader.ReadInt32();
                        if (size < 0 || size > remaining - 4) return 0;
                        var bytes = reader.ReadBytes(size);
                        if (bytes.Length != size) return 0;
                        Utf8.GetString(bytes);
                        remaining -= 4 + size;
                        strings++;
                    }
                    return Math.Max(0, strings - 2);
                }
            }
            catch (EndOfStreamException) { return 0; }
            catch (DecoderFallbackException) { return 0; }
        }

        private static string CopyPayload(IEnumerable<SourceFile> files, string title)
        {
            using (var hash = SHA256.Create())
            {
                var buffer = new byte[81920];
                foreach (var file in files.OrderBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase))
                {
                    string target = Path.GetFullPath(Path.Combine(title, file.Path.Replace('/', Path.DirectorySeparatorChar)));
                    if (!target.StartsWith(title + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                        throw new IOException(UiText.T("存档文件路径无效。"));
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    byte[] header = Utf8.GetBytes(file.Path.ToLowerInvariant() + "\0" + file.Length.ToString(CultureInfo.InvariantCulture) + "\0");
                    hash.TransformBlock(header, 0, header.Length, header, 0);
                    using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write))
                    using (var input = file.Open())
                    {
                        long remaining = file.Length;
                        while (remaining > 0)
                        {
                            int count = input.Read(buffer, 0, (int)Math.Min(remaining, buffer.Length));
                            if (count == 0) throw new IOException(UiText.T("存档文件没有复制完整，请稍后重试。"));
                            output.Write(buffer, 0, count);
                            hash.TransformBlock(buffer, 0, count, buffer, 0);
                            remaining -= count;
                        }
                        if (input.ReadByte() != -1) throw new IOException(UiText.T("存档仍在变化，请稍后重试。"));
                    }
                }
                hash.TransformFinalBlock(new byte[0], 0, 0);
                return BitConverter.ToString(hash.Hash, 0, 16).Replace("-", "").ToLowerInvariant();
            }
        }

        private SaveProfile ReadProfile(string id)
        {
            var name = GameFiles.ReadText(Path.Combine(Profiles, id, "name.txt")).Trim();
            return new SaveProfile(id, name, TitleDirectory(id));
        }

        private static bool Unlinked(string path) { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0; }
        private static bool Same(string first, string second) { return String.Equals(first, second, StringComparison.OrdinalIgnoreCase); }

        private sealed class SourceFile
        {
            public readonly string Path;
            public readonly long Length;
            public readonly Func<Stream> Open;
            public readonly DateTime Modified;

            public SourceFile(string path, long length, Func<Stream> open, DateTime modified = default(DateTime))
            {
                Path = path;
                Length = length;
                Open = open;
                Modified = modified;
            }

            public SourceFile At(string path) { return new SourceFile(path, Length, Open, Modified); }
        }
    }
}
