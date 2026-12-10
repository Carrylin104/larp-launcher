using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;

namespace LarpLauncher
{
    internal sealed class PreparedModPackage : IDisposable
    {
        private const int MaxEntries = 2048;
        private const int MaxInstalledFiles = 512;
        internal const long MaxPluginBytes = 128L * 1024 * 1024;
        private static readonly string[] ConfigExtensions = { ".ini", ".cfg", ".json", ".toml", ".yaml", ".yml", ".xml", ".csv" };
        private static readonly string[] DataExtensions = { ".txt", ".png", ".jpg", ".jpeg", ".webp", ".ttf", ".otf", ".wav" };
        private static readonly string[] RuntimeFolders = { "bin", "mfg", "d3d12", "dlss", "fsr", "streamline" };
        private readonly string work;
        internal readonly string[] Plugins, Configs;
        internal readonly DirectoryDownloadResult Download;
        internal readonly string ExtractDirectory;
        internal readonly bool HasExternalLoader;

        private PreparedModPackage(string work, string extractDirectory, string[] plugins, string[] configs,
            DirectoryDownloadResult download, bool hasExternalLoader)
        {
            this.work = work;
            ExtractDirectory = extractDirectory;
            HasExternalLoader = hasExternalLoader;
            Plugins = plugins;
            Configs = configs;
            Download = download;
        }

        internal static PreparedModPackage Fetch(GithubModAsset asset, IProgress<long> progress, CancellationToken token)
        {
            string work = Path.Combine(Path.GetTempPath(), "LarpMod-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            try
            {
                var download = ReleaseCatalog.DownloadModAsset(work, asset, progress, token);
                string extract = Path.Combine(work, "contents");
                bool externalLoader;
                var entries = Inspect(download.FilePath, extract, token, out externalLoader);
                return new PreparedModPackage(work, extract, entries.Where(GameFiles.ModExtension).ToArray(),
                    entries.Where(path => !GameFiles.ModExtension(path)).ToArray(), download, externalLoader);
            }
            catch
            {
                DeleteWork(work);
                throw;
            }
        }

        internal string FileLabel(string path)
        {
            return path.StartsWith(ExtractDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                ? path.Substring(ExtractDirectory.Length + 1) : Path.GetFileName(path);
        }

        internal static string[] Inspect(string path, string extract, CancellationToken token, out bool externalLoader)
        {
            externalLoader = false;
            if (GameFiles.ModExtension(path))
            {
                ValidatePlugin(path);
                return new[] { path };
            }
            using (var file = File.OpenRead(path))
            using (var archive = new ZipArchive(file, ZipArchiveMode.Read))
            {
                if (archive.Entries.Count > MaxEntries) throw InvalidZip();
                var files = new List<ZipArchiveEntry>();
                foreach (var entry in archive.Entries)
                {
                    token.ThrowIfCancellationRequested();
                    // Archives use both separators. A directory marker carries no payload.
                    string name = entry.FullName.Replace('\\', '/');
                    if ((entry.ExternalAttributes & 0xF0000000) == 0xA0000000 ||
                        (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                        throw InvalidZip();
                    string normalized = RuntimeUpdate.ArchivePath(name.TrimEnd('/'));
                    if (normalized == null) throw InvalidZip();
                    if (name.EndsWith("/", StringComparison.Ordinal)) continue;
                    if (String.Equals(Path.GetFileName(name), "larp.exe", StringComparison.OrdinalIgnoreCase))
                        throw new IOException(EditorField.L("这是运行库更新包。请在版本管理中导入。",
                            "This package contains the Larp runtime. Import it in Version Manager."));
                    files.Add(entry);
                }
                var executables = files.Where(entry => GameFiles.ModExtension(EntryName(entry))).ToArray();
                externalLoader = executables.Any(entry => IsRuntimeFolder(Parent(entry)));
                var plugins = executables.Where(entry => !IsRuntimeFolder(Parent(entry))).ToArray();
                var explicitMods = plugins.Where(entry => IsModsFolder(Parent(entry))).ToArray();
                if (explicitMods.Length > 0) plugins = explicitMods;
                if (plugins.Length == 0)
                    throw new IOException(EditorField.L("压缩包里没有可直接安装到 mods 的 DLL 或 ASI 插件。",
                        "The archive has no DLL or ASI plugins that can be installed into mods."));

                var parentFolders = plugins.Select(Parent).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                var selected = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
                foreach (var plugin in plugins) AddFile(selected, EntryName(plugin), plugin);
                foreach (var entry in files)
                {
                    string folder = Parent(entry);
                    string name = EntryName(entry);
                    string ext = Path.GetExtension(name);
                    bool configuration = ConfigExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase);
                    foreach (string pluginFolder in parentFolders)
                    {
                        if (String.Equals(folder, pluginFolder, StringComparison.OrdinalIgnoreCase) &&
                            (configuration || IsNamedTextFile(name, plugins)))
                        {
                            AddFile(selected, name, entry);
                            break;
                        }
                        if (explicitMods.Length > 0 && folder.StartsWith(pluginFolder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                            (configuration || DataExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase)))
                        {
                            string relative = entry.FullName.Replace('/', Path.DirectorySeparatorChar).Substring(pluginFolder.Length + 1);
                            AddFile(selected, relative, entry);
                            break;
                        }
                    }
                }
                if (selected.Count > MaxInstalledFiles) throw InvalidZip();
                long total = 0;
                foreach (var entry in selected)
                {
                    long limit = GameFiles.ModExtension(entry.Key) ? MaxPluginBytes : 8L * 1024 * 1024;
                    if (entry.Value.Length > limit || entry.Value.Length > GithubModSource.MaxDownloadBytes - total) throw InvalidZip();
                    total += entry.Value.Length;
                }

                Directory.CreateDirectory(extract);
                var extracted = new List<string>();
                var buffer = new byte[81920];
                foreach (var entry in selected)
                {
                    token.ThrowIfCancellationRequested();
                    string destination = Path.Combine(extract, entry.Key);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    using (var input = entry.Value.Open())
                    using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        long remaining = entry.Value.Length;
                        while (remaining > 0)
                        {
                            token.ThrowIfCancellationRequested();
                            int count = input.Read(buffer, 0, (int)Math.Min(remaining, buffer.Length));
                            if (count == 0) throw InvalidZip();
                            output.Write(buffer, 0, count);
                            remaining -= count;
                        }
                        if (input.ReadByte() != -1) throw InvalidZip();
                    }
                    if (GameFiles.ModExtension(destination)) ValidatePlugin(destination);
                    extracted.Add(destination);
                }
                return extracted.ToArray();
            }
        }

        private static string EntryName(ZipArchiveEntry entry) { return Path.GetFileName(entry.FullName.Replace('\\', '/')); }
        private static string Parent(ZipArchiveEntry entry) { return Path.GetDirectoryName(entry.FullName.Replace('\\', '/')) ?? ""; }
        private static bool IsModsFolder(string folder)
        {
            return String.Equals(Path.GetFileName(folder), "mods", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsRuntimeFolder(string folder)
        {
            return folder.Split(Path.DirectorySeparatorChar).Any(part =>
                RuntimeFolders.Contains(part, StringComparer.OrdinalIgnoreCase));
        }

        private static void AddFile(Dictionary<string, ZipArchiveEntry> files, string path, ZipArchiveEntry entry)
        {
            if (path.Length > 200 || files.ContainsKey(path))
                throw new IOException(EditorField.L("插件包包含同名文件或过长路径。请选择单独的 Windows 发布附件。",
                    "The archive contains duplicate names or overlong paths. Choose a separate Windows release asset."));
            files.Add(path, entry);
        }

        private static bool IsNamedTextFile(string name, ZipArchiveEntry[] plugins)
        {
            return String.Equals(Path.GetExtension(name), ".txt", StringComparison.OrdinalIgnoreCase) &&
                plugins.Any(plugin => name.StartsWith(Path.GetFileNameWithoutExtension(EntryName(plugin)) + "-", StringComparison.OrdinalIgnoreCase));
        }

        internal static void ValidatePlugin(string path, long maxBytes = MaxPluginBytes)
        {
            LocalFiles.RequireRegular(path);
            using (var file = File.OpenRead(path))
            using (var reader = new BinaryReader(file))
            {
                if (file.Length >= 256 && file.Length <= maxBytes && reader.ReadUInt16() == 0x5A4D)
                {
                    file.Position = 0x3c;
                    int header = reader.ReadInt32();
                    if (header >= 0x40 && header <= file.Length - 26)
                    {
                        file.Position = header;
                        if (reader.ReadUInt32() == 0x4550 && reader.ReadUInt16() == 0x8664)
                        {
                            file.Position = header + 22;
                            if ((reader.ReadUInt16() & 0x2000) != 0 && reader.ReadUInt16() == 0x20b) return;
                        }
                    }
                }
            }
            throw new IOException(EditorField.L("文件不是 Windows x64 DLL 插件。", "File is not a Windows x64 DLL plugin.") +
                " " + Path.GetFileName(path));
        }

        private static IOException InvalidZip()
        {
            return new IOException(EditorField.L("插件 ZIP 含不安全的路径、链接，或超出安装大小限制。",
                "The plugin ZIP contains unsafe paths or links, or exceeds the installation size limits."));
        }

        public void Dispose() { DeleteWork(work); }

        private static void DeleteWork(string directory)
        {
            try
            {
                RuntimeBundle.CheckTree(directory);
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
