using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace LarpLauncher
{
    internal sealed class DarnerRelease
    {
        internal const string Api = "https://api.github.com/repos/tyr0nsur/Darner/releases?per_page=100";
        private static readonly Regex TagFormat = new Regex(@"^v[0-9]{4}\.[0-9]{2}\.[0-9]{2}\.[0-9]{2}(?:-[a-z0-9.-]+)?$", RegexOptions.CultureInvariant);
        internal readonly string Tag;
        internal readonly bool Preview;
        internal readonly ReleasePackage Package;
        internal static readonly DarnerRelease Pinned = new DarnerRelease(DarnerRuntime.Tag, false, DarnerRuntime.Package);

        private DarnerRelease(string tag, bool preview, ReleasePackage package) { Tag = tag; Preview = preview; Package = package; }

        public override string ToString() { return Tag + (Preview ? EditorField.L(" · 预发布", " · Preview") : ""); }

        internal static string Fetch(CancellationToken token)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(Api);
            request.UserAgent = "LarpLauncher/DarnerReleaseCatalog";
            request.Accept = "application/vnd.github+json";
            request.AllowAutoRedirect = false;
            request.Timeout = request.ReadWriteTimeout = 12000;
            using (token.Register(request.Abort))
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
            {
                var buffer = new char[4096];
                var text = new StringBuilder();
                for (int count = reader.Read(buffer, 0, buffer.Length); count > 0; count = reader.Read(buffer, 0, buffer.Length))
                {
                    token.ThrowIfCancellationRequested();
                    if (text.Length + count > 4 * 1024 * 1024) throw new IOException("Darner release catalog is too large.");
                    text.Append(buffer, 0, count);
                }
                return text.ToString();
            }
        }

        internal static DarnerRelease[] Parse(string text)
        {
            var rows = String.IsNullOrWhiteSpace(text) ? new ReleaseCatalog.ReleaseJson[0] :
                new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 }.Deserialize<ReleaseCatalog.ReleaseJson[]>(text);
            var releases = new List<DarnerRelease> { Pinned };
            foreach (var row in rows ?? new ReleaseCatalog.ReleaseJson[0])
            {
                if (row == null || row.draft || !TagFormat.IsMatch(row.tag_name ?? "") || row.tag_name == DarnerRuntime.Tag) continue;
                bool preview = row.prerelease || row.tag_name.Contains("-");
                foreach (var asset in row.assets ?? new ReleaseCatalog.AssetJson[0])
                {
                    if (asset == null || !Regex.IsMatch(asset.name ?? "", @"^darner(?:\.[a-zA-Z0-9.-]+)?\.exe$") ||
                        !Regex.IsMatch(asset.digest ?? "", @"^sha256:[a-fA-F0-9]{64}$") ||
                        asset.size <= 0 || asset.size > ReleaseCatalog.MaxPackageSize) continue;
                    string expected = "https://github.com/tyr0nsur/Darner/releases/download/" + row.tag_name + "/" + asset.name;
                    if (!String.Equals(expected, asset.browser_download_url, StringComparison.Ordinal)) continue;
                    releases.Add(new DarnerRelease(row.tag_name, preview, new ReleasePackage(asset.name,
                        asset.digest.Substring(7).ToLowerInvariant(), new Uri(expected), asset.size)));
                    break;
                }
            }
            return releases.OrderByDescending(release => release.Tag.Substring(0, 14), StringComparer.Ordinal)
                .ThenBy(release => release.Preview).GroupBy(release => release.Tag).Select(group => group.First()).ToArray();
        }

        internal static void ExtractExecutable(string archive, string destination)
        {
            LocalFiles.RequireRegular(archive);
            using (var stream = File.OpenRead(archive))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                if (zip.Entries.Count > 1000) throw new InvalidDataException(EditorField.L("压缩包文件数过多。", "Archive contains too many entries."));
                var entries = zip.Entries.Where(entry => Regex.IsMatch(entry.Name ?? "", @"^darner(?:\.[a-zA-Z0-9.-]+)?\.exe$", RegexOptions.IgnoreCase)).ToArray();
                if (entries.Length != 1 || entries[0].Length <= 0 || entries[0].Length > ReleaseCatalog.MaxPackageSize)
                    throw new IOException(EditorField.L("ZIP 需包含一份 Darner EXE。", "The ZIP must contain one Darner executable."));
                using (var source = entries[0].Open())
                using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var buffer = new byte[65536];
                    long remaining = entries[0].Length;
                    for (int count = source.Read(buffer, 0, buffer.Length); count > 0; count = source.Read(buffer, 0, buffer.Length))
                    {
                        remaining -= count;
                        if (remaining < 0) throw new InvalidDataException("Unexpected Darner executable size.");
                        output.Write(buffer, 0, count);
                    }
                    if (remaining != 0) throw new InvalidDataException("Incomplete Darner executable.");
                }
            }
        }
    }

    internal sealed partial class LauncherWindow
    {
        private DarnerRelease[] darnerReleases = { DarnerRelease.Pinned };
        private DarnerRelease darnerInstalledRelease;
        private ComboBox darnerReleasePicker;
        private bool showDarnerPreview;
        private string DarnerReleaseCache { get { return IOPath("darner-releases.json"); } }
        private string DarnerCompatibilityPath { get { return IOPath("darner-compatible-runtime.sha256"); } }

        private void ReadDarnerReleases()
        {
            try { darnerReleases = DarnerRelease.Parse(GameFiles.ReadText(DarnerReleaseCache)); }
            catch (Exception error)
            {
                if (!(error is IOException) && !(error is InvalidOperationException) && !(error is ArgumentException)) throw;
                darnerReleases = new[] { DarnerRelease.Pinned };
            }
        }

        private DarnerRelease MatchDarnerRelease(string path)
        {
            if (!File.Exists(path)) return null;
            LocalFiles.RequireRegular(path);
            long size = new FileInfo(path).Length;
            if (!darnerReleases.Any(item => item.Package.Size == size)) return null;
            string hash = RuntimeUpdate.Fingerprint(path);
            return darnerReleases.FirstOrDefault(item => item.Package.Size == size &&
                String.Equals(hash, item.Package.Hash, StringComparison.OrdinalIgnoreCase));
        }

        private void ReloadDarnerReleasePicker(string preferred = null)
        {
            if (darnerReleasePicker == null) return;
            if (preferred == null && darnerReleasePicker.SelectedItem is DarnerRelease) preferred = ((DarnerRelease)darnerReleasePicker.SelectedItem).Tag;
            var available = darnerReleases.Where(item => showDarnerPreview || !item.Preview).ToArray();
            darnerReleasePicker.ItemsSource = available;
            darnerReleasePicker.SelectedItem = available.FirstOrDefault(item => item.Tag == preferred) ?? available.FirstOrDefault();
        }

        private async void CheckDarnerReleases()
        {
            if (darnerDownload != null) return;
            var request = new CancellationTokenSource();
            darnerDownload = request;
            UpdateDarnerChrome();
            try
            {
                Say(EditorField.L("正在查询 Darner 官方版本…", "Checking Darner releases…"), false);
                string json = await Task.Run(() => DarnerRelease.Fetch(request.Token));
                var releases = DarnerRelease.Parse(json);
                GameFiles.WriteText(DarnerReleaseCache, GameFiles.ReadText(DarnerReleaseCache), json);
                darnerReleases = releases;
                ReadDarnerWorkspace(false);
                ReloadDarnerReleasePicker();
                Say(EditorField.L("版本目录已刷新 · ", "Release catalog refreshed · ") + releases.Length, false);
            }
            catch (Exception error)
            {
                Say(request.IsCancellationRequested ? EditorField.L("已取消。", "Cancelled.") : error.Message, !request.IsCancellationRequested);
            }
            finally
            {
                darnerDownload = null;
                request.Dispose();
                if (darnerWorkspace) UpdateDarnerChrome();
            }
        }

        private void ToggleDarnerCompatibility()
        {
            RequireDarnerDataIdle();
            if (darnerInstalledRelease == null || String.CompareOrdinal(darnerInstalledRelease.Tag.Substring(0, 14), DarnerRuntime.Tag) <= 0)
                throw new IOException(EditorField.L("高版本兼容模式适用于已核验且比 ", "Compatibility mode applies to a verified build newer than ") + DarnerRuntime.Tag);
            string saved = GameFiles.ReadText(DarnerCompatibilityPath);
            bool enabled = saved.Trim() == darnerInstalledRelease.Package.Hash;
            if (!enabled && !ConfirmAction(EditorField.L("让此新版使用当前 Darner F1 设置表？选项可能随版本变化。许可只适用于此文件的 SHA-256。",
                "Use the current F1 settings schema with this update? Its options may have changed. Approval applies only to this executable hash."))) return;
            GameFiles.WriteText(DarnerCompatibilityPath, saved, enabled ? "" : darnerInstalledRelease.Package.Hash);
            ReadDarnerWorkspace(false);
            SelectTab(tab);
            Say(EditorField.L(enabled ? "已关闭高版本兼容模式。" : "已为该 Darner 版本启用兼容模式。",
                enabled ? "Compatibility mode disabled." : "Compatibility mode enabled for this Darner build."), false);
        }

        private void RestoreDarnerVersion()
        {
            RequireDarnerDataIdle();
            string folder = DarnerGameRoot;
            var recent = new DirectoryInfo(folder).EnumerateFiles("darner.exe.before-*")
                .OrderByDescending(file => file.CreationTimeUtc).Take(20)
                .Select(file => new { File = file, Release = MatchDarnerRelease(file.FullName) }).FirstOrDefault(item => item.Release != null);
            if (recent == null) throw new IOException(EditorField.L("没有可核验的旧版备份。更新版本目录后可再试。", "No verified runtime backup. Refresh the release catalog and retry."));
            if (!ConfirmAction(EditorField.L("恢复 Darner ", "Restore Darner ") + recent.Release.Tag + "？")) return;
            InstallDarner(recent.File.FullName, folder);
        }
    }
}
