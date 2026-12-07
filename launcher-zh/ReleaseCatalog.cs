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

        public ReleasePackage(string name, string hash, Uri url, long size)
        {
            Name = name;
            Hash = hash;
            Url = url;
            Size = size;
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

        public ReleasePackage PackageFor(string installed)
        {
            Version current;
            if (Update != null && Version.TryParse((installed ?? "").TrimStart('v'), out current) &&
                current.Major == Number.Major && current.Minor == Number.Minor && Number.Build == current.Build + 1)
                return Update;
            return Full;
        }

        public override string ToString() { return Tag; }
    }

    internal static class ReleaseCatalog
    {
        private const long MaxPackageSize = 1024L * 1024 * 1024;
        private const int MaxJsonChars = 4 * 1024 * 1024;
        private static readonly Uri Endpoint = new Uri("https://api.github.com/repos/larpcity/larp/releases?per_page=50");
        private static readonly Regex StableTag = new Regex(@"^v\d+\.\d+\.\d+$", RegexOptions.CultureInvariant);
        private static readonly Regex HashFormat = new Regex(@"^[0-9a-f]{64}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static OfficialRelease[] Fetch(CancellationToken cancellation)
        {
            var request = Request(Endpoint);
            request.Accept = "application/vnd.github+json";
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (cancellation.Register(request.Abort))
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
            {
                var text = new StringBuilder();
                var buffer = new char[8192];
                int read;
                while ((read = reader.Read(buffer, 0, buffer.Length)) != 0)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (text.Length + read > MaxJsonChars) throw new IOException("官方版本列表大小异常。");
                    text.Append(buffer, 0, read);
                }
                return Parse(text.ToString());
            }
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
                if (full == null) continue;
                var update = FindPackage(release, "UPDATE");
                accepted.Add(new OfficialRelease(release.tag_name, number, full, update));
            }
            if (accepted.Count == 0) throw new IOException("官方列表中暂时没有可验证的 Windows NVIDIA 发布包。");
            return accepted.OrderByDescending(release => release.Number).GroupBy(release => release.Tag)
                .Select(group => group.First()).ToArray();
        }

        private static ReleasePackage FindPackage(ReleaseJson release, string kind)
        {
            var expected = new Regex("^larp-" + Regex.Escape(release.tag_name) + @"-windows(?:-nvidia)?-" +
                kind + @"\.zip$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            foreach (var asset in release.assets ?? new AssetJson[0])
            {
                Uri url;
                if (asset == null || !expected.IsMatch(asset.name ?? "") || asset.size < 1 || asset.size > MaxPackageSize ||
                    !Uri.TryCreate(asset.browser_download_url, UriKind.Absolute, out url) || !AllowedUrl(url) ||
                    !String.Equals(url.Host, "github.com", StringComparison.OrdinalIgnoreCase)) continue;
                var path = url.AbsolutePath.Split('/');
                if (path.Length != 7 || (!Same(path[1], "larpcity") && !Same(path[1], "gamingwithhomie")) ||
                    !Same(path[2], "larp") || !Same(path[3], "releases") || !Same(path[4], "download") ||
                    !Same(path[5], release.tag_name) || !Same(path[6], asset.name)) continue;
                string hash = asset.digest != null && asset.digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
                    ? asset.digest.Substring(7) : "";
                if (!HashFormat.IsMatch(hash))
                    hash = Regex.Match(release.body ?? "", Regex.Escape(asset.name) + @"[^\r\n]{0,180}?\b([0-9a-f]{64})\b",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Groups[1].Value;
                if (HashFormat.IsMatch(hash)) return new ReleasePackage(asset.name, hash, url, asset.size);
            }
            return null;
        }

        public static string Download(string directory, ReleasePackage package, IProgress<long> progress,
            CancellationToken cancellation)
        {
            Directory.CreateDirectory(directory);
            if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("下载目录指向其他目录，请检查目录后再试。");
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
                            throw new IOException("下载包的 SHA-256 与官方发布记录不同。");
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
                throw new IOException("无法下载官方发布包。");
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
                            throw new IOException("下载地址跳转到了无法验证的站点。");
                        url = next;
                        continue;
                    }
                    if (status == 200) offset = 0;
                    else if (status != 206 || !ValidRange(response.Headers["Content-Range"], offset, package.Size))
                        throw new IOException("服务器返回了不匹配的下载范围。");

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
                            if (done > package.Size) throw new IOException("下载文件比官方记录更大。");
                            output.Write(buffer, 0, count);
                            if (done - reported >= buffer.Length * 8)
                            {
                                progress.Report(done);
                                reported = done;
                            }
                        }
                        if (done != package.Size) throw new IOException("文件尚未下载完整。");
                        progress.Report(done);
                    }
                    return;
                }
            }
            throw new IOException("官方发布文件的跳转次数过多。");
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
            public string body { get; set; }
            public bool draft { get; set; }
            public bool prerelease { get; set; }
            public AssetJson[] assets { get; set; }
        }

        public sealed class AssetJson
        {
            public string name { get; set; }
            public string digest { get; set; }
            public long size { get; set; }
            public string browser_download_url { get; set; }
        }
    }
}
