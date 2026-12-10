using System;
using System.IO;
using System.Text;
using System.Windows.Controls;

namespace LarpLauncher
{
    internal sealed partial class LauncherWindow
    {
        private int namedHome = -1, savedNamedHome = -1, homeSavedDevice;
        private bool pickingHome, homeSavedIntro;
        private string prefSnapshot, homeFrameTarget;
        private LaunchOptionEdit homeFrameSource;
        private Button disableHomeStart;
        private static readonly string[] LegacyHomeIds = { "home-x-quality", "home-x-performance", "home-s-quality", "home-s-performance" };

        private string HomePrefs { get { return Path.Combine(game.Root, ".larp-launcher", "home-choice.ini"); } }

        private string PrefContents()
        {
            if (!File.Exists(HomePrefs)) return "";
            if (new FileInfo(HomePrefs).Length > 1024) throw new IOException(UiText.T("启动偏好格式未知，未覆盖。"));
            return File.ReadAllText(HomePrefs);
        }

        private void ReadHomeChoice()
        {
            pickingHome = true;
            try
            {
                prefSnapshot = PrefContents();
                string[] lines = prefSnapshot.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                if (lines.Length == 0)
                {
                    homeSavedDevice = console.SelectedIndex = 0;
                    homeSavedIntro = false;
                    intro.IsChecked = false;
                    namedHome = savedNamedHome = -1;
                    return;
                }
                bool one = lines.Length == 3 && lines[0] == "version=1";
                bool two = lines.Length == 4 && lines[0] == "version=2";
                if ((!one && !two) || (lines[1] != "series=X" && lines[1] != "series=S") ||
                    (lines[2] != "intro=0" && lines[2] != "intro=1"))
                {
                    prefSnapshot = null;
                    return;
                }
                bool seriesS = lines[1] == "series=S";
                int preset = -1;
                if (two && lines[3] != "preset=none")
                {
                    preset = Array.FindIndex(HomePreset.All, item => lines[3] == "preset=" + item.Id);
                    int legacy = Array.FindIndex(LegacyHomeIds, id => lines[3] == "preset=" + id);
                    // Keep the saved console and intro on upgrade. Old preset IDs are retired.
                    bool valid = preset >= 0 ? HomePreset.All[preset].SeriesS == seriesS : legacy >= 0 && (legacy >= 2) == seriesS;
                    if (!valid)
                    {
                        prefSnapshot = null;
                        return;
                    }
                }
                homeSavedDevice = console.SelectedIndex = seriesS ? 1 : 0;
                homeSavedIntro = lines[2] == "intro=1";
                intro.IsChecked = homeSavedIntro;
                namedHome = savedNamedHome = preset;
            }
            catch (IOException) { prefSnapshot = null; }
            catch (UnauthorizedAccessException) { prefSnapshot = null; }
            finally { pickingHome = false; }
        }

        private bool HomePreferenceDirty()
        {
            return namedHome != savedNamedHome || console.SelectedIndex != homeSavedDevice ||
                (intro.IsChecked == true) != homeSavedIntro;
        }

        private bool HomeSessionDirty() { return HomePreferenceDirty() || homeFrameSource != null; }

        private void ClearHomeFrameDraft()
        {
            homeFrameSource = null;
            homeFrameTarget = null;
        }

        private void OnManualConsole()
        {
            if (pickingHome || namedHome < 0 || HomePreset.All[namedHome].SeriesS == (console.SelectedIndex == 1)) return;
            ClearNamedHome();
        }

        private void ClearNamedHome()
        {
            if (busy || updating || saveBusy || backingUpSave) return;
            if (OwnsDraft()) pending.Clear();
            homeDraft = null;
            homeTier = -1;
            namedHome = -1;
            ClearHomeFrameDraft();
            UpdateControls();
            Say(UiText.T("已切回常规启动。已保存的帧率上限可在启动参数里修改。"), false);
        }

        private void CheckHomeSnapshot()
        {
            if (prefSnapshot == null || PrefContents() != prefSnapshot)
                throw new IOException(UiText.T("启动偏好格式未知或已在别处修改。请重新读取，未覆盖。"));
        }

        private void SaveConfiguration()
        {
            if (tab == HomeTab || HomeSessionDirty()) SaveHome();
            else ApplyChanges();
        }

        private void SaveHome()
        {
            RequireIdle();
            if (updating || saveBusy || backingUpSave) throw new IOException(UiText.T("启动器正忙，请稍后保存。"));
            if (!HomeSessionDirty())
            {
                ApplyChanges();
                RefreshHomeState();
                return;
            }
            CheckHomeSnapshot();
            string file = HomePrefs;
            string folder = Path.GetDirectoryName(file);
            Directory.CreateDirectory(folder);
            using (var held = new FileStream(Path.Combine(folder, "home-choice.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                CheckHomeSnapshot();
                if (homeFrameSource != null) game.CheckPresetFrame(homeFrameSource, homeFrameTarget, UsesSeparateChineseRuntime);
                bool savedGraphics = pending.Count > 0;
                ApplyChanges();
                try
                {
                    if (homeFrameSource != null)
                    {
                        game.SavePresetFrame(homeFrameSource, homeFrameTarget, UsesSeparateChineseRuntime);
                        ClearHomeFrameDraft();
                        frameOverride = game.FrameOverride();
                    }
                    if (HomePreferenceDirty())
                    {
                        string preset = namedHome < 0 ? "none" : HomePreset.All[namedHome].Id;
                        string text = "version=2\r\nseries=" + (console.SelectedIndex == 1 ? "S" : "X") +
                            "\r\nintro=" + (intro.IsChecked == true ? "1" : "0") + "\r\npreset=" + preset + "\r\n";
                        GameFiles.WriteText(file, prefSnapshot, text, new UTF8Encoding(false));
                        prefSnapshot = text;
                        homeSavedDevice = console.SelectedIndex;
                        homeSavedIntro = intro.IsChecked == true;
                        savedNamedHome = namedHome;
                    }
                }
                catch (Exception ex)
                {
                    if (!savedGraphics) throw;
                    throw new IOException(UiText.T("画面已保存。部分启动参数仍待保存。") + "\n" + ex.Message, ex);
                }
            }
            if (tab == 0 || tab == 1) SelectTab(tab);
            else UpdateControls();
            Say(UiText.T("配置已保存，下次启动游戏时读取。"), false);
        }
    }

    internal sealed partial class GameFiles
    {
        private const string HomeEnhancedAdapter = "Larp.Home.v021.Enhanced.ps1";
        private const string Home130Adapter = "Larp.Home.v130.Stock.ps1", Home130Hash = "1A7E7B77A7D92DC89A77BE2E6B580F6FF9FA1C9AC5FDDD18C2B426D6E49307B9";
        private const string HomeStockAdapter = "Larp.Home.v021.Stock.ps1";
        private const string HomeEnhancedHash = "2290A355837D2CFA9FC416684D73FAE1B384A88A50FB1B5F8A2C8A8DC8C850BD";
        private const string HomeStockHash = "D664561654BFF381C828078CD2F6C0D4AA75869D2F5C06828976807AC4050B4B";

        internal string HomeAdapter(ScriptKind kind, bool separateChinese)
        {
            string name = kind == ScriptKind.Enhanced ? HomeEnhancedAdapter : kind == ScriptKind.Stock124 ? HomeStockAdapter : kind == ScriptKind.Stock130 ? Home130Adapter : null;
            if (name == null) throw new IOException(UiText.T("启动脚本未核验，不能使用首页指定主机。"));
            string hash = RuntimeUpdate.Fingerprint(RuntimePath(separateChinese));
            if (!StableWindows.PairAllowed(kind,hash) || (!StableWindows.Eq(hash, StableWindows.Exe130) && !StableWindows.Eq(hash, StableWindows.CurrentExe) && !CompatibilityAllowed(hash)))
                throw new IOException(EditorField.L("当前运行库需要在版本管理中确认高版本兼容模式，才能通过首页预设启动。", "Confirm newer-runtime compatibility in Version Manager before launching with home presets."));
            string path = Path.Combine(Root, name);
            string known = kind == ScriptKind.Enhanced ? HomeEnhancedHash : kind == ScriptKind.Stock130 ? Home130Hash : HomeStockHash;
            if (!StableWindows.Eq(RuntimeUpdate.Fingerprint(path), known))
                throw new IOException(UiText.T("缺少或无法核验适配器 ") + name + UiText.T("。请把新版配套脚本放在启动器同目录。"));
            return path;
        }
    }
}
