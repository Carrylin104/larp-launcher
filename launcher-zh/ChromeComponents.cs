using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace LarpLauncher
{
    internal sealed partial class LauncherWindow
    {
        private static readonly FontFamily MonoFont = new FontFamily("Cascadia Code, Consolas, Microsoft YaHei UI");
        private readonly TextBlock[] railBadges = new TextBlock[8];
        private TextBlock topBreadcrumb, topRuntimeBadge, dockSeriesBadge;
        private Border topBarPlate, footerOuterPlate;
        private TextBlock kpiFpsVal, kpiFpsSub, kpiP99Val, kpiP99Sub, kpiVramVal, kpiVramSub, kpiVramPct, kpiCacheVal;
        private ProgressBar kpiVramBar;

        private static void Detach(UIElement element)
        {
            if (element == null) return;
            var parent = VisualTreeHelper.GetParent(element) ?? LogicalTreeHelper.GetParent(element);
            var panel = parent as Panel;
            if (panel != null) { panel.Children.Remove(element); return; }
            var decorator = parent as Decorator;
            if (decorator != null) { decorator.Child = null; return; }
            var contentControl = parent as ContentControl;
            if (contentControl != null) contentControl.Content = null;
        }

        private Border KbdBadge(string keys, bool onPrimary = false)
        {
            var label = new TextBlock
            {
                Text = keys,
                FontFamily = MonoFont,
                FontSize = 10,
                Foreground = Brush(onPrimary ? "OnAccent" : "Muted"),
                VerticalAlignment = VerticalAlignment.Center
            };
            return new Border
            {
                Child = label,
                Background = onPrimary ? new SolidColorBrush(Color.FromArgb(28, 0, 0, 0)) : Brush("Canvas"),
                BorderBrush = onPrimary ? new SolidColorBrush(Color.FromArgb(58, 0, 0, 0)) : Brush("ControlBorder"),
                BorderThickness = new Thickness(1, 1, 1, 1.5),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(5, 1, 5, 1),
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private Border PillBadge(string text, string foregroundKey, string backgroundKey, string borderKey, out TextBlock textBlock)
        {
            textBlock = new TextBlock
            {
                Text = text,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush(foregroundKey),
                VerticalAlignment = VerticalAlignment.Center
            };
            return new Border
            {
                Child = textBlock,
                Background = Brush(backgroundKey),
                BorderBrush = Brush(borderKey),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(7, 2, 7, 2),
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private Border SpecChip(string text, out TextBlock textBlock)
        {
            textBlock = new TextBlock
            {
                Text = text,
                FontFamily = MonoFont,
                FontSize = 10.5,
                Foreground = Brush("Muted"),
                VerticalAlignment = VerticalAlignment.Center
            };
            return new Border
            {
                Child = textBlock,
                Background = Brush("Canvas"),
                BorderBrush = Brush("Rule"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(0, 0, 5, 3)
            };
        }

        private FrameworkElement ButtonWithKbd(string caption, string kbd, bool primary)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            panel.Children.Add(new TextBlock
            {
                Text = caption,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 7, 0)
            });
            panel.Children.Add(KbdBadge(kbd, primary));
            return panel;
        }

        private FrameworkElement NavIcon(string data)
        {
            var icon = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(data),
                StrokeThickness = 1.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 14,
                Height = 14,
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 9, 0)
            };
            icon.SetBinding(Shape.StrokeProperty, new Binding("Foreground")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1)
            });
            return icon;
        }

        private Button BuildRailNavItem(int index, string label, string iconData, string initialBadge)
        {
            var row = new DockPanel { LastChildFill = true };
            TextBlock badge = null;
            if (initialBadge != null)
            {
                badge = new TextBlock
                {
                    Text = initialBadge,
                    FontFamily = MonoFont,
                    FontSize = 10,
                    Foreground = Brush("Muted"),
                    VerticalAlignment = VerticalAlignment.Center
                };
                var badgeBox = new Border
                {
                    Child = badge,
                    Background = Brush("Input"),
                    BorderBrush = Brush("Rule"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(5, 1, 5, 1),
                    Margin = new Thickness(6, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                DockPanel.SetDock(badgeBox, Dock.Right);
                row.Children.Add(badgeBox);
                railBadges[index] = badge;
            }
            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(NavIcon(iconData));
            left.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            row.Children.Add(left);

            var button = Button("", delegate { SelectTab(index); }, "RailNav");
            button.Content = row;
            if (index == 1) button.ToolTip = UiText.T("搜索和筛选画面参数 (Ctrl+F)");
            AutomationProperties.SetName(button, label);
            AutomationProperties.SetAutomationId(button, "LauncherTab" + index.ToString(CultureInfo.InvariantCulture));
            return button;
        }

        private Border KpiTile(string caption, out TextBlock valueText, out TextBlock subText, out ProgressBar meter, out TextBlock rightText, UIElement rightAction)
        {
            var stack = new StackPanel();
            var head = new DockPanel { LastChildFill = true };
            rightText = null;
            if (rightAction != null)
            {
                DockPanel.SetDock(rightAction, Dock.Right);
                head.Children.Add(rightAction);
            }
            else
            {
                rightText = new TextBlock
                {
                    Text = "",
                    FontFamily = MonoFont,
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Brush("AccentInk"),
                    VerticalAlignment = VerticalAlignment.Center
                };
                DockPanel.SetDock(rightText, Dock.Right);
                head.Children.Add(rightText);
            }
            head.Children.Add(new TextBlock
            {
                Text = caption,
                FontSize = 11.5,
                Foreground = Brush("Muted"),
                VerticalAlignment = VerticalAlignment.Center
            });
            stack.Children.Add(head);

            valueText = new TextBlock
            {
                Text = "—",
                FontFamily = MonoFont,
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush("Text"),
                Margin = new Thickness(0, 4, 0, 2),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            stack.Children.Add(valueText);

            meter = new ProgressBar
            {
                Height = 4,
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Margin = new Thickness(0, 3, 0, 3),
                Visibility = Visibility.Collapsed
            };
            stack.Children.Add(meter);

            subText = new TextBlock
            {
                Text = "",
                FontFamily = MonoFont,
                FontSize = 10.5,
                Foreground = Brush("Muted"),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            stack.Children.Add(subText);

            return new Border
            {
                Child = stack,
                Background = Brush("Surface"),
                BorderBrush = Brush("Rule"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 8, 8)
            };
        }

        private void UpdateChromeMetadata()
        {
            if (dockSeriesBadge != null && console != null)
                dockSeriesBadge.Text = console.SelectedIndex == 1 ? "Series S" : "Series X";
            if (topRuntimeBadge != null)
            {
                topRuntimeBadge.Text = verifiedRuntimeTag != null
                    ? "●  " + verifiedRuntimeTag + " " + EditorField.L("已核验", "Verified")
                    : installedFingerprint == null
                        ? "●  " + EditorField.L("未检测到运行库", "Runtime missing")
                        : "●  " + (installedLabel ?? EditorField.L("未核验运行库", "Unverified build"));
                topRuntimeBadge.Foreground = Brush(verifiedRuntimeTag != null ? "Success" : "Muted");
            }
            if (railBadges[1] != null) railBadges[1].Text = options.Count.ToString(CultureInfo.InvariantCulture);
            if (railBadges[3] != null) railBadges[3].Text = verifiedRuntimeTag ?? (installedLabel ?? "—");
            if (railBadges[4] != null && profiles != null) railBadges[4].Text = profiles.Length.ToString(CultureInfo.InvariantCulture);
            if (railBadges[5] != null) railBadges[5].Text = ThemeNames.Length.ToString(CultureInfo.InvariantCulture);
            if (railBadges[TrainerTab] != null)
            {
                try
                {
                    int activeMods = 0;
                    foreach (var m in game.ReadMods()) if (m.Active) activeMods++;
                    railBadges[TrainerTab].Text = activeMods.ToString(CultureInfo.InvariantCulture);
                }
                catch { railBadges[TrainerTab].Text = "—"; }
            }
        }
    }
}
