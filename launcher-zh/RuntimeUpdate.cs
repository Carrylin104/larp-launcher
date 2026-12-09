using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace LarpLauncher
{
    internal sealed class RuntimeUpdate
    {
        private const int MaxBinaryBytes = 96 * 1024 * 1024;
        private const long MaxAssetBytes = 768L * 1024 * 1024;
        private const string Manifest = "manifest.txt";
        private const string BackupIntegrity = "integrity.txt";
        private static readonly Regex ReservedName = new Regex(@"^(con|prn|aux|nul|com[1-9¹²³]|lpt[1-9¹²³])(?:\.|$)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex VersionTag = new Regex(
            @"(?<![0-9])v?(?<tag>\d{1,4}\.\d{1,2}\.\d{1,3}(?:-[a-z][a-z0-9.\-]*)?)(?![0-9])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Dictionary<string, string> KnownReleases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "19FC91999B72310919D60695F386B18B99646D850A180068D52D428A4D73E633", "Enhanced v2" },
            { "52BF7D27DF2B46CAC959A4959C11E70A65A5741B1B72EAFC216E0E1E00CF7C78", "v1.0.6" }
        };

        private readonly byte[] binary;
        private readonly string archivePath, archiveHash;
        private readonly Dictionary<string, string> assets;
        private readonly string[] groups;
        public readonly string SourceName, SHA256, Version;
        public readonly bool HasChinese;

        private RuntimeUpdate(byte[] binary, string sourceName, string declaredVersion,
            string archivePath = null, string archiveHash = null, Dictionary<string, string> assets = null)
        {
            this.binary = binary;
            this.archivePath = archivePath;
            this.archiveHash = archiveHash;
            this.assets = assets;
            groups = assets == null ? new string[0] : assets.Keys.Select(key => key.Split('/')[0])
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(key => key, StringComparer.OrdinalIgnoreCase).ToArray();
            SourceName = sourceName;
            string strings = ReadRuntimeStrings(binary);
            HasChinese = SupportsChinese(strings);
            using (var sha = System.Security.Cryptography.SHA256.Create())
                SHA256 = Hex(sha.ComputeHash(binary));
            Version = KnownVersion(SHA256) ?? declaredVersion;
        }

        public bool HasAssets { get { return groups.Length > 0; } }
        public string AssetsDescription { get { return String.Join("、", groups); } }

        public static bool Accepts(string path)
        {
            return Is(Path.GetExtension(path), ".zip") || Is(Path.GetExtension(path), ".exe");
        }

        public static RuntimeUpdate Read(string path)
        {
            path = Path.GetFullPath(path);
            using (var input = File.OpenRead(path))
            {
                var fileName = Path.GetFileName(path);
                if (Is(Path.GetExtension(path), ".exe"))
                    return new RuntimeUpdate(ReadBinary(input, input.Length), fileName, IdentifyVersion(fileName));
                if (!Is(Path.GetExtension(path), ".zip"))
                    throw new IOException(UiText.T("请选择包含 larp.exe 的 ZIP，或直接选择 Larp 程序。"));

                string archiveHash = Fingerprint(input);
                input.Position = 0;
                using (var zip = new ZipArchive(input, ZipArchiveMode.Read, true))
                {
                    var candidates = zip.Entries.Where(e => Is(e.Name, "larp.exe") && EntryPath(e) != null).ToArray();
                    var installedLayout = candidates.Where(e => Is(Path.GetFileName(Path.GetDirectoryName(EntryPath(e))), "bin")).ToArray();
                    if (installedLayout.Length > 0) candidates = installedLayout;
                    if (candidates.Length == 0) throw new IOException(UiText.T("ZIP 里找不到 larp.exe。"));
                    if (candidates.Length != 1) throw new IOException(UiText.T("ZIP 里有多个 larp.exe，请选择只含一个版本的更新包。"));

                    var entry = candidates[0];
                    string runtimePath = EntryPath(entry);
                    var label = IdentifyVersion(fileName) ?? IdentifyVersion(runtimePath);
                    bool stock130 = StableWindows.PackageMatchesPin(StableWindows.Tag130,"FULL",archiveHash,input.Length) ||
                        StableWindows.PackageMatchesPin(StableWindows.Tag130,"UPDATE",archiveHash,input.Length);
                    var assets = FindAssets(zip, runtimePath);
                    if(stock130){
                        var script=zip.GetEntry(runtimePath.Substring(0,runtimePath.LastIndexOf('/')+1)+"launch.ps1");
                        if(script==null)throw new IOException(EditorField.L("官方包缺少启动脚本。", "Official package is missing its launch script."));
                        using(var stream=script.Open())if(!Is(Fingerprint(stream),StableWindows.Script130))throw new IOException(EditorField.L("官方启动脚本校验失败。", "Official launch script verification failed."));
                        assets.Add("launch.ps1",script.FullName);
                    }
                    using (var content = entry.Open())
                        return new RuntimeUpdate(ReadBinary(content, entry.Length), fileName, label, path, archiveHash, assets);
                }
            }
        }

        public static string Fingerprint(string path)
        {
            if (!File.Exists(path)) return null;
            using (var file = File.OpenRead(path))
                return Fingerprint(file);
        }

        private static string Fingerprint(Stream stream)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create()) return Hex(sha.ComputeHash(stream));
        }

        public static string KnownVersion(string sha)
        {
            string version;
            return StableWindows.Verified(sha) ?? (sha != null && KnownReleases.TryGetValue(sha, out version) ? version : null);
        }

        public static string ImportedVersion(GameFiles game, string fingerprint)
        {
            if (fingerprint == null) return null;
            string value = new IniDocument(GameFiles.ReadText(game.RuntimeVersionsPath)).Get(fingerprint);
            return value == "default" ? null : value;
        }

        public static bool HasBuiltInChinese(string path)
        {
            if (!File.Exists(path)) return false;
            try
            {
                using (var file = File.OpenRead(path))
                    return SupportsChinese(ReadRuntimeStrings(ReadBinary(file, file.Length)));
            }
            catch (IOException) { return false; }
        }

        public bool Install(GameFiles game, string expectedFingerprint)
        {
            return WithUpdateLock(game, delegate(RuntimeBundle bundle)
            {
                var existing = Fingerprint(game.RuntimePath(false));
                if (!Is(existing, expectedFingerprint))
                    throw new IOException(UiText.T("运行库版本刚发生变化。请再次选择更新包。"));
                if(Is(SHA256,StableWindows.Exe130)){
                    bool official=Is(archiveHash,StableWindows.Full130)||Is(archiveHash,StableWindows.Update130);
                    if(!official && (!Is(existing,SHA256)||HasAssets))throw new IOException(EditorField.L("升级请选未经改动的官方 v1.3.0 Windows NVIDIA FULL ZIP，不要单独替换 EXE。", "Select the original official v1.3.0 Windows NVIDIA FULL ZIP rather than a loose or repacked executable."));
                    if(Is(archiveHash,StableWindows.Update130) && (!StableWindows.HasSharedRuntime(game) || !Is(existing,StableWindows.Exe130)))
                        throw new IOException(EditorField.L("此安装未核实为完整 v1.3.0 环境，请选择 FULL 包。", "Use FULL because this is not a verified complete v1.3.0 base."));
                    var mode=game.DetectScript();
                    if(official && File.Exists(game.ScriptPath) && mode!=ScriptKind.Stock124 && mode!=ScriptKind.Stock130)
                        throw new IOException(EditorField.L("未覆盖自定义、混用或增强启动脚本，请解压官方 FULL 包到新目录，再放入启动器。", "Custom, mixed or enhanced scripts are not overwritten. Extract FULL into a new folder first."));
                }else if(Is(existing,StableWindows.Exe130) || Is(Fingerprint(game.ScriptPath),StableWindows.Script130)){
                    throw new IOException(EditorField.L("请使用还原备份或单独的旧版目录，不要混用 v1.3.0 的脚本和旧程序。", "Restore the backup or use a separate older install; do not mix v1.3.0 scripts with older binaries."));
                }
                if (Is(existing, SHA256) && !HasAssets) return false;
                try
                {
                    bundle.Begin();
                    StageAssets(bundle);
                    var changes = groups.Where(name => !RuntimeBundle.SameContents(bundle.Active(name), bundle.Staged(name))).ToArray();
                    if (Is(existing, SHA256) && changes.Length == 0) return false;
                    StageBackup(bundle, existing, changes);
                    var versions = new IniDocument(GameFiles.ReadText(game.RuntimeVersionsPath));
                    versions.Set(null, SHA256, Version ?? UiText.T("版本号未确认"));
                    File.WriteAllText(bundle.Staged(".larp-releases.ini"), versions.Text(), new UTF8Encoding(false));
                    File.WriteAllBytes(bundle.Staged("larp.exe"), binary);
                    EnsureGameIdle(game);
                    bundle.Commit(changes.Concat(new[]
                    {
                        RuntimeBundle.BackupDirectory, "larp.previous.bak", ".larp-releases.ini", "larp.exe"
                    }));
                    return true;
                }
                finally { bundle.Recover(); }
            });
        }

        public static string RollbackFingerprint(GameFiles game)
        {
            var backup = new FileInfo(game.RuntimeBackupPath);
            if (!backup.Exists) return null;
            if (backup.Length < 256 || backup.Length > MaxBinaryBytes) throw InvalidBackup();
            RuntimeBundle.CheckTree(backup.FullName);
            string hash = Fingerprint(backup.FullName);
            var bundle = new RuntimeBundle(backup.DirectoryName);
            ReadBackupManifest(bundle.Active(RuntimeBundle.BackupDirectory), hash);
            return hash;
        }

        public static bool Restore(GameFiles game, string expectedActive = null, string expectedBackup = null)
        {
            return WithUpdateLock(game, delegate(RuntimeBundle bundle)
            {
                var backup = game.RuntimeBackupPath;
                if (!File.Exists(backup)) throw new IOException(UiText.T("还没有可恢复的运行库备份。"));
                RuntimeBundle.CheckTree(backup);
                byte[] saved;
                using (var file = File.OpenRead(backup)) saved = ReadBinary(file, file.Length);
                ReadRuntimeStrings(saved);
                string existing = Fingerprint(game.RuntimePath(false));
                string savedHash;
                using (var sha = System.Security.Cryptography.SHA256.Create()) savedHash = Hex(sha.ComputeHash(saved));
                if (expectedBackup != null && (!Is(existing, expectedActive) || !Is(savedHash, expectedBackup)))
                    throw new IOException(EditorField.L("运行库或备份刚发生变化，请刷新版本后再试。",
                        "The runtime or backup changed. Refresh the version information and try again."));

                string backupRoot = bundle.Active(RuntimeBundle.BackupDirectory);
                var assets = ReadBackupManifest(backupRoot, savedHash);
                var changes = assets.Keys.ToArray();
                try
                {
                    bundle.Begin();
                    foreach (var asset in assets)
                    {
                        string source = Path.Combine(backupRoot, asset.Key);
                        string target = bundle.Staged(asset.Key);
                        RuntimeBundle.Copy(source, target);
                        if (asset.Value == null ? !RuntimeBundle.Exists(target) : AssetFingerprint(target) != asset.Value)
                            throw InvalidBackup();
                    }
                    string script = assets.ContainsKey("launch.ps1") ? bundle.Staged("launch.ps1") : game.ScriptPath;
                    if (!StableWindows.PairAllowed(StableWindows.Kind(Fingerprint(script)), savedHash))
                        throw InvalidBackup();

                    StageBackup(bundle, existing, changes);
                    File.WriteAllBytes(bundle.Staged("larp.exe"), saved);
                    EnsureGameIdle(game);
                    bundle.Commit(changes.Concat(new[]
                    {
                        RuntimeBundle.BackupDirectory, "larp.previous.bak", "larp.exe"
                    }));
                    return true;
                }
                finally { bundle.Recover(); }
            });
        }

        public static void RecoverPending(GameFiles game)
        {
            var bundle = new RuntimeBundle(Path.GetDirectoryName(game.RuntimePath(false)));
            if (bundle.Pending) WithUpdateLock(game, delegate { return false; });
        }

        private static bool WithUpdateLock(GameFiles game, Func<RuntimeBundle, bool> apply)
        {
            var directory = Path.GetDirectoryName(game.RuntimePath(false));
            Directory.CreateDirectory(directory);
            FileStream updateLock;
            try
            {
                updateLock = new FileStream(Path.Combine(directory, ".larp-update.lock"), FileMode.OpenOrCreate,
                    FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException e)
            {
                throw new IOException(UiText.T("另一个启动器正在启动游戏或更新运行库，请稍后重试。"), e);
            }
            using (updateLock)
            {
                EnsureGameIdle(game);
                var bundle = new RuntimeBundle(directory);
                bundle.Recover();
                return apply(bundle);
            }
        }

        private static void EnsureGameIdle(GameFiles game)
        {
            if (game.IsGameRunning()) throw new IOException(UiText.T("游戏正在运行。关闭游戏后可安装或恢复版本。"));
        }

        private static Dictionary<string, string> FindAssets(ZipArchive zip, string runtimePath)
        {
            var entries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int slash = runtimePath.LastIndexOf('/');
            if (slash < 0 || !Is(Path.GetFileName(runtimePath.Substring(0, slash)), "bin")) return entries;
            string prefix = runtimePath.Substring(0, slash + 1);
            long total = 0;
            foreach (var file in zip.Entries)
            {
                var path = EntryPath(file);
                if (path == null || !path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                var relative = path.Substring(prefix.Length);
                int inner = relative.IndexOf('/');
                string group = inner < 0
                    ? RuntimeBundle.AssetFiles.FirstOrDefault(name => Is(name, relative))
                    : RuntimeBundle.AssetDirectories.FirstOrDefault(name => Is(name, relative.Substring(0, inner)));
                if (group == null) continue;
                string target = inner < 0 ? group : group + relative.Substring(inner);
                if (entries.ContainsKey(target)) throw new IOException(UiText.T("更新包包含重复的配套文件。"));
                if (file.Length < 0 || file.Length > MaxAssetBytes - total || entries.Count >= 4096)
                    throw new IOException(UiText.T("更新包的配套文件超出大小或数量上限。"));
                entries.Add(target, file.FullName);
                total += file.Length;
            }
            return entries;
        }

        private void StageAssets(RuntimeBundle bundle)
        {
            if (!HasAssets) return;
            foreach (string group in groups)
            {
                // Shader replacements are versioned as a set. Keep extra plugins beside shared libraries.
                if (!Is(group, "shader-replace") && RuntimeBundle.AssetDirectories.Contains(group))
                    RuntimeBundle.Copy(bundle.Active(group), bundle.Staged(group));
            }
            using (var input = File.OpenRead(archivePath))
            {
                if (!Is(Fingerprint(input), archiveHash)) throw new IOException(UiText.T("导入的 ZIP 已被修改，请重新选择。"));
                input.Position = 0;
                using (var zip = new ZipArchive(input, ZipArchiveMode.Read, true))
                {
                    var buffer = new byte[81920];
                    foreach (var entry in assets)
                    {
                        var source = zip.GetEntry(entry.Value);
                        string target = bundle.Staged(entry.Key.Replace('/', Path.DirectorySeparatorChar));
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        using (var file = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
                        using (var content = source.Open())
                        {
                            long remaining = source.Length;
                            while (remaining > 0)
                            {
                                int read = content.Read(buffer, 0, (int)Math.Min(remaining, buffer.Length));
                                if (read == 0) throw new IOException(UiText.T("更新包的配套文件不完整。"));
                                file.Write(buffer, 0, read);
                                remaining -= read;
                            }
                            if (content.ReadByte() != -1) throw new IOException(UiText.T("更新包的配套文件大小异常。"));
                        }
                    }
                }
            }
        }

        private static void StageBackup(RuntimeBundle bundle, string previousHash, string[] assets)
        {
            if (previousHash == null) return;
            var root = bundle.Staged(RuntimeBundle.BackupDirectory);
            Directory.CreateDirectory(root);
            var integrity = new List<string> { previousHash };
            foreach (string item in assets)
            {
                string target = Path.Combine(root, item);
                RuntimeBundle.Copy(bundle.Active(item), target);
                integrity.Add(item + "\t" + AssetFingerprint(target));
            }
            RuntimeBundle.Copy(bundle.Active("larp.exe"), bundle.Staged("larp.previous.bak"));
            if (!Is(Fingerprint(bundle.Staged("larp.previous.bak")), previousHash))
                throw new IOException(UiText.T("运行库版本刚发生变化。请再次选择更新包。"));
            File.WriteAllLines(Path.Combine(root, Manifest), new[] { previousHash }.Concat(assets), new UTF8Encoding(false));
            File.WriteAllLines(Path.Combine(root, BackupIntegrity), integrity, new UTF8Encoding(false));
        }

        private static Dictionary<string, string> ReadBackupManifest(string root, string hash)
        {
            var entries = new Dictionary<string, string>(StringComparer.Ordinal);
            if (!RuntimeBundle.Exists(root)) return entries; // Older EXE-only backup.
            RuntimeBundle.EnsureUnlinked(root);
            string[] names = ReadBackupRecord(Path.Combine(root, Manifest), hash);
            var allowed = RuntimeBundle.AssetDirectories.Concat(RuntimeBundle.AssetFiles).Concat(new[] { "launch.ps1" });
            if (names.Distinct(StringComparer.Ordinal).Count() != names.Length || names.Any(name => !allowed.Contains(name)))
                throw InvalidBackup();
            string integrityPath = Path.Combine(root, BackupIntegrity);
            if (!RuntimeBundle.Exists(integrityPath))
                return names.ToDictionary(name => name, name => (string)null, StringComparer.Ordinal);

            string[] integrity = ReadBackupRecord(integrityPath, hash);
            if (integrity.Length != names.Length) throw InvalidBackup();
            for (int index = 0; index < names.Length; index++)
            {
                string[] fields = integrity[index].Split('\t');
                if (fields.Length != 2 || fields[0] != names[index] ||
                    (fields[1] != "-" && !Regex.IsMatch(fields[1], @"\A[0-9A-F]{64}\z")))
                    throw InvalidBackup();
                entries.Add(fields[0], fields[1]);
            }
            return entries;
        }

        private static string[] ReadBackupRecord(string path, string hash)
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.Length > 4096) throw InvalidBackup();
            RuntimeBundle.CheckTree(file.FullName);
            string[] lines = File.ReadAllLines(file.FullName);
            if (lines.Length == 0 || !Is(lines[0], hash)) throw InvalidBackup();
            return lines.Skip(1).ToArray();
        }

        private static string AssetFingerprint(string path)
        {
            RuntimeBundle.CheckTree(path);
            if (File.Exists(path)) return Fingerprint(path);
            if (!Directory.Exists(path)) return "-";
            var files = Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).OrderBy(file => file, StringComparer.Ordinal);
            var listing = new StringBuilder("directory\n");
            foreach (string file in files)
                listing.Append(file.Substring(path.Length + 1)).Append('\t').Append(Fingerprint(file)).Append('\n');
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(listing.ToString())));
        }

        private static IOException InvalidBackup()
        {
            return new IOException(EditorField.L("上一版备份缺失、损坏或与启动脚本不匹配，无法安全回退。",
                "The previous runtime backup is missing, damaged, or incompatible with the launch script."));
        }

        private static byte[] ReadBinary(Stream stream, long length)
        {
            if (length < 256 || length > MaxBinaryBytes) throw new IOException(UiText.T("运行库文件大小异常。"));
            var data = new byte[(int)length];
            int offset = 0;
            while (offset < data.Length)
            {
                int count = stream.Read(data, offset, data.Length - offset);
                if (count == 0) throw new IOException(UiText.T("运行库文件不完整。"));
                offset += count;
            }
            if (stream.ReadByte() != -1) throw new IOException(UiText.T("运行库大小与压缩包记录不匹配。"));
            return data;
        }

        private static string ReadRuntimeStrings(byte[] data)
        {
            int pe = BitConverter.ToInt32(data, 0x3c);
            if (data[0] != 'M' || data[1] != 'Z' || pe < 0x40 || pe > data.Length - 26 ||
                BitConverter.ToUInt32(data, pe) != 0x4550 || BitConverter.ToUInt16(data, pe + 4) != 0x8664 ||
                BitConverter.ToUInt16(data, pe + 24) != 0x20b || (BitConverter.ToUInt16(data, pe + 22) & 0x2002) != 2)
                throw new IOException(UiText.T("请选择 Windows x64 版 Larp 运行程序。"));

            var strings = Encoding.ASCII.GetString(data);
            if (!strings.Contains("Run an Xbox Series title natively on Windows") ||
                !strings.Contains("LARP_DATA_DIR") || !strings.Contains("LARP_CACHE_DIR"))
                throw new IOException(UiText.T("文件特征与 Larp 运行程序不符。"));
            return strings;
        }

        private static bool SupportsChinese(string strings)
        {
            return strings.Contains("LARP_LANGUAGE") && strings.Contains("zh-CN");
        }

        private static string EntryPath(ZipArchiveEntry entry)
        {
            return ArchivePath(entry.FullName);
        }

        internal static string ArchivePath(string path)
        {
            string normalized = path.Replace('\\', '/');
            if (normalized.Split('/').Any(part => part.Length == 0 || part.EndsWith(".") || part.EndsWith(" ") ||
                part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || ReservedName.IsMatch(part)))
                return null;
            return normalized;
        }

        private static string IdentifyVersion(string text)
        {
            var match = VersionTag.Match(Path.ChangeExtension(text, null));
            if (!match.Success) return null;
            string[] parts = Regex.Split(match.Groups["tag"].Value,
                @"-(?:windows|win64|linux|nvidia|full|update)(?:-|$)", RegexOptions.IgnoreCase);
            return "v" + parts[0];
        }

        private static string Hex(byte[] data) { return BitConverter.ToString(data).Replace("-", ""); }
        private static bool Is(string a, string b) { return String.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    }
}
