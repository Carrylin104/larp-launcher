using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Controls;

namespace LarpLauncher
{
    internal static class LauncherReleaseCheck
    {
        internal const string Project = "https://github.com/Carrylin104/larp-launcher/releases";

        internal static string LatestStable()
        {
            var request = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/Carrylin104/larp-launcher/releases/latest");
            request.Timeout = 10000;
            request.ReadWriteTimeout = 10000;
            request.UserAgent = "Carrylin104-LarpLauncher";
            request.Accept = "application/vnd.github+json";
            request.AllowAutoRedirect = false;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var result = (HttpWebResponse)request.GetResponse())
            using (var input = result.GetResponseStream())
            using (var reader = new StreamReader(input, Encoding.UTF8))
            {
                if (result.StatusCode != HttpStatusCode.OK) throw new IOException(EditorField.L("发布服务器没有返回版本。", "The release server did not return a version."));
                char[] buffer = new char[262145];
                int count = reader.ReadBlock(buffer, 0, buffer.Length);
                if (count == buffer.Length) throw new IOException(EditorField.L("版本响应过大。", "The release response was too large."));
                return Parse(new string(buffer, 0, count));
            }
        }

        internal static string Parse(string data)
        {
            var item = new JavaScriptSerializer().Deserialize<ReleaseCatalog.ReleaseJson>(data);
            if (item == null || item.draft || item.prerelease || Number(item.tag_name) == null)
                throw new IOException(EditorField.L("启动器发布版本格式无效。", "The launcher release version is invalid."));
            return item.tag_name;
        }

        internal static Version Number(string tag)
        {
            if (!Regex.IsMatch(tag ?? "", @"\Av[0-9]{1,8}(?:\.[0-9]{1,8}){1,2}\z")) return null;
            var value = new Version(tag.Substring(1));
            return value.Build < 0 ? new Version(value.Major, value.Minor, 0) : value;
        }
    }

    internal sealed partial class LauncherWindow
    {
        private bool checkingLauncherRelease;

        private void ShowBrowserPage(string url)
        {
            using (var process = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })) { }
        }

        private async void CheckLauncherRelease()
        {
            if (checkingLauncherRelease) return;
            checkingLauncherRelease = true;
            Say(EditorField.L("正在检查启动器版本…", "Checking the launcher version…"), false);
            try
            {
                string tag = await Task.Run((Func<string>)LauncherReleaseCheck.LatestStable);
                var build = (AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(
                    Assembly.GetExecutingAssembly(), typeof(AssemblyInformationalVersionAttribute));
                string local = "v" + build.InformationalVersion;
                var installedVersion = LauncherReleaseCheck.Number(local.Split('-', '+')[0]);
                var latestVersion = LauncherReleaseCheck.Number(tag);
                if (latestVersion > installedVersion || (latestVersion == installedVersion && local.Contains("-")))
                {
                    Say(EditorField.L("发现启动器新版 ", "New launcher version: ") + tag, false);
                    if (ConfirmAction(EditorField.L("打开启动器发布页？", "Open the launcher release page?") + " " + tag))
                        ShowBrowserPage(LauncherReleaseCheck.Project + "/tag/" + Uri.EscapeDataString(tag));
                }
                else Say(EditorField.L("本机 ", "Installed ") + local + "  ·  " +
                    EditorField.L("GitHub 最新正式版 ", "Latest stable release on GitHub ") + tag, false);
            }
            catch (WebException error)
            {
                var response = error.Response as HttpWebResponse;
                Say(EditorField.L("暂时无法查询启动器发布。", "The launcher release could not be checked.") + " " +
                    (response == null ? error.Status.ToString() : "HTTP " + (int)response.StatusCode), true);
                if (response != null) response.Dispose();
            }
            catch (Exception error) { Say(error.Message, true); }
            finally { checkingLauncherRelease = false; }
        }
    }
}
