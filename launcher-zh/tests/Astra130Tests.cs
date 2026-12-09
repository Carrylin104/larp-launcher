using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.IO.Compression;
namespace LarpLauncher {
internal static class Astra130Tests{
 static int count;
 static void Check(bool ok,string title){if(!ok)throw new Exception("FAIL: "+title);Console.WriteLine("PASS "+(++count)+" "+title);}
 static void Reject(Action act,string title){try{act();}catch(IOException){Check(true,title);return;}throw new Exception("FAIL: accepted "+title);}
 static void Entry(ZipArchive z,string n,string path){Directory.CreateDirectory(Path.GetDirectoryName(path)); using(var i=z.GetEntry("Larp/"+n).Open())using(var o=File.Create(path))i.CopyTo(o);}
 static void CopyPair(string zip,string dest){using(var input=File.OpenRead(zip))using(var z=new ZipArchive(input,ZipArchiveMode.Read)){Entry(z,"bin/larp.exe",Path.Combine(dest,"bin","larp.exe"));Entry(z,"bin/launch.ps1",Path.Combine(dest,"bin","launch.ps1"));}}
 static ControlBinding B(string key){return ControlBinding.All.Single(x=>x.Key==key);}
 static void Write(string p,string s){Directory.CreateDirectory(Path.GetDirectoryName(p));File.WriteAllText(p,s);}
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
         var versionsButton = (System.Windows.Controls.Button)typeof(LauncherWindow).GetField("restoreUpdate",instancePrivate).GetValue(window);
         Check(versionsButton.IsEnabled && versionsButton.Content.Equals(home.Content),"Version Management offers the same rollback target");
         Check(gameLaunch.Parent==rail && rail.Children.Contains(gameLaunch),"the same launch action returns to the sidebar in Version Management");
         var versionSections = disclosures();
         Check(versionSections.Length==2&&versionSections.All(section=>!section.IsExpanded),"online release sections start collapsed");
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

 [STAThread] static void Main(string[] a){
  if(a.Length!=3)throw new ArgumentException("Usage: tests.exe original-v1.3.0-FULL.zip original-v1.2.4-UPDATE.zip launcher-output-folder");
  AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling",false);
  AppContext.SetSwitch("Switch.System.IO.BlockLongPaths",false);
  string box=Path.Combine(Path.GetFullPath(a[2]),"Fixture-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(box);
  Console.WriteLine("FIXTURE="+box);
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
  Console.WriteLine("TOTAL="+count+" -- NO RUNTIME EXECUTED"); 
 }}}
