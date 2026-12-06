using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace AuraBarStudio
{
    public class UpdateManifest
    {
        public string version { get; set; }
        public string releaseDate { get; set; }
        public string title { get; set; }
        public string[] changelog { get; set; }
        public string downloadUrl { get; set; }
        public string sha256 { get; set; }
        public bool mandatory { get; set; }
    }

    public class UpdateCheckResult
    {
        public bool Success { get; set; }
        public bool HasUpdate { get; set; }
        public string CurrentVersion { get; set; }
        public UpdateManifest Manifest { get; set; }
        public string ErrorMessage { get; set; }
    }

    public class LegacyUpgradeReport
    {
        public bool Upgraded { get; set; }
        public string DetectedOldVersion { get; set; }
        public int OverwrittenCount { get; set; }
        public int StoppedProcessCount { get; set; }
        public string SummaryMessage { get; set; }
    }

    public static class UpdateManager
    {
        public const string CurrentVersion = "3.0.0";

        public static int CompareVersions(string vA, string vB)
        {
            int[] a = ParseParts(vA);
            int[] b = ParseParts(vB);
            for (int i = 0; i < 4; i++)
            {
                if (a[i] != b[i]) return a[i].CompareTo(b[i]);
            }
            return 0;
        }

        private static int[] ParseParts(string v)
        {
            int[] parts = new int[4];
            if (string.IsNullOrEmpty(v)) return parts;
            string clean = v.Trim();
            if (clean.StartsWith("v", StringComparison.OrdinalIgnoreCase)) clean = clean.Substring(1);
            string[] split = clean.Split('.');
            for (int i = 0; i < Math.Min(4, split.Length); i++)
            {
                int val;
                if (int.TryParse(split[i], out val)) parts[i] = val;
            }
            return parts;
        }

        public static UpdateCheckResult CheckSync(string feedUrlOrPath)
        {
            UpdateCheckResult res = new UpdateCheckResult();
            res.CurrentVersion = CurrentVersion;

            if (string.IsNullOrEmpty(feedUrlOrPath))
            {
                res.Success = false;
                res.ErrorMessage = "未配置更新源地址。请在下方填写团队发布页的 latest.json 地址，或点击「使用本地示例更新源测试」。";
                return res;
            }

            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
                string json = ReadFeedText(feedUrlOrPath.Trim());
                if (string.IsNullOrEmpty(json)) throw new Exception("更新清单内容为空。");

                JavaScriptSerializer ser = new JavaScriptSerializer();
                UpdateManifest m = ser.Deserialize<UpdateManifest>(json);
                if (m == null || string.IsNullOrEmpty(m.version))
                {
                    throw new Exception("更新清单格式无效（缺少 version 字段）。");
                }

                // Resolve relative downloadUrl for local file feeds
                if (!string.IsNullOrEmpty(m.downloadUrl) &&
                    !m.downloadUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                    !m.downloadUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
                    !System.IO.Path.IsPathRooted(m.downloadUrl))
                {
                    string localFeed = ResolveLocalPath(feedUrlOrPath.Trim());
                    if (!string.IsNullOrEmpty(localFeed))
                    {
                        string baseDir = System.IO.Path.GetDirectoryName(localFeed);
                        m.downloadUrl = System.IO.Path.Combine(baseDir, m.downloadUrl);
                    }
                }

                res.Manifest = m;
                res.HasUpdate = CompareVersions(m.version, CurrentVersion) > 0;
                res.Success = true;
            }
            catch (Exception ex)
            {
                res.Success = false;
                res.ErrorMessage = ex.Message;
            }
            return res;
        }

        public static void CheckAsync(string feedUrlOrPath, Action<UpdateCheckResult> callback)
        {
            Thread t = new Thread(new ThreadStart(delegate
            {
                UpdateCheckResult res = CheckSync(feedUrlOrPath);
                if (callback != null) callback(res);
            }));
            t.IsBackground = true;
            t.Start();
        }

        private static string ResolveLocalPath(string input)
        {
            if (File.Exists(input)) return input;
            try
            {
                Uri uri;
                if (Uri.TryCreate(input, UriKind.Absolute, out uri) && uri.IsFile && File.Exists(uri.LocalPath))
                {
                    return uri.LocalPath;
                }
            }
            catch { }
            return null;
        }

        private static string ReadFeedText(string source)
        {
            string localFile = ResolveLocalPath(source);
            if (!string.IsNullOrEmpty(localFile))
            {
                return File.ReadAllText(localFile, Encoding.UTF8);
            }
            using (HttpClient client = new HttpClient())
            {
                client.Timeout = TimeSpan.FromSeconds(8);
                client.DefaultRequestHeaders.Add("User-Agent", "HOPEdesktop/3.0");
                return client.GetStringAsync(source).Result;
            }
        }

        public static void DownloadAndApplyAsync(UpdateManifest manifest, string appDir, Action<int, string> onProgress, Action<bool, string> onDone)
        {
            Thread t = new Thread(new ThreadStart(delegate
            {
                try
                {
                    if (manifest == null || string.IsNullOrEmpty(manifest.downloadUrl))
                    {
                        throw new Exception("更新清单缺少下载包路径。");
                    }

                    string workDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "AuraBarUpdate");
                    if (Directory.Exists(workDir)) Directory.Delete(workDir, true);
                    Directory.CreateDirectory(workDir);

                    string zipPath = System.IO.Path.Combine(workDir, "update.zip");
                    string extractDir = System.IO.Path.Combine(workDir, "extracted");
                    Directory.CreateDirectory(extractDir);

                    string localZip = ResolveLocalPath(manifest.downloadUrl);
                    if (!string.IsNullOrEmpty(localZip))
                    {
                        if (onProgress != null) onProgress(45, "正在读取本地更新包...");
                        File.Copy(localZip, zipPath, true);
                        if (onProgress != null) onProgress(80, "校验更新包完整性...");
                    }
                    else
                    {
                        if (onProgress != null) onProgress(10, "正在连接发布服务器...");
                        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
                        using (HttpClient client = new HttpClient())
                        {
                            client.Timeout = TimeSpan.FromMinutes(3);
                            using (HttpResponseMessage resp = client.GetAsync(manifest.downloadUrl, HttpCompletionOption.ResponseHeadersRead).Result)
                            {
                                resp.EnsureSuccessStatusCode();
                                long total = resp.Content.Headers.ContentLength ?? -1L;
                                using (Stream src = resp.Content.ReadAsStreamAsync().Result)
                                using (FileStream dst = File.Create(zipPath))
                                {
                                    byte[] buf = new byte[65536];
                                    long readSum = 0;
                                    int n;
                                    while ((n = src.Read(buf, 0, buf.Length)) > 0)
                                    {
                                        dst.Write(buf, 0, n);
                                        readSum += n;
                                        if (total > 0 && onProgress != null)
                                        {
                                            int pct = (int)Math.Min(80, Math.Round((readSum * 80.0) / total));
                                            onProgress(pct, string.Format("下载中 {0:F0} KB / {1:F0} KB", readSum / 1024.0, total / 1024.0));
                                        }
                                    }
                                }
                            }
                        }
                    }

                    if (!string.IsNullOrEmpty(manifest.sha256))
                    {
                        if (onProgress != null) onProgress(85, "正在验证 SHA256 数字指纹...");
                        string actual = ComputeSha256(zipPath);
                        if (!string.Equals(actual, manifest.sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                        {
                            throw new Exception("更新包 SHA256 校验失败，已中止安装！");
                        }
                    }

                    if (onProgress != null) onProgress(92, "正在解压并准备热替换重启...");
                    ZipFile.ExtractToDirectory(zipPath, extractDir);

                    string exePath = System.IO.Path.Combine(appDir, "HOPEdesktop.exe");
                    string cmdPath = System.IO.Path.Combine(workDir, "apply_update.cmd");
                    int pid = Process.GetCurrentProcess().Id;
                    string bat =
                        "@echo off\r\n" +
                        "chcp 65001 >nul\r\n" +
                        "ping -n 3 127.0.0.1 >nul\r\n" +
                        "taskkill /F /PID " + pid + " >nul 2>&1\r\n" +
                        "xcopy /E /Y /I \"" + extractDir + "\\*\" \"" + appDir + "\\\" >nul\r\n" +
                        "start \"\" \"" + exePath + "\"\r\n" +
                        "rd /s /q \"" + workDir + "\" >nul 2>&1\r\n";
                    File.WriteAllText(cmdPath, bat, new UTF8Encoding(false));

                    if (onProgress != null) onProgress(100, "准备完成，正在自动重启升级...");
                    ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c \"" + cmdPath + "\"");
                    psi.WindowStyle = ProcessWindowStyle.Hidden;
                    psi.CreateNoWindow = true;
                    Process.Start(psi);

                    if (onDone != null) onDone(true, "升级包验证通过，软件正在自动重启完成更新。");
                }
                catch (Exception ex)
                {
                    if (onDone != null) onDone(false, ex.Message);
                }
            }));
            t.IsBackground = true;
            t.Start();
        }

        public static string ComputeSha256(string filePath)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream fs = File.OpenRead(filePath))
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        public static string ParseExecutableFromCommandLine(string rawCmd)
        {
            if (string.IsNullOrEmpty(rawCmd)) return "";
            string s = rawCmd.Trim();
            if (s.StartsWith("\""))
            {
                int endQ = s.IndexOf('"', 1);
                if (endQ > 1) return s.Substring(1, endQ - 1).Trim();
                return s.Trim('"').Trim();
            }
            int exeIdx = s.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeIdx > 0)
            {
                return s.Substring(0, exeIdx + 4).Trim();
            }
            int sp = s.IndexOf(' ');
            return sp > 0 ? s.Substring(0, sp).Trim() : s;
        }

        public static bool ShouldOverwriteCandidate(string candidateVersion, string currentVersion)
        {
            if (string.IsNullOrEmpty(candidateVersion)) return true;
            string trimmed = candidateVersion.Trim();
            if (string.IsNullOrEmpty(trimmed)) return true;
            return CompareVersions(trimmed, currentVersion) < 0;
        }

        public static bool CopyDirectoryRecursive(string srcDir, string dstDir)
        {
            try
            {
                if (string.IsNullOrEmpty(srcDir) || string.IsNullOrEmpty(dstDir)) return false;
                if (!Directory.Exists(srcDir)) return false;
                string fullSrc = Path.GetFullPath(srcDir).TrimEnd('\\');
                string fullDst = Path.GetFullPath(dstDir).TrimEnd('\\');
                if (string.Equals(fullSrc, fullDst, StringComparison.OrdinalIgnoreCase)) return true;

                if (!Directory.Exists(fullDst)) Directory.CreateDirectory(fullDst);

                string[] files = Directory.GetFiles(fullSrc);
                for (int i = 0; i < files.Length; i++)
                {
                    string name = Path.GetFileName(files[i]);
                    string dstFile = Path.Combine(fullDst, name);
                    File.Copy(files[i], dstFile, true);
                }

                string[] dirs = Directory.GetDirectories(fullSrc);
                for (int i = 0; i < dirs.Length; i++)
                {
                    string name = Path.GetFileName(dirs[i]);
                    CopyDirectoryRecursive(dirs[i], Path.Combine(fullDst, name));
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void AddCandidateIfValid(List<string> candidates, HashSet<string> seen, string path, string currentExeFull)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                string full = Path.GetFullPath(path.Trim());
                if (string.Equals(full, currentExeFull, StringComparison.OrdinalIgnoreCase)) return;
                string dir = Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, "build.ps1"))) return;
                if (seen.Add(full.ToLowerInvariant()))
                {
                    candidates.Add(full);
                }
            }
            catch { }
        }

        private static string ReadShortcutTarget(string lnkPath)
        {
            try
            {
                if (!File.Exists(lnkPath)) return "";
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return "";
                object shell = Activator.CreateInstance(shellType);
                object sc = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                if (sc == null) return "";
                object tp = sc.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, sc, null);
                return tp != null ? tp.ToString() : "";
            }
            catch
            {
                return "";
            }
        }

        private static void WriteShortcutTarget(string lnkPath, string targetExe)
        {
            try
            {
                string dir = Path.GetDirectoryName(targetExe);
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return;
                object shell = Activator.CreateInstance(shellType);
                object sc = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type scT = sc.GetType();
                scT.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { targetExe });
                scT.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { dir });
                scT.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { targetExe + ",0" });
                scT.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { "HOPEdesktop 全桌面琉璃化与悬浮交互工坊" });
                scT.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
            }
            catch { }
        }

        private static bool CopyFileWithRetry(string src, string dst)
        {
            for (int attempt = 0; attempt < 4; attempt++)
            {
                try
                {
                    File.Copy(src, dst, true);
                    return true;
                }
                catch
                {
                    Thread.Sleep(220);
                }
            }
            return false;
        }

        public static LegacyUpgradeReport DetectAndOverwriteLegacyInstalls()
        {
            LegacyUpgradeReport report = new LegacyUpgradeReport
            {
                Upgraded = false,
                DetectedOldVersion = "",
                OverwrittenCount = 0,
                StoppedProcessCount = 0,
                SummaryMessage = ""
            };

            try
            {
                string currentExe = Path.GetFullPath(Assembly.GetExecutingAssembly().Location);
                string currentDir = Path.GetDirectoryName(currentExe);
                string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string stdHopeDir = Path.Combine(localApp, "Programs\\HOPEdesktop");
                string stdLegacyDir = Path.Combine(localApp, "Programs\\AuraBarStudio");

                List<string> candidates = new List<string>();
                HashSet<string> seen = new HashSet<string>();

                // 1. Running processes (HOPEdesktop / AuraBarStudio only; never touch TranslucentTB)
                int myPid = Process.GetCurrentProcess().Id;
                string[] procNames = new string[] { "HOPEdesktop", "AuraBarStudio" };
                for (int pi = 0; pi < procNames.Length; pi++)
                {
                    try
                    {
                        Process[] list = Process.GetProcessesByName(procNames[pi]);
                        for (int j = 0; j < list.Length; j++)
                        {
                            if (list[j].Id == myPid) continue;
                            try
                            {
                                string exePath = list[j].MainModule != null ? list[j].MainModule.FileName : "";
                                AddCandidateIfValid(candidates, seen, exePath, currentExe);
                            }
                            catch { }
                        }
                    }
                    catch { }
                }

                // 2. Standard per-user install folders
                AddCandidateIfValid(candidates, seen, Path.Combine(stdHopeDir, "HOPEdesktop.exe"), currentExe);
                AddCandidateIfValid(candidates, seen, Path.Combine(stdLegacyDir, "AuraBarStudio.exe"), currentExe);
                AddCandidateIfValid(candidates, seen, Path.Combine(stdLegacyDir, "HOPEdesktop.exe"), currentExe);

                // 3. Auto-start registry entry
                string regExe = "";
                try
                {
                    using (RegistryKey rk = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run"))
                    {
                        if (rk != null)
                        {
                            object rv = rk.GetValue("GezhiAuraBarStudio");
                            if (rv != null) regExe = ParseExecutableFromCommandLine(rv.ToString());
                        }
                    }
                }
                catch { }
                AddCandidateIfValid(candidates, seen, regExe, currentExe);

                // 4. Desktop shortcuts
                List<string> deskDirs = new List<string>();
                deskDirs.Add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
                try
                {
                    string od = Environment.GetEnvironmentVariable("OneDrive");
                    if (!string.IsNullOrEmpty(od)) deskDirs.Add(Path.Combine(od, "Desktop"));
                }
                catch { }
                for (int di = 0; di < deskDirs.Count; di++)
                {
                    if (string.IsNullOrEmpty(deskDirs[di]) || !Directory.Exists(deskDirs[di])) continue;
                    AddCandidateIfValid(candidates, seen, ReadShortcutTarget(Path.Combine(deskDirs[di], "HOPEdesktop.lnk")), currentExe);
                    AddCandidateIfValid(candidates, seen, ReadShortcutTarget(Path.Combine(deskDirs[di], "格致灵栏 AuraBar.lnk")), currentExe);
                }

                // Inspect existing candidates for older version
                List<string> legacyPaths = new List<string>();
                string firstOldVer = "";
                for (int i = 0; i < candidates.Count; i++)
                {
                    string cand = candidates[i];
                    if (!File.Exists(cand)) continue;
                    string ver = "";
                    try
                    {
                        FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(cand);
                        ver = !string.IsNullOrEmpty(fvi.FileVersion) ? fvi.FileVersion : fvi.ProductVersion;
                    }
                    catch { }

                    bool isLegacyName = string.Equals(Path.GetFileName(cand), "AuraBarStudio.exe", StringComparison.OrdinalIgnoreCase);
                    if (isLegacyName || ShouldOverwriteCandidate(ver, CurrentVersion))
                    {
                        legacyPaths.Add(cand);
                        if (string.IsNullOrEmpty(firstOldVer) && !string.IsNullOrEmpty(ver))
                        {
                            firstOldVer = ver.Trim();
                        }
                    }
                }

                if (legacyPaths.Count == 0) return report;

                // Stop running legacy processes before replacing binaries
                for (int pi = 0; pi < procNames.Length; pi++)
                {
                    try
                    {
                        Process[] list = Process.GetProcessesByName(procNames[pi]);
                        for (int j = 0; j < list.Length; j++)
                        {
                            if (list[j].Id == myPid) continue;
                            try
                            {
                                list[j].Kill();
                                list[j].WaitForExit(2500);
                                report.StoppedProcessCount++;
                            }
                            catch { }
                        }
                    }
                    catch { }
                }
                if (report.StoppedProcessCount > 0) Thread.Sleep(250);

                string preferredTargetExe = "";
                for (int i = 0; i < legacyPaths.Count; i++)
                {
                    string cand = legacyPaths[i];
                    string candDir = Path.GetDirectoryName(cand);
                    bool isLegacyBrandDir =
                        string.Equals(Path.GetFileName(cand), "AuraBarStudio.exe", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(Path.GetFileName(candDir), "AuraBarStudio", StringComparison.OrdinalIgnoreCase);

                    string targetDir = isLegacyBrandDir ? stdHopeDir : candDir;
                    if (!Directory.Exists(targetDir)) Directory.CreateDirectory(targetDir);

                    string targetExe = Path.Combine(targetDir, "HOPEdesktop.exe");
                    if (!string.Equals(targetExe, currentExe, StringComparison.OrdinalIgnoreCase))
                    {
                        if (CopyFileWithRetry(currentExe, targetExe))
                        {
                            report.OverwrittenCount++;
                            if (string.IsNullOrEmpty(preferredTargetExe) ||
                                string.Equals(targetDir, stdHopeDir, StringComparison.OrdinalIgnoreCase))
                            {
                                preferredTargetExe = targetExe;
                            }
                        }
                    }

                    // Sync supporting folders & scripts from current directory
                    string[] subDirs = new string[] { "assets", "demo_release", "tools" };
                    for (int si = 0; si < subDirs.Length; si++)
                    {
                        string srcSub = Path.Combine(currentDir, subDirs[si]);
                        if (Directory.Exists(srcSub))
                        {
                            CopyDirectoryRecursive(srcSub, Path.Combine(targetDir, subDirs[si]));
                        }
                    }
                    string[] batNames = new string[] { "安装HOPEdesktop.bat", "卸载HOPEdesktop.bat" };
                    for (int bi = 0; bi < batNames.Length; bi++)
                    {
                        string srcBat = Path.Combine(currentDir, batNames[bi]);
                        if (File.Exists(srcBat))
                        {
                            CopyFileWithRetry(srcBat, Path.Combine(targetDir, batNames[bi]));
                        }
                    }

                    // Clean up legacy AuraBarStudio binary/directory safely
                    if (isLegacyBrandDir)
                    {
                        try { if (File.Exists(cand)) File.Delete(cand); } catch { }
                        try
                        {
                            if (string.Equals(candDir, stdLegacyDir, StringComparison.OrdinalIgnoreCase) && Directory.Exists(candDir))
                            {
                                Directory.Delete(candDir, true);
                            }
                        }
                        catch { }
                    }
                }

                // Update AutoStart entry if it existed and pointed to an old/migrated executable
                string linkTarget = !string.IsNullOrEmpty(preferredTargetExe) ? preferredTargetExe : currentExe;
                try
                {
                    using (RegistryKey rk = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run"))
                    {
                        if (rk != null)
                        {
                            object curVal = rk.GetValue("GezhiAuraBarStudio");
                            if (curVal != null)
                            {
                                rk.SetValue("GezhiAuraBarStudio", "\"" + linkTarget + "\" --tray");
                            }
                        }
                    }
                }
                catch { }

                // Clean old desktop shortcuts and refresh existing HOPEdesktop.lnk if pointed to old install
                for (int di = 0; di < deskDirs.Count; di++)
                {
                    if (string.IsNullOrEmpty(deskDirs[di]) || !Directory.Exists(deskDirs[di])) continue;
                    string oldLnk = Path.Combine(deskDirs[di], "格致灵栏 AuraBar.lnk");
                    try { if (File.Exists(oldLnk)) File.Delete(oldLnk); } catch { }

                    string mainLnk = Path.Combine(deskDirs[di], "HOPEdesktop.lnk");
                    if (File.Exists(mainLnk))
                    {
                        string curLnkTarget = ReadShortcutTarget(mainLnk);
                        if (!string.IsNullOrEmpty(curLnkTarget) &&
                            !string.Equals(curLnkTarget, linkTarget, StringComparison.OrdinalIgnoreCase))
                        {
                            WriteShortcutTarget(mainLnk, linkTarget);
                        }
                    }
                }

                report.Upgraded = (report.OverwrittenCount > 0 || report.StoppedProcessCount > 0);
                report.DetectedOldVersion = !string.IsNullOrEmpty(firstOldVer) ? ("v" + firstOldVer) : "历史旧版本";
                if (report.Upgraded)
                {
                    report.SummaryMessage = string.Format("检测到旧版本 ({0})，已自动覆盖升级至 v{1}", report.DetectedOldVersion, CurrentVersion);
                }
            }
            catch { }

            return report;
        }

        public static bool SelfCheckLegacyUpgradeVerify()
        {
            string p1 = ParseExecutableFromCommandLine("\"C:\\Program Files\\HOPEdesktop\\HOPEdesktop.exe\" --tray");
            if (!string.Equals(p1, "C:\\Program Files\\HOPEdesktop\\HOPEdesktop.exe", StringComparison.OrdinalIgnoreCase)) return false;

            string p2 = ParseExecutableFromCommandLine("C:\\Legacy\\AuraBarStudio.exe --init");
            if (!string.Equals(p2, "C:\\Legacy\\AuraBarStudio.exe", StringComparison.OrdinalIgnoreCase)) return false;

            if (!ShouldOverwriteCandidate("2.5.1", CurrentVersion)) return false;
            if (!ShouldOverwriteCandidate("", CurrentVersion)) return false;
            if (ShouldOverwriteCandidate(CurrentVersion, CurrentVersion)) return false;
            if (ShouldOverwriteCandidate("3.1.0", CurrentVersion)) return false;

            string tmpRoot = Path.Combine(Path.GetTempPath(), "hopedesktop_legacy_check_" + Guid.NewGuid().ToString("N"));
            try
            {
                string srcDir = Path.Combine(tmpRoot, "src");
                string dstDir = Path.Combine(tmpRoot, "dst");
                Directory.CreateDirectory(Path.Combine(srcDir, "assets"));
                Directory.CreateDirectory(Path.Combine(dstDir, "assets"));
                File.WriteAllText(Path.Combine(srcDir, "assets\\marker.txt"), "v3.0.0", Encoding.UTF8);
                File.WriteAllText(Path.Combine(dstDir, "assets\\marker.txt"), "v2.5.1", Encoding.UTF8);
                if (!CopyDirectoryRecursive(srcDir, dstDir)) return false;
                string updated = File.ReadAllText(Path.Combine(dstDir, "assets\\marker.txt"), Encoding.UTF8);
                return updated == "v3.0.0";
            }
            finally
            {
                try { if (Directory.Exists(tmpRoot)) Directory.Delete(tmpRoot, true); } catch { }
            }
        }
    }
}
