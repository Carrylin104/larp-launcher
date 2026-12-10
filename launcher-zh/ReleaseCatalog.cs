using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace LarpLauncher
{
    internal sealed class ReleasePackage
    {
        public readonly string Name, Hash;
        public readonly Uri Url;
        public readonly long Size;
        internal readonly string OfficialFullTag;

        public ReleasePackage(string name, string hash, Uri url, long size, string officialFullTag = null)
        {
            Name = name;
            Hash = hash;
            Url = url;
            Size = size;
            OfficialFullTag = officialFullTag;
        }
    }

    internal sealed class OfficialRelease
    {
        public readonly string Tag;
        public readonly Version Number;
        public readonly ReleasePackage Full, Update;

        public OfficialRelease(string tag, Version number, ReleasePackage full, ReleasePackage update)
        {
            Tag = tag;
            Number = number;
            Full = full;
            Update = update;
        }

        public ReleasePackage PackageFor(string verifiedInstalled, bool hasBase = false)
        {
            if (Update != null && hasBase && StableWindows.Eq(Tag,StableWindows.Current) && StableWindows.Eq(verifiedInstalled,StableWindows.Prior))
                return Update;
            return Full;
        }

        public override string ToString() { return Tag; }
    }

    internal sealed class DirectoryDownloadResult
    {
        public readonly string FilePath, SHA256;
        public readonly long Bytes;
        public readonly bool VerifiedHash, ReusedCache;

        public DirectoryDownloadResult(string filePath, string sha256, long bytes, bool verifiedHash, bool reusedCache)
        {
            FilePath = filePath;
            SHA256 = sha256;
            Bytes = bytes;
            VerifiedHash = verifiedHash;
            ReusedCache = reusedCache;
        }
    }

    internal static class ReleaseCatalog
    {
        internal const long MaxPackageSize = 1024L * 1024 * 1024;
        private const long MaxSourceSize = 512L * 1024 * 1024;
        private const int MaxJsonChars = 4 * 1024 * 1024;
        private static readonly Regex StableTag = new Regex(@"^v\d+\.\d+\.\d+$", RegexOptions.CultureInvariant);
        private static readonly Regex HashFormat = new Regex(@"^[0-9a-f]{64}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex NewFullName = new Regex(
            @"\Alarp-(?<tag>v[0-9]{1,8}\.[0-9]{1,8}\.[0-9]{1,8}(?:-(?:rc|beta|alpha|preview)(?:[.-]?[0-9]+)?)?)-windows(?:-nvidia)?-full\.zip\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal static string FutureFullTag(string name)
        {
            var match = NewFullName.Match(name ?? "");
            string tag = match.Groups["tag"].Value;
            return IsFutureRuntime(tag) ? tag : null;
        }

        internal static bool IsFutureRuntime(string tag)
        {
            var number = InventoryCatalog.Core(tag);
            return number != null && number > new Version(1, 3, 0);
        }

        internal static bool Sha256(string value)
        {
            return value != null && value.Length == 64 && HashFormat.IsMatch(value);
        }

        public static OfficialRelease[] Fetch(CancellationToken cancellation)
        {
            return InventoryCatalog.Fetch(cancellation).Rows.Where(r=>r.Install!=null).Select(r=>r.Install).OrderByDescending(r=>r.Number).ToArray();
        }

        internal static OfficialRelease[] Parse(string text)
        {
            var json = new JavaScriptSerializer { MaxJsonLength = MaxJsonChars };
            var releases = json.Deserialize<ReleaseJson[]>(text);
            var accepted = new List<OfficialRelease>();
            foreach (var release in releases ?? new ReleaseJson[0])
            {
                Version number;
                if (release == null || release.draft || release.prerelease || !StableTag.IsMatch(release.tag_name ?? "") ||
                    !Version.TryParse(release.tag_name.Substring(1), out number)) continue;
                var full = FindPackage(release, "FULL");
                if (full == null) { if(StableWindows.Eq(release.tag_name,StableWindows.Tag130))throw new IOException(EditorField.L("v1.3.0 官方 NVIDIA FULL 包校验不符。", "v1.3.0 NVIDIA FULL package verification failed.")); if(StableWindows.Eq(release.tag_name,StableWindows.Current))throw new IOException(UiText.T("v1.2.4 官方 FULL 包的摘要、大小或来源与已核验记录不符，未使用旧版替代。")); continue; }
                var update = FindPackage(release, "UPDATE");
                accepted.Add(new OfficialRelease(release.tag_name, number, full, update));
            }
            if (accepted.Count == 0) throw new IOException(UiText.T("官方列表中暂时没有可验证的 Windows NVIDIA 发布包。"));
            return accepted.OrderByDescending(release => release.Number).GroupBy(release => release.Tag)
                .Select(group => group.First()).ToArray();
        }

        internal static ReleasePackage FindPackage(ReleaseJson release, string kind, string requiredName = null)
        {
            if (release == null || release.draft || String.IsNullOrEmpty(release.tag_name)) return null;
            bool future = IsFutureRuntime(release.tag_name);
            if (future && !Same(kind, "FULL")) return null;
            var expected = new Regex("^larp-" + Regex.Escape(release.tag_name) + @"-windows(?:-nvidia)?-" +
                kind + @"\.zip$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            foreach (var asset in release.assets ?? new AssetJson[0])
            {
                Uri url;
                if (asset == null || !expected.IsMatch(asset.name ?? "") || (requiredName != null && !Same(requiredName, asset.name)) ||
                    asset.size < 1 || asset.size > MaxPackageSize ||
                    !Uri.TryCreate(asset.browser_download_url, UriKind.Absolute, out url) || !AllowedUrl(url) ||
                    !String.Equals(url.Host, "github.com", StringComparison.OrdinalIgnoreCase)||url.Query.Length!=0||url.Fragment.Length!=0) continue;
                var path = url.AbsolutePath.Split('/');
                if (path.Length != 7 || !Same(path[1], "larpcity") ||
                    !Same(path[2], "larp") || !Same(path[3], "releases") || !Same(path[4], "download") ||
                    !Same(path[5], release.tag_name) || !Same(path[6], asset.name)) continue;
                string hash = asset.digest != null && asset.digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
                    ? asset.digest.Substring(7) : "";
                string fullTag = FutureFullTag(asset.name);
                if (future)
                {
                    if (Same(fullTag, release.tag_name) && Sha256(hash) &&
                        (asset.state == null || Same(asset.state, "uploaded")) &&
                        StableWindows.PackageMatchesPin(release.tag_name, kind, hash, asset.size))
                        return new ReleasePackage(asset.name, hash, url, asset.size, release.tag_name);
                    continue;
                }
                if (!HashFormat.IsMatch(hash))
                    hash = Regex.Match(release.body ?? "", Regex.Escape(asset.name) + @"[^\r\n]{0,180}?\b([0-9a-f]{64})\b",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Groups[1].Value;
                if (HashFormat.IsMatch(hash) && StableWindows.PackageMatchesPin(release.tag_name,kind,hash,asset.size)) return new ReleasePackage(asset.name, hash, url, asset.size);
            }
            return null;
        }

        internal static ReleasePackage FetchFullForFile(string name)
        {
            string tag = FutureFullTag(name);
            if (tag == null) return null;
            var uri = new Uri("https://api.github.com/repos/larpcity/larp/releases/tags/" + Uri.EscapeDataString(tag));
            var request = Request(uri);
            request.Accept = "application/vnd.github+json";
            request.Timeout = 10000;
            request.ReadWriteTimeout = 10000;
            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                {
                    if (response.StatusCode != HttpStatusCode.OK) throw UnverifiedFull();
                    var buffer = new char[MaxJsonChars + 1];
                    int length = reader.ReadBlock(buffer, 0, buffer.Length);
                    if (length > MaxJsonChars) throw UnverifiedFull();
                    var json = new JavaScriptSerializer { MaxJsonLength = MaxJsonChars, RecursionLimit = 40 };
                    var release = json.Deserialize<ReleaseJson>(new string(buffer, 0, length));
                    var package = release != null && Same(release.tag_name, tag) ? FindPackage(release, "FULL", name) : null;
                    if (package == null) throw UnverifiedFull();
                    return package;
                }
            }
            catch (WebException e) { throw UnverifiedFull(e); }
            catch (ArgumentException e) { throw UnverifiedFull(e); }
            catch (InvalidOperationException e) { throw UnverifiedFull(e); }
        }

        private static IOException UnverifiedFull(Exception inner = null)
        {
            return new IOException(EditorField.L("无法核验这个完整包的 GitHub 官方 SHA-256。请联网后在「LarpCity 官方版本」重新检查。",
                "Could not verify the official full-package SHA-256. Recheck the LarpCity catalog once connected."), inner);
        }

        public static string Download(string directory, ReleasePackage package, IProgress<long> progress,
            CancellationToken cancellation)
        {
            Directory.CreateDirectory(directory);
            if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                throw new IOException(UiText.T("下载目录指向其他目录，请检查目录后再试。"));
            string destination = Path.Combine(directory, package.Name);
            if (Verified(destination, package)) return destination;
            string partial = destination + "." + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    try
                    {
                        DownloadPart(partial, package, progress, cancellation);
                        if (!Verified(partial, package))
                        {
                            File.Delete(partial);
                            throw new IOException(UiText.T("下载包的 SHA-256 与官方发布记录不同。"));
                        }
                        if (File.Exists(destination)) File.Replace(partial, destination, null);
                        else File.Move(partial, destination);
                        return destination;
                    }
                    catch (Exception ex)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        if (Verified(destination, package)) return destination;
                        if (attempt == 2 || (!(ex is WebException) && !(ex is IOException))) throw;
                        if (cancellation.WaitHandle.WaitOne(700)) cancellation.ThrowIfCancellationRequested();
                    }
                }
                throw new IOException(UiText.T("无法下载官方发布包。"));
            }
            finally { if (File.Exists(partial)) File.Delete(partial); }
        }

        private static void DownloadPart(string path, ReleasePackage package, IProgress<long> progress,
            CancellationToken cancellation)
        {
            long offset = File.Exists(path) ? new FileInfo(path).Length : 0;
            if (offset == package.Size) return;
            Uri url = package.Url;
            for (int redirect = 0; redirect < 5; redirect++)
            {
                var request = Request(url);
                if (offset > 0) request.AddRange(offset);
                using (cancellation.Register(request.Abort))
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    int status = (int)response.StatusCode;
                    if (status >= 300 && status < 400)
                    {
                        Uri next;
                        if (!Uri.TryCreate(url, response.Headers["Location"], out next) || !AllowedUrl(next))
                            throw new IOException(UiText.T("下载地址跳转到了无法验证的站点。"));
                        url = next;
                        continue;
                    }
                    if (status == 200) offset = 0;
                    else if (status != 206 || !ValidRange(response.Headers["Content-Range"], offset, package.Size))
                        throw new IOException(UiText.T("服务器返回了不匹配的下载范围。"));

                    using (var input = response.GetResponseStream())
                    using (var output = new FileStream(path, offset == 0 ? FileMode.Create : FileMode.Append,
                        FileAccess.Write, FileShare.None))
                    {
                        var buffer = new byte[131072];
                        long done = offset, reported = offset - buffer.Length * 8;
                        int count;
                        while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
                        {
                            cancellation.ThrowIfCancellationRequested();
                            done += count;
                            if (done > package.Size) throw new IOException(UiText.T("下载文件比官方记录更大。"));
                            output.Write(buffer, 0, count);
                            if (done - reported >= buffer.Length * 8)
                            {
                                progress.Report(done);
                                reported = done;
                            }
                        }
                        if (done != package.Size) throw new IOException(UiText.T("文件尚未下载完整。"));
                        progress.Report(done);
                    }
                    return;
                }
            }
            throw new IOException(UiText.T("官方发布文件的跳转次数过多。"));
        }

        private static bool ValidRange(string value, long offset, long size)
        {
            return value != null && value.StartsWith("bytes " + offset.ToString(CultureInfo.InvariantCulture) + "-",
                StringComparison.Ordinal) && value.EndsWith("/" + size.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        }

        private static bool Verified(string path, ReleasePackage package)
        {
            if (!File.Exists(path)) return false;
            try
            {
                return new FileInfo(path).Length == package.Size && Same(RuntimeUpdate.Fingerprint(path), package.Hash);
            }
            catch (IOException) { return false; }
        }

        private static HttpWebRequest Request(Uri uri)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(uri);
            request.UserAgent = "LarpLauncher/ReleaseManager";
            request.AllowAutoRedirect = false;
            request.Timeout = 18000;
            request.ReadWriteTimeout = 25000;
            return request;
        }

        public static DirectoryDownloadResult DownloadDirectoryItem(string directory, DirectoryDownloadItem item,
            IProgress<long> progress, CancellationToken cancellation)
        {
            if (item == null || item.Url == null) throw new IOException(EditorField.L("未选择可下载的文件。", "No downloadable file selected."));
            if (!AllowedDirectoryInitialUrl(item.Url, item.IsSourceArchive))
                throw new IOException(UiText.T("下载地址跳转到了无法验证的站点。"));
            return DownloadItem(directory, item, progress, cancellation);
        }

        internal static DirectoryDownloadResult DownloadModAsset(string directory, GithubModAsset asset,
            IProgress<long> progress, CancellationToken cancellation)
        {
            var link = GithubModSource.ParseLink(asset.Url.AbsoluteUri);
            if (link.FileName != asset.Name || link.Tag != asset.Tag ||
                asset.Size <= 0 || asset.Size > GithubModSource.MaxDownloadBytes)
                throw new IOException(UiText.T("下载地址跳转到了无法验证的站点。"));
            return DownloadItem(directory, new DirectoryDownloadItem(asset.Tag, asset.Name, asset.Name,
                asset.Sha256, asset.Url, asset.Size, false, false, 0), progress, cancellation);
        }

        internal static DirectoryDownloadResult DownloadLauncherAsset(string directory, LauncherRelease release,
            IProgress<long> progress, CancellationToken cancellation)
        {
            if (release.Asset == null) throw new IOException(EditorField.L("发布缺少可校验的 Windows x64 安装包。", "No verifiable Windows x64 launcher ZIP is available."));
            var asset = release.Asset;
            return DownloadItem(directory, new DirectoryDownloadItem(release.Tag, asset.Name, asset.Name,
                asset.Sha256, asset.Url, asset.Size, false, false, 0), progress, cancellation);
        }

        private static DirectoryDownloadResult DownloadItem(string directory, DirectoryDownloadItem item,
            IProgress<long> progress, CancellationToken cancellation)
        {
            Directory.CreateDirectory(directory);
            LocalFiles.RequireRegular(directory);
            string destination = Path.Combine(directory, item.SaveName);
            if (File.Exists(destination)) LocalFiles.RequireRegular(destination);
            if (!item.IsSourceArchive && item.Size > 0 && item.Hash.Length == 64 && File.Exists(destination))
            {
                try
                {
                    if (new FileInfo(destination).Length == item.Size)
                    {
                        string existingHash = RuntimeUpdate.Fingerprint(destination);
                        if (Same(existingHash, item.Hash))
                        {
                            progress.Report(item.Size);
                            return new DirectoryDownloadResult(destination, existingHash, item.Size, true, true);
                        }
                    }
                }
                catch (IOException) { }
            }
            string partial = destination + "." + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    try
                    {
                        long bytes = DownloadDirectoryPart(partial, item, progress, cancellation);
                        if (item.IsSourceArchive) VerifyZipHeader(partial, bytes);
                        string actualHash = RuntimeUpdate.Fingerprint(partial);
                        if (item.Hash.Length == 64 && !Same(actualHash, item.Hash))
                        {
                            File.Delete(partial);
                            throw new IOException(UiText.T("下载包的 SHA-256 与官方发布记录不同。"));
                        }
                        if (File.Exists(destination))
                        {
                            LocalFiles.RequireRegular(destination);
                            File.Replace(partial, destination, null);
                        }
                        else File.Move(partial, destination);
                        return new DirectoryDownloadResult(destination, actualHash, bytes, item.Hash.Length == 64, false);
                    }
                    catch (Exception ex)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        if (attempt == 2 || (!(ex is WebException) && !(ex is IOException))) throw;
                        if (item.IsSourceArchive && File.Exists(partial)) File.Delete(partial);
                        if (cancellation.WaitHandle.WaitOne(700)) cancellation.ThrowIfCancellationRequested();
                    }
                }
                throw new IOException(UiText.T("无法下载官方发布包。"));
            }
            finally { if (File.Exists(partial)) File.Delete(partial); }
        }

        private static long DownloadDirectoryPart(string path, DirectoryDownloadItem item, IProgress<long> progress,
            CancellationToken cancellation)
        {
            bool knownSize = !item.IsSourceArchive && item.Size > 0;
            long limit = knownSize ? item.Size : MaxSourceSize;
            long offset = knownSize && File.Exists(path) ? new FileInfo(path).Length : 0;
            if (knownSize && offset == item.Size) return offset;
            if (knownSize && offset > item.Size) offset = 0;
            Uri url = item.Url;
            for (int redirect = 0; redirect < 6; redirect++)
            {
                var request = Request(url);
                if (knownSize && offset > 0) request.AddRange(offset);
                using (cancellation.Register(request.Abort))
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    int status = (int)response.StatusCode;
                    if (status >= 300 && status < 400)
                    {
                        Uri next;
                        if (!Uri.TryCreate(url, response.Headers["Location"], out next) ||
                            !(item.IsSourceArchive ? AllowedSourceUrl(next) : AllowedUrl(next)))
                            throw new IOException(UiText.T("下载地址跳转到了无法验证的站点。"));
                        url = next;
                        continue;
                    }
                    if (status == 200) offset = 0;
                    else if (!knownSize || status != 206 || !ValidRange(response.Headers["Content-Range"], offset, item.Size))
                        throw new IOException(UiText.T("服务器返回了不匹配的下载范围。"));

                    using (var input = response.GetResponseStream())
                    using (var output = new FileStream(path, offset == 0 ? FileMode.Create : FileMode.Append,
                        FileAccess.Write, FileShare.None))
                    {
                        var buffer = new byte[131072];
                        long done = offset, reported = offset - buffer.Length * 4;
                        int count;
                        while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
                        {
                            cancellation.ThrowIfCancellationRequested();
                            done += count;
                            if (done > limit) throw new IOException(UiText.T("下载文件比官方记录更大。"));
                            output.Write(buffer, 0, count);
                            if (done - reported >= buffer.Length * 4)
                            {
                                progress.Report(done);
                                reported = done;
                            }
                        }
                        if (knownSize && done != item.Size) throw new IOException(UiText.T("文件尚未下载完整。"));
                        if (!knownSize && done < 22) throw new IOException(UiText.T("文件尚未下载完整。"));
                        progress.Report(done);
                        return done;
                    }
                }
            }
            throw new IOException(UiText.T("官方发布文件的跳转次数过多。"));
        }

        private static void VerifyZipHeader(string path, long bytes)
        {
            if (bytes < 22) throw new IOException(UiText.T("文件尚未下载完整。"));
            var header = new byte[2];
            using (var stream = File.OpenRead(path))
            {
                if (stream.Read(header, 0, 2) != 2 || header[0] != 0x50 || header[1] != 0x4B)
                    throw new IOException(EditorField.L("下载的源码归档不是有效的 ZIP 文件。", "The downloaded source archive is not a valid ZIP file."));
            }
        }

        private static bool AllowedDirectoryInitialUrl(Uri uri, bool isSource)
        {
            if (uri == null || !uri.IsAbsoluteUri || uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort ||
                uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 || !Same(uri.Host, "github.com"))
                return false;
            string prefix = isSource ? "/larpcity/larp/archive/refs/tags/" : "/larpcity/larp/releases/download/";
            return uri.AbsolutePath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        private static bool AllowedSourceUrl(Uri uri)
        {
            if (uri == null || !uri.IsAbsoluteUri || uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort || uri.UserInfo.Length != 0)
                return false;
            if (Same(uri.Host, "github.com") && uri.AbsolutePath.StartsWith("/larpcity/larp/", StringComparison.OrdinalIgnoreCase))
                return true;
            return Same(uri.Host, "codeload.github.com") && uri.AbsolutePath.StartsWith("/larpcity/larp/", StringComparison.OrdinalIgnoreCase);
        }

        private static bool AllowedUrl(Uri uri)
        {
            return uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
                (Same(uri.Host, "github.com") || Same(uri.Host, "release-assets.githubusercontent.com") ||
                 Same(uri.Host, "objects.githubusercontent.com"));
        }

        private static bool Same(string first, string second)
        {
            return String.Equals(first, second, StringComparison.OrdinalIgnoreCase);
        }

        public sealed class ReleaseJson
        {
            public string tag_name { get; set; }
            public string published_at { get; set; }
            public string body { get; set; }
            public bool draft { get; set; }
            public bool prerelease { get; set; }
            public AssetJson[] assets { get; set; }
        }

        public sealed class AssetJson
        {
            public string name { get; set; }
            public string digest { get; set; }
            public string state { get; set; }
            public long size { get; set; }
            public string browser_download_url { get; set; }
        }
    }
}
