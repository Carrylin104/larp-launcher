using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace LarpLauncher
{
    internal sealed class Dlss5Plugin
    {
        private const string Store = ".larp-dlss5";
        private const string Work = ".larp-dlss5-swap";
        private const string Loader = "dxgi.dll";
        private const string Addon = "dlss5-nr.addon64";
        private const string Model = "nvngx_dlssnr.dll";
        private const string Config = "ReShade.ini";
        private const string Receipt = "package.txt";
        private const string Requested = ".larp-dlss5-enabled";
        private const string Ownership = ".larp-dlss5-loader";
        private const long MaxModelBytes = 512L * 1024 * 1024;
        private const long MaxZipBytes = 1024L * 1024 * 1024;
        private const string ResourcePrefix = "Larp.Plugins.Dlss5.";
        private static readonly string[] Payload = { Loader, Addon, Model };
        private static readonly string[] Managed = { Store, Loader, Config, Requested, Ownership };
        private readonly GameFiles game;
        private readonly string bin;

        internal Dlss5Plugin(GameFiles game)
        {
            this.game = game;
            bin = Path.GetDirectoryName(game.RuntimePath(false));
        }

        internal bool Enabled { get { return File.Exists(Path.Combine(bin, Requested)); } }

        internal static bool HasBundledPackage
        {
            get
            {
                return Payload.All(name => typeof(Dlss5Plugin).Assembly.GetManifestResourceInfo(ResourcePrefix + name) != null);
            }
        }

        internal string Version
        {
            get
            {
                var bundle = new RuntimeBundle(bin, Work, Managed);
                var package = ReadReceipt(bundle);
                return package == null ? null : package[0];
            }
        }

        internal void Import(string path)
        {
            WithLock(bundle =>
            {
                if (Enabled || File.Exists(bundle.Active(Ownership)))
                    throw new IOException(EditorField.L("请先关闭 DLSS 5，再更换插件包。", "Turn off DLSS 5 before replacing its package."));
                LocalFiles.RequireRegular(path);
                using (var input = File.OpenRead(path))
                {
                    if (input.Length < 1 || input.Length > MaxZipBytes) throw InvalidPackage();
                    using (var archive = new ZipArchive(input, ZipArchiveMode.Read))
                    {
                        var files = SelectPayload(archive);
                        StorePayload(bundle, (name, target, limit) => Extract(files[name], target, limit));
                    }
                }
            });
        }

        private static void StorePayload(RuntimeBundle bundle, Action<string, string, long> extract)
        {
            try
            {
                bundle.Begin();
                string directory = bundle.Staged(Store);
                Directory.CreateDirectory(directory);
                var hashes = new List<string>();
                foreach (string name in Payload)
                {
                    string target = Path.Combine(directory, name);
                    long limit = name == Model ? MaxModelBytes : PreparedModPackage.MaxPluginBytes;
                    extract(name, target, limit);
                    PreparedModPackage.ValidatePlugin(target, limit);
                    hashes.Add(RuntimeUpdate.Fingerprint(target));
                }
                string loaderProduct = FileVersionInfo.GetVersionInfo(Path.Combine(directory, Loader)).ProductName;
                string modelProduct = FileVersionInfo.GetVersionInfo(Path.Combine(directory, Model)).ProductName;
                var addon = FileVersionInfo.GetVersionInfo(Path.Combine(directory, Addon));
                if (!StableWindows.Eq(loaderProduct, "ReShade") ||
                    !StableWindows.Eq(modelProduct, "NVIDIA DLSSNR") ||
                    !StableWindows.Eq(addon.ProductName, "DLSS5 NR"))
                    throw InvalidPackage();
                string version = (addon.FileVersion ?? "").Trim();
                if (version.Length == 0 || version.Length > 80 || version.Any(Char.IsControl)) version = "DLSS5 NR";
                File.WriteAllLines(Path.Combine(directory, Receipt), new[] { version }.Concat(hashes), new UTF8Encoding(false));
                bundle.Commit(new[] { Store });
            }
            finally { bundle.Recover(); }
        }

        private static void ExtractResource(string name, string path, long max)
        {
            using (var input = typeof(Dlss5Plugin).Assembly.GetManifestResourceStream(ResourcePrefix + name))
            {
                if (input == null) throw InvalidPackage();
                CopyPayload(input, input.Length, path, max);
            }
        }

        internal void SetEnabled(bool enabled)
        {
            WithLock(bundle => Configure(bundle, enabled, true));
        }

        internal Process Start(bool cleanLaunch, Func<Process> start)
        {
            if (!Directory.Exists(Path.Combine(bin, Store)) && !Directory.Exists(Path.Combine(bin, Work)) &&
                !Enabled && !File.Exists(Path.Combine(bin, Ownership))) return start();
            Process result = null;
            WithLock(bundle =>
            {
                Configure(bundle, Enabled && !cleanLaunch, false);
                result = start();
            });
            return result;
        }

        private void WithLock(Action<RuntimeBundle> action)
        {
            RuntimeUpdate.WithUpdateLock(game, unused =>
            {
                var bundle = new RuntimeBundle(bin, Work, Managed);
                bundle.Recover();
                action(bundle);
                return false;
            });
        }

        private void Configure(RuntimeBundle bundle, bool enable, bool saveChoice)
        {
            string[] receipt = null;
            var owner = ReadSmallFile(bundle.Active(Ownership), 80);
            if (owner != null && !ReleaseCatalog.Sha256(owner)) throw InvalidPackage();
            var loader = bundle.Active(Loader);
            if (RuntimeBundle.Exists(loader)) LocalFiles.RequireRegular(loader);
            bool ownsLoader = owner != null && StableWindows.Eq(owner, RuntimeUpdate.Fingerprint(loader));
            bool addLoader = enable && !ownsLoader;
            if (enable)
            {
                if (addLoader && RuntimeBundle.Exists(loader))
                    throw new IOException(EditorField.L("bin 中已有其他 DXGI 插件。请先停用它，再开启 DLSS 5。",
                        "Another DXGI plug-in is present in bin. Disable it before turning on DLSS 5."));
                if (!RuntimeBundle.Exists(bundle.Active(Store)) && HasBundledPackage)
                    StorePayload(bundle, ExtractResource);
                receipt = ReadReceipt(bundle);
                if (receipt == null) throw InvalidPackage();
                for (int index = 0; index < Payload.Length; index++)
                {
                    string path = Path.Combine(bundle.Active(Store), Payload[index]);
                    RuntimeBundle.CheckTree(path);
                    if (!StableWindows.Eq(RuntimeUpdate.Fingerprint(path), receipt[index + 1])) throw InvalidPackage();
                }
            }

            string oldConfig = null, newConfig = null;
            if (enable || ownsLoader)
            {
                oldConfig = ReadSmallFile(bundle.Active(Config), 1024 * 1024);
                var ini = new IniDocument(oldConfig ?? "", true);
                string addonPath = ini.SectionValue("ADDON", "AddonPath");
                if (enable && (!LocalAddonPath(addonPath) ||
                    !String.IsNullOrWhiteSpace(ini.SectionValue("INSTALL", "BasePath")) ||
                    !String.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RESHADE_BASE_PATH_OVERRIDE"))))
                    throw new IOException(EditorField.L("现有 ReShade 使用自定义插件目录。请恢复默认目录后再开启 DLSS 5。",
                        "ReShade uses a custom add-on folder. Restore its default folder before turning on DLSS 5."));
                if (enable || StableWindows.Eq(addonPath, Store))
                    ini.SectionValue("ADDON", "AddonPath", enable ? Store : ".");
                ini.SectionValue("RenoDX.DLSS5", "NeuralUplift", enable ? "1" : "0");
                newConfig = ini.Text();
            }
            bool changeConfig = newConfig != null && !String.Equals(oldConfig, newConfig, StringComparison.Ordinal);
            bool changeChoice = saveChoice && Enabled != enable;
            if (!addLoader && (enable || owner == null) && !changeConfig && !changeChoice) return;

            try
            {
                bundle.Begin();
                var changes = new List<string>();
                if (addLoader)
                {
                    RuntimeBundle.Copy(Path.Combine(bundle.Active(Store), Loader), bundle.Staged(Loader));
                    File.WriteAllText(bundle.Staged(Ownership), receipt[1]);
                    changes.Add(Ownership);
                    changes.Add(Loader);
                }
                if (!enable && owner != null)
                {
                    if (ownsLoader) changes.Add(Loader);
                    changes.Add(Ownership);
                }
                if (changeConfig)
                {
                    File.WriteAllText(bundle.Staged(Config), newConfig, new UTF8Encoding(false));
                    changes.Add(Config);
                }
                if (changeChoice)
                {
                    if (enable) File.WriteAllText(bundle.Staged(Requested), "1");
                    changes.Add(Requested);
                }
                bundle.Commit(changes);
            }
            finally { bundle.Recover(); }
        }

        private static bool LocalAddonPath(string path)
        {
            return String.IsNullOrWhiteSpace(path) || path == "." || path == @".\" || path == "./" ||
                StableWindows.Eq(path, Store);
        }

        private static string[] ReadReceipt(RuntimeBundle bundle)
        {
            string directory = bundle.Active(Store);
            if (!RuntimeBundle.Exists(directory)) return null;
            LocalFiles.RequireRegular(directory);
            string receipt = ReadSmallFile(Path.Combine(directory, Receipt), 512);
            if (receipt == null) throw InvalidPackage();
            var fields = receipt.TrimEnd('\r', '\n').Split('\n').Select(line => line.TrimEnd('\r')).ToArray();
            if (fields.Length != 4 || String.IsNullOrWhiteSpace(fields[0]) || fields[0].Any(Char.IsControl) ||
                fields.Skip(1).Any(hash => !ReleaseCatalog.Sha256(hash))) throw InvalidPackage();
            return fields;
        }

        private static string ReadSmallFile(string path, long limit)
        {
            if (!RuntimeBundle.Exists(path)) return null;
            LocalFiles.RequireRegular(path);
            var file = new FileInfo(path);
            if (!file.Exists || file.Length > limit) throw InvalidPackage();
            return GameFiles.ReadText(path);
        }

        private static Dictionary<string, ZipArchiveEntry> SelectPayload(ZipArchive archive)
        {
            var candidates = new List<Tuple<string, string, ZipArchiveEntry>>();
            foreach (var item in archive.Entries)
            {
                string normalized = RuntimeUpdate.ArchivePath(item.FullName);
                if (normalized == null) continue;
                string name = Path.GetFileName(normalized);
                string key = Payload.FirstOrDefault(part => StableWindows.Eq(part, name));
                if (key == null && name.StartsWith("renodx-dlss5", StringComparison.OrdinalIgnoreCase) &&
                    name.EndsWith(".addon64", StringComparison.OrdinalIgnoreCase)) key = Addon;
                if (key != null) candidates.Add(Tuple.Create(Path.GetDirectoryName(normalized) ?? "", key, item));
            }
            var groups = candidates.GroupBy(item => item.Item1, StringComparer.OrdinalIgnoreCase)
                .Where(group => Payload.All(name => group.Any(item => item.Item2 == name))).ToArray();
            if (groups.Length != 1 || groups[0].Count() != Payload.Length) throw InvalidPackage();
            return groups[0].ToDictionary(item => item.Item2, item => item.Item3, StringComparer.Ordinal);
        }

        private static void Extract(ZipArchiveEntry item, string path, long max)
        {
            if ((item.ExternalAttributes & 0xF0000000) == 0xA0000000 ||
                (item.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0) throw InvalidPackage();
            using (var input = item.Open())
                CopyPayload(input, item.Length, path, max);
        }

        private static void CopyPayload(Stream input, long length, string path, long max)
        {
            if (length < 256 || length > max) throw InvalidPackage();
            using (var output = File.Create(path))
            {
                var buffer = new byte[81920];
                long remaining = length;
                while (remaining > 0)
                {
                    int read = input.Read(buffer, 0, (int)Math.Min(remaining, buffer.Length));
                    if (read == 0) throw InvalidPackage();
                    output.Write(buffer, 0, read);
                    remaining -= read;
                }
                if (input.ReadByte() != -1) throw InvalidPackage();
            }
        }

        private static IOException InvalidPackage()
        {
            return new IOException(EditorField.L("需要同一目录内的 ReShade、RenoDX DLSS 5 插件和 NVIDIA NR 模型。请重新导入完整插件 ZIP。",
                "The ZIP must contain ReShade, the RenoDX DLSS 5 add-on, and the NVIDIA NR model in one folder. Import the complete package again."));
        }
    }

    internal sealed partial class LauncherWindow
    {
        private CheckBox dlss5Enabled;
        private Button importDlss5;
        private TextBlock dlss5Status;

        private UIElement Dlss5Row()
        {
            var panel = new StackPanel();
            panel.Children.Add(Text(EditorField.L("DLSS 5 神经渲染", "DLSS 5 Neural Rendering"), 16, "Text", true));
            var actions = new WrapPanel { Margin = new Thickness(0, 6, 0, 4) };
            dlss5Enabled = new CheckBox
            {
                Content = EditorField.L("启动游戏时启用 DLSS 5", "Enable DLSS 5 when launching the game"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            };
            dlss5Enabled.Click += async delegate
            {
                bool enable = dlss5Enabled.IsChecked == true;
                await ChangeDlss5(() => new Dlss5Plugin(game).SetEnabled(enable));
            };
            actions.Children.Add(dlss5Enabled);
            importDlss5 = Button(EditorField.L("导入插件 ZIP…", "Import plug-in ZIP…"), PickDlss5);
            actions.Children.Add(importDlss5);
            panel.Children.Add(actions);
            dlss5Status = HomeText("", 12, "Muted");
            panel.Children.Add(dlss5Status);
            return Card(panel, new Thickness(14, 10, 14, 10), new Thickness(0, 0, 0, 10));
        }

        private void RefreshDlss5()
        {
            if (tab != 0 || dlss5Enabled == null) return;
            var plugin = new Dlss5Plugin(game);
            bool enabled = plugin.Enabled;
            bool idle = !busy && !BlocksWindowClose;
            bool bundled = Dlss5Plugin.HasBundledPackage;
            string version = null;
            string problem = null;
            try { version = plugin.Version; }
            catch (IOException e) { problem = e.Message; }
            catch (UnauthorizedAccessException e) { problem = e.Message; }
            dlss5Enabled.IsChecked = enabled;
            dlss5Enabled.IsEnabled = idle && (enabled || version != null || (bundled && problem == null));
            importDlss5.IsEnabled = idle && !enabled;
            dlss5Status.Foreground = Brush(problem == null ? "Muted" : "Error");
            dlss5Status.Text = problem ?? (version == null
                ? bundled
                    ? EditorField.L("已内置 RenoDX DLSS 5。首次启用时自动安装。", "RenoDX DLSS 5 is built in. It installs the first time you enable it.")
                    : EditorField.L("导入含 RenoDX DLSS 5 的本地插件包后即可使用。", "Import a local RenoDX DLSS 5 package to use this plug-in.")
                : "RenoDX " + version + " · " + (enabled
                    ? EditorField.L("开启。使用 DLSS 超分进入游戏后加载。", "On. Loads when you play with DLSS Super Resolution.")
                    : EditorField.L("已导入，当前关闭。", "Imported and turned off.")));
        }

        private async void PickDlss5()
        {
            var dialog = new OpenFileDialog
            {
                Title = EditorField.L("选择 DLSS 5 插件 ZIP", "Choose a DLSS 5 plug-in ZIP"),
                Filter = EditorField.L("ZIP 压缩包|*.zip", "ZIP archives|*.zip"),
                CheckFileExists = true
            };
            if (dialog.ShowDialog(this) != true) return;
            await ChangeDlss5(() => new Dlss5Plugin(game).Import(dialog.FileName));
        }

        private async Task ChangeDlss5(Action change)
        {
            if (BlocksWindowClose) return;
            try
            {
                RequireIdle();
                updating = true;
                runtimePhase = EditorField.L("正在应用 DLSS 5 插件设置", "Applying DLSS 5 plug-in settings");
                UpdateControls();
                await Task.Run(change);
            }
            catch (Exception e) { Say(e.Message, true); }
            finally
            {
                updating = false;
                runtimePhase = null;
                UpdateControls();
            }
        }
    }
}
