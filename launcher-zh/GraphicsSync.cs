using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace LarpLauncher
{
    internal sealed class SyncedGraphicsOption
    {
        internal GraphicsOption Option;
        internal string Before, After;
    }

    internal sealed partial class LauncherWindow
    {
        private IniDocument graphicsAtLaunch;
        private string syncedGraphicsPath;
        private List<SyncedGraphicsOption> syncedGraphics = new List<SyncedGraphicsOption>();
        private readonly HashSet<string> graphicsConflicts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        internal static List<SyncedGraphicsOption> GraphicsChanges(IEnumerable<GraphicsOption> catalog, IniDocument before, IniDocument after)
        {
            return catalog.Select(option => new SyncedGraphicsOption {
                Option = option, Before = before.Get(option.Key), After = after.Get(option.Key)
            }).Where(change => !GraphicsValueEquals(change.Before, change.After)).ToList();
        }

        private static bool GraphicsValueEquals(string a, string b)
        {
            return String.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        private void SyncGraphicsAfterGame()
        {
            var before = graphicsAtLaunch;
            graphicsAtLaunch = null;
            if (before == null || !GraphicsValueEquals(before.SourcePath, game.SettingsPath) ||
                !GraphicsValueEquals(baseline.SourcePath, before.SourcePath)) return;
            var current = game.ReadGraphics();
            if (String.Equals(baseline.Original, current.Original, StringComparison.Ordinal)) return;

            syncedGraphicsPath = current.SourcePath;
            syncedGraphics = GraphicsChanges(options, before, current);
            // Check the draft's baseline too, including edits made before this session attached.
            foreach (var change in GraphicsChanges(options, baseline, current))
            {
                string key = change.Option.Key, draft;
                if (!pending.TryGetValue(key, out draft)) continue;
                if (GraphicsValueEquals(draft, change.After))
                {
                    pending.Remove(key);
                    graphicsConflicts.Remove(key);
                }
                else graphicsConflicts.Add(key);
            }
            baseline = current;
            if (tab == 0 || tab == 1) SelectTab(tab);
            else UpdateControls();
        }

        private void AddGraphicsSyncSummary(Panel panel)
        {
            if (!GraphicsValueEquals(syncedGraphicsPath, baseline.SourcePath) || syncedGraphics.Count == 0) return;
            var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            row.Children.Add(HomeText(String.Format(EditorField.L("已同步 {0} 项游戏内画面设置", "Synced {0} in-game graphics settings"),
                syncedGraphics.Count), 13, "AccentInk", true));
            AddTool(row, EditorField.L("查看改动", "View changes"), ShowSyncedGraphics);
            panel.Children.Add(row);
        }

        private void ShowSyncedGraphics()
        {
            var title = EditorField.L("游戏内画面设置改动", "In-game graphics changes");
            var dialog = SessionDialog(title, 650, 465);
            var layout = DialogLayout(dialog);
            Add(layout, HomeText(title, 20, "Text", true), 0);
            var items = new StackPanel { Margin = new Thickness(0, 12, 10, 8) };
            foreach (var change in syncedGraphics)
            {
                string value = Display(change.Before) + "  →  " + Display(change.After);
                string draft;
                if (graphicsConflicts.Contains(change.Option.Key) && pending.TryGetValue(change.Option.Key, out draft))
                    value += "\n" + EditorField.L("启动器草稿 ", "Launcher draft ") + Display(draft);
                items.Children.Add(HomeText(change.Option.Name, 13, "Text", true));
                var detail = HomeText(value, 12, "Muted");
                detail.Margin = new Thickness(0, 2, 0, 9);
                items.Children.Add(detail);
            }
            if (graphicsConflicts.Any(key => pending.ContainsKey(key)))
                items.Children.Add(HomeText(EditorField.L("保存时可选择保留游戏内设置或启动器草稿。",
                    "Choose between the in-game settings and the launcher draft when you save."), 12, "AccentInk"));
            Add(layout, Scroll(items), 1);
            var close = Button(EditorField.L("关闭", "Close"), dialog.Close, "SubtleBtn");
            close.IsCancel = true;
            close.HorizontalAlignment = HorizontalAlignment.Right;
            Add(layout, close, 2);
            dialog.ShowDialog();
        }

        private IDictionary<string, string> ResolveGraphicsConflicts()
        {
            if (graphicsConflicts.Count == 0) return pending;
            var result = new Dictionary<string, string>(pending);
            foreach (var option in options.Where(item => graphicsConflicts.Contains(item.Key)))
            {
                string draft;
                if (!result.TryGetValue(option.Key, out draft)) continue;
                string gameValue = baseline.Get(option.Key);
                if (GraphicsValueEquals(draft, gameValue)) { result.Remove(option.Key); continue; }
                string note = String.Format(EditorField.L(
                    "游戏内设置 · {0}\n启动器草稿 · {1}\n\n选「是」保留启动器草稿，选「否」保留游戏内设置。",
                    "In-game setting · {0}\nLauncher draft · {1}\n\nChoose Yes to keep the launcher draft or No to keep the in-game setting."),
                    Display(gameValue), Display(draft));
                var choice = MessageBox.Show(this, note, option.Name, MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
                if (choice == MessageBoxResult.Cancel) throw new OperationCanceledException();
                if (choice == MessageBoxResult.No) result.Remove(option.Key);
            }
            return result;
        }
    }
}
