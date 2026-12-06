using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Microsoft.Win32;

namespace AuraBarStudio
{
    public class MusicPlayerPickerWindow : Window
    {
        private readonly AppConfig _cfg;
        private readonly Action<InstalledMusicApp, bool> _onChosen;
        private readonly Action<string> _statusCallback;
        private CheckBox _rememberChk;
        private bool _pickingFile = false;
        private bool _completed = false;

        public MusicPlayerPickerWindow(
            AppConfig cfg,
            List<InstalledMusicApp> apps,
            Rect anchorDockRect,
            Action<InstalledMusicApp, bool> onChosen,
            Action<string> statusCallback)
        {
            _cfg = cfg;
            _onChosen = onChosen;
            _statusCallback = statusCallback;

            Title = "选择音乐软件";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.Height;
            Width = 348;

            BuildUi(apps ?? new List<InstalledMusicApp>());
            PositionNearAnchor(anchorDockRect);

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    CloseSafely();
                }
            };
            Deactivated += delegate
            {
                if (!_pickingFile && !_completed)
                {
                    CloseSafely();
                }
            };
        }

        private void CloseSafely()
        {
            if (_completed) return;
            _completed = true;
            try { Close(); } catch { }
        }

        private void BuildUi(List<InstalledMusicApp> apps)
        {
            ThemePalette pal = ThemeManager.GetPalette(_cfg.ThemeId);

            Border outer = new Border();
            outer.Margin = new Thickness(12);
            outer.CornerRadius = new CornerRadius(14);
            outer.Background = ThemeManager.Brush(pal.BgSurface);
            outer.BorderBrush = ThemeManager.Brush(pal.BorderStrong);
            outer.BorderThickness = new Thickness(1);
            outer.Padding = new Thickness(14, 12, 14, 12);
            outer.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 20,
                ShadowDepth = 4,
                Opacity = pal.IsLight ? 0.18 : 0.45
            };

            StackPanel root = new StackPanel();

            // Header
            StackPanel hdr = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            Border icoWrap = new Border
            {
                Width = 32,
                Height = 32,
                CornerRadius = new CornerRadius(9),
                Background = ThemeManager.Brush(pal.BgActive),
                Margin = new Thickness(0, 0, 10, 0)
            };
            icoWrap.Child = VectorIcons.BuildNavIcon("music", 16, ThemeManager.Brush(pal.Brand));
            hdr.Children.Add(icoWrap);

            StackPanel hdrText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            hdrText.Children.Add(new TextBlock
            {
                Text = "当前未播放音乐 · 请选择播放器",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Brush(pal.TextPrimary)
            });
            hdrText.Children.Add(new TextBlock
            {
                Text = string.Format("已自动检索本机 {0} 个可用音乐应用，点击启动：", apps.Count),
                FontSize = 11,
                Foreground = ThemeManager.Brush(pal.TextMuted),
                Margin = new Thickness(0, 1, 0, 0)
            });
            hdr.Children.Add(hdrText);
            root.Children.Add(hdr);

            // Apps scroll list
            ScrollViewer sv = new ScrollViewer();
            sv.MaxHeight = 240;
            sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            sv.Margin = new Thickness(0, 2, 0, 8);

            StackPanel listCol = new StackPanel();
            for (int i = 0; i < apps.Count; i++)
            {
                InstalledMusicApp app = apps[i];
                listCol.Children.Add(BuildAppRow(app, pal));
            }
            sv.Content = listCol;
            root.Children.Add(sv);

            // Remember default checkbox
            _rememberChk = new CheckBox
            {
                Content = "设为默认播放器（下次无音乐时点击直接启动）",
                IsChecked = false,
                FontSize = 11.5,
                Foreground = ThemeManager.Brush(pal.TextSecondary),
                Margin = new Thickness(0, 2, 0, 10)
            };
            root.Children.Add(_rememberChk);

            // Footer buttons
            Grid footer = new Grid();
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Button bBrowse = MakeFooterButton("浏览其他音乐软件 (.exe)", pal, true);
            bBrowse.HorizontalAlignment = HorizontalAlignment.Left;
            bBrowse.Click += delegate
            {
                _pickingFile = true;
                try
                {
                    OpenFileDialog dlg = new OpenFileDialog();
                    dlg.Title = "选择本机音乐播放器程序";
                    dlg.Filter = "应用程序|*.exe|所有文件|*.*";
                    if (dlg.ShowDialog(this) == true && !string.IsNullOrEmpty(dlg.FileName))
                    {
                        InstalledMusicApp custom = new InstalledMusicApp();
                        custom.Name = System.IO.Path.GetFileNameWithoutExtension(dlg.FileName);
                        custom.ExecutablePath = dlg.FileName;
                        custom.Arguments = "";
                        custom.SourceHint = "手动选择";
                        bool remember = (_rememberChk.IsChecked == true);
                        _completed = true;
                        if (_onChosen != null) _onChosen(custom, remember);
                        Close();
                    }
                }
                finally
                {
                    _pickingFile = false;
                }
            };
            Grid.SetColumn(bBrowse, 0);
            footer.Children.Add(bBrowse);

            Button bCancel = MakeFooterButton("取消", pal, false);
            bCancel.Margin = new Thickness(8, 0, 0, 0);
            bCancel.Click += delegate { CloseSafely(); };
            Grid.SetColumn(bCancel, 1);
            footer.Children.Add(bCancel);

            root.Children.Add(footer);
            outer.Child = root;
            Content = outer;
        }

        private Border BuildAppRow(InstalledMusicApp app, ThemePalette pal)
        {
            Border row = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                BorderBrush = ThemeManager.Brush(pal.Border),
                Background = ThemeManager.Brush(pal.BgSurface2),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 6),
                Cursor = Cursors.Hand
            };

            Grid rg = new Grid();
            rg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            FrameworkElement tile;
            if (!string.IsNullOrEmpty(app.ExecutablePath) && !app.ExecutablePath.EndsWith(":", StringComparison.Ordinal))
            {
                tile = VectorIcons.BuildAppTile("custom", app.ExecutablePath, 28);
            }
            else
            {
                Border mt = new Border
                {
                    Width = 28,
                    Height = 28,
                    CornerRadius = new CornerRadius(7),
                    Background = new LinearGradientBrush(pal.Brand3, pal.Brand, new Point(0, 0), new Point(1, 1))
                };
                mt.Child = VectorIcons.BuildNavIcon("music", 14, Brushes.White);
                tile = mt;
            }
            Grid.SetColumn(tile, 0);
            rg.Children.Add(tile);

            StackPanel info = new StackPanel { Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock
            {
                Text = app.Name,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Brush(pal.TextPrimary),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            info.Children.Add(new TextBlock
            {
                Text = app.SourceHint,
                FontSize = 10,
                Foreground = ThemeManager.Brush(pal.TextMuted),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            Grid.SetColumn(info, 1);
            rg.Children.Add(info);

            FrameworkElement go = VectorIcons.BuildNavIcon("play", 12, ThemeManager.Brush(pal.Brand));
            go.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(go, 2);
            rg.Children.Add(go);

            row.Child = rg;

            row.MouseEnter += delegate
            {
                row.Background = ThemeManager.Brush(pal.BgActive);
                row.BorderBrush = ThemeManager.Brush(pal.BorderGlow);
            };
            row.MouseLeave += delegate
            {
                row.Background = ThemeManager.Brush(pal.BgSurface2);
                row.BorderBrush = ThemeManager.Brush(pal.Border);
            };
            row.MouseLeftButtonUp += delegate
            {
                bool remember = (_rememberChk != null && _rememberChk.IsChecked == true);
                _completed = true;
                if (_onChosen != null) _onChosen(app, remember);
                try { Close(); } catch { }
            };
            return row;
        }

        private Button MakeFooterButton(string text, ThemePalette pal, bool accent)
        {
            Button btn = new Button
            {
                Content = text,
                FontSize = 11.5,
                Cursor = Cursors.Hand,
                Foreground = ThemeManager.Brush(accent ? pal.Brand : pal.TextSecondary)
            };
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            bd.SetValue(Border.BackgroundProperty, ThemeManager.Brush(pal.BgSurface2));
            bd.SetValue(Border.BorderBrushProperty, ThemeManager.Brush(pal.Border));
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            bd.SetValue(Border.PaddingProperty, new Thickness(10, 5, 10, 5));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            Trigger hov = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hov.Setters.Add(new Setter(Border.BackgroundProperty, ThemeManager.Brush(pal.BgHover), "bd"));
            tpl.Triggers.Add(hov);
            btn.Template = tpl;
            return btn;
        }

        private void PositionNearAnchor(Rect anchor)
        {
            UpdateLayout();
            Measure(new Size(Width, double.PositiveInfinity));
            double estH = DesiredSize.Height > 40 ? DesiredSize.Height : 320;
            Rect wa = SystemParameters.WorkArea;

            double x = anchor.Left;
            double y = anchor.Bottom + 4;

            if (_cfg.DockEdgeMode == "LeftEdge")
            {
                x = anchor.Right + 6;
                y = anchor.Top + 16;
            }
            else if (_cfg.DockEdgeMode == "RightEdge")
            {
                x = anchor.Left - Width - 6;
                y = anchor.Top + 16;
            }
            else if (anchor.Top > wa.Top + wa.Height * 0.55)
            {
                y = anchor.Top - estH - 4;
            }

            Left = Math.Max(wa.Left + 6, Math.Min(wa.Right - Width - 6, x));
            Top = Math.Max(wa.Top + 6, Math.Min(wa.Bottom - estH - 6, y));
        }
    }
}
