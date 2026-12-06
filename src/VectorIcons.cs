using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace AuraBarStudio
{
    public static class VectorIcons
    {
        private static readonly Dictionary<string, string> NavGeometries = new Dictionary<string, string>
        {
            { "overview", "M4,4 H10 V10 H4 Z M14,4 H20 V10 H14 Z M4,14 H10 V20 H4 Z M14,14 H20 V20 H14 Z" },
            { "taskbar",  "M3,6 C3,4.8 3.8,4 5,4 H19 C20.2,4 21,4.8 21,6 V18 C21,19.2 20.2,20 19,20 H5 C3.8,20 3,19.2 3,18 Z M6,15.5 H18 M8,15.5 V17.5" },
            { "icons",    "M12,3 L14.4,8.6 L20,11 L14.4,13.4 L12,19 L9.6,13.4 L4,11 L9.6,8.6 Z M18.5,16.5 L19.5,18.5 L21.5,19.5 L19.5,20.5 L18.5,22.5 L17.5,20.5 L15.5,19.5 L17.5,18.5 Z" },
            { "memory",   "M7,7 H17 V17 H7 Z M9,2 V5 M15,2 V5 M9,19 V22 M15,19 V22 M2,9 H5 M2,15 H5 M19,9 H22 M19,15 H22 M10.5,10.5 H13.5 V13.5 H10.5 Z" },
            { "update",   "M12,3 V14 M7.5,8.5 L12,3 L16.5,8.5 M4,16 V18 C4,19.5 5,20.5 6.5,20.5 H17.5 C19,20.5 20,19.5 20,18 V16" },
            { "theme",    "M12,3 C7,3 3,7 3,12 C3,17 7,21 12,21 C13.2,21 14,20.2 14,19 C14,18.4 13.8,17.9 13.5,17.5 C13.2,17.1 13,16.6 13,16 C13,15 13.8,14 15,14 H17 C19.5,14 21,12.2 21,9.8 C21,6 17,3 12,3 Z" },
            { "check",    "M5,13 L9.5,17.5 L19,7.5" },
            { "chevron",  "M6,9 L12,15 L18,9" },
            { "close",    "M6,6 L18,18 M18,6 L6,18" },
            { "minimize", "M5,12 H19" },
            { "plus",     "M12,5 V19 M5,12 H19" },
            { "trash",    "M4,7 H20 M9,7 V4 H15 V7 M6,7 L7,20 H17 L18,7" },
            { "clock",    "M12,3 A9,9 0 1 1 11.99,3 Z M12,7 V12 L15.5,14" },
            { "bolt",     "M13,2 L4,14 H11 L10,22 L20,10 H13 Z" },
            { "play",     "M7,5 L19,12 L7,19 Z" },
            { "pause",    "M7,5 H10.5 V19 H7 Z M13.5,5 H17 V19 H13.5 Z" },
            { "studio",   "M4,7.5 C4,5.6 5.6,4 7.5,4 H16.5 C18.4,4 20,5.6 20,7.5 V16.5 C20,18.4 18.4,20 16.5,20 H7.5 C5.6,20 4,18.4 4,16.5 Z M7.5,15 H16.5 M12,8 A1.6,1.6 0 1 1 11.99,8 Z" },
            { "music",    "M9,18 V6 L19,4 V16 M9,18 A2.5,2.5 0 1 1 6.5,15.5 A2.5,2.5 0 0 1 9,18 Z M19,16 A2.5,2.5 0 1 1 16.5,13.5 A2.5,2.5 0 0 1 19,16 Z" },
            { "prev",     "M6,6 V18 M18,6 L9,12 L18,18 Z" },
            { "next",     "M18,6 V18 M6,6 L15,12 L6,18 Z" },
            { "grip",     "M9,6 A1,1 0 1 1 8.99,6 Z M15,6 A1,1 0 1 1 14.99,6 Z M9,12 A1,1 0 1 1 8.99,12 Z M15,12 A1,1 0 1 1 14.99,12 Z M9,18 A1,1 0 1 1 8.99,18 Z M15,18 A1,1 0 1 1 14.99,18 Z" },
            { "lock",     "M6,11 H18 V20 H6 Z M8,11 V8 A4,4 0 0 1 16,8 V11" },
            { "unlock",   "M6,11 H18 V20 H6 Z M8,11 V8 A4,4 0 0 1 15.5,6" },
            { "focus",    "M12,3 A9,9 0 1 0 21,12 M12,7 V12 L15.5,14 M17,3 L19,5 L22,2" },
            { "image",    "M4,6 C4,4.9 4.9,4 6,4 H18 C19.1,4 20,4.9 20,6 V18 C20,19.1 19.1,20 18,20 H6 C4.9,20 4,19.1 4,18 Z M4,16 L9,11 L13,15 L16,12 L20,16 M9,8.5 A1.2,1.2 0 1 1 8.99,8.5 Z" },
            { "video",    "M3,7 C3,5.9 3.9,5 5,5 H14 C15.1,5 16,5.9 16,7 V17 C16,18.1 15.1,19 14,19 H5 C3.9,19 3,18.1 3,17 Z M16,10 L21,7 V17 L16,14 Z" },
            { "calendar", "M4,6 H20 V20 H4 Z M4,10 H20 M8,3 V6 M16,3 V6 M8,14 H10 M12,14 H14 M16,14 H17" },
            { "copy",     "M9,9 H19 V19 H9 Z M5,15 H4 V5 H14 V6" },
            { "sparkles", "M12,3 L13.8,8.2 L19,10 L13.8,11.8 L12,17 L10.2,11.8 L5,10 L10.2,8.2 Z M18.5,15.5 L19.3,17.7 L21.5,18.5 L19.3,19.3 L18.5,21.5 L17.7,19.3 L15.5,18.5 L17.7,17.7 Z" },
            { "journal",  "M5,4 H17 C18.1,4 19,4.9 19,6 V18 C19,19.1 18.1,20 17,20 H5 C4.4,20 4,19.6 4,19 V5 C4,4.4 4.4,4 5,4 Z M8,8 H15 M8,12 H15 M8,16 H12" },
            { "maximize", "M5,5 H19 V19 H5 Z" },
            { "restore",  "M8,5 H19 V16 M5,8 H16 V19 H5 Z" },
            { "wallpaper","M3,6 C3,4.8 3.8,4 5,4 H19 C20.2,4 21,4.8 21,6 V16 C21,17.2 20.2,18 19,18 H5 C3.8,18 3,17.2 3,16 Z M4,15 L9,10 L13.5,14 L16.5,11.5 L21,15.5 M8,8.5 A1.3,1.3 0 1 1 7.99,8.5 Z M7,21 H17" },
            { "games",    "M6,8 H18 C20.2,8 21.5,9.5 21.5,12.5 L20.5,17 C20.2,18.2 19,19 17.8,19 C16.5,19 15.8,18.2 15,17 H9 C8.2,18.2 7.5,19 6.2,19 C5,19 3.8,18.2 3.5,17 L2.5,12.5 C2.5,9.5 3.8,8 6,8 Z M6.5,12 H10.5 M8.5,10 V14 M15.5,11 A0.8,0.8 0 1 1 15.49,11 Z M17.5,13 A0.8,0.8 0 1 1 17.49,13 Z" },
            { "undo",     "M9,14 L4,9 L9,4 M4,9 H14.5 C17.8,9 20,11.2 20,14.5 C20,17.8 17.8,20 14.5,20 H11" },
            { "refresh",  "M20,11 A8,8 0 1 0 18.2,17.2 M20,4 V11 H13" },
            { "star",     "M12,3 L14.8,8.8 L21,9.7 L16.5,14.1 L17.6,20.3 L12,17.3 L6.4,20.3 L7.5,14.1 L3,9.7 L9.2,8.8 Z" },
            { "wand",     "M4,20 L15,9 M12.5,6.5 L17.5,11.5 M18,3 L18.8,5.2 L21,6 L18.8,6.8 L18,9 L17.2,6.8 L15,6 L17.2,5.2 Z M7,4 L7.5,5.5 L9,6 L7.5,6.5 L7,8 L6.5,6.5 L5,6 L6.5,5.5 Z" },
            { "chat",     "M4,6 C4,4.9 4.9,4 6,4 H18 C19.1,4 20,4.9 20,6 V15 C20,16.1 19.1,17 18,17 H9 L5,21 V17 H6 C4.9,17 4,16.1 4,15 Z M8,9 H16 M8,12.5 H13" },
            { "heart",    "M12,20.5 L4.5,13.2 C2.6,11.3 2.6,8.2 4.5,6.3 C6.3,4.5 9.2,4.5 11,6.3 L12,7.3 L13,6.3 C14.8,4.5 17.7,4.5 19.5,6.3 C21.4,8.2 21.4,11.3 19.5,13.2 Z" },
            { "shield",   "M12,3 L19,6 V11.5 C19,16.2 16,19.8 12,21.5 C8,19.8 5,16.2 5,11.5 V6 Z M9.5,12 L11.5,14 L15,10" },
            { "key",      "M14.5,10.5 A4,4 0 1 1 10.5,6.5 A4,4 0 0 1 14.5,10.5 Z M13.3,13.3 L19,19 M16.5,16.5 L18.5,14.5 M14.5,18.5 L16.5,16.5" }
        };

        public static string[] GetAllKnownNavKeys()
        {
            List<string> list = new List<string>(NavGeometries.Keys);
            return list.ToArray();
        }

        public static Geometry GetNavGeometry(string key)
        {
            string data;
            if (!NavGeometries.TryGetValue(key ?? "overview", out data))
            {
                data = NavGeometries["overview"];
            }
            return Geometry.Parse(data);
        }

        public static System.Windows.Shapes.Path BuildNavIcon(string key, double size, System.Windows.Media.Brush strokeBrush)
        {
            System.Windows.Shapes.Path p = new System.Windows.Shapes.Path();
            p.Data = GetNavGeometry(key);
            p.Width = size;
            p.Height = size;
            p.Stretch = Stretch.Uniform;
            p.Stroke = strokeBrush;
            p.StrokeThickness = 1.75;
            p.StrokeStartLineCap = PenLineCap.Round;
            p.StrokeEndLineCap = PenLineCap.Round;
            p.StrokeLineJoin = PenLineJoin.Round;
            return p;
        }

        private static LinearGradientBrush Grad(string c1, string c2)
        {
            LinearGradientBrush g = new LinearGradientBrush(
                (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(c1),
                (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(c2),
                new System.Windows.Point(0, 0),
                new System.Windows.Point(1, 1));
            g.Freeze();
            return g;
        }

        private static BitmapImage _cachedStudioIcon;

        private static BitmapImage GetStudioBrandIcon()
        {
            if (_cachedStudioIcon != null) return _cachedStudioIcon;
            try
            {
                string png = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets\\hope_icon.png");
                if (File.Exists(png))
                {
                    BitmapImage bi = new BitmapImage();
                    bi.BeginInit();
                    bi.UriSource = new Uri(png);
                    bi.DecodePixelWidth = 128;
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.EndInit();
                    bi.Freeze();
                    _cachedStudioIcon = bi;
                    return bi;
                }
            }
            catch { }
            return null;
        }

        public static FrameworkElement BuildAppTile(string iconKey, string targetPath, double size)
        {
            if (iconKey == "studio")
            {
                BitmapImage brandBmp = GetStudioBrandIcon();
                if (brandBmp != null)
                {
                    System.Windows.Controls.Image img = new System.Windows.Controls.Image();
                    img.Source = brandBmp;
                    img.Width = size;
                    img.Height = size;
                    img.Stretch = Stretch.Uniform;
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    return img;
                }
            }
            if (iconKey == "custom" && !string.IsNullOrEmpty(targetPath))
            {
                FrameworkElement native = TryBuildNativeFileTile(targetPath, size);
                if (native != null) return native;
            }

            string topCol = "#334155";
            string botCol = "#0F172A";
            if (iconKey == "explorer") { topCol = "#FBBF24"; botCol = "#D97706"; }
            else if (iconKey == "browser") { topCol = "#38BDF8"; botCol = "#2563EB"; }
            else if (iconKey == "terminal") { topCol = "#1E293B"; botCol = "#020617"; }
            else if (iconKey == "settings") { topCol = "#64748B"; botCol = "#334155"; }
            else if (iconKey == "snip") { topCol = "#FB7185"; botCol = "#E11D48"; }
            else if (iconKey == "calc") { topCol = "#34D399"; botCol = "#059669"; }
            else if (iconKey == "desktop") { topCol = "#8B5CF6"; botCol = "#4F46E5"; }
            else if (iconKey == "studio") { topCol = "#7C3AED"; botCol = "#312E81"; }

            Border squircle = new Border();
            squircle.Width = size;
            squircle.Height = size;
            squircle.CornerRadius = new CornerRadius(size * 0.27);
            squircle.Background = Grad(topCol, botCol);
            squircle.BorderThickness = new Thickness(1);
            squircle.BorderBrush = ThemeManager.Brush(System.Windows.Media.Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF));

            Grid inner = new Grid();

            // Specular upper glass glint inside the squircle (Apple aesthetic)
            Border sheen = new Border();
            sheen.CornerRadius = new CornerRadius(size * 0.25);
            sheen.Height = size * 0.48;
            sheen.VerticalAlignment = VerticalAlignment.Top;
            LinearGradientBrush sb = new LinearGradientBrush(
                System.Windows.Media.Color.FromArgb(0x52, 0xFF, 0xFF, 0xFF),
                System.Windows.Media.Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF),
                new System.Windows.Point(0, 0),
                new System.Windows.Point(0, 1));
            sb.Freeze();
            sheen.Background = sb;
            inner.Children.Add(sheen);

            double gSz = size * 0.54;
            if (iconKey == "browser")
            {
                // Multi-tone geometric globe/orb inspired by Chrome + Safari
                Ellipse outerRing = new Ellipse();
                outerRing.Width = gSz;
                outerRing.Height = gSz;
                outerRing.Stroke = ThemeManager.Brush(Colors.White);
                outerRing.StrokeThickness = 1.8;
                inner.Children.Add(outerRing);

                Ellipse core = new Ellipse();
                core.Width = gSz * 0.42;
                core.Height = gSz * 0.42;
                core.Fill = Grad("#FEF08A", "#22D3EE");
                inner.Children.Add(core);
            }
            else if (iconKey == "explorer")
            {
                System.Windows.Shapes.Path folder = new System.Windows.Shapes.Path();
                folder.Data = Geometry.Parse("M3,6 C3,4.9 3.9,4 5,4 H9.5 L11.5,6.5 H19 C20.1,6.5 21,7.4 21,8.5 V18 C21,19.1 20.1,20 19,20 H5 C3.9,20 3,19.1 3,18 Z");
                folder.Width = gSz;
                folder.Height = gSz;
                folder.Stretch = Stretch.Uniform;
                folder.Fill = ThemeManager.Brush(System.Windows.Media.Color.FromArgb(0xEB, 0xFF, 0xFB, 0xEB));
                inner.Children.Add(folder);
            }
            else if (iconKey == "terminal")
            {
                System.Windows.Shapes.Path term = new System.Windows.Shapes.Path();
                term.Data = Geometry.Parse("M5,7 L10,12 L5,17 M12,17 H19");
                term.Width = gSz;
                term.Height = gSz;
                term.Stretch = Stretch.Uniform;
                term.Stroke = ThemeManager.Brush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#38BDF8"));
                term.StrokeThickness = 2.2;
                term.StrokeStartLineCap = PenLineCap.Round;
                term.StrokeEndLineCap = PenLineCap.Round;
                term.StrokeLineJoin = PenLineJoin.Round;
                inner.Children.Add(term);
            }
            else if (iconKey == "settings")
            {
                System.Windows.Shapes.Path gear = new System.Windows.Shapes.Path();
                gear.Data = Geometry.Parse("M12,8.5 A3.5,3.5 0 1 1 11.99,8.5 Z M12,2 V4.5 M12,19.5 V22 M4.9,4.9 L6.7,6.7 M17.3,17.3 L19.1,19.1 M2,12 H4.5 M19.5,12 H22 M4.9,19.1 L6.7,17.3 M17.3,6.7 L19.1,4.9");
                gear.Width = gSz;
                gear.Height = gSz;
                gear.Stretch = Stretch.Uniform;
                gear.Stroke = ThemeManager.Brush(Colors.White);
                gear.StrokeThickness = 1.9;
                gear.StrokeStartLineCap = PenLineCap.Round;
                gear.StrokeEndLineCap = PenLineCap.Round;
                inner.Children.Add(gear);
            }
            else if (iconKey == "snip")
            {
                System.Windows.Shapes.Path crop = new System.Windows.Shapes.Path();
                crop.Data = Geometry.Parse("M6,3 V16 C6,17.1 6.9,18 8,18 H21 M3,6 H16 C17.1,6 18,6.9 18,8 V21");
                crop.Width = gSz;
                crop.Height = gSz;
                crop.Stretch = Stretch.Uniform;
                crop.Stroke = ThemeManager.Brush(Colors.White);
                crop.StrokeThickness = 2.0;
                crop.StrokeStartLineCap = PenLineCap.Round;
                crop.StrokeEndLineCap = PenLineCap.Round;
                inner.Children.Add(crop);
            }
            else if (iconKey == "calc")
            {
                System.Windows.Shapes.Path sym = new System.Windows.Shapes.Path();
                sym.Data = Geometry.Parse("M5,7 H10 M7.5,4.5 V9.5 M14,7 H19 M5,16.5 L10,16.5 M14,14.8 H19 M14,18.2 H19");
                sym.Width = gSz;
                sym.Height = gSz;
                sym.Stretch = Stretch.Uniform;
                sym.Stroke = ThemeManager.Brush(Colors.White);
                sym.StrokeThickness = 2.0;
                sym.StrokeStartLineCap = PenLineCap.Round;
                inner.Children.Add(sym);
            }
            else if (iconKey == "desktop")
            {
                System.Windows.Shapes.Path desk = new System.Windows.Shapes.Path();
                desk.Data = Geometry.Parse("M3,6 C3,4.9 3.9,4 5,4 H19 C20.1,4 21,4.9 21,6 V16 C21,17.1 20.1,18 19,18 H5 C3.9,18 3,17.1 3,16 Z M7,14 H17 M12,10 A2,2 0 1 1 11.99,10 Z");
                desk.Width = gSz;
                desk.Height = gSz;
                desk.Stretch = Stretch.Uniform;
                desk.Stroke = ThemeManager.Brush(Colors.White);
                desk.StrokeThickness = 1.85;
                desk.StrokeStartLineCap = PenLineCap.Round;
                inner.Children.Add(desk);
            }
            else
            {
                // Vector fallback matching Option B (overlapping translucent glass layers)
                Border backWin = new Border
                {
                    Width = size * 0.48,
                    Height = size * 0.44,
                    CornerRadius = new CornerRadius(size * 0.10),
                    Background = ThemeManager.Brush(System.Windows.Media.Color.FromArgb(0xA8, 0xE0, 0xF2, 0xFE)),
                    BorderThickness = new Thickness(0.8),
                    BorderBrush = ThemeManager.Brush(System.Windows.Media.Color.FromArgb(0xB8, 0xFF, 0xFF, 0xFF)),
                    Margin = new Thickness(-size * 0.16, -size * 0.18, 0, 0)
                };
                Border frontWin = new Border
                {
                    Width = size * 0.48,
                    Height = size * 0.44,
                    CornerRadius = new CornerRadius(size * 0.10),
                    Background = ThemeManager.Brush(System.Windows.Media.Color.FromArgb(0xEC, 0xFF, 0xFF, 0xFF)),
                    BorderThickness = new Thickness(0.8),
                    BorderBrush = ThemeManager.Brush(Colors.White),
                    Margin = new Thickness(size * 0.16, size * 0.18, 0, 0)
                };
                inner.Children.Add(backWin);
                inner.Children.Add(frontWin);
            }

            squircle.Child = inner;
            return squircle;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        private const uint SHGFI_ICON = 0x000000100;
        private const uint SHGFI_LARGEICON = 0x000000000;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SHGetFileInfoW(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        private static FrameworkElement TryBuildNativeFileTile(string path, double size)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return null;
                if (!File.Exists(path) && !Directory.Exists(path)) return null;

                BitmapSource bmp = null;
                SHFILEINFO shfi = new SHFILEINFO();
                IntPtr res = SHGetFileInfoW(path, 0, ref shfi, (uint)Marshal.SizeOf(typeof(SHFILEINFO)), SHGFI_ICON | SHGFI_LARGEICON);
                if (res != IntPtr.Zero && shfi.hIcon != IntPtr.Zero)
                {
                    try
                    {
                        bmp = Imaging.CreateBitmapSourceFromHIcon(
                            shfi.hIcon,
                            Int32Rect.Empty,
                            BitmapSizeOptions.FromWidthAndHeight((int)Math.Round(size * 0.72), (int)Math.Round(size * 0.72)));
                        bmp.Freeze();
                    }
                    finally
                    {
                        DestroyIcon(shfi.hIcon);
                    }
                }

                if (bmp == null && File.Exists(path))
                {
                    using (Icon ico = System.Drawing.Icon.ExtractAssociatedIcon(path))
                    {
                        if (ico != null)
                        {
                            bmp = Imaging.CreateBitmapSourceFromHIcon(
                                ico.Handle,
                                Int32Rect.Empty,
                                BitmapSizeOptions.FromWidthAndHeight((int)Math.Round(size * 0.72), (int)Math.Round(size * 0.72)));
                            bmp.Freeze();
                        }
                    }
                }
                if (bmp == null) return null;

                Border squircle = new Border();
                squircle.Width = size;
                squircle.Height = size;
                squircle.CornerRadius = new CornerRadius(size * 0.27);
                squircle.Background = Grad("#33FFFFFF", "#180F172A");
                squircle.BorderThickness = new Thickness(1);
                squircle.BorderBrush = ThemeManager.Brush(System.Windows.Media.Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF));

                System.Windows.Controls.Image img = new System.Windows.Controls.Image();
                img.Source = bmp;
                img.Width = size * 0.70;
                img.Height = size * 0.70;
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                squircle.Child = img;
                return squircle;
            }
            catch { return null; }
        }
    }
}
