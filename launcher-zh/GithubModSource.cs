using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace LarpLauncher
{
    internal sealed class GithubModAsset
    {
        internal readonly string Name, Sha256, Tag;
        internal readonly Uri Url;
        internal readonly long Size;

        internal GithubModAsset(string name, string sha256, string tag, Uri url, long size)
        {
            Name = name;
            Sha256 = sha256;
            Tag = tag;
            Url = url;
            Size = size;
        }

        public override string ToString() { return Name + "   ·   " + LocalFiles.Size(Size); }
    }

    internal sealed class GithubModRelease
    {
        internal readonly string Repository, Tag;
        internal readonly bool Prerelease;
        internal readonly GithubModAsset[] Assets;

        internal GithubModRelease(string repository, string tag, bool prerelease, GithubModAsset[] assets)
        {
            Repository = repository;
            Tag = tag;
            Prerelease = prerelease;
            Assets = assets;
        }
    }

    internal sealed class GithubModSource
    {
        internal const long MaxDownloadBytes = 256L * 1024 * 1024;
        private const int MaxMetadata = 2 * 1024 * 1024;
        private static readonly Regex OwnerName = new Regex(@"\A[A-Za-z0-9-]{1,39}\z");
        private static readonly Regex RepositoryName = new Regex(@"\A[A-Za-z0-9_.-]{1,100}\z");
        private static readonly Regex Digest = new Regex(@"\Asha256:([A-Fa-f0-9]{64})\z", RegexOptions.IgnoreCase);
        internal readonly string Repository, Tag, FileName;

        private GithubModSource(string repository, string tag, string fileName)
        {
            Repository = repository;
            Tag = tag;
            FileName = fileName;
        }

        internal static GithubModSource ParseLink(string input)
        {
            string link = (input ?? "").Trim();
            if (link.StartsWith("github.com/", StringComparison.OrdinalIgnoreCase)) link = "https://" + link;
            Uri url;
            if (link.Length > 2048 || link.IndexOf('\\') >= 0 || !Uri.TryCreate(link, UriKind.Absolute, out url) ||
                url.Scheme != Uri.UriSchemeHttps || !Same(url.Host, "github.com") || !url.IsDefaultPort || url.UserInfo.Length != 0)
                throw InvalidLink();
            string[] parts = url.AbsolutePath.Trim('/').Split('/').Select(Uri.UnescapeDataString).ToArray();
            if (parts.Length < 2 || parts[1] == "." || parts[1] == ".." ||
                !OwnerName.IsMatch(parts[0]) || !RepositoryName.IsMatch(parts[1])) throw InvalidLink();
            string repo = parts[0] + "/" + parts[1];
            if (parts.Length == 2) return new GithubModSource(repo, null, null);
            if (!Same(parts[2], "releases")) throw InvalidLink();
            if (parts.Length == 3 || (parts.Length == 4 && Same(parts[3], "latest")))
                return new GithubModSource(repo, null, null);
            if (parts.Length == 6 && Same(parts[3], "latest") && Same(parts[4], "download") && IsAssetName(parts[5]))
                return new GithubModSource(repo, null, parts[5]);
            if (parts.Length >= 5 && Same(parts[3], "tag"))
                return new GithubModSource(repo, TagName(String.Join("/", parts.Skip(4))), null);
            if (parts.Length >= 6 && Same(parts[3], "download") && IsAssetName(parts.Last()))
                return new GithubModSource(repo, TagName(String.Join("/", parts.Skip(4).Take(parts.Length - 5))), parts.Last());
            throw InvalidLink();
        }

        internal static bool IsAssetName(string name)
        {
            return !String.IsNullOrEmpty(name) && name.Length <= 150 && name.IndexOf('/') < 0 &&
                RuntimeUpdate.ArchivePath(name) == name &&
                (GameFiles.ModExtension(name) || Same(Path.GetExtension(name), ".zip"));
        }

        private static string TagName(string tag)
        {
            if (String.IsNullOrEmpty(tag) || tag.Length > 200 || tag.Any(Char.IsControl) || tag.IndexOf('\\') >= 0 ||
                tag.Split('/').Any(part => part.Length == 0 || part == "." || part == "..")) throw InvalidLink();
            return tag;
        }

        private static IOException InvalidLink()
        {
            return new IOException(EditorField.L("请粘贴 GitHub 仓库、Releases、指定发布或插件附件链接。",
                "Paste a GitHub repository, Releases page, release tag, or plugin attachment link."));
        }

        internal GithubModRelease Resolve(CancellationToken cancellation)
        {
            return Resolve(url => ReadMetadata(url, cancellation));
        }

        internal GithubModRelease Resolve(Func<Uri, string> read)
        {
            var parser = new JavaScriptSerializer { MaxJsonLength = MaxMetadata, RecursionLimit = 32 };
            string endpoint = "https://api.github.com/repos/" + Repository + "/releases";
            string release = read(new Uri(endpoint + (Tag == null ? "/latest" : "/tags/" + Uri.EscapeDataString(Tag))));
            if (release == null && Tag == null && FileName == null)
            {
                string list = read(new Uri(endpoint + "?per_page=10"));
                foreach (var row in list == null ? new ReleaseCatalog.ReleaseJson[0] :
                    parser.Deserialize<ReleaseCatalog.ReleaseJson[]>(list) ?? new ReleaseCatalog.ReleaseJson[0])
                {
                    var result = ReadRelease(row);
                    if (result != null && result.Assets.Length > 0) return result;
                }
            }
            else if (release != null)
            {
                var result = ReadRelease(parser.Deserialize<ReleaseCatalog.ReleaseJson>(release));
                if (result != null && result.Assets.Length > 0) return result;
            }
            throw new IOException(EditorField.L("该发布没有找到可用的 ZIP、DLL 或 ASI 附件。可以粘贴另一个发布的链接。",
                "No eligible ZIP, DLL or ASI attachments were found for this release. Try a different release link."));
        }

        private GithubModRelease ReadRelease(ReleaseCatalog.ReleaseJson release)
        {
            if (release == null || release.draft || String.IsNullOrEmpty(release.tag_name)) return null;
            string tag = TagName(release.tag_name);
            if (Tag != null && !String.Equals(tag, Tag, StringComparison.Ordinal)) return null;
            var choices = new List<GithubModAsset>();
            foreach (var entry in release.assets ?? new ReleaseCatalog.AssetJson[0])
            {
                Uri uri;
                if (entry == null || !IsAssetName(entry.name) || entry.size <= 0 || entry.size > MaxDownloadBytes ||
                    (FileName != null && !String.Equals(entry.name, FileName, StringComparison.Ordinal)) ||
                    !Uri.TryCreate(entry.browser_download_url, UriKind.Absolute, out uri) || uri.Query.Length != 0 ||
                    uri.Fragment.Length != 0) continue;
                GithubModSource source;
                try { source = ParseLink(uri.AbsoluteUri); }
                catch (IOException) { continue; }
                if (!Same(source.Repository, Repository) || source.Tag != tag || source.FileName != entry.name) continue;
                Match digest = Digest.Match(entry.digest ?? "");
                if (!String.IsNullOrEmpty(entry.digest) && !digest.Success) continue;
                choices.Add(new GithubModAsset(entry.name, digest.Groups[1].Value, tag, uri, entry.size));
            }
            return new GithubModRelease(Repository, tag, release.prerelease,
                choices.GroupBy(asset => asset.Name, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() == 1)
                    .Select(group => group.Single()).OrderBy(asset => asset.Name, StringComparer.OrdinalIgnoreCase).ToArray());
        }

        private static string ReadMetadata(Uri url, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "LarpLauncher/PluginMarket";
            request.Accept = "application/vnd.github+json";
            request.AllowAutoRedirect = false;
            request.Timeout = 15000;
            request.ReadWriteTimeout = 15000;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (cancellation.Register(request.Abort))
            {
                try
                {
                    using (var response = (HttpWebResponse)request.GetResponse())
                    {
                        if (response.StatusCode != HttpStatusCode.OK)
                            throw new IOException(EditorField.L("GitHub 返回了意外响应。请使用仓库的当前链接。",
                                "GitHub returned an unexpected response. Use the repository's current URL."));
                        using (var input = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                        {
                            var text = new StringBuilder();
                            var buffer = new char[8192];
                            int count;
                            while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                cancellation.ThrowIfCancellationRequested();
                                if (text.Length + count > MaxMetadata)
                                    throw new IOException(EditorField.L("GitHub 发布信息过大。", "The GitHub release metadata is too large."));
                                text.Append(buffer, 0, count);
                            }
                            return text.ToString();
                        }
                    }
                }
                catch (WebException error)
                {
                    using (var response = error.Response as HttpWebResponse)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        if (response != null && response.StatusCode == HttpStatusCode.NotFound) return null;
                        string message = response == null ? error.Status.ToString() : "HTTP " + (int)response.StatusCode;
                        throw new IOException(EditorField.L("无法读取 GitHub 的公开发布。", "Could not read the public GitHub release.") + " " + message, error);
                    }
                }
            }
        }

        private static bool Same(string a, string b) { return String.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    }
}