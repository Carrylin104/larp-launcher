using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace LarpLauncher
{
    internal enum TrainerStatus { Available, Disabled, Enabled, Conflict }

    internal sealed class LarpCityExtras
    {
        private const string Plugin = "ghst-trainer.dll";
        private const string PluginHash = "8CAB3871A0AAB85C7BBD256CD792FA9CB19BB4CEE227AE7091C669FD470728F8";
        private const string StoryHash = "C10D0BB3642E630529BA1510A17B8B0A9C9CA6F945AD6480A830972A579F8E34";
        private const string Vehicles = "ghst-trainer-zh-vehicles.example.txt";
        private const string Config = "ghst-trainer-zh.ini";
        private const string ResourcePrefix = "Larp.Plugins.Trainer.";
        private readonly string mods, parked;
        private readonly string assets;

        internal LarpCityExtras(string gameRoot, string launcherRoot)
        {
            mods = Path.Combine(gameRoot, "mods");
            parked = Path.Combine(gameRoot, "mods-off");
            assets = Path.Combine(launcherRoot, "LarpCityExtras");
        }

        internal string ConfigPath { get { return Path.Combine(mods, Config); } }
        internal string VehicleListPath { get { return Path.Combine(mods, "ghst-trainer-zh-vehicles.txt"); } }
        internal string VehicleExamplePath { get { return Path.Combine(mods, Vehicles); } }
        internal string LogPath { get { return Path.Combine(mods, "ghst-trainer-zh.log"); } }
        internal string StoryPath { get { return Path.Combine(assets, "LarpCity-剧情存档.zip"); } }
        internal static bool HasBundledTrainer
        {
            get { return typeof(LarpCityExtras).Assembly.GetManifestResourceInfo(ResourcePrefix + Plugin) != null; }
        }
        internal bool HasPackage { get { return HasBundledTrainer || File.Exists(Path.Combine(assets, Plugin)); } }

        private static bool Linked(string path)
        {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }

        private static bool IsFile(string path, string hash)
        {
            return File.Exists(path) && !Linked(path) && StableWindows.Eq(RuntimeUpdate.Fingerprint(path), hash);
        }

        internal static bool VerifyPlugin(string path)
        {
            return Path.GetFileName(path).Equals(Plugin, StringComparison.OrdinalIgnoreCase) && IsFile(path, PluginHash);
        }

        private static bool UnsafeDirectory(string path)
        {
            return File.Exists(path) || (Directory.Exists(path) && Linked(path));
        }

        internal string VerifiedStory()
        {
            if (UnsafeDirectory(assets) || !IsFile(StoryPath, StoryHash))
                throw new IOException(UiText.T("找不到100%存档文件，或文件校验失败。"));
            return StoryPath;
        }

        internal TrainerStatus ReadTrainer()
        {
            string active = Path.Combine(mods, Plugin), inactive = Path.Combine(parked, Plugin);
            if (UnsafeDirectory(mods) || UnsafeDirectory(parked) ||
                File.Exists(Path.Combine(mods, "ghst-trainer-zh.dll")) ||
                Directory.Exists(active) || Directory.Exists(inactive) ||
                (File.Exists(active) && File.Exists(inactive)))
                return TrainerStatus.Conflict;
            if (File.Exists(active)) return IsFile(active, PluginHash) ? TrainerStatus.Enabled : TrainerStatus.Conflict;
            if (File.Exists(inactive)) return IsFile(inactive, PluginHash) ? TrainerStatus.Disabled : TrainerStatus.Conflict;
            return TrainerStatus.Available;
        }

        internal void SetTrainer(bool enabled)
        {
            var state = ReadTrainer();
            if (state == TrainerStatus.Conflict)
                throw new IOException(UiText.T("发现另一版 GHST、重复文件或链接目录，请先检查 mods 和 mods-off。"));
            string active = Path.Combine(mods, Plugin), inactive = Path.Combine(parked, Plugin);
            if (!enabled)
            {
                if (state != TrainerStatus.Enabled) return;
                Directory.CreateDirectory(parked);
                File.Move(active, inactive);
                return;
            }
            if (state == TrainerStatus.Enabled) return;

            string source = Path.Combine(assets, Plugin);
            if (state == TrainerStatus.Available && !HasBundledTrainer && (UnsafeDirectory(assets) || !IsFile(source, PluginHash)))
                throw new IOException(UiText.T("找不到随附的 GHST 修改器，或文件校验失败。"));

            Directory.CreateDirectory(mods);
            CopyOptional(Config, ConfigPath);
            CopyOptional(Vehicles, Path.Combine(mods, Vehicles));
            if (state == TrainerStatus.Disabled)
            {
                File.Move(inactive, active);
                return;
            }

            string temporary = active + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var bundled = typeof(LarpCityExtras).Assembly.GetManifestResourceStream(ResourcePrefix + Plugin))
                {
                    if (bundled == null) File.Copy(source, temporary);
                    else
                    {
                        using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                            bundled.CopyTo(file);
                    }
                }
                if (!IsFile(temporary, PluginHash)) throw new IOException(UiText.T("GHST 修改器文件校验失败。"));
                File.Move(temporary, active);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        private void CopyOptional(string name, string destination)
        {
            if (File.Exists(destination) || Directory.Exists(destination)) return;
            using (var bundled = typeof(LarpCityExtras).Assembly.GetManifestResourceStream(ResourcePrefix + name))
            {
                if (bundled != null)
                {
                    LocalFiles.WriteNew(destination, bundled.CopyTo);
                    return;
                }
            }
            var source = Path.Combine(assets, name);
            if (!UnsafeDirectory(assets) && File.Exists(source) && !Linked(source))
                File.Copy(source, destination);
        }
    }

    internal sealed partial class LauncherWindow
    {
        private const int TrainerTab = 7;
        private TextBlock trainerStatus;
        private Button enableTrainer, disableTrainer, trainerConfig, trainerLog, trainerVehicles;

        private LarpCityExtras Extras { get { return new LarpCityExtras(game.Root, AppDomain.CurrentDomain.BaseDirectory); } }

        private UIElement TrainerPane()
        {
            var body = new StackPanel();
            body.Children.Add(ModList());
            var trainer = new StackPanel();
            trainer.Children.Add(HomeText(UiText.T("GHST 中文修改器"), 18, "Text", true));
            string trainerVersion = LarpCityExtras.HasBundledTrainer
                ? EditorField.L("v0.6.0 · 内置 · 支持自瞄", "v0.6.0 · Built in · Aim assist")
                : UiText.T("v0.6.0 · 约 1.2 MB · 支持自瞄");
            var version = HomeText(trainerVersion, 12, "Muted");
            version.Margin = new Thickness(0, 3, 0, 0);
            trainer.Children.Add(version);
            trainerStatus = HomeText("", 13, "AccentInk", true);
            trainerStatus.Margin = new Thickness(0, 7, 0, 10);
            trainer.Children.Add(trainerStatus);
            trainer.Children.Add(HomeText(UiText.T("启用后，修改器 DLL 和配置位于游戏目录的 mods 文件夹。下次启动游戏时加载，启停在本地完成。"), 13, "Muted"));

            var shortcuts = HomeText(UiText.T("默认热键"), 13, "Text", true);
            shortcuts.Margin = new Thickness(0, 11, 0, 3);
            trainer.Children.Add(shortcuts);
            trainer.Children.Add(HomeText(UiText.T("F4 打开菜单 · F7 切换自瞄 · F5 生成载具 · F6 发放装备 · Shift+F10 切换无敌 · Ctrl+F11 生成同伴"), 13, "Text"));

            var aim = HomeText(UiText.T("开启自瞄后，按住鼠标右键或手柄 LT 才会锁定视野内的可见目标。默认距离 60 米、视角 25°、跟枪速度 5，可在「F4 → 玩家 → 自瞄」调整。"), 13, "Muted");
            aim.Margin = new Thickness(0, 8, 0, 0);
            trainer.Children.Add(aim);
            var saves = HomeText(EditorField.L("修改器用于单人剧情模式。开启金钱修改时自动备份当前存档。", "Use the trainer in story mode. Enabling money changes backs up the active save first."), 13, "Muted");
            saves.Margin = new Thickness(0, 5, 0, 0);
            trainer.Children.Add(saves);

            var actions = new WrapPanel { Margin = new Thickness(0, 13, 0, 0) };
            enableTrainer = Button(UiText.T("启用修改器"), delegate { ToggleTrainer(true); }, "Primary");
            disableTrainer = Button(UiText.T("关闭修改器"), delegate { ToggleTrainer(false); });
            trainerConfig = Button(UiText.T("打开修改器设置"), EditTrainer);
            trainerVehicles = Button(EditorField.L("编辑载具列表", "Edit vehicle list"), EditVehicles);
            trainerLog = Button(UiText.T("查看修改器日志"), delegate { Open(Extras.LogPath, false); });
            foreach (var button in new[] { enableTrainer, disableTrainer, trainerConfig, trainerVehicles, trainerLog })
            {
                button.Margin = new Thickness(0, 0, 8, 4);
                actions.Children.Add(button);
            }
            trainer.Children.Add(actions);
            body.Children.Add(Card(trainer, new Thickness(16), new Thickness(0, 0, 7, 12)));
            return Scroll(body);
        }

        private void RefreshTrainerControls()
        {
            if (tab != TrainerTab || trainerStatus == null) return;
            var extras = Extras;
            var state = TrainerStatus.Conflict;
            string problem = null;
            try { state = extras.ReadTrainer(); }
            catch (IOException e) { problem = e.Message; }
            catch (UnauthorizedAccessException e) { problem = e.Message; }
            bool missing = state == TrainerStatus.Available && !extras.HasPackage;
            trainerStatus.Text = problem ?? UiText.T(
                state == TrainerStatus.Enabled ? "已启用" :
                state == TrainerStatus.Disabled ? "已关闭，配置已保留" :
                state == TrainerStatus.Conflict ? "发现另一版 GHST、重复文件或链接目录，请先检查 mods 和 mods-off。" :
                missing ? "缺少 LarpCityExtras 里的修改器文件" : "可启用");
            if (missing && problem == null)
                trainerStatus.Text = EditorField.L(
                    "请将兼容的 GHST 文件放到启动器旁的 LarpCityExtras 文件夹。",
                    "Place the compatible GHST files in LarpCityExtras beside the launcher.");
            trainerStatus.Foreground = Brush(state == TrainerStatus.Conflict ? "Error" : "AccentInk");
            bool idle = !busy && !updating && !backingUpSave;
            enableTrainer.IsEnabled = idle && !missing &&
                (state == TrainerStatus.Available || state == TrainerStatus.Disabled);
            disableTrainer.IsEnabled = idle && state == TrainerStatus.Enabled;
            trainerConfig.IsEnabled = idle && File.Exists(extras.ConfigPath);
            trainerVehicles.IsEnabled = idle && Directory.Exists(Path.GetDirectoryName(extras.VehicleListPath));
            trainerLog.IsEnabled = File.Exists(extras.LogPath);
            FillMods();
        }

        private void ToggleTrainer(bool enabled)
        {
            RequireIdle();
            if (updating || backingUpSave) return;
            try
            {
                game.EditModFiles(() =>
                {
                    if (enabled) BackupBeforeTrainer(false);
                    Extras.SetTrainer(enabled);
                });
                Say(UiText.T(enabled ? "修改器将在下次启动时加载。进入剧情模式后按 F4。" :
                    "下次启动时关闭修改器，配置已保留。"), false);
            }
            finally { RefreshTrainerControls(); }
        }
    }
}
