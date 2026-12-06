using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace AuraBarStudio
{
    /// <summary>
    /// 致敬龙腾猫跃 PCL2 启动器「百宝箱 · 千万别点」经典整活彩蛋引擎（100% 纯娱乐无害，全可逆可退出）
    /// </summary>
    public static class DontClickEasterEgg
    {
        public const string BilibiliTrollUrl = "https://www.bilibili.com/video/BV1GJ411x7h7";

        public static readonly string[] GagNames = new string[]
        {
            "全员「确定」套娃 × B站大礼",
            "主界面 180° 倒立翻车",
            "抓不到的逃跑按钮",
            "HOPEdesktop 滑稽伪蓝屏",
            "满屏吐槽弹幕暴走",
            "全主题霓虹蹦迪模式",
            "3 秒终极惩罚倒计时 × B站",
            "PCL 风格官方免责声明"
        };

        private static readonly bool[] _unlockedFlags = new bool[8];
        private static int _totalClicks = 0;
        private static int _lastGagIndex = -1;
        private static readonly Random _rng = new Random();

        private static DispatcherTimer _flipResetTimer;
        private static DispatcherTimer _discoTimer;
        private static Action<string> _activeRestoreThemeCallback;
        private static string _discoSavedThemeId;

        public static int TotalClicks
        {
            get { return _totalClicks; }
        }

        public static bool IsUnlocked(int index)
        {
            if (index < 0 || index >= _unlockedFlags.Length) return false;
            return _unlockedFlags[index];
        }

        public static int GetUnlockedCount()
        {
            int cnt = 0;
            for (int i = 0; i < _unlockedFlags.Length; i++)
            {
                if (_unlockedFlags[i]) cnt++;
            }
            return cnt;
        }

        public static void OpenBilibiliVideo()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(BilibiliTrollUrl);
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch { }
        }

        public static int ComputeDailyLuck(DateTime date, string machineCode)
        {
            string seed = string.Format("{0:yyyy-MM-dd}|{1}|PCL_JRRP", date, machineCode ?? "HOPE");
            uint h = 2166136261u;
            for (int i = 0; i < seed.Length; i++)
            {
                h ^= (uint)seed[i];
                h *= 16777619u;
            }
            return (int)(h % 101u);
        }

        public static string GetDailyLuckComment(int score)
        {
            if (score == 100) return "今天人品拉满！去点「千万别点」说不定真不会翻车（才怪）";
            if (score >= 85) return "欧气爆棚！今天适合把桌面整得清清爽爽、顺手给作者投喂个面包";
            if (score >= 60) return "稳稳的幸福，适合静下心来打开番茄钟专注一会儿";
            if (score >= 30) return "中规中矩，建议多用 Ctrl+S，以及千万别乱点红色按钮";
            if (score >= 10) return "略微非酋，今日宜保持桌面极简，远离好奇心陷阱";
            return "大凶警告！强烈建议立刻点击「千万别点」以毒攻毒 😂";
        }

        public static bool SelfCheckVerify()
        {
            if (GagNames == null || GagNames.Length != 8) return false;
            if (string.IsNullOrEmpty(BilibiliTrollUrl) || BilibiliTrollUrl.IndexOf("BV1GJ411x7h7", StringComparison.OrdinalIgnoreCase) < 0) return false;
            DateTime fixedDate = new DateTime(2026, 12, 6);
            int s1 = ComputeDailyLuck(fixedDate, "TEST-0001");
            int s2 = ComputeDailyLuck(fixedDate, "TEST-0001");
            if (s1 < 0 || s1 > 100 || s1 != s2) return false;
            return !string.IsNullOrEmpty(GetDailyLuckComment(s1));
        }

        public static void ResetInterfaceState(Border mainRootBorder, Action<string> applyThemeTemp, string originalThemeId)
        {
            if (_flipResetTimer != null)
            {
                try { _flipResetTimer.Stop(); } catch { }
                _flipResetTimer = null;
            }
            if (_discoTimer != null)
            {
                try { _discoTimer.Stop(); } catch { }
                _discoTimer = null;
            }
            if (mainRootBorder != null)
            {
                mainRootBorder.RenderTransformOrigin = new Point(0.5, 0.5);
                RotateTransform rt = mainRootBorder.RenderTransform as RotateTransform;
                if (rt != null)
                {
                    rt.BeginAnimation(RotateTransform.AngleProperty, null);
                    rt.Angle = 0.0;
                }
                else
                {
                    mainRootBorder.RenderTransform = Transform.Identity;
                }
            }
            string restoreId = !string.IsNullOrEmpty(_discoSavedThemeId) ? _discoSavedThemeId : originalThemeId;
            if (_activeRestoreThemeCallback != null && !string.IsNullOrEmpty(restoreId))
            {
                try { _activeRestoreThemeCallback(restoreId); } catch { }
                _activeRestoreThemeCallback = null;
                _discoSavedThemeId = null;
            }
            else if (applyThemeTemp != null && !string.IsNullOrEmpty(restoreId))
            {
                try { applyThemeTemp(restoreId); } catch { }
            }
        }

        public static void TriggerNextGag(
            Window owner,
            Border mainRootBorder,
            ThemePalette pal,
            Action<string> applyThemeTemp,
            string originalThemeId,
            Action<string> showToast,
            Action onStateChanged)
        {
            _totalClicks++;
            int nextIdx = -1;
            for (int i = 0; i < _unlockedFlags.Length; i++)
            {
                if (!_unlockedFlags[i])
                {
                    nextIdx = i;
                    break;
                }
            }
            if (nextIdx < 0)
            {
                do
                {
                    nextIdx = _rng.Next(0, GagNames.Length);
                } while (GagNames.Length > 1 && nextIdx == _lastGagIndex);
            }
            TriggerSpecificGag(nextIdx, owner, mainRootBorder, pal, applyThemeTemp, originalThemeId, showToast, onStateChanged);
        }

        public static void TriggerSpecificGag(
            int gagIndex,
            Window owner,
            Border mainRootBorder,
            ThemePalette pal,
            Action<string> applyThemeTemp,
            string originalThemeId,
            Action<string> showToast,
            Action onStateChanged)
        {
            int idx = Math.Max(0, Math.Min(GagNames.Length - 1, gagIndex));
            _lastGagIndex = idx;
            _unlockedFlags[idx] = true;
            if (onStateChanged != null) onStateChanged();

            ThemePalette safePal = pal ?? ThemeManager.GetPalette("pure_white");

            if (idx == 0) ShowGag0ConfirmInceptionBili(owner, safePal, showToast);
            else if (idx == 1) TriggerGag1FlipMainWindow(mainRootBorder, showToast);
            else if (idx == 2) ShowGag2RunawayButton(owner, safePal, showToast);
            else if (idx == 3) ShowGag3FakeBlueScreen(owner, showToast);
            else if (idx == 4) ShowGag4DanmakuStorm(owner, safePal, showToast);
            else if (idx == 5) TriggerGag5NeonDisco(applyThemeTemp, originalThemeId, showToast);
            else if (idx == 6) ShowGag6CountdownBili(owner, safePal, showToast);
            else ShowGag7PclDisclaimer(owner, safePal, showToast);
        }

        // =========================================================================
        // Gag 0: 全员「确定」套娃对话 × 跳转 B站 BV1GJ411x7h7
        // =========================================================================
        private static void ShowGag0ConfirmInceptionBili(Window owner, ThemePalette pal, Action<string> showToast)
        {
            int step = 0;
            Window win = CreateLayeredPopupWindow(owner, pal, "PCL2 经典套娃警告", 456);
            StackPanel body = new StackPanel();
            TextBlock msgTxt = new TextBlock
            {
                Text = "不是，上面不是明晃晃写着「千万别点」四个大字吗？你怎么还真点啊？！",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Brush(pal.TextPrimary),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 22,
                Margin = new Thickness(0, 0, 0, 8)
            };
            TextBlock subTxt = new TextBlock
            {
                Text = "现在给你三次反悔机会，请慎重选择下方按钮：",
                FontSize = 12,
                Foreground = ThemeManager.Brush(pal.TextMuted),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 16)
            };
            body.Children.Add(msgTxt);
            body.Children.Add(subTxt);

            Grid btnRow = new Grid();
            btnRow.ColumnDefinitions.Add(new ColumnDefinition());
            btnRow.ColumnDefinitions.Add(new ColumnDefinition());
            btnRow.ColumnDefinitions.Add(new ColumnDefinition());

            Button b1 = MakeDialogButton(pal, "确定", false);
            Button b2 = MakeDialogButton(pal, "还是确定", true);
            Button b3 = MakeDialogButton(pal, "坚决确定", false);
            b1.Margin = new Thickness(0, 0, 6, 0);
            b2.Margin = new Thickness(3, 0, 3, 0);
            b3.Margin = new Thickness(6, 0, 0, 0);
            Grid.SetColumn(b1, 0);
            Grid.SetColumn(b2, 1);
            Grid.SetColumn(b3, 2);
            btnRow.Children.Add(b1);
            btnRow.Children.Add(b2);
            btnRow.Children.Add(b3);
            body.Children.Add(btnRow);

            Action advance = delegate
            {
                step++;
                if (step == 1)
                {
                    msgTxt.Text = "检测到好奇心严重超标！⚠️ 都让你别点了还点「确定」？";
                    subTxt.Text = "再点一次就要为您奉上作者龙腾猫跃同款神秘大礼了哦！";
                    b1.Content = "我就点！";
                    b2.Content = "快端上来吧";
                    b3.Content = "不怕，继续确定";
                }
                else if (step == 2)
                {
                    msgTxt.Text = "🎁 恭喜解锁最高机密隐藏福利！";
                    subTxt.Text = "即将为您用默认浏览器打开「你绝对意想不到的 B 站绝世好活」，记得开声音！";
                    b1.Visibility = Visibility.Collapsed;
                    b3.Visibility = Visibility.Collapsed;
                    Grid.SetColumnSpan(b2, 3);
                    b2.Margin = new Thickness(0);
                    b2.Content = "立即打开 B 站神秘视频 🎵";
                }
                else
                {
                    OpenBilibiliVideo();
                    if (showToast != null) showToast("🎵 你被骗了！B 站经典名曲《Never Gonna Give You Up》已送达");
                    win.Close();
                }
            };

            b1.Click += delegate { advance(); };
            b2.Click += delegate { advance(); };
            b3.Click += delegate { advance(); };

            AttachBodyAndShow(win, pal, "sparkles", "「千万别点」互动警报", "致敬 PCL2 百宝箱经典名场面", body);
        }

        // =========================================================================
        // Gag 1: 主界面 180° 倒立翻车（4.5 秒后自动翻正）
        // =========================================================================
        private static void TriggerGag1FlipMainWindow(Border mainRootBorder, Action<string> showToast)
        {
            if (mainRootBorder == null) return;
            if (_flipResetTimer != null)
            {
                try { _flipResetTimer.Stop(); } catch { }
            }
            mainRootBorder.RenderTransformOrigin = new Point(0.5, 0.5);
            RotateTransform rt = mainRootBorder.RenderTransform as RotateTransform;
            if (rt == null)
            {
                rt = new RotateTransform(0);
                mainRootBorder.RenderTransform = rt;
            }
            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
            rt.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(180.0, TimeSpan.FromMilliseconds(480)) { EasingFunction = ease });
            if (showToast != null) showToast("🙃 完了完了！界面被你点倒立翻车了（4.5 秒后自动翻正）");

            _flipResetTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.5) };
            _flipResetTimer.Tick += delegate
            {
                _flipResetTimer.Stop();
                _flipResetTimer = null;
                rt.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(460)) { EasingFunction = ease });
                if (showToast != null) showToast("已重新扶正！下次别乱点咯~");
            };
            _flipResetTimer.Start();
        }

        // =========================================================================
        // Gag 2: 抓不到的逃跑按钮
        // =========================================================================
        private static void ShowGag2RunawayButton(Window owner, ThemePalette pal, Action<string> showToast)
        {
            Window win = CreateLayeredPopupWindow(owner, pal, "抓不到我", 480);
            Canvas arena = new Canvas
            {
                Width = 420,
                Height = 230,
                Background = ThemeManager.Brush(pal.BgSurface2),
                ClipToBounds = true
            };

            TextBlock tip = new TextBlock
            {
                Text = "试试看能不能点到下面这个按钮关闭我 👇",
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                Foreground = ThemeManager.Brush(pal.TextMuted)
            };
            Canvas.SetLeft(tip, 84);
            Canvas.SetTop(tip, 14);
            arena.Children.Add(tip);

            Button runner = MakeDialogButton(pal, "点我关闭彩蛋", true);
            runner.Width = 148;
            runner.Height = 36;
            Canvas.SetLeft(runner, 136);
            Canvas.SetTop(runner, 98);
            arena.Children.Add(runner);

            string[] taunts = new string[]
            {
                "点不到我~ 😜",
                "略略略，手速不行啊",
                "差一点点就抓到了！",
                "你抓得着吗你",
                "再追我就要去B站了",
                "好吧认输，让你点一下 ❤️"
            };
            int dodges = 0;

            runner.MouseEnter += delegate
            {
                if (dodges >= 6) return;
                dodges++;
                runner.Content = taunts[Math.Min(taunts.Length - 1, dodges - 1)];
                double nx = _rng.Next(18, 250);
                double ny = _rng.Next(48, 178);
                Canvas.SetLeft(runner, nx);
                Canvas.SetTop(runner, ny);
                if (dodges >= 6)
                {
                    tip.Text = "跑不动了，这次真的站着不动让你点 👇";
                }
            };
            runner.Click += delegate
            {
                if (showToast != null) showToast("🏆 抓到逃跑按钮！反射神经测试通过");
                win.Close();
            };

            AttachBodyAndShow(win, pal, "bolt", "极限拉扯挑战", "支持按 Esc 随时跳过", arena);
        }

        // =========================================================================
        // Gag 3: 滑稽伪蓝屏（纯无害整活窗口，点击任意处或 Esc 秒关闭）
        // =========================================================================
        private static void ShowGag3FakeBlueScreen(Window owner, Action<string> showToast)
        {
            Window bsod = new Window
            {
                Title = "HOPEdesktop · 愚人整活",
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                Topmost = true,
                ShowInTaskbar = false,
                ResizeMode = ResizeMode.NoResize,
                Width = 620,
                Height = 360,
                WindowStartupLocation = owner != null && owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen
            };
            if (owner != null && owner.IsVisible) bsod.Owner = owner;

            UseHighDpiDefaults(bsod);

            Border card = new Border
            {
                CornerRadius = new CornerRadius(18),
                Background = ThemeManager.Brush(Color.FromRgb(0x00, 0x78, 0xD7)),
                Padding = new Thickness(34, 28, 34, 26),
                Cursor = Cursors.Hand
            };
            StackPanel sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = ":(", FontSize = 54, FontWeight = FontWeights.Light, Foreground = Brushes.White });
            TextBlock head = new TextBlock
            {
                Text = "你的 HOPEdesktop 遇到了一点好奇心问题，需要冷静一下。\n我们正在替你收集滑稽表情包，然后假装重启。",
                FontSize = 15,
                Foreground = Brushes.White,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 24,
                Margin = new Thickness(0, 12, 0, 14)
            };
            sp.Children.Add(head);

            TextBlock pctTxt = new TextBlock
            {
                Text = "0% 已完成",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                Margin = new Thickness(0, 0, 0, 16)
            };
            sp.Children.Add(pctTxt);

            sp.Children.Add(new TextBlock
            {
                Text = "终止代码：CURIOSITY_KILLED_THE_TASKBAR（纯属整活彩蛋 · 点击窗口或按 Esc 立即关闭）",
                FontSize = 11.5,
                Foreground = ThemeManager.Brush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)),
                TextWrapping = TextWrapping.Wrap
            });
            card.Child = sp;
            bsod.Content = card;

            int pct = 0;
            DispatcherTimer t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(45) };
            t.Tick += delegate
            {
                if (pct < 99)
                {
                    pct += 3;
                    if (pct > 99) pct = 99;
                    pctTxt.Text = pct + "% 已完成";
                }
                else
                {
                    t.Stop();
                    head.Text = "哈哈骗你的！你的电脑、桌面和文件完全安全 😂\n欢迎回来继续使用极简流畅的 HOPEdesktop！";
                    pctTxt.Text = "100% 整活完毕（点击任意处关闭）";
                }
            };

            card.MouseLeftButtonUp += delegate { t.Stop(); bsod.Close(); if (showToast != null) showToast("😂 虚惊一场！纯属娱乐小彩蛋"); };
            bsod.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) { t.Stop(); bsod.Close(); } };
            bsod.Loaded += delegate { t.Start(); };
            bsod.Show();
        }

        // =========================================================================
        // Gag 4: 满屏吐槽弹幕暴走（纯透明鼠标穿透）
        // =========================================================================
        private static void ShowGag4DanmakuStorm(Window owner, ThemePalette pal, Action<string> showToast)
        {
            double w = owner != null && owner.IsVisible ? owner.ActualWidth : 920;
            double h = owner != null && owner.IsVisible ? owner.ActualHeight : 600;
            double left = owner != null && owner.IsVisible ? owner.Left : (SystemParameters.PrimaryScreenWidth - w) / 2.0;
            double top = owner != null && owner.IsVisible ? owner.Top : (SystemParameters.PrimaryScreenHeight - h) / 2.0;

            Window layer = new Window
            {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false,
                Topmost = true,
                IsHitTestVisible = false,
                Left = left,
                Top = top,
                Width = Math.Max(640, w),
                Height = Math.Max(420, h)
            };

            Canvas cv = new Canvas { ClipToBounds = true, IsHitTestVisible = false };
            layer.Content = cv;

            string[] quotes = new string[]
            {
                "都说了千万别点！",
                "Issue 不予受理（龙腾猫跃附体）",
                "好奇心害死猫 🐱",
                "正在向作者发送你手痒的证据...",
                "Never Gonna Give You Up ♪",
                "点完是不是很爽？",
                "前方高能弹幕护体！",
                "再点一下试试（不是）",
                "HOPEdesktop v3.0 整活成功",
                "前方 B 站经典名曲预警！",
                "哈哈哈被整蛊了吧",
                "其实什么都不会坏掉~"
            };
            Color[] cols = new Color[]
            {
                pal.Brand,
                Color.FromRgb(0xF4, 0x3F, 0x5E),
                Color.FromRgb(0xF5, 0x9E, 0x0B),
                Color.FromRgb(0x10, 0xB9, 0x81),
                Color.FromRgb(0x8B, 0x5C, 0xF6)
            };

            layer.Loaded += delegate
            {
                for (int i = 0; i < 16; i++)
                {
                    string q = quotes[i % quotes.Length];
                    Color c = cols[i % cols.Length];
                    Border pill = new Border
                    {
                        CornerRadius = new CornerRadius(14),
                        Background = ThemeManager.Brush(c),
                        Padding = new Thickness(12, 6, 12, 6),
                        Opacity = 0.94
                    };
                    pill.Child = new TextBlock
                    {
                        Text = q,
                        FontSize = 12.5,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Brushes.White
                    };
                    double y = 36 + ((i * 33) % Math.Max(120, (int)layer.Height - 90));
                    Canvas.SetTop(pill, y);
                    Canvas.SetLeft(pill, layer.Width + 20);
                    cv.Children.Add(pill);

                    TranslateTransform tt = new TranslateTransform(0, 0);
                    pill.RenderTransform = tt;
                    TimeSpan delay = TimeSpan.FromMilliseconds((i % 8) * 180);
                    tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, -(layer.Width + 340), TimeSpan.FromMilliseconds(2600 + (i % 3) * 350)) { BeginTime = delay });
                }

                DispatcherTimer closeT = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.6) };
                closeT.Tick += delegate
                {
                    closeT.Stop();
                    try { layer.Close(); } catch { }
                };
                closeT.Start();
            };

            if (showToast != null) showToast("💬 弹幕暴走警告！百宝箱吐槽正在刷屏");
            layer.Show();
        }

        // =========================================================================
        // Gag 5: 全主题霓虹蹦迪模式（自动精准还原用户原主题）
        // =========================================================================
        private static void TriggerGag5NeonDisco(Action<string> applyThemeTemp, string originalThemeId, Action<string> showToast)
        {
            if (applyThemeTemp == null) return;
            if (_discoTimer != null)
            {
                try { _discoTimer.Stop(); } catch { }
            }
            if (string.IsNullOrEmpty(_discoSavedThemeId))
            {
                _discoSavedThemeId = string.IsNullOrEmpty(originalThemeId) ? "pure_white" : originalThemeId;
            }
            _activeRestoreThemeCallback = applyThemeTemp;

            int tickCount = 0;
            string[] order = ThemeManager.ThemeOrder;
            if (showToast != null) showToast("🪩 霓虹蹦迪模式启动！3 秒后自动恢复原主题");

            _discoTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(320) };
            _discoTimer.Tick += delegate
            {
                tickCount++;
                if (tickCount <= 10)
                {
                    applyThemeTemp(order[tickCount % order.Length]);
                }
                else
                {
                    _discoTimer.Stop();
                    _discoTimer = null;
                    string restore = _discoSavedThemeId ?? "pure_white";
                    _discoSavedThemeId = null;
                    _activeRestoreThemeCallback = null;
                    applyThemeTemp(restore);
                    if (showToast != null) showToast("✨ 蹦迪结束！已精准还原你的专属主题");
                }
            };
            _discoTimer.Start();
        }

        // =========================================================================
        // Gag 6: 3 秒终极惩罚倒计时 × B 站直通车
        // =========================================================================
        private static void ShowGag6CountdownBili(Window owner, ThemePalette pal, Action<string> showToast)
        {
            Window win = CreateLayeredPopupWindow(owner, pal, "终极惩罚倒计时", 430);
            StackPanel body = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };

            TextBlock numTxt = new TextBlock
            {
                Text = "3",
                FontSize = 64,
                FontWeight = FontWeights.Bold,
                Foreground = ThemeManager.Brush(pal.Danger),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            TextBlock descTxt = new TextBlock
            {
                Text = "正在准备不可逆的终极惩罚仪式...",
                FontSize = 13.5,
                Foreground = ThemeManager.Brush(pal.TextSecondary),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 18)
            };
            body.Children.Add(numTxt);
            body.Children.Add(descTxt);

            StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Visibility = Visibility.Collapsed };
            Button bGo = MakeDialogButton(pal, "立即接收惩罚（打开 B 站）", true);
            bGo.Margin = new Thickness(0, 0, 10, 0);
            bGo.Click += delegate
            {
                OpenBilibiliVideo();
                if (showToast != null) showToast("🎵 惩罚已兑现！请欣赏 B 站名场面");
                win.Close();
            };
            Button bEscape = MakeDialogButton(pal, "我认怂了", false);
            bEscape.Click += delegate { win.Close(); };
            btns.Children.Add(bGo);
            btns.Children.Add(bEscape);
            body.Children.Add(btns);

            int left = 3;
            DispatcherTimer cd = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(720) };
            cd.Tick += delegate
            {
                left--;
                if (left > 0)
                {
                    numTxt.Text = left.ToString();
                }
                else
                {
                    cd.Stop();
                    numTxt.Text = "🎵";
                    numTxt.Foreground = ThemeManager.Brush(pal.Brand);
                    descTxt.Text = "惩罚揭晓：免费赠送 B 站镇站神曲《Never Gonna Give You Up》一首！";
                    btns.Visibility = Visibility.Visible;
                }
            };
            win.Closed += delegate { cd.Stop(); };
            win.Loaded += delegate { cd.Start(); };

            AttachBodyAndShow(win, pal, "clock", "好奇心惩罚倒计时", "倒计时结束将揭晓终极惩罚", body);
        }

        // =========================================================================
        // Gag 7: PCL 风格官方免责声明
        // =========================================================================
        private static void ShowGag7PclDisclaimer(Window owner, ThemePalette pal, Action<string> showToast)
        {
            Window win = CreateLayeredPopupWindow(owner, pal, "官方免责声明", 470);
            StackPanel body = new StackPanel();
            Border quote = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = ThemeManager.Brush(pal.BgSurface2),
                BorderBrush = ThemeManager.Brush(pal.Border),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 12, 14, 12),
                Margin = new Thickness(0, 0, 0, 16)
            };
            quote.Child = new TextBlock
            {
                Text = "根据「百宝箱开源整活公约」，HOPEdesktop 明确不受理任何因主动点击『千万别点』引发的反馈、吐槽，以及脑内单曲循环《Never Gonna Give You Up》的后遗症。",
                FontSize = 13,
                Foreground = ThemeManager.Brush(pal.TextPrimary),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 22
            };
            body.Children.Add(quote);

            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            row.ColumnDefinitions.Add(new ColumnDefinition());

            Button bWatch = MakeDialogButton(pal, "去 B 站温习神曲", false);
            bWatch.Click += delegate
            {
                OpenBilibiliVideo();
                if (showToast != null) showToast("🎵 已直达 BV1GJ411x7h7！");
                win.Close();
            };
            Grid.SetColumn(bWatch, 0);
            row.Children.Add(bWatch);

            Button bAck = MakeDialogButton(pal, "我知错了（下次还敢）", true);
            bAck.Click += delegate { win.Close(); };
            Grid.SetColumn(bAck, 2);
            row.Children.Add(bAck);
            body.Children.Add(row);

            AttachBodyAndShow(win, pal, "shield", "致敬 PCL2 经典百宝箱声明", "8 / 8 整活图鉴圆满集齐！", body);
        }

        // =========================================================================
        // Shared Popup Chrome (ClearType Safe: Shadow on Sibling Empty Border)
        // =========================================================================
        private static void UseHighDpiDefaults(Window w)
        {
            w.UseLayoutRounding = true;
            w.SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(w, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(w, TextRenderingMode.ClearType);
            TextOptions.SetTextHintingMode(w, TextHintingMode.Fixed);
            RenderOptions.SetBitmapScalingMode(w, BitmapScalingMode.HighQuality);
        }

        private static Window CreateLayeredPopupWindow(Window owner, ThemePalette pal, string title, double width)
        {
            Window win = new Window
            {
                Title = title,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                Topmost = true,
                ShowInTaskbar = false,
                ResizeMode = ResizeMode.NoResize,
                SizeToContent = SizeToContent.WidthAndHeight,
                WindowStartupLocation = owner != null && owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Tag = width
            };
            if (owner != null && owner.IsVisible) win.Owner = owner;
            UseHighDpiDefaults(win);
            win.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) win.Close();
            };
            return win;
        }

        private static void AttachBodyAndShow(Window win, ThemePalette pal, string iconKey, string heading, string subHeading, UIElement bodyContent)
        {
            double cardWidth = win.Tag is double ? (double)win.Tag : 460.0;
            Grid root = new Grid { Margin = new Thickness(20), Opacity = 0 };
            ScaleTransform st = new ScaleTransform(0.93, 0.93);
            root.RenderTransformOrigin = new Point(0.5, 0.5);
            root.RenderTransform = st;

            Border shadowLayer = new Border
            {
                Width = cardWidth,
                CornerRadius = new CornerRadius(16),
                Background = ThemeManager.Brush(pal.BgSurface),
                IsHitTestVisible = false,
                Effect = new DropShadowEffect
                {
                    Color = pal.IsLight ? Color.FromRgb(0x1E, 0x29, 0x3B) : Colors.Black,
                    BlurRadius = 26,
                    ShadowDepth = 6,
                    Opacity = pal.IsLight ? 0.16 : 0.44
                }
            };
            root.Children.Add(shadowLayer);

            Border card = new Border
            {
                Width = cardWidth,
                CornerRadius = new CornerRadius(16),
                BorderThickness = new Thickness(1),
                BorderBrush = ThemeManager.Brush(pal.BorderStrong),
                Background = ThemeManager.Brush(pal.BgSurface),
                ClipToBounds = true
            };
            card.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.LeftButton == MouseButtonState.Pressed)
                {
                    try { win.DragMove(); } catch { }
                }
            };

            StackPanel outer = new StackPanel();
            outer.Children.Add(new Border
            {
                Height = 3.5,
                Background = new LinearGradientBrush(Color.FromRgb(0xF4, 0x3F, 0x5E), pal.Brand, new Point(0, 0), new Point(1, 0))
            });

            StackPanel inner = new StackPanel { Margin = new Thickness(22, 16, 22, 20) };
            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border icoWrap = new Border
            {
                Width = 36,
                Height = 36,
                CornerRadius = new CornerRadius(10),
                Background = ThemeManager.Brush(Color.FromArgb(0x1C, 0xF4, 0x3F, 0x5E)),
                Margin = new Thickness(0, 0, 10, 0)
            };
            icoWrap.Child = VectorIcons.BuildNavIcon(iconKey, 17, ThemeManager.Brush(Color.FromRgb(0xF4, 0x3F, 0x5E)));
            Grid.SetColumn(icoWrap, 0);
            hdr.Children.Add(icoWrap);

            StackPanel titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titles.Children.Add(new TextBlock { Text = heading, FontSize = 15, FontWeight = FontWeights.Bold, Foreground = ThemeManager.Brush(pal.TextPrimary) });
            titles.Children.Add(new TextBlock { Text = subHeading, FontSize = 11, Foreground = ThemeManager.Brush(pal.TextMuted), Margin = new Thickness(0, 2, 0, 0) });
            Grid.SetColumn(titles, 1);
            hdr.Children.Add(titles);

            Button bClose = MakeDialogButton(pal, "×", false);
            bClose.Width = 28;
            bClose.Height = 28;
            bClose.Padding = new Thickness(0);
            bClose.Click += delegate { win.Close(); };
            Grid.SetColumn(bClose, 2);
            hdr.Children.Add(bClose);

            inner.Children.Add(hdr);
            inner.Children.Add(bodyContent);
            outer.Children.Add(inner);
            card.Child = outer;
            root.Children.Add(card);
            win.Content = root;

            win.Loaded += delegate
            {
                CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                root.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
                st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.93, 1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
                st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.93, 1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
            };
            win.Show();
        }

        private static Button MakeDialogButton(ThemePalette pal, string text, bool primary)
        {
            Button btn = new Button
            {
                Content = text,
                FontSize = 12.5,
                FontWeight = primary ? FontWeights.SemiBold : FontWeights.Medium,
                Cursor = Cursors.Hand,
                Padding = new Thickness(12, 8, 12, 8)
            };
            Brush bg = primary
                ? (Brush)new LinearGradientBrush(pal.Brand, pal.Brand3, new Point(0, 0), new Point(1, 0))
                : ThemeManager.Brush(pal.BgSurface2);
            Brush bdr = primary ? ThemeManager.Brush(pal.Brand2) : ThemeManager.Brush(pal.BorderStrong);
            Brush fg = primary ? Brushes.White : ThemeManager.Brush(pal.TextPrimary);

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            bd.SetValue(Border.BackgroundProperty, bg);
            bd.SetValue(Border.BorderBrushProperty, bdr);
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            Trigger hov = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hov.Setters.Add(new Setter(Border.OpacityProperty, 0.88, "bd"));
            tpl.Triggers.Add(hov);
            btn.Template = tpl;
            btn.Foreground = fg;
            return btn;
        }
    }
}
