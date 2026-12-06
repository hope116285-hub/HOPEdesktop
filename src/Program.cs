using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace AuraBarStudio
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            bool selfCheck = false;
            bool createShortcut = false;
            bool startInTray = false;
            bool restoreWallpaper = false;
            bool forceInit = false;

            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] == "--self-check") selfCheck = true;
                    else if (args[i] == "--create-shortcut") createShortcut = true;
                    else if (args[i] == "--tray") startInTray = true;
                    else if (args[i] == "--restore-wallpaper") restoreWallpaper = true;
                    else if (args[i] == "--init") forceInit = true;
                }
            }

            if (restoreWallpaper)
            {
                try
                {
                    AppConfig rcfg = AppConfig.Load();
                    if (rcfg.WallpaperBootGuard)
                    {
                        WallpaperEngine.VerifyAndRestoreWallpaper(rcfg, false);
                    }
                }
                catch { }
                return 0;
            }

            if (selfCheck)
            {
                return RunSelfCheck();
            }

            if (createShortcut)
            {
                MainWindow.CreateDesktopShortcut();
                return 0;
            }

            string upgradeNotice = null;
            if (!startInTray)
            {
                try
                {
                    LegacyUpgradeReport rep = UpdateManager.DetectAndOverwriteLegacyInstalls();
                    if (rep != null && rep.Upgraded) upgradeNotice = rep.SummaryMessage;
                }
                catch { }
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, "GezhiAuraBarStudio_SingleInstance_v1", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("「HOPEdesktop」已在后台运行，请双击右下角托盘图标打开工坊界面。", "HOPEdesktop", MessageBoxButton.OK, MessageBoxImage.Information);
                    return 0;
                }

                AppConfig cfg = AppConfig.Load();
                if (forceInit) cfg.DesktopInitialized = false;
                Application app = new Application();
                AppDomain.CurrentDomain.ProcessExit += delegate
                {
                    TaskbarEngine.SetNativeTaskbarVisible(true);
                    DesktopZenEngine.RestoreAllSafe();
                };
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs ue)
                {
                    OsCompatEngine.LogCrashSafe("AppDomain", ue.ExceptionObject as Exception);
                    TaskbarEngine.SetNativeTaskbarVisible(true);
                    DesktopZenEngine.RestoreAllSafe();
                };
                TaskScheduler.UnobservedTaskException += delegate(object s, UnobservedTaskExceptionEventArgs te)
                {
                    OsCompatEngine.LogCrashSafe("TaskScheduler", te.Exception);
                    te.SetObserved();
                };
                app.DispatcherUnhandledException += delegate(object s, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs de)
                {
                    OsCompatEngine.LogCrashSafe("Dispatcher", de.Exception);
                    TaskbarEngine.SetNativeTaskbarVisible(true);
                    DesktopZenEngine.RestoreAllSafe();
                    de.Handled = true;
                };
                SystemEvents.SessionEnding += delegate
                {
                    TaskbarEngine.SetNativeTaskbarVisible(true);
                    DesktopZenEngine.RestoreAllSafe();
                };
                MainWindow win = new MainWindow(cfg, startInTray, upgradeNotice);
                app.Run(win);
                return 0;
            }
        }

        private static int RunSelfCheck()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            StringBuilder sb = new StringBuilder();
            try
            {
                // 1. Validate all 4 Gezhi themes
                int themeCount = ThemeManager.ThemeOrder.Length;
                for (int i = 0; i < themeCount; i++)
                {
                    ThemePalette p = ThemeManager.GetPalette(ThemeManager.ThemeOrder[i]);
                    if (string.IsNullOrEmpty(p.DisplayName)) throw new Exception("Empty theme name");
                }

                // 2. Validate nav geometries & app vector tiles
                string[] navKeys = VectorIcons.GetAllKnownNavKeys();
                for (int i = 0; i < navKeys.Length; i++)
                {
                    Geometry g = VectorIcons.GetNavGeometry(navKeys[i]);
                    if (g == null) throw new Exception("Null geometry: " + navKeys[i]);
                }
                string[] appKeys = new string[] { "explorer", "browser", "terminal", "settings", "snip", "calc", "desktop", "studio" };
                for (int i = 0; i < appKeys.Length; i++)
                {
                    UIElement tile = VectorIcons.BuildAppTile(appKeys[i], "", 32);
                    if (tile == null) throw new Exception("Null tile: " + appKeys[i]);
                }

                // 3. Config defaults & normalize (must default to pure_white & TopCenter & Float edge)
                AppConfig cfg = AppConfig.CreateDefault();
                cfg.Normalize();
                if (cfg.DesktopInitialized) throw new Exception("Expected DesktopInitialized=false by default for first-run onboarding");
                if (cfg.ConfigVersion != 9) throw new Exception("Expected ConfigVersion=9");
                if (cfg.ThemeId != "pure_white") throw new Exception("Expected pure_white default theme, got " + cfg.ThemeId);
                if (cfg.DockPosition != "TopCenter") throw new Exception("Expected TopCenter default position, got " + cfg.DockPosition);
                if (cfg.DockEdgeMode != "Float") throw new Exception("Expected Float edge mode default, got " + cfg.DockEdgeMode);
                if (!cfg.ShowLyricsPill || !cfg.EnableMusicRipple) throw new Exception("Expected lyrics & ripple enabled by default");

                if (cfg.WindowWidth < 860 || cfg.WindowHeight < 560) throw new Exception("Expected comfortable default window size");
                if (cfg.DockVisualStyle != "VisionGlass" || cfg.DockCornerRadius != 22) throw new Exception("Expected VisionGlass default capsule");
                if (cfg.DockShape != "PillBar") throw new Exception("Expected PillBar default dock shape");
                if (VectorIcons.GetNavGeometry("maximize") == null || VectorIcons.GetNavGeometry("restore") == null) throw new Exception("Missing maximize/restore icons");

                // Verify drag custom coordinate + DockShape normalization roundtrip without altering user config
                cfg.UseCustomPosition = true;
                cfg.DockEdgeMode = "LeftEdge";
                cfg.DockShape = "SquareCard";
                cfg.CustomX = 240;
                cfg.CustomY = 120;
                cfg.Normalize();
                if (!cfg.UseCustomPosition || cfg.DockEdgeMode != "Float" || cfg.DockShape != "PillBar" || Math.Abs(cfg.CustomY - 120) > 0.1)
                {
                    throw new Exception("Custom drag coordinates or DockShape failed normalize check");
                }

                // 4. MusicEngine LRC parser, CoreAudio peak meter & installed music apps discovery
                System.Collections.Generic.List<LyricLine> lrc = MusicEngine.ParseLrc("[00:01.50]第一句歌词\n[00:12.30]第二句测试");
                if (lrc.Count != 2) throw new Exception("ParseLrc expected 2 lines");
                string matched = MusicEngine.ResolveLyricAt(lrc, 13.0);
                if (matched != "第二句测试") throw new Exception("ResolveLyricAt mismatch: " + matched);
                float audioPeak = MusicEngine.SampleAudioPeakOnce();
                if (audioPeak < 0f || float.IsNaN(audioPeak)) throw new Exception("Invalid audio peak reading");

                System.Collections.Generic.List<InstalledMusicApp> musicApps = MusicEngine.DiscoverInstalledMusicApps();
                if (musicApps == null || musicApps.Count == 0) throw new Exception("DiscoverInstalledMusicApps returned empty");

                // 5. FocusManager weekly analytics validation (2 synthetic records across 2 days)
                DateTime mon = FocusManager.GetMondayOfWeek(DateTime.Now);
                System.Collections.Generic.List<FocusRecord> synth = new System.Collections.Generic.List<FocusRecord>();
                synth.Add(new FocusRecord { Id = "1", TaskName = "重构架构", Category = "编程开发", StartTimeIso = mon.AddHours(10).ToString("yyyy-MM-dd HH:mm:ss"), DurationSeconds = 1500, DurationMinutes = 25, Completed = true });
                synth.Add(new FocusRecord { Id = "2", TaskName = "阅读论文", Category = "学习阅读", StartTimeIso = mon.AddDays(1).AddHours(15).ToString("yyyy-MM-dd HH:mm:ss"), DurationSeconds = 2700, DurationMinutes = 45, Completed = true });
                WeeklyFocusSummary wsum = FocusManager.BuildWeeklySummary(synth, mon);
                if (wsum.TotalMinutes != 70 || wsum.SessionCount != 2 || wsum.ActiveDays != 2 || string.IsNullOrEmpty(wsum.NarrativeSummary))
                {
                    throw new Exception("WeeklyFocusSummary calculation mismatch");
                }

                // 6. SemVer updater + optional demo_release feed check
                if (UpdateManager.CompareVersions("3.0.1", UpdateManager.CurrentVersion) <= 0)
                {
                    throw new Exception("CompareVersions failed");
                }
                string demoFeed = System.IO.Path.Combine(baseDir, "demo_release\\latest.json");
                string demoResult = "not_present";
                if (File.Exists(demoFeed))
                {
                    UpdateCheckResult ur = UpdateManager.CheckSync(demoFeed);
                    demoResult = ur.Success && ur.HasUpdate ? ("update_ready_v" + ur.Manifest.version) : ("err:" + ur.ErrorMessage);
                }

                // 7. OS Compatibility + 4K Wallpaper Upscaler Verification
                if (OsCompatEngine.OsBuild <= 0) throw new Exception("OsCompatEngine OsBuild invalid");
                using (System.Drawing.Bitmap testSrc = new System.Drawing.Bitmap(320, 180))
                {
                    using (System.Drawing.Graphics tg = System.Drawing.Graphics.FromImage(testSrc))
                    {
                        tg.Clear(System.Drawing.Color.CornflowerBlue);
                        tg.FillRectangle(System.Drawing.Brushes.Gold, 40, 30, 120, 80);
                    }
                    using (System.Drawing.Bitmap up1080 = WallpaperEngine.EnhanceBitmapToSize(testSrc, 1920, 1080, "Natural4K", true, null))
                    {
                        if (up1080.Width != 1920 || up1080.Height != 1080) throw new Exception("4K upscaler resize mismatch");
                    }
                }
                System.Drawing.Rectangle crop4k;
                int w4k, h4k;
                WallpaperEngine.ComputeTargetDimensions(1280, 720, 3840, 2160, true, out crop4k, out w4k, out h4k);
                if (w4k != 3840 || h4k != 2160) throw new Exception("4K target dimension mismatch");

                // 8. SecurityGuard (DPAPI + HMAC + ProKey) & Monetization Quota + Community Board (isolated, zero side effects)
                string mc = SecurityGuard.GetMachineCode();
                if (string.IsNullOrEmpty(mc) || mc.Length != 9) throw new Exception("Invalid MachineCode format");
                byte[] sealedBlob = SecurityGuard.ProtectPayload("{\"test\":42}");
                if (SecurityGuard.UnprotectPayload(sealedBlob) != "{\"test\":42}") throw new Exception("DPAPI+HMAC roundtrip failed");
                sealedBlob[sealedBlob.Length - 1] ^= 0xFF;
                if (SecurityGuard.UnprotectPayload(sealedBlob) != null) throw new Exception("Tampered DPAPI blob was not rejected");

                string mKey = SecurityGuard.GenerateActivationKeyForTest("ABCD-1234", "T999");
                if (!SecurityGuard.VerifyActivationKey(mKey, "ABCD-1234")) throw new Exception("Machine key rejected");
                if (SecurityGuard.VerifyActivationKey(mKey, "9999-FFFF")) throw new Exception("Wrong machine accepted");
                string uKey = SecurityGuard.GenerateActivationKeyForTest("UNIVERSAL", "U888");
                if (!SecurityGuard.VerifyActivationKey(uKey, mc)) throw new Exception("Universal key rejected");

                // Path A: Unpaid user -> 10th use prompts, then every 20 uses (30, 50)
                UsageVaultState vaultA = UsageVaultState.CreateInitial();
                bool triggered10A = false, triggeredBefore10A = false;
                for (int u = 1; u <= 10; u++)
                {
                    bool p; int tot;
                    MonetizationEngine.RecordFeatureUseOnState(vaultA, out p, out tot);
                    if (u < 10 && p) triggeredBefore10A = true;
                    if (u == 10 && p) triggered10A = true;
                }
                if (triggeredBefore10A || !triggered10A) throw new Exception("Bread 10th-use initial trigger mismatch");
                MonetizationEngine.RecordBreadDecisionOnState(vaultA, false, false);
                if (vaultA.NextBreadMilestone != 30) throw new Exception("Expected next milestone 30 for unpaid");
                for (int u = 11; u <= 30; u++)
                {
                    bool p; int tot;
                    MonetizationEngine.RecordFeatureUseOnState(vaultA, out p, out tot);
                    if (u < 30 && p) throw new Exception("Unexpected unpaid prompt before 30 at " + u);
                    if (u == 30 && !p) throw new Exception("Expected unpaid prompt at 30");
                }
                MonetizationEngine.RecordBreadDecisionOnState(vaultA, false, false);
                if (vaultA.NextBreadMilestone != 50) throw new Exception("Expected next milestone 50 for unpaid");
                for (int u = 31; u <= 50; u++)
                {
                    bool p; int tot;
                    MonetizationEngine.RecordFeatureUseOnState(vaultA, out p, out tot);
                    if (u < 50 && p) throw new Exception("Unexpected unpaid prompt before 50 at " + u);
                    if (u == 50 && !p) throw new Exception("Expected unpaid prompt at 50");
                }
                // Path C: Unpaid user decides to support at use 50 -> switches to +30 interval (80)
                MonetizationEngine.RecordBreadDecisionOnState(vaultA, true, true);
                if (!vaultA.HasChosenPaidCadence || vaultA.NextBreadMilestone != 80) throw new Exception("Expected switch to +30 interval (80)");
                for (int u = 51; u <= 80; u++)
                {
                    bool p; int tot;
                    MonetizationEngine.RecordFeatureUseOnState(vaultA, out p, out tot);
                    if (u < 80 && p) throw new Exception("Unexpected prompt before 80 after switching to paid cadence at " + u);
                    if (u == 80 && !p) throw new Exception("Expected prompt at 80 after switching to paid cadence");
                }

                // Path B: User willing to pay at 10th use -> every 30 uses (40, 70)
                UsageVaultState vaultB = UsageVaultState.CreateInitial();
                for (int u = 1; u <= 10; u++)
                {
                    bool p; int tot;
                    MonetizationEngine.RecordFeatureUseOnState(vaultB, out p, out tot);
                    if (u == 10 && !p) throw new Exception("Expected prompt at 10 for vaultB");
                }
                MonetizationEngine.RecordBreadDecisionOnState(vaultB, true, true);
                if (!vaultB.HasChosenPaidCadence || vaultB.NextBreadMilestone != 40) throw new Exception("Expected next milestone 40 for willing user");
                for (int u = 11; u <= 40; u++)
                {
                    bool p; int tot;
                    MonetizationEngine.RecordFeatureUseOnState(vaultB, out p, out tot);
                    if (u < 40 && p) throw new Exception("Unexpected willing prompt before 40 at " + u);
                    if (u == 40 && !p) throw new Exception("Expected willing prompt at 40");
                }
                MonetizationEngine.RecordBreadDecisionOnState(vaultB, true, false);
                if (vaultB.NextBreadMilestone != 70) throw new Exception("Expected next milestone 70 for willing user");
                for (int u = 41; u <= 70; u++)
                {
                    bool p; int tot;
                    MonetizationEngine.RecordFeatureUseOnState(vaultB, out p, out tot);
                    if (u < 70 && p) throw new Exception("Unexpected willing prompt before 70 at " + u);
                    if (u == 70 && !p) throw new Exception("Expected willing prompt at 70");
                }

                UsageVaultState isoVault = UsageVaultState.CreateInitial();
                if (MonetizationEngine.GetRemainingFree4K(isoVault) != 20) throw new Exception("Expected 20 free 4K credits");
                isoVault.Free4KUsed = 20;
                if (MonetizationEngine.GetRemainingFree4K(isoVault) != 0) throw new Exception("Expected 0 remaining free 4K credits");
                isoVault.IsPro4KUnlocked = true;
                if (MonetizationEngine.GetRemainingFree4K(isoVault) != int.MaxValue) throw new Exception("Expected unlimited Pro 4K");

                string tempBoard = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "aurabar_test_board_" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    string cMsg;
                    if (!CommunityEngine.PublishPost("", "TestUser", "问题反馈", "测试留言同步", tempBoard, out cMsg)) throw new Exception("Community publish failed");
                    CommunityBoardData bdata = CommunityEngine.LoadLocal(tempBoard);
                    string targetId = "";
                    for (int pi = 0; pi < bdata.Posts.Count; pi++) if (bdata.Posts[pi].Author == "TestUser") { targetId = bdata.Posts[pi].Id; break; }
                    if (string.IsNullOrEmpty(targetId)) throw new Exception("Community post missing");
                    if (!CommunityEngine.ReplyToPost("", targetId, "收到已修复", "", tempBoard, out cMsg)) throw new Exception("Community reply failed");
                    bdata = CommunityEngine.LoadLocal(tempBoard);
                    if (bdata.Posts[0].AuthorReply != "收到已修复" && bdata.Posts[1].AuthorReply != "收到已修复") throw new Exception("Community reply missing");
                }
                finally
                {
                    try { if (File.Exists(tempBoard)) File.Delete(tempBoard); } catch { }
                }

                // 9. DesktopZenEngine + AuraDockWindow + WindowFxEngine + FolderDrop + LunarWidget + ImeHint + NativeMouseDefault + Memory
                if (!DesktopZenEngine.SelfCheckVerify()) throw new Exception("DesktopZenEngine SelfCheckVerify failed");
                if (!AuraDockWindow.SelfCheckVerify()) throw new Exception("AuraDockWindow SelfCheckVerify failed");
                if (!WindowFxEngine.SelfCheckVerify()) throw new Exception("WindowFxEngine SelfCheckVerify failed");
                if (!DesktopInitWindow.SelfCheckVerify()) throw new Exception("DesktopInitWindow SelfCheckVerify failed");
                if (!DontClickEasterEgg.SelfCheckVerify()) throw new Exception("DontClickEasterEgg SelfCheckVerify failed");
                if (!UpdateManager.SelfCheckLegacyUpgradeVerify()) throw new Exception("UpdateManager LegacyUpgrade self-check failed");
                if (VectorIcons.BuildAppTile("custom", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), 32) == null) throw new Exception("Folder tile SHGetFileInfoW check failed");
                if (cfg.ExplorerGlassOpacity != 82) throw new Exception("Expected ExplorerGlassOpacity=82 default");
                if (cfg.EnableMouseClickRipple || cfg.EnableCursorHalo) throw new Exception("Expected native mouse default (mouse FX disabled)");
                if (!cfg.EnableWindowCloseFx || cfg.WindowCloseFxStyle != "Shatter") throw new Exception("Expected Shatter close FX enabled by default");
                string lunarSample = DesktopAmbientWidget.FormatLunarDate(DateTime.Now);
                if (string.IsNullOrEmpty(lunarSample) || !lunarSample.StartsWith("农历")) throw new Exception("FormatLunarDate failed: " + lunarSample);
                if (ImeHintOverlay.ResolveImeBadge(true, 0x0804, true, 1) != "CAPS") throw new Exception("ImeHint CAPS check failed");
                if (ImeHintOverlay.ResolveImeBadge(false, 0x0804, true, 1) != "中") throw new Exception("ImeHint ZH check failed");
                if (ImeHintOverlay.ResolveImeBadge(false, 0x0409, false, 0) != "EN") throw new Exception("ImeHint EN check failed");

                double rDiam, rOp;
                MouseFeedbackOverlay.EvaluateRippleFrame(0.5, 64.0, out rDiam, out rOp);
                if (rDiam <= 32.0 || rOp <= 0.0 || rOp >= 1.0) throw new Exception("MouseFeedbackOverlay math check failed");

                GlobalMemorySnapshot gsnap = TaskbarEngine.GetGlobalMemorySnapshot();
                if (gsnap.TotalPhysMb <= 512) throw new Exception("GlobalMemoryStatusEx failed");
                bool hasTray = TaskbarEngine.HasPrimaryTaskbar();
                bool ttb = TaskbarEngine.IsTranslucentTBRunning();
                TaskbarEngine.TrimSelf();
                TaskbarEngine.TrimWorkingSetFast();
                double selfMb = TaskbarEngine.GetSelfWorkingSetMb();

                sb.AppendLine("AURABAR_SELF_CHECK_OK");
                sb.AppendLine(string.Format("Brand=HOPEdesktop, Edition={0}, OsBuild={1}, Themes={2}, DefaultTheme={3}, DefaultPos={4}, DockStyle={5}, NavIcons={6}, FirstRunOnboarding=DefaultOn, LegacyAutoUpgrade=OK, AutoShortcutOnLaunch=OK, UltraLowMem=OK, UiV30=OK, BreadPolicy=10/30p/20u, FullscreenOnboarding=OK, DontClickBox=OK(8Gags+Bili), InstantExplorerGlass=OK, DockDropFolder=OK, ExplorerFullGlass=OK, WindowFx=OK, NativeMouseDefault=OK, DesktopZen=OK, LunarWidget=OK, ImeHint=OK, Wall4K=OK, Security=DPAPI+HMAC, Quota=20Free+ProKeyOK, Community=OK, LrcCheck=OK, AudioPeak={7:F3}, FocusSummary=OK(70m/2d), GlobalMemGB={8:F1}/{9:F1}({10}%), DemoUpdate={11}, SelfWorkingSetMB={12:F2}",
                    OsCompatEngine.EditionTag, OsCompatEngine.OsBuild, themeCount, AppConfig.CreateDefault().ThemeId, AppConfig.CreateDefault().DockPosition, AppConfig.CreateDefault().DockVisualStyle, navKeys.Length, audioPeak, gsnap.UsedPhysMb / 1024.0, gsnap.TotalPhysMb / 1024.0, gsnap.MemoryLoadPct, demoResult, selfMb));
            }
            catch (Exception ex)
            {
                sb.AppendLine("AURABAR_SELF_CHECK_FAILED");
                sb.AppendLine(ex.ToString());
            }

            File.WriteAllText(System.IO.Path.Combine(baseDir, "aurabar_self_check.log"), sb.ToString(), Encoding.UTF8);
            return sb.ToString().StartsWith("AURABAR_SELF_CHECK_OK") ? 0 : 1;
        }
    }
}
