using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace LarpLauncher
{
    internal sealed partial class LauncherWindow
    {
        private Border setupGuide;
        private TextBlock setupGame, setupRuntime, setupPreflight;
        private Button setupGameAction, setupRuntimeAction, setupPrimary;
        private bool setupRequested, setupDismissed;
        private bool? lastSetupCheck;

        private Border BuildSetupGuide()
        {
            var body = new StackPanel();
            body.Children.Add(HomeText(EditorField.L("启动准备", "Launch setup"), 17, "Text", true));
            AddSetupStep(body, "1", EditorField.L("找到游戏目录", "Locate the game"), EditorField.L("选择目录", "Choose folder"),
                PickGame, out setupGame, out setupGameAction);
            AddSetupStep(body, "2", EditorField.L("识别或导入运行库", "Detect or import the runtime"), EditorField.L("导入运行库", "Import runtime"),
                OpenRuntimeSetup, out setupRuntime, out setupRuntimeAction);
            AddSetupStep(body, "3", EditorField.L("完成启动预检", "Run the preflight check"), EditorField.L("开始预检", "Run preflight"),
                CheckLaunchAction, out setupPreflight, out setupPrimary);
            var tools = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            AddTool(tools, EditorField.L("自动查找与快捷安装", "Find folders & quick install"), OpenQuickInstallManual);
            AddTool(tools, EditorField.L("收起引导", "Hide setup"), delegate { setupRequested = false; setupDismissed = true; RefreshSetupGuide(); });
            body.Children.Add(tools);
            var card = Card(body, new Thickness(15, 12, 15, 10), new Thickness(0, 0, 0, 12));
            AutomationProperties.SetAutomationId(card, "FusionSetupGuide");
            return card;
        }

        private void AddSetupStep(Panel body, string number, string label, string actionText, Action action, out TextBlock detail, out Button button)
        {
            var row = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 8, 0, 0) };
            button = Button(actionText, action, "SubtleBtn");
            button.VerticalAlignment = VerticalAlignment.Center;
            button.Margin = new Thickness(10, 0, 0, 0);
            DockPanel.SetDock(button, Dock.Right);
            row.Children.Add(button);
            var index = Text(number, 12, "AccentInk", true);
            index.FontFamily = TelemetryFont;
            index.Width = 23;
            index.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(index);
            var labels = new StackPanel();
            labels.Children.Add(Text(label, 12, "Text", true));
            detail = Text("", 11, "Muted");
            detail.TextTrimming = TextTrimming.CharacterEllipsis;
            labels.Children.Add(detail);
            row.Children.Add(labels);
            body.Children.Add(row);
        }

        private void RefreshSetupGuide()
        {
            if (setupGuide == null || tab != HomeTab) return;
            setupGuide.Visibility = setupRequested || (!setupDismissed && (!launchReady || lastSetupCheck == false))
                ? Visibility.Visible : Visibility.Collapsed;
            setupGame.Text = gameReady ? gameDirectory : EditorField.L("定位到包含 GTA VI 主程序的文件夹", "Select the folder that contains the GTA VI executable");
            setupGame.ToolTip = setupGame.Text;
            setupRuntime.Text = runtimeReady
                ? (verifiedRuntimeTag ?? StableWindows.Describe(detectedScript)) + "  " + EditorField.L("已识别", "Detected")
                : EditorField.L("等待已核验的运行库和配套启动脚本", "Waiting for a verified runtime and companion launch script");
            setupRuntime.ToolTip = setupRuntime.Text;
            setupPreflight.Text = lastSetupCheck == true ? EditorField.L("上次启动预检通过", "Last preflight passed")
                : lastSetupCheck == false ? EditorField.L("上次预检有待处理项", "Last preflight found issues")
                : EditorField.L("检查游戏、运行库、存档与启动选项", "Check the game, runtime, save and launch options");
            setupGameAction.IsEnabled = !busy && !updating;
            setupRuntimeAction.Content = runtimeReady ? EditorField.L("版本管理", "Manage versions")
                : EditorField.L("下载或导入 Larp", "Get Larp");
            setupRuntimeAction.IsEnabled = !busy && !updating && !checkingReleases;
            setupPrimary.IsEnabled = !busy && !updating && gameReady && runtimeReady;
        }
    }
}
