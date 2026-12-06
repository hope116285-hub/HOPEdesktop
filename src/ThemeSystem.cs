using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Media;

namespace AuraBarStudio
{
    public class DockItemConfig
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Target { get; set; }
        public string Arguments { get; set; }
        public string IconKey { get; set; }
        public bool Enabled { get; set; }

        public DockItemConfig()
        {
            Id = "";
            Title = "";
            Target = "";
            Arguments = "";
            IconKey = "custom";
            Enabled = true;
        }

        public DockItemConfig(string id, string title, string target, string args, string iconKey, bool enabled)
        {
            Id = id;
            Title = title;
            Target = target;
            Arguments = args;
            IconKey = iconKey;
            Enabled = enabled;
        }
    }

    public class AppConfig
    {
        public int ConfigVersion { get; set; }
        public string ThemeId { get; set; }
        public string TaskbarStyle { get; set; }
        public bool DockEnabled { get; set; }
        public string DockPosition { get; set; }
        public string DockEdgeMode { get; set; }
        public bool UseCustomPosition { get; set; }
        public double CustomX { get; set; }
        public double CustomY { get; set; }
        public bool LockPosition { get; set; }
        public bool HideNativeTaskbar { get; set; }
        public bool ShowLyricsPill { get; set; }
        public bool EnableMusicRipple { get; set; }
        public string PreferredMusicAppPath { get; set; }
        public string PreferredMusicAppName { get; set; }
        public string FocusBgMode { get; set; }
        public string FocusBgPath { get; set; }
        public string FocusAmbientTheme { get; set; }
        public int FocusBgDimOpacity { get; set; }
        public int FocusBgBlurRadius { get; set; }
        public bool FocusVideoMute { get; set; }
        public int FocusDefaultMinutes { get; set; }
        public string FocusLastTask { get; set; }
        public string FocusLastCategory { get; set; }
        public double WindowWidth { get; set; }
        public double WindowHeight { get; set; }
        public bool WindowMaximized { get; set; }
        public string DockVisualStyle { get; set; }
        public bool DockCompactIdle { get; set; }
        public int DockCornerRadius { get; set; }
        public string DockShape { get; set; }
        public int DockHeight { get; set; }
        public int SpecularIntensity { get; set; }
        public bool MagneticHover { get; set; }
        public bool AutoHideDock { get; set; }
        public bool ShowClockPill { get; set; }
        public bool ShowMemoryPill { get; set; }
        public bool AutoTrimOnHide { get; set; }
        public bool MinimizeToTray { get; set; }
        public string UpdateFeedUrl { get; set; }
        public bool AutoCheckUpdate { get; set; }
        public string ActiveWallpaperId { get; set; }
        public string ActiveWallpaperPath { get; set; }
        public string ActiveWallpaperFit { get; set; }
        public bool WallpaperBootGuard { get; set; }
        public string WallpaperDefaultPreset { get; set; }
        public bool WallpaperAutoApplyAfter4K { get; set; }
        public string CommunityApiUrl { get; set; }
        public string CommunityNickname { get; set; }
        public bool EnableMouseClickRipple { get; set; }
        public bool EnableCursorHalo { get; set; }
        public string MouseEffectPreset { get; set; }
        public int MouseRippleSize { get; set; }
        public bool DesktopInitialized { get; set; }
        public bool EnableDesktopDoubleClickHide { get; set; }
        public bool EnableExplorerGlass { get; set; }
        public int ExplorerGlassOpacity { get; set; }
        public bool EnableWindowCloseFx { get; set; }
        public string WindowCloseFxStyle { get; set; }
        public bool EnableWindowMinimizeFx { get; set; }
        public bool EnableDesktopWidget { get; set; }
        public string DesktopWidgetStyle { get; set; }
        public bool DesktopWidgetShowStats { get; set; }
        public bool DesktopWidgetShowAudio { get; set; }
        public bool DesktopWidgetLocked { get; set; }
        public double DesktopWidgetX { get; set; }
        public double DesktopWidgetY { get; set; }
        public bool EnableImeHint { get; set; }
        public List<DockItemConfig> PinnedItems { get; set; }

        public static AppConfig CreateDefault()
        {
            AppConfig cfg = new AppConfig();
            cfg.ConfigVersion = 9;
            cfg.ThemeId = "pure_white";
            cfg.TaskbarStyle = "SmartDynamic";
            cfg.DockEnabled = true;
            cfg.DockPosition = "TopCenter";
            cfg.DockEdgeMode = "Float";
            cfg.UseCustomPosition = false;
            cfg.CustomX = -1;
            cfg.CustomY = -1;
            cfg.LockPosition = false;
            cfg.HideNativeTaskbar = false;
            cfg.ShowLyricsPill = true;
            cfg.EnableMusicRipple = true;
            cfg.PreferredMusicAppPath = "";
            cfg.PreferredMusicAppName = "";
            cfg.FocusBgMode = "Ambient";
            cfg.FocusBgPath = "";
            cfg.FocusAmbientTheme = "MidnightDeep";
            cfg.FocusBgDimOpacity = 42;
            cfg.FocusBgBlurRadius = 6;
            cfg.FocusVideoMute = true;
            cfg.FocusDefaultMinutes = 25;
            cfg.FocusLastTask = "深度专注";
            cfg.FocusLastCategory = "深度工作";
            cfg.WindowWidth = 980;
            cfg.WindowHeight = 640;
            cfg.WindowMaximized = false;
            cfg.DockVisualStyle = "VisionGlass";
            cfg.DockCompactIdle = false;
            cfg.DockCornerRadius = 22;
            cfg.DockShape = "PillBar";
            cfg.DockHeight = 46;
            cfg.SpecularIntensity = 82;
            cfg.MagneticHover = true;
            cfg.AutoHideDock = false;
            cfg.ShowClockPill = true;
            cfg.ShowMemoryPill = true;
            cfg.AutoTrimOnHide = true;
            cfg.MinimizeToTray = true;
            cfg.UpdateFeedUrl = "";
            cfg.AutoCheckUpdate = true;
            cfg.ActiveWallpaperId = "";
            cfg.ActiveWallpaperPath = "";
            cfg.ActiveWallpaperFit = "Fill";
            cfg.WallpaperBootGuard = true;
            cfg.WallpaperDefaultPreset = "Natural4K";
            cfg.WallpaperAutoApplyAfter4K = true;
            cfg.CommunityApiUrl = "";
            cfg.CommunityNickname = "热心用户";
            cfg.EnableMouseClickRipple = false;
            cfg.EnableCursorHalo = false;
            cfg.MouseEffectPreset = "AuroraGlass";
            cfg.MouseRippleSize = 64;
            cfg.DesktopInitialized = false;
            cfg.EnableDesktopDoubleClickHide = true;
            cfg.EnableExplorerGlass = true;
            cfg.ExplorerGlassOpacity = 82;
            cfg.EnableWindowCloseFx = true;
            cfg.WindowCloseFxStyle = "Shatter";
            cfg.EnableWindowMinimizeFx = true;
            cfg.EnableDesktopWidget = true;
            cfg.DesktopWidgetStyle = "Cover";
            cfg.DesktopWidgetShowStats = true;
            cfg.DesktopWidgetShowAudio = true;
            cfg.DesktopWidgetLocked = true;
            cfg.DesktopWidgetX = -1;
            cfg.DesktopWidgetY = -1;
            cfg.EnableImeHint = true;
            cfg.PinnedItems = new List<DockItemConfig>
            {
                new DockItemConfig("explorer", "文件管理器", "explorer.exe", "", "explorer", true),
                new DockItemConfig("browser", "浏览器", "msedge.exe", "", "browser", true),
                new DockItemConfig("terminal", "终端", "wt.exe", "", "terminal", true),
                new DockItemConfig("snip", "截图工具", "explorer.exe", "ms-screenclip:", "snip", true),
                new DockItemConfig("settings", "系统设置", "explorer.exe", "ms-settings:", "settings", true),
                new DockItemConfig("calc", "计算器", "calc.exe", "", "calc", false),
                new DockItemConfig("desktop", "回到桌面", "internal:desktop", "", "desktop", true)
            };
            return cfg;
        }

        public static string GetConfigDirectory()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return System.IO.Path.Combine(local, "GezhiAuraBar");
        }

        public static string GetConfigPath()
        {
            return System.IO.Path.Combine(GetConfigDirectory(), "config.json");
        }

        public static AppConfig Load()
        {
            string path = GetConfigPath();
            try
            {
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    AppConfig loaded = ser.Deserialize<AppConfig>(json);
                    if (loaded != null)
                    {
                        bool dirty = false;
                        if (loaded.ConfigVersion < 2)
                        {
                            loaded.ThemeId = "pure_white";
                            loaded.DockPosition = "TopCenter";
                            loaded.UseCustomPosition = false;
                            loaded.CustomX = -1;
                            loaded.CustomY = -1;
                            loaded.ShowLyricsPill = true;
                            loaded.EnableMusicRipple = true;
                            dirty = true;
                        }
                        if (loaded.ConfigVersion < 3)
                        {
                            loaded.ConfigVersion = 3;
                            loaded.DockVisualStyle = "VisionGlass";
                            loaded.DockCornerRadius = 22;
                            dirty = true;
                        }
                        if (loaded.ConfigVersion < 4)
                        {
                            loaded.ConfigVersion = 4;
                            loaded.WallpaperBootGuard = true;
                            loaded.WallpaperAutoApplyAfter4K = true;
                            dirty = true;
                        }
                        if (loaded.ConfigVersion < 5)
                        {
                            loaded.ConfigVersion = 5;
                            if (string.IsNullOrEmpty(loaded.CommunityNickname)) loaded.CommunityNickname = "热心用户";
                            dirty = true;
                        }
                        if (loaded.ConfigVersion < 6)
                        {
                            loaded.ConfigVersion = 6;
                            loaded.EnableMouseClickRipple = true;
                            loaded.EnableCursorHalo = true;
                            loaded.MouseEffectPreset = "AuroraGlass";
                            loaded.MouseRippleSize = 64;
                            dirty = true;
                        }
                        if (loaded.ConfigVersion < 7)
                        {
                            loaded.ConfigVersion = 7;
                            loaded.DesktopInitialized = false;
                            loaded.EnableDesktopDoubleClickHide = true;
                            loaded.EnableExplorerGlass = true;
                            loaded.EnableDesktopWidget = true;
                            loaded.DesktopWidgetStyle = "Cover";
                            loaded.DesktopWidgetShowStats = true;
                            loaded.DesktopWidgetShowAudio = true;
                            loaded.DesktopWidgetLocked = true;
                            loaded.DesktopWidgetX = -1;
                            loaded.DesktopWidgetY = -1;
                            loaded.EnableImeHint = true;
                            dirty = true;
                        }
                        if (loaded.ConfigVersion < 8)
                        {
                            loaded.ConfigVersion = 8;
                            loaded.EnableMouseClickRipple = false;
                            loaded.EnableCursorHalo = false;
                            loaded.EnableExplorerGlass = true;
                            loaded.ExplorerGlassOpacity = 82;
                            loaded.EnableWindowCloseFx = true;
                            loaded.WindowCloseFxStyle = "Shatter";
                            loaded.EnableWindowMinimizeFx = true;
                            dirty = true;
                        }
                        if (loaded.ConfigVersion < 9)
                        {
                            loaded.ConfigVersion = 9;
                            loaded.DesktopInitialized = false;
                            dirty = true;
                        }
                        loaded.Normalize();
                        if (dirty) loaded.Save();
                        return loaded;
                    }
                }
            }
            catch { }
            AppConfig def = CreateDefault();
            def.Normalize();
            return def;
        }

        public void Normalize()
        {
            if (ConfigVersion <= 0) ConfigVersion = 3;
            if (string.IsNullOrEmpty(ThemeId)) ThemeId = "pure_white";
            if (string.IsNullOrEmpty(TaskbarStyle)) TaskbarStyle = "SmartDynamic";
            if (string.IsNullOrEmpty(DockPosition)) DockPosition = "TopCenter";
            if (string.IsNullOrEmpty(DockVisualStyle)) DockVisualStyle = "VisionGlass";
            DockShape = "PillBar";
            DockEdgeMode = "Float";
            if (PreferredMusicAppPath == null) PreferredMusicAppPath = "";
            if (PreferredMusicAppName == null) PreferredMusicAppName = "";
            if (string.IsNullOrEmpty(FocusBgMode)) FocusBgMode = "Ambient";
            if (FocusBgPath == null) FocusBgPath = "";
            if (string.IsNullOrEmpty(FocusAmbientTheme)) FocusAmbientTheme = "MidnightDeep";
            if (FocusBgDimOpacity < 15 || FocusBgDimOpacity > 85) FocusBgDimOpacity = 42;
            if (FocusBgBlurRadius < 0) FocusBgBlurRadius = 0;
            if (FocusBgBlurRadius > 24) FocusBgBlurRadius = 24;
            if (FocusDefaultMinutes < 1 || FocusDefaultMinutes > 180) FocusDefaultMinutes = 25;
            if (string.IsNullOrEmpty(FocusLastTask)) FocusLastTask = "深度专注";
            if (string.IsNullOrEmpty(FocusLastCategory)) FocusLastCategory = "深度工作";
            if (WindowWidth < 860 || WindowWidth > 3840) WindowWidth = 980;
            if (WindowHeight < 560 || WindowHeight > 2160) WindowHeight = 640;
            if (DockCornerRadius < 4) DockCornerRadius = 4;
            if (DockCornerRadius > 26) DockCornerRadius = 26;
            if (DockHeight < 36) DockHeight = 36;
            if (DockHeight > 54) DockHeight = 54;
            if (SpecularIntensity < 0) SpecularIntensity = 0;
            if (SpecularIntensity > 100) SpecularIntensity = 100;
            if (ActiveWallpaperId == null) ActiveWallpaperId = "";
            if (ActiveWallpaperPath == null) ActiveWallpaperPath = "";
            if (ActiveWallpaperFit != "Fill" && ActiveWallpaperFit != "Fit" && ActiveWallpaperFit != "Stretch" && ActiveWallpaperFit != "Center" && ActiveWallpaperFit != "Span")
            {
                ActiveWallpaperFit = "Fill";
            }
            if (WallpaperDefaultPreset != "Natural4K" && WallpaperDefaultPreset != "CrispLandscape" && WallpaperDefaultPreset != "AnimeClean")
            {
                WallpaperDefaultPreset = "Natural4K";
            }
            if (CommunityApiUrl == null) CommunityApiUrl = "";
            if (string.IsNullOrEmpty(CommunityNickname)) CommunityNickname = "热心用户";
            if (MouseEffectPreset != "AuroraGlass" && MouseEffectPreset != "ApplePure" && MouseEffectPreset != "SakuraGlow")
            {
                MouseEffectPreset = "AuroraGlass";
            }
            if (MouseRippleSize < 36) MouseRippleSize = 36;
            if (MouseRippleSize > 110) MouseRippleSize = 110;
            if (DesktopWidgetStyle != "Cover" && DesktopWidgetStyle != "Tilt" && DesktopWidgetStyle != "Glass" && DesktopWidgetStyle != "Minimal")
            {
                DesktopWidgetStyle = "Cover";
            }
            if (ExplorerGlassOpacity < 55 || ExplorerGlassOpacity > 96) ExplorerGlassOpacity = 82;
            if (WindowCloseFxStyle != "Shatter" && WindowCloseFxStyle != "ThanosSnap" && WindowCloseFxStyle != "MacScale")
            {
                WindowCloseFxStyle = "Shatter";
            }
            if (PinnedItems == null || PinnedItems.Count == 0)
            {
                PinnedItems = CreateDefault().PinnedItems;
            }
        }

        public void Save()
        {
            try
            {
                Normalize();
                string dir = GetConfigDirectory();
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                string json = ser.Serialize(this);
                File.WriteAllText(GetConfigPath(), json, new UTF8Encoding(false));
            }
            catch { }
        }
    }

    public class ThemePalette
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public bool IsLight { get; set; }
        public Color BgCanvas { get; set; }
        public Color BgSidebar { get; set; }
        public Color BgSurface { get; set; }
        public Color BgSurface2 { get; set; }
        public Color BgHover { get; set; }
        public Color BgActive { get; set; }
        public Color Border { get; set; }
        public Color BorderStrong { get; set; }
        public Color BorderGlow { get; set; }
        public Color TextPrimary { get; set; }
        public Color TextSecondary { get; set; }
        public Color TextMuted { get; set; }
        public Color Brand { get; set; }
        public Color Brand2 { get; set; }
        public Color Brand3 { get; set; }
        public Color Accent { get; set; }
        public Color Success { get; set; }
        public Color Danger { get; set; }
        public Color DockFillTop { get; set; }
        public Color DockFillBottom { get; set; }
    }

    public static class ThemeManager
    {
        public static readonly string[] ThemeOrder = new string[]
        {
            "pure_white",
            "daylight_lavender",
            "obsidian_purple",
            "midnight_dark",
            "starlight_plum"
        };

        public static event Action PaletteChanged;

        public static void NotifyPaletteChanged()
        {
            Action h = PaletteChanged;
            if (h != null) h();
        }

        public static Color ParseHex(string hex)
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }

        public static SolidColorBrush Brush(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public static ThemePalette GetPalette(string id)
        {
            if (id == "midnight_dark")
            {
                ThemePalette p = new ThemePalette();
                p.Id = "midnight_dark";
                p.DisplayName = "深邃暗夜";
                p.IsLight = false;
                p.BgCanvas = ParseHex("#05070C");
                p.BgSidebar = ParseHex("#0A0E17");
                p.BgSurface = ParseHex("#0F1522");
                p.BgSurface2 = ParseHex("#161F30");
                p.BgHover = Color.FromArgb(0x1E, 0x94, 0xA3, 0xB8);
                p.BgActive = Color.FromArgb(0x32, 0x81, 0x8C, 0xF8);
                p.Border = Color.FromArgb(0x2A, 0x94, 0xA3, 0xB8);
                p.BorderStrong = Color.FromArgb(0x55, 0x94, 0xA3, 0xB8);
                p.BorderGlow = Color.FromArgb(0x88, 0x81, 0x8C, 0xF8);
                p.TextPrimary = ParseHex("#F1F5F9");
                p.TextSecondary = ParseHex("#CBD5E1");
                p.TextMuted = ParseHex("#7C8BA1");
                p.Brand = ParseHex("#6366F1");
                p.Brand2 = ParseHex("#818CF8");
                p.Brand3 = ParseHex("#38BDF8");
                p.Accent = ParseHex("#38BDF8");
                p.Success = ParseHex("#34D399");
                p.Danger = ParseHex("#FB7185");
                p.DockFillTop = Color.FromArgb(0xD8, 0x10, 0x18, 0x28);
                p.DockFillBottom = Color.FromArgb(0xEB, 0x07, 0x0B, 0x14);
                return p;
            }
            if (id == "starlight_plum")
            {
                ThemePalette p = new ThemePalette();
                p.Id = "starlight_plum";
                p.DisplayName = "星云幻紫";
                p.IsLight = false;
                p.BgCanvas = ParseHex("#10061C");
                p.BgSidebar = ParseHex("#170929");
                p.BgSurface = ParseHex("#200D38");
                p.BgSurface2 = ParseHex("#2B134A");
                p.BgHover = Color.FromArgb(0x24, 0xE8, 0x79, 0xF9);
                p.BgActive = Color.FromArgb(0x40, 0xD9, 0x46, 0xEF);
                p.Border = Color.FromArgb(0x38, 0xE8, 0x79, 0xF9);
                p.BorderStrong = Color.FromArgb(0x6C, 0xE8, 0x79, 0xF9);
                p.BorderGlow = Color.FromArgb(0x9E, 0xF0, 0xAB, 0xFC);
                p.TextPrimary = ParseHex("#FDF4FF");
                p.TextSecondary = ParseHex("#E9D5FF");
                p.TextMuted = ParseHex("#B695D8");
                p.Brand = ParseHex("#C026D3");
                p.Brand2 = ParseHex("#E879F9");
                p.Brand3 = ParseHex("#8B5CF6");
                p.Accent = ParseHex("#F472B6");
                p.Success = ParseHex("#34D399");
                p.Danger = ParseHex("#FB7185");
                p.DockFillTop = Color.FromArgb(0xD8, 0x24, 0x0F, 0x3D);
                p.DockFillBottom = Color.FromArgb(0xEB, 0x14, 0x08, 0x24);
                return p;
            }
            if (id == "daylight_lavender")
            {
                ThemePalette p = new ThemePalette();
                p.Id = "daylight_lavender";
                p.DisplayName = "清透浅紫";
                p.IsLight = true;
                p.BgCanvas = ParseHex("#F6F4FC");
                p.BgSidebar = ParseHex("#FFFFFF");
                p.BgSurface = ParseHex("#FFFFFF");
                p.BgSurface2 = ParseHex("#F3EFFB");
                p.BgHover = ParseHex("#EFEAFA");
                p.BgActive = ParseHex("#E8DFFC");
                p.Border = ParseHex("#E2DAF2");
                p.BorderStrong = ParseHex("#C9BBE6");
                p.BorderGlow = Color.FromArgb(0x78, 0x7C, 0x3A, 0xED);
                p.TextPrimary = ParseHex("#1B1330");
                p.TextSecondary = ParseHex("#4B3F6B");
                p.TextMuted = ParseHex("#766A96");
                p.Brand = ParseHex("#7C3AED");
                p.Brand2 = ParseHex("#9333EA");
                p.Brand3 = ParseHex("#4F46E5");
                p.Accent = ParseHex("#0891B2");
                p.Success = ParseHex("#047857");
                p.Danger = ParseHex("#BE123C");
                p.DockFillTop = Color.FromArgb(0xE8, 0xFF, 0xFF, 0xFF);
                p.DockFillBottom = Color.FromArgb(0xDC, 0xEE, 0xE8, 0xFA);
                return p;
            }

            if (id == "obsidian_purple")
            {
                ThemePalette p = new ThemePalette();
                p.Id = "obsidian_purple";
                p.DisplayName = "暗夜曜紫";
                p.IsLight = false;
                p.BgCanvas = ParseHex("#070511");
                p.BgSidebar = ParseHex("#0D0A1B");
                p.BgSurface = ParseHex("#130F26");
                p.BgSurface2 = ParseHex("#1B1535");
                p.BgHover = Color.FromArgb(0x20, 0x8B, 0x5C, 0xF6);
                p.BgActive = Color.FromArgb(0x3B, 0x8B, 0x5C, 0xF6);
                p.Border = Color.FromArgb(0x30, 0xA7, 0x8B, 0xFA);
                p.BorderStrong = Color.FromArgb(0x5E, 0xA7, 0x8B, 0xFA);
                p.BorderGlow = Color.FromArgb(0x90, 0xC0, 0x84, 0xFC);
                p.TextPrimary = ParseHex("#F5F3FF");
                p.TextSecondary = ParseHex("#C8BFE7");
                p.TextMuted = ParseHex("#8E83B5");
                p.Brand = ParseHex("#8B5CF6");
                p.Brand2 = ParseHex("#A855F7");
                p.Brand3 = ParseHex("#6366F1");
                p.Accent = ParseHex("#22D3EE");
                p.Success = ParseHex("#34D399");
                p.Danger = ParseHex("#FB7185");
                p.DockFillTop = Color.FromArgb(0xDB, 0x17, 0x11, 0x2F);
                p.DockFillBottom = Color.FromArgb(0xED, 0x0B, 0x07, 0x1A);
                return p;
            }

            // Default: pure_white (格致工坊 · 温和瓷白 HD)
            ThemePalette def = new ThemePalette();
            def.Id = "pure_white";
            def.DisplayName = "极简纯白";
            def.IsLight = true;
            def.BgCanvas = ParseHex("#F7F9FC");
            def.BgSidebar = ParseHex("#FFFFFF");
            def.BgSurface = ParseHex("#FFFFFF");
            def.BgSurface2 = ParseHex("#F3F6FA");
            def.BgHover = Color.FromArgb(0x10, 0x1E, 0x29, 0x3B);
            def.BgActive = Color.FromArgb(0x16, 0x3B, 0x82, 0xF6);
            def.Border = ParseHex("#E6ECF4");
            def.BorderStrong = ParseHex("#D0DAE8");
            def.BorderGlow = Color.FromArgb(0x78, 0x3B, 0x82, 0xF6);
            def.TextPrimary = ParseHex("#1E293B");
            def.TextSecondary = ParseHex("#52627A");
            def.TextMuted = ParseHex("#7B8BA1");
            def.Brand = ParseHex("#3B82F6");
            def.Brand2 = ParseHex("#60A5FA");
            def.Brand3 = ParseHex("#5B7CFA");
            def.Accent = ParseHex("#3B82F6");
            def.Success = ParseHex("#10B981");
            def.Danger = ParseHex("#F43F5E");
            def.DockFillTop = Color.FromArgb(0xF4, 0xFF, 0xFF, 0xFF);
            def.DockFillBottom = Color.FromArgb(0xEA, 0xF3, 0xF6, 0xFA);
            return def;
        }
    }
}
