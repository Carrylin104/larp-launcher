using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;

namespace LarpLauncher
{
    internal static class LauncherUpdater
    {
        internal const string RestoreTool = "Larp-Launcher-Restore.exe";
        private const string Work = ".larp-launcher-swap";
        private const string Backup = ".larp-launcher-previous";
        private const string Manifest = "manifest.json";
        private static readonly string[] Adapters =
        {
            "Larp.Home.v130.Stock.ps1", "Larp.Home.v021.Stock.ps1", "Larp.Home.v021.Enhanced.ps1"
        };

        public sealed class Request
        {
            public string Package { get; set; }
            public long Bytes { get; set; }
            public string Sha256 { get; set; }
            public string ActiveSha256 { get; set; }
            public string Installed { get; set; }
            public string Tag { get; set; }
        }

        public sealed class Change
        {
            public string Name { get; set; }
            public string Before { get; set; }
            public string After { get; set; }
        }

        public sealed class Receipt
        {
            public string Previous { get; set; }
            public string Installed { get; set; }
            public Change[] Files { get; set; }
        }

        private static string Storage(string root)
        {
            LocalFiles.RequireRegular(root);
            var appData = Path.Combine(root, ".larp-launcher");
            Directory.CreateDirectory(appData);
            LocalFiles.RequireRegular(appData);
            var path = Path.Combine(appData, "launcher-updates");
            Directory.CreateDirectory(path);
            LocalFiles.RequireRegular(path);
            return path;
        }

        private static bool FileName(string name)
        {
            return !String.IsNullOrEmpty(name) && name.Length <= 128 && name == name.Trim(' ', '.') &&
                name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
                !Regex.IsMatch(name, @"\A(?:CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³])(?:\.|\z)", RegexOptions.IgnoreCase);
        }

        private static bool Hash(string value)
        {
            return value != null && Regex.IsMatch(value, @"\A[0-9a-fA-F]{64}\z");
        }

        private static string Fingerprint(string path)
        {
            if (!RuntimeBundle.Exists(path)) return null;
            LocalFiles.RequireRegular(path);
            if (!File.Exists(path)) throw new IOException("Unexpected directory: " + Path.GetFileName(path));
            return RuntimeUpdate.Fingerprint(path);
        }

        private static bool EqualHash(string first, string second)
        {
            return String.Equals(first, second, StringComparison.OrdinalIgnoreCase);
        }

        private static T ReadRecord<T>(string path)
        {
            LocalFiles.RequireRegular(path);
            if (new FileInfo(path).Length > 16384) throw new IOException("Invalid launcher update record.");
            return new JavaScriptSerializer().Deserialize<T>(File.ReadAllText(path, Encoding.UTF8));
        }

        private static void WriteRecord(string path, object record)
        {
            LocalFiles.WriteNew(path, stream =>
            {
                var bytes = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(record));
                stream.Write(bytes, 0, bytes.Length);
            });
        }

        internal static string Prepare(string root, string executable, string installed, LauncherRelease release,
            IProgress<long> progress, CancellationToken cancellation)
        {
            string storage = Storage(root);
            string activeHash = Fingerprint(executable);
            if (!Hash(activeHash)) throw new IOException("The current launcher could not be verified.");
            var download = ReleaseCatalog.DownloadLauncherAsset(storage, release, progress, cancellation);
            cancellation.ThrowIfCancellationRequested();
            string token = Guid.NewGuid().ToString("N");
            WriteRecord(Path.Combine(storage, token + ".json"), new Request
            {
                Package = Path.GetFileName(download.FilePath), Bytes = release.Asset.Size,
                Sha256 = release.Asset.Sha256, ActiveSha256 = activeHash, Installed = installed, Tag = release.Tag
            });
            return token;
        }

        internal static bool HasBackup(string root)
        {
            return File.Exists(Path.Combine(root, Backup, Manifest));
        }

        internal static void StartWorker(string root, string executable, string token, string mode)
        {
            string storage = Storage(root);
            string target = Path.GetFileName(executable);
            if (!ValidTarget(target)) throw new IOException("Invalid launcher executable name.");
            string helper = Path.Combine(root, RestoreTool);
            string targetRecord = Path.Combine(storage, "target.json");
            if (File.Exists(targetRecord) && ReadRecord<string>(targetRecord) != target)
                throw new IOException(EditorField.L("恢复工具已为同目录的另一个启动器配置。", "The restore tool belongs to another launcher in this folder."));
            if (!File.Exists(targetRecord)) WriteRecord(targetRecord, target);
            if (!File.Exists(helper)) LocalFiles.WriteNew(helper, output =>
            {
                using (var source = File.OpenRead(executable)) source.CopyTo(output);
            });
            if (!EqualHash(Fingerprint(helper), Fingerprint(executable)))
                throw new IOException(EditorField.L("目录里已有另一个启动器恢复工具。", "Another launcher restore tool is already in this folder."));
            using (var parent = Process.GetCurrentProcess())
            {
                string arguments = String.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "{0} {1} {2} {3}", mode, token, parent.Id, parent.StartTime.ToUniversalTime().Ticks);
                using (var worker = Process.Start(new ProcessStartInfo(helper, arguments) { UseShellExecute = false, WorkingDirectory = root }))
                    if (worker == null) throw new IOException("Could not start the launcher update helper.");
            }
        }

        private static bool ValidTarget(string name)
        {
            return FileName(name) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                !String.Equals(name, RestoreTool, StringComparison.OrdinalIgnoreCase) &&
                !String.Equals(name, "larp.exe", StringComparison.OrdinalIgnoreCase) &&
                !String.Equals(name, "game_scarlett_master.exe", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool RunHelper(string executable, string[] args)
        {
            if (!String.Equals(Path.GetFileName(executable), RestoreTool, StringComparison.OrdinalIgnoreCase)) return false;
            string root = Path.GetDirectoryName(executable);
            string target = null;
            bool restartOnFailure = false;
            try
            {
                string storage = Storage(root);
                target = ReadRecord<string>(Path.Combine(storage, "target.json"));
                if (!ValidTarget(target)) throw new IOException("Invalid launcher restore target.");
                if (args.Length == 0)
                {
                    string prompt = EditorField.L("恢复上一版启动器？请先退出正在运行的启动器和游戏。",
                        "Restore the previous launcher? Close the launcher and game before continuing.");
                    if (MessageBox.Show(prompt, "Larp", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                        return true;
                    Restore(root, target);
                }
                else
                {
                    int pid;
                    long started;
                    if (args.Length != 4 || !Int32.TryParse(args[2], out pid) || !Int64.TryParse(args[3], out started) ||
                        (args[0] != "--install-launcher" && args[0] != "--restore-launcher"))
                        throw new IOException("Invalid launcher update request.");
                    WaitForParent(pid, started, Path.Combine(root, target));
                    restartOnFailure = true;
                    if (args[0] == "--install-launcher") Install(root, target, args[1]);
                    else Restore(root, target);
                }
                restartOnFailure = false;
                Restart(root, target);
            }
            catch (Exception error)
            {
                MessageBox.Show(error.Message, EditorField.L("启动器更新", "Launcher update"), MessageBoxButton.OK, MessageBoxImage.Error);
                if (restartOnFailure && target != null && File.Exists(Path.Combine(root, target)) && !LauncherRunning(root, target))
                    try { Restart(root, target); } catch (Exception restart)
                    { MessageBox.Show(restart.Message, "Larp", MessageBoxButton.OK, MessageBoxImage.Error); }
            }
            return true;
        }

        private static void WaitForParent(int pid, long started, string target)
        {
            Process parent;
            try { parent = Process.GetProcessById(pid); }
            catch (ArgumentException) { return; }
            using (parent)
            {
                if (parent.HasExited || parent.StartTime.ToUniversalTime().Ticks != started) return;
                if (!String.Equals(parent.MainModule.FileName, target, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("The update request belongs to another process.");
                if (!parent.WaitForExit(30000)) throw new IOException(EditorField.L("请退出旧启动器后重试更新。", "Close the old launcher and retry the update."));
            }
        }

        private static void Restart(string root, string target)
        {
            using (var app = Process.Start(new ProcessStartInfo(Path.Combine(root, target)) { UseShellExecute = false, WorkingDirectory = root }))
                if (app == null) throw new IOException("Could not restart the launcher.");
        }

        private static bool LauncherRunning(string root, string target)
        {
            string path = Path.Combine(root, target);
            foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(target)))
            {
                using (process)
                {
                    try
                    {
                        if (!process.HasExited && String.Equals(process.MainModule.FileName, path, StringComparison.OrdinalIgnoreCase)) return true;
                    }
                    catch (System.ComponentModel.Win32Exception) { if (!process.HasExited) return true; }
                    catch (InvalidOperationException) { }
                }
            }
            return false;
        }

        internal static void Install(string root, string target, string token)
        {
            Guid id;
            if (!Guid.TryParseExact(token, "N", out id)) throw new IOException("Invalid launcher update request.");
            string storage = Storage(root);
            string requestPath = Path.Combine(storage, id.ToString("N") + ".json");
            var request = ReadRecord<Request>(requestPath);
            if (request == null || !FileName(request.Package) || !request.Package.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                request.Bytes <= 0 || request.Bytes > 32 * 1024 * 1024 || !Hash(request.Sha256) || !Hash(request.ActiveSha256) ||
                LauncherReleaseCheck.Number(request.Tag) == null)
                throw new IOException("Invalid launcher update package record.");
            WithBundle(root, target, bundle =>
            {
                if (!EqualHash(Fingerprint(bundle.Active(target)), request.ActiveSha256))
                    throw new IOException(EditorField.L("启动器文件已变化，请重新检查再更新。", "Launcher files changed. Check for updates again."));
                string package = Path.Combine(storage, request.Package);
                LocalFiles.RequireRegular(package);
                using (var input = File.OpenRead(package))
                using (var sha = SHA256.Create())
                {
                    var digest = BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "");
                    if (input.Length != request.Bytes || !EqualHash(digest, request.Sha256))
                        throw new IOException(EditorField.L("安装包 SHA-256 校验失败。", "The launcher ZIP failed SHA-256 verification."));
                    input.Position = 0;
                    using (var zip = new ZipArchive(input, ZipArchiveMode.Read))
                        StageRelease(zip, bundle, target, request.Tag);
                }
                Swap(bundle, target, request.Installed, request.Tag, Adapters.Concat(new[] { target }).Where(name => File.Exists(bundle.Staged(name))));
            });
            try { File.Delete(requestPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        private static void StageRelease(ZipArchive zip, RuntimeBundle bundle, string target, string tag)
        {
            var launchNames = new[] { "Larp-Launcher-" + tag.Substring(1) + ".exe", "Larp 启动器.exe" };
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (zip.Entries.Count > 80) throw new IOException("Unexpected launcher ZIP layout.");
            foreach (var entry in zip.Entries)
            {
                string known = launchNames.Contains(entry.FullName, StringComparer.OrdinalIgnoreCase) ? target :
                    Adapters.FirstOrDefault(name => String.Equals(name, entry.FullName, StringComparison.OrdinalIgnoreCase));
                if (known == null) continue;
                long cap = known == target ? 16 * 1024 * 1024 : 128 * 1024;
                if (!names.Add(known) || entry.Length <= 0 || entry.Length > cap || entry.Name != entry.FullName)
                    throw new IOException("Unexpected or duplicate files in the launcher ZIP.");
                using (var source = entry.Open())
                using (var destination = new FileStream(bundle.Staged(known), FileMode.CreateNew))
                {
                    var buffer = new byte[32768];
                    int count;
                    long total = 0;
                    while ((count = source.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        total += count;
                        if (total > entry.Length) throw new IOException("The launcher ZIP entry exceeds its declared size.");
                        destination.Write(buffer, 0, count);
                    }
                    if (total != entry.Length) throw new IOException("The launcher ZIP entry is incomplete.");
                }
            }
            if (!names.Contains(target)) throw new IOException("The launcher executable is missing from the ZIP.");
            string executable = bundle.Staged(target);
            var version = FileVersionInfo.GetVersionInfo(executable);
            var expected = LauncherReleaseCheck.Number(tag);
            if (new Version(version.FileMajorPart, version.FileMinorPart, version.FileBuildPart) != expected)
                throw new IOException("The launcher executable version does not match the GitHub release.");
            if (AssemblyName.GetAssemblyName(executable).ProcessorArchitecture != ProcessorArchitecture.Amd64)
                throw new IOException("This installer requires a Windows x64 launcher executable.");
        }

        internal static void Restore(string root, string target)
        {
            WithBundle(root, target, bundle =>
            {
                string path = bundle.Active(Backup);
                RuntimeBundle.CheckTree(path);
                var receipt = ReadRecord<Receipt>(Path.Combine(path, Manifest));
                var allowed = new HashSet<string>(Adapters.Concat(new[] { target }), StringComparer.Ordinal);
                if (receipt == null || receipt.Files == null || receipt.Files.Length == 0 ||
                    !receipt.Files.Any(file => file != null && file.Name == target && Hash(file.Before) && Hash(file.After)))
                    throw new IOException("No valid launcher backup was found.");
                foreach (var file in receipt.Files)
                {
                    if (file == null || !allowed.Remove(file.Name) || (file.Before != null && !Hash(file.Before)) ||
                        (file.After != null && !Hash(file.After)) ||
                        !EqualHash(Fingerprint(bundle.Active(file.Name)), file.After) ||
                        !EqualHash(Fingerprint(Path.Combine(path, file.Name)), file.Before))
                        throw new IOException(EditorField.L("启动器或备份文件已变化，无法安全回退。", "Launcher or backup files changed. Restore was stopped."));
                    if (file.Before != null) File.Copy(Path.Combine(path, file.Name), bundle.Staged(file.Name));
                }
                Swap(bundle, target, receipt.Installed, receipt.Previous, receipt.Files.Select(file => file.Name));
            });
        }

        private static void WithBundle(string root, string target, Action<RuntimeBundle> action)
        {
            if (!ValidTarget(target)) throw new IOException("Invalid launcher update target.");
            string lockPath = Path.Combine(Storage(root), "switch.lock");
            if (RuntimeBundle.Exists(lockPath)) LocalFiles.RequireRegular(lockPath);
            using (new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                var bundle = new RuntimeBundle(root, Work, Adapters.Concat(new[] { target, Backup }).ToArray());
                if (new GameFiles(root).IsGameRunning())
                    throw new IOException(EditorField.L("请先退出游戏再更新启动器。", "Close the game before updating the launcher."));
                if (LauncherRunning(root, target))
                    throw new IOException(EditorField.L("请退出同目录下正在运行的启动器后重试。", "Close the launcher running from this folder and retry."));
                bundle.Begin();
                try { action(bundle); }
                finally { bundle.Recover(); }
            }
        }

        private static void Swap(RuntimeBundle bundle, string target, string previous, string installed, IEnumerable<string> candidates)
        {
            var files = candidates.Select(name => new Change { Name = name, Before = Fingerprint(bundle.Active(name)),
                After = Fingerprint(bundle.Staged(name)) }).Where(file => !EqualHash(file.Before, file.After)).ToArray();
            if (!files.Any(file => file.Name == target && Hash(file.Before) && Hash(file.After)))
                throw new IOException(EditorField.L("没有可替换的启动器版本。", "There is no different launcher version to install."));
            var backup = bundle.Staged(Backup);
            Directory.CreateDirectory(backup);
            foreach (var file in files)
            {
                if (file.Before != null) File.Copy(bundle.Active(file.Name), Path.Combine(backup, file.Name));
                if (!EqualHash(Fingerprint(Path.Combine(backup, file.Name)), file.Before))
                    throw new IOException("A launcher file changed while being backed up.");
            }
            WriteRecord(Path.Combine(backup, Manifest), new Receipt { Previous = previous, Installed = installed, Files = files });
            bundle.Commit(files.Select(file => file.Name).Concat(new[] { Backup }));
        }
    }
}
