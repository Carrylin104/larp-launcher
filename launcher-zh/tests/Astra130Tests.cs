using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.IO.Compression;
using System.Threading;
namespace LarpLauncher {
internal static class Astra130Tests{
 static int count;
 static void Check(bool ok,string title){if(!ok)throw new Exception("FAIL: "+title);Console.WriteLine("PASS "+(++count)+" "+title);}
 static void Reject(Action act,string title){try{act();}catch(IOException){Check(true,title);return;}throw new Exception("FAIL: accepted "+title);}
 static void Entry(ZipArchive z,string n,string path){Directory.CreateDirectory(Path.GetDirectoryName(path)); using(var i=z.GetEntry("Larp/"+n).Open())using(var o=File.Create(path))i.CopyTo(o);}
 static void CopyPair(string zip,string dest){using(var input=File.OpenRead(zip))using(var z=new ZipArchive(input,ZipArchiveMode.Read)){Entry(z,"bin/larp.exe",Path.Combine(dest,"bin","larp.exe"));Entry(z,"bin/launch.ps1",Path.Combine(dest,"bin","launch.ps1"));}}
 static ControlBinding B(string key){return ControlBinding.All.Single(x=>x.Key==key);}
 static void Write(string p,string s){Directory.CreateDirectory(Path.GetDirectoryName(p));File.WriteAllText(p,s);}
 static void CheckLauncherUpdate(string workspace)
 {
     string root = Path.Combine(workspace, "launcher-update-fixture");
     string name = "Trial Launcher.exe";
     string target = Path.Combine(root, name);
     string addon = Path.Combine(root, "Larp.Home.v021.Stock.ps1");
     string newAddon = Path.Combine(root, "Larp.Home.v130.Stock.ps1");
     string options = Path.Combine(root, "options.ini");
     Write(target, "old executable fixture");
     Write(addon, "previous adapter");
     Write(options, "graphics settings sentinel");
     string tag = LauncherWindow.LauncherVersion;
     string version = tag.Substring(1);
     string assetName = "Larp-" + version + "-win-x64.zip";
     string storage = Path.Combine(root, ".larp-launcher", "launcher-updates");
     Directory.CreateDirectory(storage);
     string archive = Path.Combine(storage, assetName);
     string source = typeof(Astra130Tests).Assembly.Location;
     using (var output = File.Create(archive))
     using (var zip = new ZipArchive(output, ZipArchiveMode.Create))
     {
         using (var executable = File.OpenRead(source))
         using (var entry = zip.CreateEntry("Larp-Launcher-" + version + ".exe").Open()) executable.CopyTo(entry);
         using (var writer = new StreamWriter(zip.CreateEntry(Path.GetFileName(addon)).Open())) writer.Write("new adapter");
         using (var writer = new StreamWriter(zip.CreateEntry(Path.GetFileName(newAddon)).Open())) writer.Write("new optional adapter");
         using (var writer = new StreamWriter(zip.CreateEntry("README.txt").Open())) writer.Write("release notes");
     }
     string oldHash = RuntimeUpdate.Fingerprint(target);
     string newHash = RuntimeUpdate.Fingerprint(source);
     var release = LauncherReleaseCheck.ParseRelease(new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new
     {
         tag_name = tag,
         assets = new[] { new { name = assetName, size = new FileInfo(archive).Length, digest = "sha256:" + RuntimeUpdate.Fingerprint(archive),
             browser_download_url = LauncherReleaseCheck.Project + "/download/" + tag + "/" + assetName } }
     }));
     Check(release.Asset != null && release.Asset.Name == assetName, "GitHub update selects the matching checksummed Windows x64 package");
     string token = LauncherUpdater.Prepare(root, target, "previous fixture", release, new Progress<long>(), System.Threading.CancellationToken.None);
     byte[] originalZip = File.ReadAllBytes(archive);
     File.AppendAllText(archive, "invalid checksum");
     Reject(() => LauncherUpdater.Install(root, name, token), "modified download rejected at install time");
     File.WriteAllBytes(archive, originalZip);
     Check(RuntimeUpdate.Fingerprint(target) == oldHash && !LauncherUpdater.HasBackup(root), "corrupt download leaves launcher untouched");
     using (var runningImage = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read))
         Reject(() => LauncherUpdater.Install(root, name, token), "locked launcher causes a recoverable switch failure");
     Check(RuntimeUpdate.Fingerprint(target) == oldHash && File.ReadAllText(addon) == "previous adapter" && !File.Exists(newAddon),
         "a failed switch restores the files replaced before the executable");
     LauncherUpdater.Install(root, name, token);
     Check(RuntimeUpdate.Fingerprint(target) == newHash && LauncherUpdater.HasBackup(root) &&
         File.ReadAllText(addon) == "new adapter" && File.Exists(newAddon) && !File.Exists(Path.Combine(root, "README.txt")),
         "installation preserves the launcher filename, backs up the previous launcher and extracts only managed files");
     string originalBackup = Path.Combine(root, ".larp-launcher-previous", name);
     File.AppendAllText(originalBackup, "modified backup");
     Reject(() => LauncherUpdater.Restore(root, name), "modified launcher backup refused");
     File.WriteAllText(originalBackup, "old executable fixture");
     LauncherUpdater.Restore(root, name);
     Check(RuntimeUpdate.Fingerprint(target) == oldHash && File.ReadAllText(addon) == "previous adapter" && !File.Exists(newAddon),
         "rollback restores the previous launcher, previous adapters, and absent files");
     LauncherUpdater.Restore(root, name);
     Check(RuntimeUpdate.Fingerprint(target) == newHash && File.ReadAllText(options) == "graphics settings sentinel",
         "the backup can switch forward again without changing user configuration");
 }
 static void CheckLauncherLayout(string root)
 {
     var app = new System.Windows.Application();
     using(var theme=typeof(Astra130Tests).Assembly.GetManifestResourceStream("Theme.xaml"))
         app.Resources.MergedDictionaries.Add((System.Windows.ResourceDictionary)System.Windows.Markup.XamlReader.Load(theme));
     var window = new LauncherWindow(root, suppressQuickInstall: true);
     const System.Reflection.BindingFlags instancePrivate =
         System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
     try
     {
         var autoField = typeof(LauncherWindow).GetField("automaticFrameProtection", instancePrivate);
         var tabSelector = typeof(LauncherWindow).GetMethod("SelectTab", instancePrivate);
         Func<string, object> field = name => typeof(LauncherWindow).GetField(name, instancePrivate).GetValue(window);
         var monitor = (System.Windows.Controls.Border)field("monitorPanel");
         var status = (System.Windows.Controls.Button)field("fusionStatus");
         var toggle = typeof(LauncherWindow).GetMethod("ToggleMonitor", instancePrivate);
         var layoutMonitor = typeof(LauncherWindow).GetMethod("LayoutMonitor", instancePrivate);
         var monitorColumn = (System.Windows.Controls.ColumnDefinition)field("monitorColumn");
         Check(monitor.Visibility == System.Windows.Visibility.Collapsed && status.Content != null, "fusion starts with a persistent status and a closed activity panel");
         toggle.Invoke(window, null);
         layoutMonitor.Invoke(window, new object[] { 1150d });
         Check(monitor.Visibility == System.Windows.Visibility.Visible && monitorColumn.Width.Value > 0, "activity panel docks on a wide layout");
         layoutMonitor.Invoke(window, new object[] { 1000d });
         Check(monitorColumn.Width.Value == 0 && monitor.Width == 320, "activity panel leaves the mid-width editor at full width");
         layoutMonitor.Invoke(window, new object[] { 560d });
         Check(monitorColumn.Width.Value == 0 && monitor.Visibility == System.Windows.Visibility.Visible, "activity panel overlays without narrowing the page on a small layout");
         typeof(LauncherWindow).GetMethod("OpenFusionStatus", instancePrivate).Invoke(window, null);
         Check(field("setupGuide") != null && ((System.Windows.Controls.Border)field("setupGuide")).Visibility == System.Windows.Visibility.Visible,
             "persistent status opens the launch setup guide");
         Check(autoField.GetValue(window) == null, "home has no automatic VRAM control");
         tabSelector.Invoke(window, new object[] { 0 });
         var autoProtection = (System.Windows.Controls.CheckBox)autoField.GetValue(window);
         Check(autoProtection != null && autoProtection.IsChecked == false, "graphics settings have an opt-in automatic VRAM checkbox");
         autoProtection.IsChecked = true;
         autoProtection.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
         Check(new GameFiles(root).ReadFrameProtection().Automatic, "graphics checkbox saves automatic protection immediately");
         autoProtection.IsChecked = false;
         autoProtection.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
         tabSelector.Invoke(window, new object[] { 6 });
         var game = new GameFiles(root);
         var telemetryAt = DateTime.UtcNow;
         game.SetAutomaticFrameProtection(true, telemetryAt.AddSeconds(-50).Ticks);
         var busyField = typeof(LauncherWindow).GetField("busy", instancePrivate);
         var gameFolder = typeof(LauncherWindow).GetField("gameDirectory", instancePrivate);
         string previousFolder = (string)gameFolder.GetValue(window);
         busyField.SetValue(window, true);
         gameFolder.SetValue(window, root);
         typeof(LauncherWindow).GetField("launchedAt", instancePrivate).SetValue(window, new DateTimeOffset(telemetryAt.AddMinutes(-1)));
         var capture = typeof(LauncherWindow).GetMethod("UpdateLiveTelemetry", instancePrivate);
         capture.Invoke(window, new object[] { FrameWindowLog(telemetryAt.AddSeconds(-45), 9800, 65, 268) });
         var stage = (System.Windows.Controls.TextBlock)field("monitorStage");
         Check(!stage.Text.Contains("268") && stage.Text.Contains("00:00"), "old pipeline counts are hidden while elapsed time remains visible");
         capture.Invoke(window, new object[] { FrameWindowLog(telemetryAt.AddSeconds(-18), 9800, 65, 268) });
         Check(status.Content.ToString().Contains("268") && ((System.Windows.Controls.TextBlock)field("monitorFps")).Text == "—",
             "pipeline status uses the real pending count and suppresses FPS during compilation");
         Check(stage.Text.Contains("268") && stage.Text.Contains("00:00"), "activity shows a fresh pipeline count and elapsed time together");
         string pressureLog = FrameWindowLog(telemetryAt.AddSeconds(-16), 10700, 65) +
             FrameWindowLog(telemetryAt.AddSeconds(-11), 11200, 60) + FrameWindowLog(telemetryAt.AddSeconds(-6), 10800, 35);
         typeof(LauncherWindow).GetMethod("ObserveFrameProtection", instancePrivate).Invoke(window, new object[] { pressureLog });
         Check(game.ReadFrameProtection().Next != null && game.ReadFrameProtection().Next.Budget == 10496,
             "launcher schedules the budget automatically while the graphics tab is closed");
         capture.Invoke(window, new object[] { pressureLog });
         Check(((System.Windows.Controls.TextBlock)field("monitorFps")).Text.EndsWith(" FPS") &&
             ((System.Windows.Controls.TextBlock)field("monitorP99")).Text.EndsWith(" ms") &&
             ((System.Windows.Controls.TextBlock)field("monitorProtection")).Text.Contains(10496.ToString("N0")),
             "activity panel shows gameplay samples and the queued VRAM protection across tabs");
         toggle.Invoke(window, null);
         game.SetAutomaticFrameProtection(false, telemetryAt.Ticks);
         busyField.SetValue(window, false);
         gameFolder.SetValue(window, previousFolder);

         var home = (System.Windows.Controls.Button)typeof(LauncherWindow).GetField("homeRestoreUpdate",instancePrivate).GetValue(window);
         Check(home.IsEnabled && home.Visibility==System.Windows.Visibility.Visible && home.Content.ToString().Contains("v1.2.4"),
             "Home displays an enabled shortcut with the exact previous runtime");
         var gameLaunch = (System.Windows.Controls.Button)typeof(LauncherWindow).GetField("launch",instancePrivate).GetValue(window);
         var rail = (System.Windows.Controls.StackPanel)typeof(LauncherWindow).GetField("sidebarLaunchHost",instancePrivate).GetValue(window);
         Check(gameLaunch.Parent!=rail && !rail.Children.Contains(gameLaunch),"one launch action is placed inside the home banner");
         var presetButtons = (System.Windows.Controls.Button[])typeof(LauncherWindow).GetField("homeCards",instancePrivate).GetValue(window);
         var seriesS = (System.Windows.Controls.Button)typeof(LauncherWindow).GetField("segSeriesS",instancePrivate).GetValue(window);
         var shown = System.Windows.Visibility.Visible;
         Check(presetButtons[0].Visibility==shown&&presetButtons[2].Visibility!=shown&&presetButtons[4].Visibility==shown,
             "home initially shows Series X and Ultimate presets");
         seriesS.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
         Check(presetButtons[0].Visibility!=shown&&presetButtons[2].Visibility==shown&&presetButtons[4].Visibility==shown,
             "Series S switch reveals its presets while keeping Ultimate accessible");
         var content = (System.Windows.Controls.Grid)typeof(LauncherWindow).GetField("content",instancePrivate).GetValue(window);
         Func<System.Windows.Controls.Expander[]> disclosures = () =>
             ((System.Windows.Controls.StackPanel)((System.Windows.Controls.ScrollViewer)content.Children[0]).Content)
             .Children.OfType<System.Windows.Controls.Border>().Select(card=>card.Child).OfType<System.Windows.Controls.Expander>().ToArray();
         var homeSections = disclosures();
         Check(homeSections.Length==3&&homeSections.All(section=>!section.IsExpanded),"launch settings, custom presets and hardware start collapsed");
         homeSections[0].IsExpanded = true;
         typeof(LauncherWindow).GetField("checkedReleases",instancePrivate).SetValue(window,true);
         int versions = (int)typeof(LauncherWindow).GetField("VersionsTab",
             System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).GetRawConstantValue();
         typeof(LauncherWindow).GetMethod("SelectTab",instancePrivate).Invoke(window,new object[] { versions });
         var badge = (System.Windows.Controls.Button)field("launcherReleaseBadge");
         var releaseDetails = (System.Windows.Controls.TextBlock)field("launcherReleaseDetails");
         var installRelease = (System.Windows.Controls.Button)field("launcherReleaseInstall");
         var applyRelease = typeof(LauncherWindow).GetMethod("ApplyLauncherRelease", instancePrivate);
         var claimNotice = typeof(LauncherWindow).GetMethod("ClaimLauncherNotice", instancePrivate);
         var saveReleasePreference = typeof(LauncherWindow).GetMethod("SaveLauncherReleasePreference", instancePrivate);
         var latestRelease = typeof(LauncherWindow).GetField("latestLauncherRelease", instancePrivate);
         Action<string> applyReleaseWithAsset = tag =>
         {
             string archiveName = "larp-launcher-zh-" + tag + "-win-x64.zip";
             var url = new Uri(LauncherReleaseCheck.Project + "/download/" + tag + "/" + archiveName);
             latestRelease.SetValue(window, new LauncherRelease(tag, new LauncherReleaseAsset(archiveName, new string('a', 64), url, 1)));
             applyRelease.Invoke(window, new object[] { tag, false });
         };
         Check(LauncherReleaseCheck.Parse("{\"tag_name\":\"v0.25.0\",\"draft\":false,\"prerelease\":false}") == "v0.25.0",
             "GitHub stable launcher release payload parsed");
         Reject(() => LauncherReleaseCheck.Parse("{\"tag_name\":\"v0.29.0\",\"draft\":true}"), "draft launcher release rejected");
         Reject(() => LauncherReleaseCheck.Parse("{\"tag_name\":\"v0.29.0\",\"prerelease\":true}"), "preview launcher release rejected");
         applyReleaseWithAsset("v0.27.0");
         Check(badge.Visibility == System.Windows.Visibility.Collapsed && installRelease.Visibility == System.Windows.Visibility.Collapsed &&
             releaseDetails.Text.Contains("v0.27.0") && releaseDetails.Text.Contains(LauncherWindow.LauncherVersion),
             "older GitHub release is displayed without a notice or install action");
         applyReleaseWithAsset(LauncherWindow.LauncherVersion);
         Check(badge.Visibility == System.Windows.Visibility.Collapsed && installRelease.Visibility == System.Windows.Visibility.Collapsed &&
             !(bool)claimNotice.Invoke(window, new object[] { LauncherWindow.LauncherVersion }),
             "the installed version cannot notify or offer reinstallation");
         var launcherVersion = new Version(LauncherWindow.LauncherVersion.Substring(1));
         string futureLauncher = "v" + new Version(launcherVersion.Major, launcherVersion.Minor, launcherVersion.Build + 1);
         string anotherRelease = "v" + new Version(launcherVersion.Major, launcherVersion.Minor, launcherVersion.Build + 2);
         applyReleaseWithAsset(futureLauncher);
         Check(badge.Visibility == System.Windows.Visibility.Visible && badge.Content.ToString().Contains(futureLauncher) &&
             installRelease.Visibility == System.Windows.Visibility.Visible,
             "a newer stable release shows the notice and in-app install action");
         Check((bool)claimNotice.Invoke(window, new object[] { futureLauncher }), "first release notice is recorded");
         typeof(LauncherWindow).GetField("launcherNotifiedTag", instancePrivate).SetValue(window, null);
         Check(!(bool)claimNotice.Invoke(window, new object[] { futureLauncher }), "recorded release does not notify twice across app sessions");
         saveReleasePreference.Invoke(window, new object[] { "launcher_release_notifications", "0" });
         Check(!(bool)claimNotice.Invoke(window, new object[] { anotherRelease }), "automatic release notice respects the opt-out");
         typeof(LauncherWindow).GetMethod("MarkLauncherReleaseRead", instancePrivate).Invoke(window, null);
         applyReleaseWithAsset(futureLauncher);
         Check(badge.Visibility == System.Windows.Visibility.Collapsed && releaseDetails.Text.Contains(futureLauncher) &&
             installRelease.Visibility == System.Windows.Visibility.Visible &&
             new GameFiles(root).DesktopPreferences().GetEntry("launcher_read_release") == futureLauncher,
             "reading an update clears the badge and preserves the install action");
         Check(LauncherReleaseCheck.ReleasePage("v0.26.0") == LauncherReleaseCheck.Project + "/tag/v0.26.0",
             "release action uses the pinned GitHub repository");
         var versionsButton = (System.Windows.Controls.Button)typeof(LauncherWindow).GetField("restoreUpdate",instancePrivate).GetValue(window);
         Check(versionsButton.IsEnabled && versionsButton.Content.Equals(home.Content),"Version Management offers the same rollback target");
         Check(gameLaunch.Parent==rail && rail.Children.Contains(gameLaunch),"the same launch action returns to the sidebar in Version Management");
         var versionSections = disclosures();
         Check(versionSections.Length==2&&versionSections.All(section=>!section.IsExpanded),"online release sections start collapsed");
         var versionCards = ((System.Windows.Controls.StackPanel)((System.Windows.Controls.ScrollViewer)content.Children[0]).Content).Children;
         var runtimeCard = (System.Windows.Controls.Border)versionCards[0];
         Check(((System.Windows.Controls.StackPanel)runtimeCard.Child).Children.Contains((System.Windows.UIElement)field("installedRuntime")) &&
             ReferenceEquals(versionCards[1], versionSections[0].Parent) && ReferenceEquals(versionCards[2], versionSections[1].Parent) &&
             System.Windows.Automation.AutomationProperties.GetName(versionSections[0]) == "LarpCity 官方版本" &&
             System.Windows.Automation.AutomationProperties.GetName(versionSections[1]) == "Windows NVIDIA 稳定包",
             "official versions and stable packages sit directly below the installed runtime card");
         typeof(LauncherWindow).GetField("updating",instancePrivate).SetValue(window,true);
         typeof(LauncherWindow).GetMethod("UpdateControls",instancePrivate).Invoke(window,null);
         Check(!versionsButton.IsEnabled,"rollback UI disabled during an update");
         typeof(LauncherWindow).GetField("updating",instancePrivate).SetValue(window,false);
         typeof(LauncherWindow).GetMethod("SelectTab",instancePrivate).Invoke(window,new object[] { 6 });
         Check(gameLaunch.Parent!=rail&&disclosures()[0].IsExpanded,"returning home restores the launch button and open tool section");
         var seriesX = (System.Windows.Controls.Button)typeof(LauncherWindow).GetField("segSeriesX",instancePrivate).GetValue(window);
         seriesX.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
         typeof(LauncherWindow).GetMethod("SelectTab",instancePrivate).Invoke(window,new object[] { 7 });
         var modPage = (System.Windows.Controls.StackPanel)((System.Windows.Controls.ScrollViewer)content.Children[0]).Content;
         var modCard = (System.Windows.Controls.StackPanel)((System.Windows.Controls.Border)modPage.Children[0]).Child;
         var market = (System.Windows.Controls.Button)((System.Windows.Controls.DockPanel)modCard.Children[0]).Children[0];
         Check(market.IsEnabled && market.Content.ToString()=="插件市场","Mod Center exposes Plugin Market");

         var windowType = typeof(LauncherWindow);
         Action<string, object> set = (name, value) => windowType.GetField(name, instancePrivate).SetValue(window, value);
         Action refresh = () => windowType.GetMethod("UpdateControls", instancePrivate).Invoke(window, null);
         set("gameDirectory", "");
         refresh();
         Check(gameLaunch.IsEnabled && gameLaunch.Content.ToString() == "选择游戏目录", "empty setup offers folder selection");
         set("gameDirectory", Path.Combine(root, "dummy game"));
         set("detectedScript", ScriptKind.Missing);
         refresh();
         Check(gameLaunch.IsEnabled && gameLaunch.Content.ToString() == "下载并安装 Larp", "missing runtime offers the verified install flow");
         set("detectedScript", game.DetectScript());
         refresh();
         Check(gameLaunch.IsEnabled && gameLaunch.Content.ToString() == "启动游戏", "ready setup offers normal start");

         var click = new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent);
         var say = windowType.GetMethod("Say", instancePrivate);
         say.Invoke(window, new object[] { "", false });
         tabSelector.Invoke(window, new object[] { 6 });
         var footer = (System.Windows.Controls.Border)field("footerOuterPlate");
         var context = (System.Windows.Controls.Border)field("homeSessionSummary");
         var links = (System.Windows.Controls.Primitives.UniformGrid)context.Child;
         Check(context.Visibility == shown && links.Children.Count == 3 &&
             System.Windows.Automation.AutomationProperties.GetHelpText((System.Windows.Controls.Button)links.Children[0]) == game.Saves.List()[0].Name,
             "ready home exposes the active save, graphics and runtime as named actions");
         Check(footer.Visibility == System.Windows.Visibility.Collapsed,
             "home has no save bar when there are no changes or messages");
         ((System.Windows.Controls.Button)links.Children[1]).RaiseEvent(click);
         Check((int)field("tab") == 0 && footer.Visibility == shown, "the graphics summary opens the common settings");
         var draft = (Dictionary<string,string>)field("pending");
         draft["gamma"] = "19";
         refresh();
         Check(gameLaunch.Content.ToString() == "保存并启动" && ((System.Windows.Controls.Button)field("save")).IsEnabled,
             "the launch action discloses that pending graphics edits will be saved");
         tabSelector.Invoke(window, new object[] { 1 });
         var nav = (Dictionary<int,System.Windows.Controls.Button>)field("navigation");
         Check(!nav.ContainsKey(1) && System.Windows.Automation.AutomationProperties.GetItemStatus(nav[0]) == "当前页",
             "advanced settings keep the same active graphics entry in navigation");
         draft.Remove("gamma");
         tabSelector.Invoke(window, new object[] { 6 });
         set("gameDirectory", "");
         refresh();
         Check(((System.Windows.Controls.Border)field("homeSessionSummary")).Visibility == System.Windows.Visibility.Collapsed &&
             ((System.Windows.Controls.Border)field("setupGuide")).Visibility == shown &&
             ((System.Windows.Controls.Button)field("setupGameAction")).Visibility == System.Windows.Visibility.Collapsed,
             "first-run Home highlights folder selection once and shows setup steps");
         set("gameDirectory", Path.Combine(root, "dummy game"));
         refresh();
         try { game.CheckBeforeLaunch("", false); throw new Exception("Missing folder accepted"); }
         catch (LaunchCheckError error)
         {
             Check(error.Remedy == LaunchRemedy.GameFolder, "preflight assigns the missing-folder action");
             windowType.GetMethod("SetLaunchIssue", instancePrivate).Invoke(window, new object[] { error });
         }
         windowType.GetMethod("ShowLaunchActivity", instancePrivate).Invoke(window, null);
         Check(((System.Windows.Controls.Button)field("monitorFix")).Content.ToString() == "重新选择游戏目录",
             "missing-folder action is beside the startup report");
         set("launchFailure", "fixture exit");
         Write(Path.Combine(root,"mods","fixture.asi"), "inert fixture");
         windowType.GetMethod("ClassifySessionFailure", instancePrivate).Invoke(window, null);
         Check((LaunchRemedy)field("launchRemedy") == LaunchRemedy.Clean, "a crash with active mods offers the clean comparison");
         set("sessionWasClean", true);
         windowType.GetMethod("ClassifySessionFailure", instancePrivate).Invoke(window, null);
         Check((LaunchRemedy)field("launchRemedy") == LaunchRemedy.None, "a clean-session failure does not offer the identical retry");
         Check(LauncherWindow.ReportsMissingGameDirectory("no game-dir.txt: run configure.cmd first"),
             "PowerShell missing game-dir message mapped");

         var oldGraphics = GameFiles.ReadText(game.SettingsPath);
         Write(game.SettingsPath, "gamma=15\nfirst_person=off\nreflex=off\n");
         var snapshot = game.ReadGraphics();
         set("baseline", snapshot);
         set("graphicsAtLaunch", snapshot);
         var drafts = (Dictionary<string,string>)field("pending");
         drafts["gamma"] = "19";
         drafts["first_person"] = "on";
         drafts["reflex"] = "boost";
         Write(game.SettingsPath, "gamma=17\nfirst_person=on\nreflex=off\n");
         windowType.GetMethod("SyncGraphicsAfterGame", instancePrivate).Invoke(window, null);
         var changes = (List<SyncedGraphicsOption>)field("syncedGraphics");
         var conflicts = (HashSet<string>)field("graphicsConflicts");
         Check(changes.Count == 2 && ((IniDocument)field("baseline")).Get("gamma") == "17" && conflicts.SetEquals(new[] { "gamma" }),
             "game exit reloads two known options and detects only the conflicting draft");
         Check(drafts.Count == 2 && drafts["gamma"] == "19" && drafts["reflex"] == "boost" &&
             File.ReadAllText(game.SettingsPath).Contains("gamma=17"), "exit sync retains unrelated and conflicting drafts, removes a converged draft and leaves disk untouched");
         drafts.Clear();
         Write(game.SettingsPath, oldGraphics);
     }
     finally { window.Close(); }
 }
 static void MarketEntry(ZipArchive archive,string name,byte[] body)
 {
     using(var stream=archive.CreateEntry(name).Open())stream.Write(body,0,body.Length);
 }
 static void CheckPluginMarket(string root)
 {
     string baseUrl="https://github.com/fixture/larp-plugin";
     string assetUrl=baseUrl+"/releases/download/v1.0/demo.zip";
     var fixture = new ReleaseCatalog.ReleaseJson { tag_name="v1.0", assets=new[] {
         new ReleaseCatalog.AssetJson { name="demo.zip", size=800, browser_download_url=assetUrl, digest="sha256:"+new string('a',64) },
         new ReleaseCatalog.AssetJson { name="extra.asi", size=256, browser_download_url=baseUrl+"/releases/download/v1.0/extra.asi" },
         new ReleaseCatalog.AssetJson { name="unsafe.dll", size=256, browser_download_url="https://example.com/unsafe.dll" },
         new ReleaseCatalog.AssetJson { name="bad.zip", size=256, browser_download_url=baseUrl+"/releases/download/v1.0/bad.zip", digest="invalid" },
         new ReleaseCatalog.AssetJson { name="run.exe", size=256, browser_download_url=baseUrl+"/releases/download/v1.0/run.exe" },
         new ReleaseCatalog.AssetJson { name="oversize.zip", size=GithubModSource.MaxDownloadBytes+1, browser_download_url=baseUrl+"/releases/download/v1.0/oversize.zip" }
     }};
     var serializer=new System.Web.Script.Serialization.JavaScriptSerializer();
     string json=serializer.Serialize(fixture);
     var repo=GithubModSource.ParseLink(baseUrl+"/releases");
     var stable=repo.Resolve(url=>{
         if(url.AbsoluteUri!="https://api.github.com/repos/fixture/larp-plugin/releases/latest")throw new Exception("wrong latest API");
         return json;
     });
     Check(stable.Assets.Length==2&&stable.Assets[0].Sha256.Length==64,"market discovers release assets and filters unsupported downloads");
     var exact=GithubModSource.ParseLink(assetUrl+"?download=1").Resolve(url=>{
         if(!url.AbsolutePath.EndsWith("/releases/tags/v1.0"))throw new Exception("wrong tag API");
         return json;
     });
     Check(exact.Assets.Length==1&&exact.Assets[0].Url.AbsoluteUri==assetUrl,"direct GitHub attachment selects the exact asset and tag");
     var latest=GithubModSource.ParseLink(baseUrl+"/releases/latest/download/extra.asi").Resolve(url=>json);
     Check(latest.Assets.Single().Name=="extra.asi","GitHub latest download alias resolves the selected attachment");
     fixture.prerelease=true;
     var pre=repo.Resolve(url=>url.AbsolutePath.EndsWith("/latest")?null:serializer.Serialize(new[]{fixture}));
     Check(pre.Prerelease&&pre.Tag=="v1.0","repository with only a prerelease can use its public attachment");
     Reject(()=>GithubModSource.ParseLink("https://github.com.example.net/fixture/plugin"),"market rejects an unrelated host");
     Reject(()=>GithubModSource.ParseLink("https://fixture@github.com/fixture/plugin"),"market rejects credential-bearing links");
     Reject(()=>GithubModSource.ParseLink(baseUrl+"/archive/refs/tags/v1.0.zip"),"market does not mistake source archive links for release assets");

     var nativeDll=new byte[512];
     nativeDll[0]=0x4d; nativeDll[1]=0x5a; nativeDll[0x3c]=0x80;
     nativeDll[0x80]=0x50; nativeDll[0x81]=0x45; nativeDll[0x84]=0x64; nativeDll[0x85]=0x86;
     nativeDll[0x96]=0x02; nativeDll[0x97]=0x20; nativeDll[0x98]=0x0b; nativeDll[0x99]=0x02;
     var flags=System.Threading.CancellationToken.None;
     string fixtureRoot=Path.Combine(root,"plugin-market");
     Directory.CreateDirectory(fixtureRoot);
     string source=Path.Combine(fixtureRoot,"demo.zip"), extract=Path.Combine(fixtureRoot,"extracted");
     using(var zip=new ZipArchive(File.Create(source),ZipArchiveMode.Create))
     {
         MarketEntry(zip,"Package/mods/Example.dll",nativeDll);
         MarketEntry(zip,"Package/mods/Settings.asi",nativeDll);
         MarketEntry(zip,"Package/mods/Example.ini",Encoding.UTF8.GetBytes("fresh=true"));
         MarketEntry(zip,"Package/mods/Example/locations.json",Encoding.UTF8.GetBytes("{}"));
         MarketEntry(zip,"Package/bin/dinput8.dll",nativeDll);
         MarketEntry(zip,"Package/Install.cmd",Encoding.UTF8.GetBytes("inert test text"));
     }
     bool external;
     var paths=PreparedModPackage.Inspect(source,extract,flags,out external);
     Check(external&&paths.Length==4&&File.Exists(Path.Combine(extract,"Example","locations.json"))&&
         !File.Exists(Path.Combine(extract,"dinput8.dll")),"ZIP inspection previews only native plugins and retains nested companion paths");
     var plugins=paths.Where(GameFiles.ModExtension).ToArray();
     var configs=paths.Where(path=>!GameFiles.ModExtension(path)).ToArray();
     var game=new GameFiles(fixtureRoot+Path.DirectorySeparatorChar);
     string existing=Path.Combine(fixtureRoot,"mods","Example.ini");
     Write(existing,"keep=true");
     var preserved=game.InstallMarketMods(plugins,configs,extract,false);
     Check(game.ReadMods().Length==2&&game.ReadMods().All(mod=>!mod.Active),"market writes disabled plugins into the regular Mod Center library");
     Check(File.ReadAllText(existing)=="keep=true"&&preserved.Single()=="Example.ini"&&
         File.Exists(Path.Combine(fixtureRoot,"mods","Example","locations.json")),"install keeps custom config and copies missing companions");
     string newPlugin=Path.Combine(extract,"NewPlugin.dll");
     File.WriteAllBytes(newPlugin,nativeDll);
     Reject(()=>game.InstallMarketMods(new[]{newPlugin,plugins[0]},new string[0],extract,true),
         "a duplicate prevents any plugin in the batch from being installed");
     Check(!File.Exists(Path.Combine(fixtureRoot,"mods","NewPlugin.dll")),"failed installation has no partial writes");
     game.InstallMarketMods(new[]{newPlugin},new string[0],extract,true);
     Check(game.ReadMods().Single(mod=>mod.Name=="NewPlugin.dll").Active,"install and enable adds the plugin to the active folder");
     bool unused;
     string bad=Path.Combine(fixtureRoot,"traversal.zip");
     using(var zip=new ZipArchive(File.Create(bad),ZipArchiveMode.Create))
         MarketEntry(zip,"../Outside.dll",nativeDll);
     Reject(()=>PreparedModPackage.Inspect(bad,Path.Combine(fixtureRoot,"invalid"),flags,out unused),"unsafe ZIP entry is rejected before extraction");
     string symlink=Path.Combine(fixtureRoot,"linked.zip");
     using(var zip=new ZipArchive(File.Create(symlink),ZipArchiveMode.Create))
         zip.CreateEntry("Link.dll").ExternalAttributes=unchecked((int)0xA0000000);
     Reject(()=>PreparedModPackage.Inspect(symlink,Path.Combine(fixtureRoot,"invalid"),flags,out unused),"ZIP symbolic links cannot be installed");
     string runtime=Path.Combine(fixtureRoot,"runtime.zip");
     using(var zip=new ZipArchive(File.Create(runtime),ZipArchiveMode.Create))
         MarketEntry(zip,"Larp/bin/larp.exe",nativeDll);
     Reject(()=>PreparedModPackage.Inspect(runtime,Path.Combine(fixtureRoot,"invalid"),flags,out unused),"runtime bundles are kept out of the plugin installer");
     string wrongArchitecture=Path.Combine(fixtureRoot,"x86.dll");
     nativeDll[0x84]=0x4c;nativeDll[0x85]=0x01;
     File.WriteAllBytes(wrongArchitecture,nativeDll);
     Reject(()=>PreparedModPackage.ValidatePlugin(wrongArchitecture),"Win32 binary is refused by the x64 plugin installer");
 }

 private static string FrameWindowLog(DateTime time, int used, double p99, int pipelines = 0)
 {
     Func<int,string> prefix = milliseconds => time.AddMilliseconds(milliseconds).ToString("o") + " INFO larp_gpu::host: ";
     return prefix(0) + "times between presents over 120 frames: median 30.0, 95th percentile 34.0, 99th " +
         p99.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n" +
         prefix(1) + "30.0 fps, 33.3 ms, 381 draws/frame; pipelines (" + pipelines + " being made)\n" +
         prefix(2) + "card's own in use " + used + " MB of a budget of 11175 MB\n";
 }

 private static void CheckFrameProtection(string box)
 {
     var start = new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);
     var latest = start.AddSeconds(31);
     string first = FrameWindowLog(start.AddSeconds(20), 10700, 65);
     string second = FrameWindowLog(start.AddSeconds(25), 11200, 60);
     string third = FrameWindowLog(start.AddSeconds(30), 10800, 35);
     string windows = first + second + third;
     Func<string,int?> monitor = tail => new FrameTimeProtection().Observe(SessionPerformance.ReadFrameWindows(tail), start.Ticks, latest.Ticks);
     Check(monitor(windows) == 11175, "three pressure windows with two slow P99 trigger protection, including usage above budget");
     Check(monitor(first + first + second + second) == null, "duplicate log windows do not count as sustained pressure");
     Check(monitor(first + FrameWindowLog(start.AddSeconds(25), 10800, 35) + third) == null, "single slow frame window is ignored");
     Check(monitor(first + FrameWindowLog(start.AddSeconds(25), 10900, 80, 800) + third) == null, "pipeline compilation breaks the pressure sequence");
     Check(monitor(first + FrameWindowLog(start.AddSeconds(25), 1024, 313.6) + third) == null, "slow frames with available VRAM do not trigger protection");
     Check(monitor(windows.Replace("11175 MB", "0 MB")) == null, "missing system budget cannot schedule protection");
     Check(monitor(first + second.Substring(0, second.LastIndexOf('\n', second.Length - 2)) + "\n──────── 运行诊断 ────────\n" +
         second.Substring(second.LastIndexOf('\n', second.Length - 2) + 1) + third) == null, "partial records cannot pair across log streams");
     Check(new FrameTimeProtection().Observe(SessionPerformance.ReadFrameWindows(windows), start.AddSeconds(10).Ticks, latest.Ticks) == null &&
         new FrameTimeProtection().Observe(SessionPerformance.ReadFrameWindows(windows), start.Ticks, latest.AddMinutes(1).Ticks) == null,
         "startup samples and expired samples are ignored");
     Check(new FrameTimeProtection().Observe(SessionPerformance.ReadFrameWindows(windows), start.Ticks, latest.Ticks, start.AddSeconds(23).Ticks) == null,
         "samples from before switching on cannot schedule protection");
     var incremental = new FrameTimeProtection();
     incremental.Observe(SessionPerformance.ReadFrameWindows(first + second), start.Ticks, start.AddSeconds(26).Ticks);
     Check(incremental.Observe(SessionPerformance.ReadFrameWindows(third), start.Ticks, latest.Ticks) == 11175,
         "rolling samples survive log-tail truncation");
     Check(FrameTimeProtection.RecommendBudget(11175, null) == 10496 && FrameTimeProtection.RecommendBudget(11175, 10000) == null &&
         FrameTimeProtection.RecommendBudget(10620, null) == 10240 && FrameTimeProtection.RecommendBudget(10414, null) == null &&
         FrameTimeProtection.RecommendBudget(3300, null) == null, "budget math and Larp allocation safeguards");

     var game = new GameFiles(Path.Combine(box, "frame-guard"));
     string settings = "[picture]\nresolution=2560x1440\nframe_generation=4x\n";
     Write(game.SettingsPath, settings);
     Write(game.OptionsPath, "stream_budget=3200\nframe_rate=60\n");
     string menu = Path.Combine(game.TitleDataPath, "menu_style.ini");
     Write(menu, "card_budget=8000\ncard_budget = 10600\n");
     string scope = game.FrameProtectionScope(box, StableWindows.Exe130, false, -1);
     int? sent = null;
     Func<int?, System.Diagnostics.Process> capture = budget => { sent = budget; return null; };
     long enabled = start.Ticks;
     Action queue = () => game.ScheduleAutomaticFrameProtection(scope, 11175, latest.Ticks, enabled);
     queue();
     Check(game.ReadFrameProtection().Next == null, "disabled automatic protection cannot schedule a budget");
     game.SetAutomaticFrameProtection(true, enabled);
     queue();
     var reopened = new GameFiles(game.Root).ReadFrameProtection();
     Check(reopened.Automatic && reopened.Next.Budget == 10496, "automatic budget and opt-in survive launcher restart");
     Reject(() => game.StartWithFrameProtection(scope, latest.Ticks, budget => { throw new IOException(); }), "failed process start");
     Check(game.ReadFrameProtection().Next != null, "failed start retains automatic budget");
     game.StartWithFrameProtection(scope, latest.Ticks, capture);
     var receipt = game.ReadFrameProtection().LastStart;
     Check(sent == 10496 && receipt.Budget == 10496 && game.ReadFrameProtection().Next == null &&
         game.ReadFrameProtection().Automatic, "budget is used once and automatic mode stays enabled");
     game.StartWithFrameProtection(scope, latest.Ticks, capture);
     Check(!sent.HasValue, "subsequent ordinary launch has no budget override");
     queue();
     game.SetAutomaticFrameProtection(false, latest.Ticks);
     game.StartWithFrameProtection(scope, latest.Ticks, capture);
     Check(!sent.HasValue && game.ReadFrameProtection().Next == null, "turning off clears a scheduled budget");
     enabled++;
     game.SetAutomaticFrameProtection(true, enabled);
     game.ScheduleAutomaticFrameProtection(scope, 11175, latest.Ticks, enabled - 1);
     Check(game.ReadFrameProtection().Next == null, "samples from an earlier opt-in cannot arm a new opt-in");
     queue();
     game.StartWithFrameProtection(scope, latest.AddHours(24).Ticks, capture);
     Check(!sent.HasValue, "queued protection expires after 24 hours");
     queue();
     game.StartWithFrameProtection(game.FrameProtectionScope(box, StableWindows.Exe130, true, -1), latest.Ticks, capture);
     Check(!sent.HasValue, "changed console invalidates scheduled budget");
     Write(menu, "card_budget=9000");
     queue();
     game.StartWithFrameProtection(scope, latest.Ticks, capture);
     Check(!sent.HasValue && File.ReadAllText(game.SettingsPath) == settings &&
         File.ReadAllText(game.OptionsPath) == "stream_budget=3200\nframe_rate=60\n", "manual cap and graphics and streaming options are preserved");
     string confirmation = latest.AddSeconds(1).ToString("o") + " INFO larp_gpu::cardmem: card memory: budget 10496 MB (--card-budget)\n";
     Write(game.LogPath + ".err", confirmation + FrameWindowLog(latest.AddSeconds(5), 9900, 32));
     Check(SessionPerformance.Read(game.LogPath, null, receipt).FrameProtectionBudget == 10496 &&
         !SessionPerformance.Read(game.LogPath, null).FrameProtectionBudget.HasValue, "history requires a runtime confirmation and matching protected launch");
 }

 static void CheckPreviewUpgrade(GameFiles game, RuntimeUpdate stable, string previewPath, string fakeGame)
 {
     var preview = RuntimeUpdate.Read(previewPath);
     Check(preview.Version == StableWindows.Tag131Rc3 && preview.AssetsDescription.Contains("launch.ps1"),
         "verified RC FULL contains the matching stock script");
     Check(preview.Install(game, StableWindows.Exe130) && game.DetectScript() == ScriptKind.Stock131Rc3,
         "official rc.3 FULL installs over v1.3.0 as a matched pair");
     Check(game.SaveProfileId == "default" && game.CheckBeforeLaunch(fakeGame, false).Contains("40 FPS") &&
         game.LoadControlsEdit(false).PresetValue(B("flight_pitch_down"), "classic") == "NUM8, I",
         "rc.3 stock preflight and control defaults work with preserved options");
     var seriesX = game.LaunchInfo(false, false, false, false, true, true);
     var encoded = seriesX.Arguments.Substring(seriesX.Arguments.LastIndexOf(' ') + 1);
     var launch = System.Text.Encoding.Unicode.GetString(Convert.FromBase64String(encoded));
     Check(launch.Contains("@('--console', 'series-x')") &&
         launch.IndexOf("$env:LARP_NO_MODS = '1'", StringComparison.Ordinal) > launch.IndexOf(". $userPs1", StringComparison.Ordinal) &&
         launch.IndexOf("$env:LARP_NO_MODS = '1'", StringComparison.Ordinal) < launch.IndexOf("$p = Start-Process", StringComparison.Ordinal),
         "RC launch keeps user hooks, honors explicit Series X and suppresses mods for the requested session");
     Check(game.LaunchInfo(false, true, true, false, true).Arguments.EndsWith("launch.ps1\" -SeriesS -Intro"),
         "RC Series S and intro use its pinned stock script");
     Check(RuntimeUpdate.RollbackFingerprint(game) == StableWindows.Exe130 && RuntimeUpdate.Restore(game) &&
         game.DetectScript() == ScriptKind.Stock130 && RuntimeUpdate.RollbackFingerprint(game) == StableWindows.Exe131Rc3,
         "restore switches the RC executable and script back to v1.3.0 together");
     Check(RuntimeUpdate.Restore(game) && game.DetectScript() == ScriptKind.Stock131Rc3 &&
         stable.Install(game, StableWindows.Exe131Rc3) && game.DetectScript() == ScriptKind.Stock130,
         "switching forward and installing the stable full package keep matched pairs");
     var repacked = Path.Combine(game.Root, "repacked-rc.zip");
     File.Copy(previewPath, repacked);
     using (var file = File.Open(repacked, FileMode.Open, FileAccess.ReadWrite))
     using (var zip = new ZipArchive(file, ZipArchiveMode.Update))
         MarketEntry(zip, "unexpected.txt", System.Text.Encoding.ASCII.GetBytes("changed"));
     Reject(() => RuntimeUpdate.Read(repacked).Install(game, StableWindows.Exe130), "repacked RC is refused");
     Check(game.DetectScript() == ScriptKind.Stock130 &&
         !StableWindows.PairAllowed(ScriptKind.Stock130, StableWindows.Exe131Rc3) &&
         !StableWindows.PairAllowed(ScriptKind.Stock131Rc3, StableWindows.Exe130) &&
         File.ReadAllText(game.OptionsPath).Contains("unrecognized = untouched") &&
         File.ReadAllText(Path.Combine(game.Root,"data","7952987A","saves","fixture.keep")) == "not a real save",
         "mixed pairs are rejected and the round trip preserves settings and saves");
 }

 static void CheckFutureOfficialUpgrade(GameFiles game, RuntimeUpdate stable, string previewPath, string fakeGame)
 {
     const string tag = "v2.8.1";
     const string name = "larp-v2.8.1-windows-nvidia-FULL.zip";
     var file = Path.Combine(game.Root, name);
     File.Copy(previewPath, file);
     using (var stream = File.Open(file, FileMode.Open, FileAccess.ReadWrite))
     using (var zip = new ZipArchive(stream, ZipArchiveMode.Update))
     {
         using (var binary = zip.GetEntry("Larp/bin/larp.exe").Open())
         {
             binary.Position = binary.Length;
             binary.WriteByte(71);
         }
         using (var script = zip.GetEntry("Larp/bin/launch.ps1").Open())
         {
             script.Position = script.Length;
             var marker = System.Text.Encoding.ASCII.GetBytes("\n# future version test script\n");
             script.Write(marker, 0, marker.Length);
         }
         MarketEntry(zip, "Larp/bin/future.dll", System.Text.Encoding.ASCII.GetBytes("unexecuted test dependency"));
     }
     var asset = new ReleaseCatalog.AssetJson
     {
         name = name, browser_download_url = "https://github.com/larpcity/larp/releases/download/" + tag + "/" + name,
         size = new FileInfo(file).Length, digest = "sha256:" + RuntimeUpdate.Fingerprint(file)
     };
     var metadata = new ReleaseCatalog.ReleaseJson { tag_name = tag, assets = new[] { asset } };
     var json = new System.Web.Script.Serialization.JavaScriptSerializer();
     var snapshot = InventoryCatalog.Load((kind, page, token) => new InventoryPage(kind == "releases"
         ? json.Serialize(new[] { metadata }) : kind == "latest" ? json.Serialize(metadata) : "[]"), CancellationToken.None);
     var item = snapshot.Latest.Downloads.Single(value => value.Name == name);
     Check(snapshot.Latest.Install.Full.OfficialFullTag == tag && item.IsWindowsRuntime && item.VerifiedPackage.Hash == asset.digest.Substring(7),
         "both official update entries recognize a future stable full from GitHub metadata");
     var valid = item.VerifiedPackage;
     var previewName = "larp-v2.8.2-rc.12-windows-FULL.zip";
     var preview = new ReleaseCatalog.ReleaseJson
     {
         tag_name = "v2.8.2-rc.12", prerelease = true, assets = new[] {
             new ReleaseCatalog.AssetJson {
                 name = previewName, size = valid.Size, digest = "sha256:" + valid.Hash,
                 browser_download_url = "https://github.com/larpcity/larp/releases/download/v2.8.2-rc.12/" + previewName
             }
         }
     };
     Check(ReleaseCatalog.FindPackage(preview, "FULL").OfficialFullTag == preview.tag_name &&
         ReleaseCatalog.FindPackage(preview, "UPDATE") == null, "future prerelease is eligible using FULL");
     preview.assets[0].state = "new";
     Check(ReleaseCatalog.FindPackage(preview, "FULL") == null, "unfinished GitHub upload is not offered for installation");
     asset.digest = null;
     Check(ReleaseCatalog.FindPackage(metadata, "FULL") == null, "future full without GitHub SHA-256 cannot be installed");
     asset.digest = "sha256:" + new String('A', 64);
     Reject(() => RuntimeUpdate.Read(file, ReleaseCatalog.FindPackage(metadata, "FULL")), "future full with wrong SHA-256 rejected");
     asset.digest = "sha256:" + valid.Hash;
     asset.size--;
     Reject(() => RuntimeUpdate.Read(file, ReleaseCatalog.FindPackage(metadata, "FULL")), "future full with wrong size rejected");
     asset.size++;
     asset.browser_download_url = asset.browser_download_url.Replace("/larpcity/larp/", "/example/larp/");
     Check(ReleaseCatalog.FindPackage(metadata, "FULL") == null, "foreign GitHub releases are never trusted");
     var incomplete = Path.Combine(game.Root, "fixture-partial.zip");
     using (var stream = File.Create(incomplete))
     using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
     {
         MarketEntry(zip, "Larp/bin/larp.exe", new byte[] { 0 });
         MarketEntry(zip, "Larp/bin/D3D12/D3D12Core.dll", new byte[] { 0 });
         MarketEntry(zip, "Larp/bin/dlss/nvngx_dlss.dll", new byte[] { 0 });
     }
     var matchingPartial = new ReleasePackage(name, RuntimeUpdate.Fingerprint(incomplete), valid.Url,
         new FileInfo(incomplete).Length, tag);
     Reject(() => RuntimeUpdate.Read(incomplete, matchingPartial), "even a matching checksum cannot install a FULL missing its launch script");
     Reject(() => RuntimeUpdate.Read(file).Install(game, StableWindows.Exe130), "unverified future full cannot replace verified runtime");
     var next = RuntimeUpdate.Read(file, null, nameToVerify => nameToVerify == name ? valid : null);
     Check(next.VerifiedFull && next.Install(game, StableWindows.Exe130) && game.DetectScript() == ScriptKind.OfficialFull &&
         game.CheckBeforeLaunch(fakeGame, false).Contains("40 FPS"), "local future full verifies then installs and passes preflight");
     string dll = Path.Combine(game.Root, "bin", "future.dll");
     var reopened = new GameFiles(game.Root);
     var recorded = reopened.VerifiedOfficialIdentity(RuntimeUpdate.Fingerprint(game.RuntimePath(false)));
     Check(recorded != null && recorded.Tag == tag && recorded.PackageHash == valid.Hash && File.Exists(dll) &&
         reopened.LaunchInfo(false, true, true, false, true).Arguments.EndsWith("launch.ps1\" -SeriesS -Intro"),
         "fresh launcher process recognizes the installed pair and uses the official launch script");
     Check(!next.Install(game, next.SHA256) && RuntimeUpdate.RollbackFingerprint(game) == StableWindows.Exe130,
         "reinstalling the same verified bundle preserves the rollback target");
     var runtimeScript = File.ReadAllBytes(game.ScriptPath);
     File.AppendAllText(game.ScriptPath, "\n# edited");
     Check(game.DetectScript() == ScriptKind.Unverified, "changed future script invalidates the installed pair");
     File.WriteAllBytes(game.ScriptPath, runtimeScript);
     Check(RuntimeUpdate.Restore(game, next.SHA256, StableWindows.Exe130) && game.DetectScript() == ScriptKind.Stock130 &&
         !File.Exists(dll), "offline rollback restores the previous exe and script and removes the added DLL");
     var backupIdentity = Path.Combine(game.Root, "bin", RuntimeBundle.BackupDirectory, OfficialRuntimeIdentity.FileName);
     var receipt = File.ReadAllBytes(backupIdentity);
     File.AppendAllText(backupIdentity, "changed");
     Reject(() => RuntimeUpdate.Restore(game), "altered future rollback identity is refused");
     File.WriteAllBytes(backupIdentity, receipt);
     Check(RuntimeUpdate.Restore(game) && game.DetectScript() == ScriptKind.OfficialFull && File.Exists(dll) &&
         stable.Install(game, next.SHA256) && game.DetectScript() == ScriptKind.Stock130,
         "future identity and assets survive offline switch-back, and a verified stable FULL remains installable");
 }

 [STAThread] static void Main(string[] a){
  if(a.Length!=4)throw new ArgumentException("Usage: tests.exe original-v1.3.0-FULL.zip original-v1.2.4-UPDATE.zip launcher-output-folder original-v1.3.1-rc.3-FULL.zip");
  AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling",false);
  AppContext.SetSwitch("Switch.System.IO.BlockLongPaths",false);
  string box=Path.Combine(Path.GetFullPath(a[2]),"Fixture-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(box);
  Console.WriteLine("FIXTURE="+box);
  CheckLauncherUpdate(box);
  var g=new GameFiles(box);string fake=Path.Combine(box,"dummy game"),ini=g.OptionsPath;Write(Path.Combine(fake,"game_scarlett_master.exe"),"NOT EXECUTABLE -- detection fixture only");
  Check(StableWindows.PackageMatchesPin("v1.3.0","FULL",RuntimeUpdate.Fingerprint(a[0]),new FileInfo(a[0]).Length),"actual FULL digest and bytes");
  Check(StableWindows.PackageMatchesPin("v1.2.4","UPDATE",RuntimeUpdate.Fingerprint(a[1]),new FileInfo(a[1]).Length),"actual legacy UPDATE digest and bytes");
  Check(StableWindows.PackageMatchesPin("v1.3.0","UPDATE",StableWindows.Update130,17728411)&&!StableWindows.PackageMatchesPin("v1.3.0","UPDATE",StableWindows.Update130,17728410)&&!StableWindows.PackageMatchesPin("v1.3.0","FULL",StableWindows.CurrentFull,132928911),"pin checks reject swapped digest or size");
  foreach(string ad in Directory.GetFiles(a[2],"Larp.Home.*.ps1"))File.Copy(ad,Path.Combine(box,Path.GetFileName(ad)));
  CopyPair(a[1],box); Check(g.DetectScript()==ScriptKind.Stock124,"legacy v1.2.4 pair still recognized");
  Check(StableWindows.Verified(StableWindows.PriorExe)=="v1.2.3"&&StableWindows.Kind(StableWindows.EnhancedScript)==ScriptKind.Enhanced,"legacy pins retained");
  var old=g.LoadControlsEdit(false);Check(old.PresetValue(B("flight_pitch_down"),"classic")=="W, NUM8","legacy Classic flight unchanged");
  Write(ini,"# sentinel\nframe_rate = 40\nunrecognized = untouched\nsave_profile = stale\n");Write(Path.Combine(box,"data","7952987A","saves","fixture.keep"),"not a real save");Write(Path.Combine(box,"cache","fixture.keep"),"not a real cache");
  var upd=RuntimeUpdate.Read(a[0]);Check(upd.Version==StableWindows.Tag130 && upd.AssetsDescription.Contains("launch.ps1"),"pinned FULL imports the matching script");
  var firstInstall = new GameFiles(Path.Combine(box, "first-install"));
  Check(upd.Install(firstInstall, null) && firstInstall.DetectScript() == ScriptKind.Stock130 &&
      firstInstall.CheckBeforeLaunch(firstInstall.SetGameDirectory(fake), false).Contains("60 FPS"),
      "clean setup installs the verified FULL runtime and then passes preflight");
  Check(upd.Install(g,StableWindows.CurrentExe),"synthetic upgrade atomically installs FULL from legacy stock");
  Check(g.DetectScript()==ScriptKind.Stock130 && StableWindows.Verified(RuntimeUpdate.Fingerprint(g.RuntimePath(false)))=="v1.3.0","official pair v1.3.0 / version detection");
  Check(File.ReadAllText(ini).Contains("unrecognized = untouched")&&File.ReadAllText(Path.Combine(box,"data","7952987A","saves","fixture.keep")).StartsWith("not a real")&&File.ReadAllText(Path.Combine(box,"cache","fixture.keep")).StartsWith("not a real"),"upgrade left options/save/cache markers unchanged");
  string backupDir=Path.Combine(box,"bin",RuntimeBundle.BackupDirectory);
  string oldScript=Path.Combine(backupDir,"launch.ps1");
  string integrity=Path.Combine(backupDir,"integrity.txt");
  string manifest=Path.Combine(backupDir,"manifest.txt");
  var previous=RuntimeUpdate.RollbackFingerprint(g);
  Check(previous==StableWindows.CurrentExe&&RuntimeUpdate.KnownVersion(previous)=="v1.2.4","previous version identified immediately after upgrade");
  Reject(()=>RuntimeUpdate.Restore(g,StableWindows.Exe130,StableWindows.PriorExe),"stale confirmation cannot restore a different backup");
  using(var updateLock=new FileStream(Path.Combine(box,"bin",".larp-update.lock"),FileMode.Open,FileAccess.ReadWrite,FileShare.None))
      Reject(()=>RuntimeUpdate.Restore(g),"rollback respects runtime update lock");
  File.AppendAllText(oldScript,"\n# damaged");
  Reject(()=>RuntimeUpdate.Restore(g),"corrupt backed-up script refused");
  Check(g.DetectScript()==ScriptKind.Stock130&&RuntimeUpdate.RollbackFingerprint(g)==previous,"failed rollback leaves active and previous runtime intact");
  using(var input=File.OpenRead(a[1]))using(var zip=new ZipArchive(input,ZipArchiveMode.Read))Entry(zip,"bin/launch.ps1",oldScript);
  File.Move(manifest,manifest+".test");
  Reject(()=>RuntimeUpdate.Restore(g),"missing manifest cannot silently restore only the executable");
  File.Move(manifest+".test",manifest);
  string trackedAsset=Path.Combine(box,"bin","D3D12","D3D12Core.dll");
  Check(File.Exists(trackedAsset),"full install added a tracked asset not in the older fixture");
  Check(RuntimeUpdate.Restore(g,StableWindows.Exe130,previous)&&g.DetectScript()==ScriptKind.Stock124&&!File.Exists(trackedAsset),
    "rollback restored old script and binary and removed assets absent from that version");
  Check(RuntimeUpdate.RollbackFingerprint(g)==StableWindows.Exe130,"the version left by rollback is available for switching back");
  Check(RuntimeUpdate.Restore(g)&&g.DetectScript()==ScriptKind.Stock130&&File.Exists(trackedAsset),"switching back restored new script, binary and assets");
  Check(!upd.Install(g,StableWindows.Exe130)&&RuntimeUpdate.RollbackFingerprint(g)==previous,"no-op update retained previous version");
  Check(File.ReadAllText(ini).Contains("unrecognized = untouched")&&File.ReadAllText(Path.Combine(box,"data","7952987A","saves","fixture.keep")).StartsWith("not a real")&&File.ReadAllText(Path.Combine(box,"cache","fixture.keep")).StartsWith("not a real"),"rollback and switch back left options/save/cache markers unchanged");
  string newIntegrity=File.ReadAllText(integrity);
  File.AppendAllText(integrity,"launch.ps1\t-\n");
  Reject(()=>RuntimeUpdate.Restore(g),"corrupt integrity record refused");
  File.WriteAllText(integrity,newIntegrity);
  // Exercise the older manifest with a complete snapshot of the same v1.3.0 bundle.
  Check(RuntimeUpdate.Restore(g)&&g.DetectScript()==ScriptKind.Stock124,"prepare complete legacy-style backup");
  File.Delete(integrity);
  Check(RuntimeUpdate.RollbackFingerprint(g)==StableWindows.Exe130&&RuntimeUpdate.Restore(g)&&g.DetectScript()==ScriptKind.Stock130,
    "complete backups from the prior launcher remain restorable");
  CheckLauncherLayout(box);
  CheckPreviewUpgrade(g,upd,a[3],fake);
  CheckFutureOfficialUpgrade(g,upd,a[3],fake);
  Check(g.SaveProfileId=="default","stock ignores stale enhanced save_profile");
  string pre=g.CheckBeforeLaunch(fake,false);Check(pre.Contains("40 FPS"),"unknown options ignored during preflight");
  Write(ini,"# keep\nwave_lanes=16\nbad line\nframe_rate=30\nframe_rate=60 # winner\nstream_budget=1048576\n");
  var ed=g.LoadLaunchOptionEdit(false);Check(ed.FrameRate=="60"&&ed.StreamBudget=="1048576","duplicate/comment keys and upper budget parsed");
  Check(g.SaveLaunchOptionEdit(ed,"40","1",false)&&File.ReadAllText(ini).Contains("wave_lanes=16")&&File.ReadAllText(ini).Contains("bad line"),"editor preserved unknown options and malformed lines");
  Write(ini,"stream_budget=default\n");Check(g.FrameOverride()=="60"&&g.LoadLaunchOptionEdit(false).FrameRate=="60","missing rate resolves to 60 (not F10)");
  foreach(var x in new[]{"0","1048577","9999999","-1","1.5"}){Write(ini,"stream_budget="+x);Reject(()=>g.CheckBeforeLaunch(fake,false),"invalid budget "+x);}
  Write(ini,"frame_rate=default");Reject(()=>g.CheckBeforeLaunch(fake,false),"unsupported stock default frame rate");
  foreach(var fr in new[]{"30","40","60"}){Write(ini,"frame_rate="+fr);Check(g.CheckBeforeLaunch(fake,false).Contains(fr+" FPS"),"stock FPS "+fr);}
  Check(!g.LaunchInfo(false,false,false).Arguments.Contains("Home")&&!g.LaunchInfo(false,false,false).Arguments.Contains("-SeriesS"),"ordinary launch uses stock default (no forced console)");
  Check(g.LaunchInfo(false,true,true,false,true).Arguments.Contains("Larp.Home.v130.Stock.ps1\" -SeriesS -Intro"),"named Series S and intro reach new adapter");
  Check(g.LaunchInfo(false,false,false,false,true).Arguments.Contains("Larp.Home.v130.Stock.ps1\""),"named Series X selects pinned adapter");
  var oldLogFilter = Environment.GetEnvironmentVariable("RUST_LOG");
  try
  {
      Environment.SetEnvironmentVariable("RUST_LOG", "warn");
      Check(g.LaunchInfo(false,false,false).EnvironmentVariables["RUST_LOG"] == "warn,larp_gpu::host=info" &&
          g.LaunchInfo(false,false,false,false,false,false,10496).EnvironmentVariables["RUST_LOG"].EndsWith(",larp_gpu::cardmem=info"),
          "inherited warn retains required pressure telemetry and protected runtime confirmation");
  }
  finally { Environment.SetEnvironmentVariable("RUST_LOG", oldLogFilter); }
  var cmd=g.LaunchInfo(false,false,false,false,true,true).Arguments.Split(' ').Last();Check(Encoding.Unicode.GetString(Convert.FromBase64String(cmd)).Contains("$env:LARP_NO_MODS = '1'"),"tuned home script fingerprint path");
  Reject(()=>g.LaunchInfo(true,false,false),"stock cannot receive enhanced language switch");
  var adpath=Path.Combine(box,"Larp.Home.v130.Stock.ps1");File.AppendAllText(adpath,"\n# changed");Reject(()=>g.LaunchInfo(false,false,false,false,true),"changed adapter refused");File.Copy(Path.Combine(a[2],"Larp.Home.v130.Stock.ps1"),adpath,true);
  string fp=Path.Combine(box,"controls.ini"); var now=g.LoadControlsEdit(false);Check(now.Values[B("flight_throttle_up")]=="W, NUMADD"&&now.Values[B("flight_pitch_down")]=="NUM8, I"&&!File.Exists(fp),"fresh Classic defaults without file writes");
  var keys=new List<string>();foreach(var binding in ControlBinding.All)keys.Add(binding.Key+"="+old.PresetValue(binding,"classic"));string unchanged="profile=classic\n"+String.Join("\n",keys);Write(fp,unchanged);
  Check(g.LoadControlsEdit(false).Values[B("flight_pitch_down")]=="NUM8, I"&&File.ReadAllText(fp)==unchanged,"exact old Classic displayed migrated; no eager write");
  Write(fp,unchanged.Replace("flight_pitch_down=W, NUM8","flight_pitch_down=U"));Check(g.LoadControlsEdit(false).Values[B("flight_pitch_down")]=="U"&&g.LoadControlsEdit(false).Values[B("flight_throttle_up")]=="NUMADD","single edited binding keeps custom layout");
  Write(fp,unchanged.Replace("profile=classic","profile=custom"));Check(g.LoadControlsEdit(false).Values[B("flight_pitch_down")]=="W, NUM8","explicit custom never migrates");
  Write(fp,"profile=custom\nflightpitchdown=NONE\ncustom_key=untouched");var custom=g.LoadControlsEdit(false);g.SaveControlsEdit(custom,new Dictionary<ControlBinding,string>{{B("flight_pitch_down"),"J"}},false);Check(File.ReadAllText(fp).Contains("flightpitchdown=J")&&File.ReadAllText(fp).Contains("custom_key=untouched"),"legacy aliases edited in place; preserves unknown fields");
  string fall=Path.Combine(box,"data","7952987A","controls.ini");File.Move(fp,fall);Check(g.LoadControlsEdit(false).File.Path==fall,"data lookup fallback");
  string log=g.LogPath;Write(log,"2026-12-09T12:01:02Z INFO larp_gpu::host: times between presents over 60 frames: median 15.3, 95th percentile 21.0, 99th 26.1\n2026-12-09T12:01:02Z INFO larp_gpu::host: 56.2 fps, 15.3 ms, 381 draws/frame; pipelines (0 being made), the card about 87% busy\n2026-12-09T12:01:03Z INFO larp_gpu::host: card's own in use 3300 MB of a budget of 8000 MB\n");var perf=SessionPerformance.Read(log,"fixture");Check(perf.Windows==1&&perf.Frames==60&&perf.RecentFps==56.2&&perf.PeakGpuPercent==87&&perf.PeakVramMb==3300,"1.3.0 render sample, frametime, GPU busy and VRAM");
  Write(log,"DXIL warning; no timing records");Check(SessionPerformance.Read(log,"fixture").Windows==0,"warnings alone never yield FPS samples");
  string oldBin=Path.Combine(box,"old-sample");CopyPair(a[1],oldBin);File.Copy(Path.Combine(oldBin,"bin","launch.ps1"),g.ScriptPath,true);
  Reject(()=>g.LaunchInfo(false,false,false),"v1.3.0 exe + v1.2.4 script rejected");CopyPair(a[0],box);File.Copy(Path.Combine(oldBin,"bin","larp.exe"),g.RuntimePath(false),true);
  Reject(()=>g.LaunchInfo(false,false,false),"v1.2.4 exe + v1.3.0 script rejected");File.WriteAllText(g.RuntimePath(false),"not a runtime");Reject(()=>g.LaunchInfo(false,false,false),"unknown executable + v1.3.0 script rejected");
  CheckPluginMarket(box);
  CheckFrameProtection(box);
  Console.WriteLine("TOTAL="+count+" -- NO RUNTIME EXECUTED");
 }}}
