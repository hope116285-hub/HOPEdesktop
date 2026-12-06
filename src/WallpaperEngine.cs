using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace AuraBarStudio
{
    public class WallpaperEntry
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string OriginalPath { get; set; }
        public string VaultPath { get; set; }
        public string ThumbPath { get; set; }
        public int OrigWidth { get; set; }
        public int OrigHeight { get; set; }
        public int FinalWidth { get; set; }
        public int FinalHeight { get; set; }
        public bool Is4K { get; set; }
        public string Preset { get; set; }
        public string FitMode { get; set; }
        public bool Favorite { get; set; }
        public string AddedAtIso { get; set; }
        public long FileSizeKb { get; set; }
    }

    public class WallpaperLibraryStore
    {
        public List<WallpaperEntry> Items { get; set; }

        public WallpaperLibraryStore()
        {
            Items = new List<WallpaperEntry>();
        }

        public static string GetStorePath()
        {
            return Path.Combine(WallpaperEngine.GetVaultDirectory(), "library.json");
        }

        public static WallpaperLibraryStore Load()
        {
            try
            {
                string path = GetStorePath();
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    WallpaperLibraryStore store = ser.Deserialize<WallpaperLibraryStore>(json);
                    if (store != null && store.Items != null)
                    {
                        List<WallpaperEntry> valid = new List<WallpaperEntry>();
                        for (int i = 0; i < store.Items.Count; i++)
                        {
                            WallpaperEntry e = store.Items[i];
                            if (e != null && !string.IsNullOrEmpty(e.VaultPath) && File.Exists(e.VaultPath))
                            {
                                valid.Add(e);
                            }
                        }
                        store.Items = valid;
                        return store;
                    }
                }
            }
            catch { }
            return new WallpaperLibraryStore();
        }

        public void Save()
        {
            try
            {
                string dir = WallpaperEngine.GetVaultDirectory();
                Directory.CreateDirectory(dir);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                string json = ser.Serialize(this);
                string tmp = GetStorePath() + ".tmp";
                File.WriteAllText(tmp, json, Encoding.UTF8);
                File.Copy(tmp, GetStorePath(), true);
                try { File.Delete(tmp); } catch { }
            }
            catch { }
        }
    }

    public static class WallpaperEngine
    {
        private const int SPI_SETDESKWALLPAPER = 0x0014;
        private const int SPI_GETDESKWALLPAPER = 0x0073;
        private const int SPIF_UPDATEINIFILE = 0x01;
        private const int SPIF_SENDWININICHANGE = 0x02;
        private const string BootGuardRunKey = "GezhiAuraBarWallpaperGuard";

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SystemParametersInfoW(int uAction, int uParam, string lpvParam, int fuWinIni);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SystemParametersInfoW(int uAction, int uParam, StringBuilder lpvParam, int fuWinIni);

        public static string GetVaultDirectory()
        {
            string dir = Path.Combine(AppConfig.GetConfigDirectory(), "wallpapers");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            return dir;
        }

        public static string GetActiveVaultWallpaperPath()
        {
            return Path.Combine(GetVaultDirectory(), "active_wallpaper.jpg");
        }

        public static string GetCurrentSystemWallpaperPath()
        {
            try
            {
                StringBuilder sb = new StringBuilder(520);
                if (SystemParametersInfoW(SPI_GETDESKWALLPAPER, sb.Capacity, sb, 0))
                {
                    return sb.ToString().TrimEnd('\0').Trim();
                }
            }
            catch { }
            return "";
        }

        public static Bitmap LoadBitmapUnlocked(string filePath)
        {
            byte[] data = File.ReadAllBytes(filePath);
            using (MemoryStream ms = new MemoryStream(data))
            {
                using (Image img = Image.FromStream(ms, true, true))
                {
                    Bitmap bmp = new Bitmap(img.Width, img.Height, PixelFormat.Format24bppRgb);
                    bmp.SetResolution(96, 96);
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.CompositingMode = CompositingMode.SourceCopy;
                        g.DrawImage(img, new Rectangle(0, 0, img.Width, img.Height), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel);
                    }
                    return bmp;
                }
            }
        }

        public static void ComputeTargetDimensions(int srcW, int srcH, int reqW, int reqH, bool coverCrop, out Rectangle srcCrop, out int outW, out int outH)
        {
            srcCrop = new Rectangle(0, 0, srcW, srcH);
            if (coverCrop && reqW > 0 && reqH > 0)
            {
                double srcAspect = srcW / (double)srcH;
                double dstAspect = reqW / (double)reqH;
                if (srcAspect > dstAspect)
                {
                    int cw = Math.Max(1, (int)Math.Round(srcH * dstAspect));
                    int cx = Math.Max(0, (srcW - cw) / 2);
                    srcCrop = new Rectangle(cx, 0, Math.Min(srcW - cx, cw), srcH);
                }
                else if (srcAspect < dstAspect)
                {
                    int ch = Math.Max(1, (int)Math.Round(srcW / dstAspect));
                    int cy = Math.Max(0, (srcH - ch) / 2);
                    srcCrop = new Rectangle(0, cy, srcW, Math.Min(srcH - cy, ch));
                }
                outW = reqW;
                outH = reqH;
            }
            else
            {
                int longTarget = Math.Max(reqW, reqH);
                if (longTarget <= 0) longTarget = 3840;
                if (srcW >= srcH)
                {
                    outW = longTarget;
                    outH = Math.Max(1, (int)Math.Round(srcH * (longTarget / (double)srcW)));
                }
                else
                {
                    outH = longTarget;
                    outW = Math.Max(1, (int)Math.Round(srcW * (longTarget / (double)srcH)));
                }
            }
        }

        public static Bitmap EnhanceBitmapToSize(Bitmap src, int targetW, int targetH, string preset, bool coverCrop, Action<int, string> progress)
        {
            if (src == null) throw new ArgumentNullException("src");
            if (progress != null) progress(12, "正在分析构图与像素密度...");

            Rectangle srcCrop;
            int outW;
            int outH;
            ComputeTargetDimensions(src.Width, src.Height, targetW, targetH, coverCrop, out srcCrop, out outW, out outH);

            Bitmap cur = null;
            try
            {
                // Stage 1: Progressive multi-pass HighQualityBicubic upscaling (or clean downscale)
                if (srcCrop.Width == outW && srcCrop.Height == outH && srcCrop.X == 0 && srcCrop.Y == 0 && src.PixelFormat == PixelFormat.Format24bppRgb)
                {
                    cur = (Bitmap)src.Clone();
                }
                else if (srcCrop.Width >= outW && srcCrop.Height >= outH)
                {
                    if (progress != null) progress(38, "正在执行高精度双三次重采样...");
                    cur = DrawResizedStep(src, srcCrop, outW, outH);
                }
                else
                {
                    int pass = 1;
                    int nextW = Math.Min(outW, srcCrop.Width * 2);
                    int nextH = Math.Min(outH, srcCrop.Height * 2);
                    if (nextW < outW && outW - nextW < 64) nextW = outW;
                    if (nextH < outH && outH - nextH < 64) nextH = outH;

                    if (progress != null) progress(25, string.Format("正在逐级 2x 超分采样 ({0}x{1})...", nextW, nextH));
                    cur = DrawResizedStep(src, srcCrop, nextW, nextH);

                    while (cur.Width < outW || cur.Height < outH)
                    {
                        pass++;
                        int w2 = Math.Min(outW, cur.Width * 2);
                        int h2 = Math.Min(outH, cur.Height * 2);
                        if (w2 < outW && outW - w2 < 64) w2 = outW;
                        if (h2 < outH && outH - h2 < 64) h2 = outH;

                        int pct = Math.Min(62, 25 + pass * 14);
                        if (progress != null) progress(pct, string.Format("正在多阶高清细节重构 ({0}x{1})...", w2, h2));

                        Bitmap next = DrawResizedStep(cur, new Rectangle(0, 0, cur.Width, cur.Height), w2, h2);
                        cur.Dispose();
                        cur = next;
                    }
                }

                // Stage 2: Edge-preserving parallel Unsharp Mask + Clarity + Vibrance
                if (progress != null) progress(70, "正在执行边缘锐化与色彩纯净重构...");
                ApplyDetailAndClarityPass(cur, preset);

                if (progress != null) progress(88, "正在封装 4K 高保真图像...");
                Bitmap result = cur;
                cur = null;
                return result;
            }
            finally
            {
                if (cur != null) cur.Dispose();
            }
        }

        private static Bitmap DrawResizedStep(Image source, Rectangle srcRect, int dstW, int dstH)
        {
            Bitmap dst = new Bitmap(dstW, dstH, PixelFormat.Format24bppRgb);
            dst.SetResolution(96, 96);
            using (Graphics g = Graphics.FromImage(dst))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (ImageAttributes attr = new ImageAttributes())
                {
                    attr.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(source, new Rectangle(0, 0, dstW, dstH), srcRect.X, srcRect.Y, srcRect.Width, srcRect.Height, GraphicsUnit.Pixel, attr);
                }
            }
            return dst;
        }

        private static void ApplyDetailAndClarityPass(Bitmap bmp, string preset)
        {
            double amount = 0.52;
            int threshold = 5;
            double contrast = 1.03;
            double vibrance = 0.10;

            if (preset == "CrispLandscape")
            {
                amount = 0.76;
                threshold = 4;
                contrast = 1.06;
                vibrance = 0.16;
            }
            else if (preset == "AnimeClean")
            {
                amount = 0.42;
                threshold = 10;
                contrast = 1.02;
                vibrance = 0.08;
            }

            int w = bmp.Width;
            int h = bmp.Height;
            if (w < 8 || h < 8) return;

            Rectangle rect = new Rectangle(0, 0, w, h);
            BitmapData bd = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format24bppRgb);
            try
            {
                int stride = bd.Stride;
                int totalBytes = Math.Abs(stride) * h;
                byte[] srcBuf = new byte[totalBytes];
                byte[] hBlur = new byte[totalBytes];
                byte[] vBlur = new byte[totalBytes];
                Marshal.Copy(bd.Scan0, srcBuf, 0, totalBytes);

                // Horizontal 5-tap separable Gaussian [1, 4, 6, 4, 1] / 16
                Parallel.For(0, h, delegate(int y)
                {
                    int row = y * stride;
                    for (int x = 0; x < w; x++)
                    {
                        int xm2 = (x >= 2 ? x - 2 : 0) * 3 + row;
                        int xm1 = (x >= 1 ? x - 1 : 0) * 3 + row;
                        int x0 = x * 3 + row;
                        int xp1 = (x + 1 < w ? x + 1 : w - 1) * 3 + row;
                        int xp2 = (x + 2 < w ? x + 2 : w - 1) * 3 + row;

                        for (int c = 0; c < 3; c++)
                        {
                            int sum = srcBuf[xm2 + c] + (srcBuf[xm1 + c] << 2) + (srcBuf[x0 + c] * 6) + (srcBuf[xp1 + c] << 2) + srcBuf[xp2 + c];
                            hBlur[x0 + c] = (byte)(sum >> 4);
                        }
                    }
                });

                // Vertical 5-tap separable Gaussian [1, 4, 6, 4, 1] / 16
                Parallel.For(0, h, delegate(int y)
                {
                    int ym2 = (y >= 2 ? y - 2 : 0) * stride;
                    int ym1 = (y >= 1 ? y - 1 : 0) * stride;
                    int y0 = y * stride;
                    int yp1 = (y + 1 < h ? y + 1 : h - 1) * stride;
                    int yp2 = (y + 2 < h ? y + 2 : h - 1) * stride;

                    for (int x = 0; x < w; x++)
                    {
                        int dx = x * 3;
                        for (int c = 0; c < 3; c++)
                        {
                            int sum = hBlur[ym2 + dx + c] + (hBlur[ym1 + dx + c] << 2) + (hBlur[y0 + dx + c] * 6) + (hBlur[yp1 + dx + c] << 2) + hBlur[yp2 + dx + c];
                            vBlur[y0 + dx + c] = (byte)(sum >> 4);
                        }
                    }
                });

                // Apply thresholded Unsharp Mask + micro-contrast + natural vibrance
                Parallel.For(0, h, delegate(int y)
                {
                    int row = y * stride;
                    for (int x = 0; x < w; x++)
                    {
                        int idx = row + x * 3;
                        int ob = srcBuf[idx];
                        int og = srcBuf[idx + 1];
                        int orr = srcBuf[idx + 2];

                        int db = ob - vBlur[idx];
                        int dg = og - vBlur[idx + 1];
                        int dr = orr - vBlur[idx + 2];

                        double b = Math.Abs(db) > threshold ? ob + db * amount : ob;
                        double g = Math.Abs(dg) > threshold ? og + dg * amount : og;
                        double r = Math.Abs(dr) > threshold ? orr + dr * amount : orr;

                        // Subtle micro-contrast
                        b = (b - 127.5) * contrast + 127.5;
                        g = (g - 127.5) * contrast + 127.5;
                        r = (r - 127.5) * contrast + 127.5;

                        // Natural vibrance (lifts muted colors slightly more than already vibrant pixels)
                        if (vibrance > 0.001)
                        {
                            double maxC = Math.Max(r, Math.Max(g, b));
                            double minC = Math.Min(r, Math.Min(g, b));
                            double sat = (maxC > 1.0) ? ((maxC - minC) / maxC) : 0.0;
                            double boost = 1.0 + vibrance * (1.0 - sat);
                            double avg = (r + g + b) / 3.0;
                            r = avg + (r - avg) * boost;
                            g = avg + (g - avg) * boost;
                            b = avg + (b - avg) * boost;
                        }

                        srcBuf[idx] = (byte)(b < 0 ? 0 : (b > 255 ? 255 : (int)b));
                        srcBuf[idx + 1] = (byte)(g < 0 ? 0 : (g > 255 ? 255 : (int)g));
                        srcBuf[idx + 2] = (byte)(r < 0 ? 0 : (r > 255 ? 255 : (int)r));
                    }
                });

                Marshal.Copy(srcBuf, 0, bd.Scan0, totalBytes);
            }
            finally
            {
                bmp.UnlockBits(bd);
            }
        }

        private static ImageCodecInfo GetJpegEncoder()
        {
            ImageCodecInfo[] codecs = ImageCodecInfo.GetImageEncoders();
            for (int i = 0; i < codecs.Length; i++)
            {
                if (codecs[i].FormatID == ImageFormat.Jpeg.Guid) return codecs[i];
            }
            return null;
        }

        public static void SaveHighQualityJpeg(Bitmap bmp, string outPath, long quality)
        {
            string tmp = outPath + ".tmp";
            ImageCodecInfo jpg = GetJpegEncoder();
            if (jpg != null)
            {
                using (EncoderParameters eps = new EncoderParameters(1))
                {
                    eps.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
                    bmp.Save(tmp, jpg, eps);
                }
            }
            else
            {
                bmp.Save(tmp, ImageFormat.Jpeg);
            }
            File.Copy(tmp, outPath, true);
            try { File.Delete(tmp); } catch { }
        }

        public static WallpaperEntry ImportAndProcess(string sourcePath, bool upscaleTo4K, int targetW, int targetH, bool coverCrop, string preset, string fitMode, Action<int, string> progress)
        {
            if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath))
            {
                throw new FileNotFoundException("未找到源图片文件", sourcePath);
            }

            string vault = GetVaultDirectory();
            string id = DateTime.Now.ToString("yyyyMMdd_HHmmss_") + Guid.NewGuid().ToString("N").Substring(0, 6);
            string outFile = Path.Combine(vault, "img_" + id + (upscaleTo4K ? "_4k.jpg" : "_orig.jpg"));
            string thumbFile = Path.Combine(vault, "thumb_" + id + ".jpg");

            int origW = 0;
            int origH = 0;
            int finalW = 0;
            int finalH = 0;

            using (Bitmap src = LoadBitmapUnlocked(sourcePath))
            {
                origW = src.Width;
                origH = src.Height;
                if (origW < 32 || origH < 32) throw new Exception("图片尺寸过小，请选择有效的壁纸图像。");

                if (upscaleTo4K)
                {
                    using (Bitmap enhanced = EnhanceBitmapToSize(src, targetW, targetH, preset, coverCrop, progress))
                    {
                        finalW = enhanced.Width;
                        finalH = enhanced.Height;
                        SaveHighQualityJpeg(enhanced, outFile, 97L);
                        using (Bitmap thumb = DrawResizedStep(enhanced, new Rectangle(0, 0, enhanced.Width, enhanced.Height), 360, Math.Max(120, (int)Math.Round(360.0 * enhanced.Height / enhanced.Width))))
                        {
                            SaveHighQualityJpeg(thumb, thumbFile, 88L);
                        }
                    }
                }
                else
                {
                    if (progress != null) progress(45, "正在导入高保真原图至壁纸库...");
                    finalW = origW;
                    finalH = origH;
                    SaveHighQualityJpeg(src, outFile, 98L);
                    using (Bitmap thumb = DrawResizedStep(src, new Rectangle(0, 0, src.Width, src.Height), 360, Math.Max(120, (int)Math.Round(360.0 * src.Height / src.Width))))
                    {
                        SaveHighQualityJpeg(thumb, thumbFile, 88L);
                    }
                }
            }

            if (progress != null) progress(96, "正在更新壁纸索引库...");
            FileInfo fi = new FileInfo(outFile);
            WallpaperEntry entry = new WallpaperEntry
            {
                Id = id,
                Title = Path.GetFileNameWithoutExtension(sourcePath),
                OriginalPath = sourcePath,
                VaultPath = outFile,
                ThumbPath = thumbFile,
                OrigWidth = origW,
                OrigHeight = origH,
                FinalWidth = finalW,
                FinalHeight = finalH,
                Is4K = Math.Max(finalW, finalH) >= 3800,
                Preset = upscaleTo4K ? preset : "Original",
                FitMode = string.IsNullOrEmpty(fitMode) ? "Fill" : fitMode,
                Favorite = false,
                AddedAtIso = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                FileSizeKb = fi.Exists ? (fi.Length / 1024) : 0
            };

            WallpaperLibraryStore store = WallpaperLibraryStore.Load();
            store.Items.Insert(0, entry);
            store.Save();
            if (progress != null) progress(100, "完成！");
            return entry;
        }

        public static bool ApplyWallpaper(string sourcePath, string fitMode, AppConfig cfg, string entryId)
        {
            if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath)) return false;

            try
            {
                string activePath = GetActiveVaultWallpaperPath();
                string dir = GetVaultDirectory();
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

                if (!string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(activePath), StringComparison.OrdinalIgnoreCase))
                {
                    using (Bitmap verifyBmp = LoadBitmapUnlocked(sourcePath))
                    {
                        if (verifyBmp.Width < 64 || verifyBmp.Height < 64) return false;
                        SaveHighQualityJpeg(verifyBmp, activePath, 98L);
                    }
                }
                else
                {
                    using (Bitmap verifyBmp = LoadBitmapUnlocked(activePath))
                    {
                        if (verifyBmp.Width < 64 || verifyBmp.Height < 64) return false;
                    }
                }

                string normFit = NormalizeFitMode(fitMode);
                SetDesktopRegistryFit(normFit, activePath);
                bool ok = SystemParametersInfoW(SPI_SETDESKWALLPAPER, 0, activePath, SPIF_UPDATEINIFILE | SPIF_SENDWININICHANGE);

                if (cfg != null)
                {
                    if (!string.IsNullOrEmpty(entryId)) cfg.ActiveWallpaperId = entryId;
                    cfg.ActiveWallpaperPath = activePath;
                    cfg.ActiveWallpaperFit = normFit;
                    cfg.Save();
                }
                return ok;
            }
            catch
            {
                return false;
            }
        }

        public static string NormalizeFitMode(string fitMode)
        {
            if (fitMode == "Fit" || fitMode == "Stretch" || fitMode == "Center" || fitMode == "Span") return fitMode;
            return "Fill";
        }

        private static void SetDesktopRegistryFit(string fitMode, string activePath)
        {
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.CreateSubKey("Control Panel\\Desktop"))
                {
                    if (rk == null) return;
                    string style = "10"; // Fill
                    string tile = "0";
                    if (fitMode == "Fit") { style = "6"; tile = "0"; }
                    else if (fitMode == "Stretch") { style = "2"; tile = "0"; }
                    else if (fitMode == "Center") { style = "0"; tile = "0"; }
                    else if (fitMode == "Span") { style = "22"; tile = "0"; }

                    rk.SetValue("WallpaperStyle", style, RegistryValueKind.String);
                    rk.SetValue("TileWallpaper", tile, RegistryValueKind.String);
                    rk.SetValue("Wallpaper", activePath, RegistryValueKind.String);
                    rk.SetValue("JPEGImportQuality", 100, RegistryValueKind.DWord);
                }
            }
            catch { }
        }

        public static bool VerifyAndRestoreWallpaper(AppConfig cfg, bool forceReapply)
        {
            try
            {
                if (cfg == null) cfg = AppConfig.Load();
                string activePath = GetActiveVaultWallpaperPath();
                string candidate = activePath;

                if (!File.Exists(candidate) || new FileInfo(candidate).Length < 2048)
                {
                    candidate = "";
                    if (!string.IsNullOrEmpty(cfg.ActiveWallpaperPath) && File.Exists(cfg.ActiveWallpaperPath))
                    {
                        candidate = cfg.ActiveWallpaperPath;
                    }
                    else
                    {
                        WallpaperLibraryStore store = WallpaperLibraryStore.Load();
                        if (!string.IsNullOrEmpty(cfg.ActiveWallpaperId))
                        {
                            for (int i = 0; i < store.Items.Count; i++)
                            {
                                if (store.Items[i].Id == cfg.ActiveWallpaperId && File.Exists(store.Items[i].VaultPath))
                                {
                                    candidate = store.Items[i].VaultPath;
                                    break;
                                }
                            }
                        }
                        if (string.IsNullOrEmpty(candidate) && store.Items.Count > 0)
                        {
                            candidate = store.Items[0].VaultPath;
                        }
                    }

                    if (string.IsNullOrEmpty(candidate)) return false;

                    // Heal active_wallpaper.jpg cleanly
                    ApplyWallpaper(candidate, cfg.ActiveWallpaperFit, cfg, cfg.ActiveWallpaperId);
                    return true;
                }

                string sysPath = GetCurrentSystemWallpaperPath();
                bool needsRestore = forceReapply || string.IsNullOrEmpty(sysPath) || !File.Exists(sysPath) ||
                    !string.Equals(Path.GetFullPath(sysPath), Path.GetFullPath(activePath), StringComparison.OrdinalIgnoreCase);

                if (!needsRestore) return true;

                for (int attempt = 0; attempt < 3; attempt++)
                {
                    if (ApplyWallpaper(activePath, cfg.ActiveWallpaperFit, cfg, cfg.ActiveWallpaperId))
                    {
                        return true;
                    }
                    Thread.Sleep(1200);
                }
            }
            catch { }
            return false;
        }

        public static bool IsBootGuardRegistryEnabled()
        {
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run"))
                {
                    if (rk != null) return rk.GetValue(BootGuardRunKey) != null;
                }
            }
            catch { }
            return false;
        }

        public static void SetBootGuardRegistryEnabled(bool enable)
        {
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run"))
                {
                    if (rk == null) return;
                    if (enable)
                    {
                        string exe = Assembly.GetExecutingAssembly().Location;
                        rk.SetValue(BootGuardRunKey, "\"" + exe + "\" --restore-wallpaper");
                    }
                    else
                    {
                        rk.DeleteValue(BootGuardRunKey, false);
                    }
                }
            }
            catch { }
        }
    }
}
