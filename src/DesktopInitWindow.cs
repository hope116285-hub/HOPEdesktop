using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace AuraBarStudio
{
    public class DesktopOnboardingOptions
    {
        public AppConfig Config { get; set; }
        public Func<bool> GetAutoStart { get; set; }
        public Action<bool> SetAutoStart { get; set; }
        public Action<bool> ApplyHideNativeTaskbar { get; set; }
        public Action<bool, string> ApplyDesktopWidget { get; set; }
        public Action<bool> ApplyDoubleClickHide { get; set; }
        public Action ToggleRealDesktopIcons { get; set; }
        public Action ApplyFinalPolish { get; set; }
        public Action OnFinishToDesktop { get; set; }
        public Action OnFinishToStudio { get; set; }
    }

    /// <summary>
    /// HOPEdesktop 3.0 全屏苹果风互动初始化向导
    /// 6 阶段沉浸式交互体验：全屏问候 -> 一键关闭/保留原生任务栏 -> 选择桌面大字时间 -> 双击空白隐图标实操练习 -> 开机静默自启 -> 焕新就绪汇总
    /// </summary>
    public class DesktopInitWindow : Window
    {
        public static readonly string[] StageTitles = new string[]
        {
            "问候与欢迎",
            "系统原生任务栏",
            "桌面大字时间",
            "双击空白隐图标教学",
            "开机自动静默启动",
            "全部设置就绪"
        };

        private readonly ThemePalette _pal;
        private readonly DesktopOnboardingOptions _opts;
        private readonly AppConfig _cfg;

        private Grid _rootBackdrop;
        private Grid _stageHost;
        private StackPanel _dotsRow;
        private Button _btnBack;
        private Button _btnSkip;
        private TextBlock _topProgressLabel;

        private readonly List<DispatcherTimer> _activeTimers = new List<DispatcherTimer>();
        private int _stage = 0;
        private bool _isClosing = false;
        private bool _practicedDoubleClick = false;
        private bool _practiceIconsHidden = false;
        private bool _autoStartChoice;
        private bool _finalPolished = false;

        public DesktopInitWindow(ThemePalette pal, DesktopOnboardingOptions opts)
        {
            _pal = ThemeManager.GetPalette("pure_white");
            _opts = opts ?? new DesktopOnboardingOptions();
            _cfg = _opts.Config ?? AppConfig.CreateDefault();
            _autoStartChoice = (_opts.GetAutoStart != null) ? _opts.GetAutoStart() : false;

            Title = "HOPEdesktop 3.0 · 全屏互动体验引导";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = false;
            WindowState = WindowState.Normal;
            ResizeMode = ResizeMode.NoResize;
            Left = 0;
            Top = 0;
            Width = SystemParameters.PrimaryScreenWidth;
            Height = SystemParameters.PrimaryScreenHeight;
            Background = Brushes.White;
            Topmost = true;
            ShowInTaskbar = false;

            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
            TextOptions.SetTextHintingMode(this, TextHintingMode.Fixed);
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);

            BuildShell();

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    SkipAndFinish();
                }
            };

            Loaded += delegate
            {
                PlayFullscreenEntrance();
                ShowStage(0);
            };
        }

        public static bool SelfCheckVerify()
        {
            if (StageTitles == null || StageTitles.Length != 6) return false;
            DesktopOnboardingOptions opts = new DesktopOnboardingOptions();
            if (opts == null) return false;
            return StageTitles[0] == "问候与欢迎" && StageTitles[5] == "全部设置就绪";
        }

        private void StopStageTimers()
        {
            for (int i = 0; i < _activeTimers.Count; i++)
            {
                try { _activeTimers[i].Stop(); } catch { }
            }
            _activeTimers.Clear();
        }

        private DispatcherTimer ScheduleAfter(int ms, Action action)
        {
            DispatcherTimer t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Max(10, ms)) };
            t.Tick += delegate
            {
                t.Stop();
                if (!_isClosing && action != null) action();
            };
            _activeTimers.Add(t);
            t.Start();
            return t;
        }

        private void BuildShell()
        {
            _rootBackdrop = new Grid
            {
                Opacity = 0,
                Background = Brushes.White
            };

            // Layer 0: Three soft radial aurora orbs (zero BlurEffect on text, smooth 8s breathing drift)
            Canvas ambientCanvas = new Canvas { IsHitTestVisible = false, ClipToBounds = true };
            double sw = SystemParameters.PrimaryScreenWidth;
            double sh = SystemParameters.PrimaryScreenHeight;

            ambientCanvas.Children.Add(CreateAmbientOrb(
                sw * 0.56, sw * 0.56,
                -sw * 0.08, -sh * 0.14,
                Color.FromArgb(0x16, _pal.Brand.R, _pal.Brand.G, _pal.Brand.B),
                42, 28, 7.8));

            ambientCanvas.Children.Add(CreateAmbientOrb(
                sw * 0.48, sw * 0.48,
                sw * 0.58, sh * 0.46,
                Color.FromArgb(0x12, _pal.Brand3.R, _pal.Brand3.G, _pal.Brand3.B),
                -36, -26, 9.2));

            ambientCanvas.Children.Add(CreateAmbientOrb(
                sw * 0.36, sw * 0.36,
                sw * 0.32, sh * 0.62,
                Color.FromArgb(0x10, _pal.Brand2.R, _pal.Brand2.G, _pal.Brand2.B),
                24, -30, 10.4));

            _rootBackdrop.Children.Add(ambientCanvas);

            // Layer 1: Clean 3-row interactive layout
            Grid frame = new Grid { Margin = new Thickness(44, 28, 44, 30) };
            frame.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            frame.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            frame.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Top Chrome Row
            Grid topBar = new Grid();
            StackPanel topBrand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border miniDot = new Border
            {
                Width = 10,
                Height = 10,
                CornerRadius = new CornerRadius(5),
                Background = new LinearGradientBrush(_pal.Brand, _pal.Brand3, new Point(0, 0), new Point(1, 1)),
                Margin = new Thickness(0, 0, 10, 0)
            };
            topBrand.Children.Add(miniDot);
            topBrand.Children.Add(new TextBlock
            {
                Text = "HOPEdesktop 3.0  ·  全桌面交互初始化",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Brush(_pal.TextSecondary),
                VerticalAlignment = VerticalAlignment.Center
            });
            _topProgressLabel = new TextBlock
            {
                Text = "",
                FontSize = 12,
                Foreground = ThemeManager.Brush(_pal.TextMuted),
                Margin = new Thickness(12, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            topBrand.Children.Add(_topProgressLabel);
            topBar.Children.Add(topBrand);

            _btnSkip = MakePillButton("跳过引导", false, 34, 15);
            _btnSkip.HorizontalAlignment = HorizontalAlignment.Right;
            _btnSkip.Click += delegate { SkipAndFinish(); };
            topBar.Children.Add(_btnSkip);

            Grid.SetRow(topBar, 0);
            frame.Children.Add(topBar);

            // Center Stage Host
            _stageHost = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 960
            };
            Grid.SetRow(_stageHost, 1);
            frame.Children.Add(_stageHost);

            // Bottom Navigation & Capsule Dots
            Grid bottomBar = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            bottomBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
            bottomBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bottomBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });

            _btnBack = MakePillButton("← 上一步", false, 36, 16);
            _btnBack.HorizontalAlignment = HorizontalAlignment.Left;
            _btnBack.Visibility = Visibility.Hidden;
            _btnBack.Click += delegate
            {
                if (_stage > 0 && _stage < 5)
                {
                    ShowStage(_stage - 1);
                }
            };
            Grid.SetColumn(_btnBack, 0);
            bottomBar.Children.Add(_btnBack);

            _dotsRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            for (int i = 0; i < StageTitles.Length; i++)
            {
                Border dot = new Border
                {
                    Width = i == 0 ? 26 : 8,
                    Height = 8,
                    CornerRadius = new CornerRadius(4),
                    Margin = new Thickness(4, 0, 4, 0),
                    Background = ThemeManager.Brush(i == 0 ? _pal.Brand : _pal.BorderStrong)
                };
                _dotsRow.Children.Add(dot);
            }
            Grid.SetColumn(_dotsRow, 1);
            bottomBar.Children.Add(_dotsRow);

            TextBlock escHint = new TextBlock
            {
                Text = "按 Esc 可随时跳过",
                FontSize = 11.5,
                Foreground = ThemeManager.Brush(_pal.TextMuted),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(escHint, 2);
            bottomBar.Children.Add(escHint);

            Grid.SetRow(bottomBar, 2);
            frame.Children.Add(bottomBar);

            _rootBackdrop.Children.Add(frame);
            Content = _rootBackdrop;
        }

        private Ellipse CreateAmbientOrb(double w, double h, double left, double top, Color centerColor, double dx, double dy, double seconds)
        {
            RadialGradientBrush rgb = new RadialGradientBrush();
            rgb.GradientStops.Add(new GradientStop(centerColor, 0.0));
            rgb.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, centerColor.R, centerColor.G, centerColor.B), 1.0));
            rgb.Freeze();

            Ellipse orb = new Ellipse
            {
                Width = w,
                Height = h,
                Fill = rgb
            };
            Canvas.SetLeft(orb, left);
            Canvas.SetTop(orb, top);

            TranslateTransform tt = new TranslateTransform(0, 0);
            orb.RenderTransform = tt;
            SineEase ease = new SineEase { EasingMode = EasingMode.EaseInOut };
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, dx, TimeSpan.FromSeconds(seconds)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease });
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, dy, TimeSpan.FromSeconds(seconds * 1.15)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease });
            return orb;
        }

        private void PlayFullscreenEntrance()
        {
            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            _rootBackdrop.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(320)) { EasingFunction = ease });
        }

        private void UpdateChromeForStage()
        {
            if (_topProgressLabel != null)
            {
                _topProgressLabel.Text = string.Format("步骤 {0} / {1}  ·  {2}", _stage + 1, StageTitles.Length, StageTitles[_stage]);
            }
            if (_btnBack != null)
            {
                _btnBack.Visibility = (_stage >= 1 && _stage <= 4) ? Visibility.Visible : Visibility.Hidden;
            }
            if (_btnSkip != null)
            {
                _btnSkip.Visibility = (_stage == 5) ? Visibility.Hidden : Visibility.Visible;
            }
            if (_dotsRow != null)
            {
                CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                for (int i = 0; i < _dotsRow.Children.Count; i++)
                {
                    Border dot = _dotsRow.Children[i] as Border;
                    if (dot == null) continue;
                    bool active = (i == _stage);
                    bool passed = (i < _stage);
                    dot.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(active ? 26.0 : 8.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
                    dot.Background = ThemeManager.Brush(active ? _pal.Brand : (passed ? _pal.Success : _pal.BorderStrong));
                }
            }
        }

        private void ShowStage(int index)
        {
            StopStageTimers();
            _stage = Math.Max(0, Math.Min(StageTitles.Length - 1, index));
            UpdateChromeForStage();
            _stageHost.Children.Clear();

            UIElement content;
            if (_stage == 0) content = BuildStage0Greeting();
            else if (_stage == 1) content = BuildStage1Taskbar();
            else if (_stage == 2) content = BuildStage2DesktopClock();
            else if (_stage == 3) content = BuildStage3DoubleClickLesson();
            else if (_stage == 4) content = BuildStage4AutoStart();
            else content = BuildStage5Summary();

            _stageHost.Children.Add(content);
        }

        private void PrepareAndAnimateStagger(UIElement el, int orderIdx, int extraDelayMs)
        {
            if (el == null) return;
            TranslateTransform slide = new TranslateTransform(0, 26);
            ScaleTransform scale = new ScaleTransform(0.96, 0.96);
            TransformGroup tg = new TransformGroup();
            tg.Children.Add(scale);
            tg.Children.Add(slide);
            el.RenderTransformOrigin = new Point(0.5, 0.5);
            el.RenderTransform = tg;
            el.Opacity = 0;

            TimeSpan delay = TimeSpan.FromMilliseconds(extraDelayMs + orderIdx * 75);
            TimeSpan dur = TimeSpan.FromMilliseconds(440);
            QuinticEase ease = new QuinticEase { EasingMode = EasingMode.EaseOut };

            el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(360)) { BeginTime = delay, EasingFunction = ease });
            slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(26.0, 0.0, dur) { BeginTime = delay, EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, 1.0, dur) { BeginTime = delay, EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, 1.0, dur) { BeginTime = delay, EasingFunction = ease });
        }

        // =========================================================================
        // Stage 0: Apple-Style Fullscreen Greeting Animation ("你好" -> "Hello" -> Brand Hero)
        // =========================================================================
        private UIElement BuildStage0Greeting()
        {
            Grid stage = new Grid { MinWidth = 760, MinHeight = 460 };

            // Phase A/B: Giant Apple-style cursive/clean greeting morph ("你好" -> "Hello")
            TextBlock greetingWord = new TextBlock
            {
                Text = "你好",
                FontSize = 86,
                FontWeight = FontWeights.Light,
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0
            };
            ScaleTransform gwScale = new ScaleTransform(0.92, 0.92);
            greetingWord.RenderTransformOrigin = new Point(0.5, 0.5);
            greetingWord.RenderTransform = gwScale;
            stage.Children.Add(greetingWord);

            // Phase C: Final Welcome Hero Lockup (hidden until greeting finishes)
            StackPanel hero = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0,
                IsHitTestVisible = false
            };

            // Brand Lockup Card with ambient ring
            Grid iconWrap = new Grid { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 26) };
            Border glowRing = new Border
            {
                Width = 104,
                Height = 104,
                CornerRadius = new CornerRadius(30),
                Background = ThemeManager.Brush(Color.FromArgb(0x26, _pal.Brand.R, _pal.Brand.G, _pal.Brand.B)),
                IsHitTestVisible = false
            };
            iconWrap.Children.Add(glowRing);

            Border logoTile = BuildHeroBrandBadge(84);
            logoTile.HorizontalAlignment = HorizontalAlignment.Center;
            logoTile.VerticalAlignment = VerticalAlignment.Center;
            iconWrap.Children.Add(logoTile);
            hero.Children.Add(iconWrap);

            TextBlock title = new TextBlock
            {
                Text = "你好，欢迎来到 HOPEdesktop 3.0",
                FontSize = 38,
                FontWeight = FontWeights.Bold,
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center
            };
            hero.Children.Add(title);

            TextBlock sub = new TextBlock
            {
                Text = "极简、轻盈、一目了然 · 用 30 秒定制你的理想 Windows 桌面",
                FontSize = 16,
                Foreground = ThemeManager.Brush(_pal.TextSecondary),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 12, 0, 28)
            };
            hero.Children.Add(sub);

            // Mini capability badges
            StackPanel tags = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 32)
            };
            string[] tagTexts = new string[] { "一键藏栏", "大字时钟", "双击隐图标", "静默零打扰" };
            for (int i = 0; i < tagTexts.Length; i++)
            {
                Border tp = new Border
                {
                    CornerRadius = new CornerRadius(14),
                    Padding = new Thickness(12, 5, 12, 5),
                    Margin = new Thickness(4, 0, 4, 0),
                    Background = ThemeManager.Brush(_pal.BgSurface),
                    BorderBrush = ThemeManager.Brush(_pal.Border),
                    BorderThickness = new Thickness(1)
                };
                tp.Child = new TextBlock
                {
                    Text = tagTexts[i],
                    FontSize = 12,
                    FontWeight = FontWeights.Medium,
                    Foreground = ThemeManager.Brush(_pal.TextSecondary)
                };
                tags.Children.Add(tp);
            }
            hero.Children.Add(tags);

            Button bStart = MakePillButton("开始定制体验  →", true, 48, 34);
            bStart.FontSize = 15.5;
            bStart.HorizontalAlignment = HorizontalAlignment.Center;
            bStart.Click += delegate { ShowStage(1); };
            hero.Children.Add(bStart);

            stage.Children.Add(hero);

            // Choreograph: 0ms "你好" in -> 650ms "Hello" -> 1300ms reveal Hero Lockup staggered
            CubicEase easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };
            greetingWord.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(320)) { EasingFunction = easeOut });
            gwScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.92, 1.0, TimeSpan.FromMilliseconds(380)) { EasingFunction = easeOut });
            gwScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.92, 1.0, TimeSpan.FromMilliseconds(380)) { EasingFunction = easeOut });

            ScheduleAfter(560, delegate
            {
                DoubleAnimation out1 = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(180));
                out1.Completed += delegate
                {
                    greetingWord.Text = "Hello";
                    greetingWord.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(260)) { EasingFunction = easeOut });
                    gwScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(280)) { EasingFunction = easeOut });
                    gwScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(280)) { EasingFunction = easeOut });
                };
                greetingWord.BeginAnimation(UIElement.OpacityProperty, out1);
            });

            ScheduleAfter(1250, delegate
            {
                DoubleAnimation fadeWord = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(220));
                fadeWord.Completed += delegate
                {
                    greetingWord.Visibility = Visibility.Collapsed;
                    hero.Opacity = 1.0;
                    hero.IsHitTestVisible = true;
                    PrepareAndAnimateStagger(iconWrap, 0, 0);
                    PrepareAndAnimateStagger(title, 1, 0);
                    PrepareAndAnimateStagger(sub, 2, 0);
                    PrepareAndAnimateStagger(tags, 3, 0);
                    PrepareAndAnimateStagger(bStart, 4, 0);
                };
                greetingWord.BeginAnimation(UIElement.OpacityProperty, fadeWord);
            });

            return stage;
        }

        // =========================================================================
        // Stage 1: One-Click Hide / Keep Native Windows Taskbar
        // =========================================================================
        private UIElement BuildStage1Taskbar()
        {
            StackPanel col = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Width = 840 };

            UIElement hdr = BuildStageHeader("告别杂乱的底部任务栏", "顶部悬浮光感交互坞已就绪，选择你喜欢的 Windows 桌面形态");
            col.Children.Add(hdr);
            PrepareAndAnimateStagger(hdr, 0, 0);

            Grid cardsGrid = new Grid { Margin = new Thickness(0, 6, 0, 26) };
            cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border cardHide = null;
            Border cardKeep = null;
            TextBlock badgeHide = null;
            TextBlock badgeKeep = null;

            Action syncVisual = delegate
            {
                bool hide = _cfg.HideNativeTaskbar;
                StyleChoiceCard(cardHide, hide);
                StyleChoiceCard(cardKeep, !hide);
                if (badgeHide != null)
                {
                    badgeHide.Text = hide ? "✓ 已隐藏原生任务栏（退出软件自动恢复）" : "点击切换为极简单栏桌面";
                    badgeHide.Foreground = ThemeManager.Brush(hide ? _pal.Success : _pal.TextMuted);
                }
                if (badgeKeep != null)
                {
                    badgeKeep.Text = !hide ? "✓ 已保留原生任务栏（智能透明共存）" : "点击保留底部原生任务栏";
                    badgeKeep.Foreground = ThemeManager.Brush(!hide ? _pal.Brand : _pal.TextMuted);
                }
            };

            cardHide = BuildInteractiveChoiceCard(
                "一键隐藏原生任务栏（极简沉浸 · 推荐）",
                "隐藏系统底部拥挤状态条，顶部光感交互坞接管常用应用与内存状态；退出软件秒速复原。",
                BuildMiniDesktopIllustration(false),
                out badgeHide,
                delegate
                {
                    _cfg.HideNativeTaskbar = true;
                    _cfg.Save();
                    if (_opts.ApplyHideNativeTaskbar != null) _opts.ApplyHideNativeTaskbar(true);
                    syncVisual();
                });
            Grid.SetColumn(cardHide, 0);
            cardsGrid.Children.Add(cardHide);

            cardKeep = BuildInteractiveChoiceCard(
                "保留原生任务栏（智能全透共存）",
                "保留熟悉的工作栏与系统托盘区域，并自动协调为全透或液态玻璃材质，与顶部坞协同工作。",
                BuildMiniDesktopIllustration(true),
                out badgeKeep,
                delegate
                {
                    _cfg.HideNativeTaskbar = false;
                    if (_cfg.TaskbarStyle == "Native") _cfg.TaskbarStyle = "SmartDynamic";
                    _cfg.Save();
                    if (_opts.ApplyHideNativeTaskbar != null) _opts.ApplyHideNativeTaskbar(false);
                    syncVisual();
                });
            Grid.SetColumn(cardKeep, 2);
            cardsGrid.Children.Add(cardKeep);

            syncVisual();
            col.Children.Add(cardsGrid);
            PrepareAndAnimateStagger(cardsGrid, 1, 0);

            Button bNext = MakePillButton("下一步  →", true, 46, 36);
            bNext.FontSize = 15;
            bNext.HorizontalAlignment = HorizontalAlignment.Center;
            bNext.Click += delegate { ShowStage(2); };
            col.Children.Add(bNext);
            PrepareAndAnimateStagger(bNext, 2, 0);

            return col;
        }

        // =========================================================================
        // Stage 2: Choose Whether to Display Desktop Big Clock
        // =========================================================================
        private UIElement BuildStage2DesktopClock()
        {
            StackPanel col = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Width = 840 };

            UIElement hdr = BuildStageHeader("桌面大字时间，由你决定", "若你的动态壁纸已自带时钟，可在此关闭避免画面重叠");
            col.Children.Add(hdr);
            PrepareAndAnimateStagger(hdr, 0, 0);

            // Live Clock Preview Capsule
            Border previewCard = CreateLayeredCard(new Thickness(24, 14, 24, 14), 16, false);
            previewCard.HorizontalAlignment = HorizontalAlignment.Center;
            previewCard.Margin = new Thickness(0, 0, 0, 20);
            StackPanel pvStack = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            TextBlock pvTime = new TextBlock
            {
                Text = DateTime.Now.ToString("HH:mm"),
                FontSize = 34,
                FontWeight = FontWeights.Bold,
                Foreground = ThemeManager.Brush(_pal.Brand),
                VerticalAlignment = VerticalAlignment.Center
            };
            pvStack.Children.Add(pvTime);
            StackPanel pvMeta = new StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            TextBlock pvDate = new TextBlock
            {
                Text = DesktopAmbientWidget.FormatHeaderDate(DateTime.Now),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Brush(_pal.TextPrimary)
            };
            TextBlock pvStatus = new TextBlock
            {
                Text = _cfg.EnableDesktopWidget ? "当前已开启桌面展示" : "当前已关闭，桌面保持纯壁纸留白",
                FontSize = 11.5,
                Foreground = ThemeManager.Brush(_pal.TextMuted),
                Margin = new Thickness(0, 2, 0, 0)
            };
            pvMeta.Children.Add(pvDate);
            pvMeta.Children.Add(pvStatus);
            pvStack.Children.Add(pvMeta);
            previewCard.Child = pvStack;
            col.Children.Add(previewCard);
            PrepareAndAnimateStagger(previewCard, 1, 0);

            Grid cardsGrid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border cardOn = null;
            Border cardOff = null;
            TextBlock badgeOn = null;
            TextBlock badgeOff = null;
            StackPanel styleRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 22)
            };

            string[] stKeys = new string[] { "Cover", "Tilt", "Glass", "Minimal" };
            string[] stNames = new string[] { "大字封面", "倾斜投影", "琉璃卡片", "极简细体" };
            List<Button> styleBtns = new List<Button>();

            Action syncVisual = delegate
            {
                bool on = _cfg.EnableDesktopWidget;
                StyleChoiceCard(cardOn, on);
                StyleChoiceCard(cardOff, !on);
                badgeOn.Text = on ? "✓ 已开启桌面时间与真实农历" : "点击在桌面底层显示时钟小组件";
                badgeOn.Foreground = ThemeManager.Brush(on ? _pal.Success : _pal.TextMuted);
                badgeOff.Text = !on ? "✓ 已关闭桌面时间（适配自带时钟壁纸）" : "点击关闭桌面时间，绝不遮挡壁纸";
                badgeOff.Foreground = ThemeManager.Brush(!on ? _pal.Brand : _pal.TextMuted);

                pvTime.Opacity = on ? 1.0 : 0.32;
                pvStatus.Text = on
                    ? string.Format("当前样式：{0} · 鼠标穿透不挡窗口", stNames[Math.Max(0, Array.IndexOf(stKeys, _cfg.DesktopWidgetStyle ?? "Cover"))])
                    : "已关闭桌面时间小组件 · 完美避让壁纸自带时钟";
                styleRow.Visibility = on ? Visibility.Visible : Visibility.Collapsed;

                for (int si = 0; si < styleBtns.Count; si++)
                {
                    bool active = (_cfg.DesktopWidgetStyle == stKeys[si]);
                    styleBtns[si].Foreground = ThemeManager.Brush(active ? _pal.Brand : _pal.TextSecondary);
                    styleBtns[si].FontWeight = active ? FontWeights.SemiBold : FontWeights.Medium;
                    styleBtns[si].Background = ThemeManager.Brush(active ? _pal.BgActive : _pal.BgSurface);
                    styleBtns[si].BorderBrush = ThemeManager.Brush(active ? _pal.Brand : _pal.Border);
                }
            };

            cardOn = BuildInteractiveChoiceCard(
                "开启桌面时间小组件（推荐）",
                "在壁纸层温柔显示实时大字时钟、农历节气与音乐频谱条，鼠标完全穿透不干扰操作。",
                null,
                out badgeOn,
                delegate
                {
                    _cfg.EnableDesktopWidget = true;
                    _cfg.Save();
                    if (_opts.ApplyDesktopWidget != null) _opts.ApplyDesktopWidget(true, _cfg.DesktopWidgetStyle);
                    syncVisual();
                });
            Grid.SetColumn(cardOn, 0);
            cardsGrid.Children.Add(cardOn);

            cardOff = BuildInteractiveChoiceCard(
                "不需要桌面时间",
                "适合自带时间的动态壁纸（如 Wallpaper Engine），彻底告别画面时间重叠。",
                null,
                out badgeOff,
                delegate
                {
                    _cfg.EnableDesktopWidget = false;
                    _cfg.Save();
                    if (_opts.ApplyDesktopWidget != null) _opts.ApplyDesktopWidget(false, _cfg.DesktopWidgetStyle);
                    syncVisual();
                });
            Grid.SetColumn(cardOff, 2);
            cardsGrid.Children.Add(cardOff);

            col.Children.Add(cardsGrid);
            PrepareAndAnimateStagger(cardsGrid, 2, 0);

            styleRow.Children.Add(new TextBlock
            {
                Text = "切换时钟风格：",
                FontSize = 12,
                Foreground = ThemeManager.Brush(_pal.TextMuted),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            });
            for (int i = 0; i < stKeys.Length; i++)
            {
                string sk = stKeys[i];
                Button sb = MakeStyleChip(stNames[i]);
                sb.Click += delegate
                {
                    _cfg.EnableDesktopWidget = true;
                    _cfg.DesktopWidgetStyle = sk;
                    _cfg.Save();
                    if (_opts.ApplyDesktopWidget != null) _opts.ApplyDesktopWidget(true, sk);
                    syncVisual();
                };
                styleBtns.Add(sb);
                styleRow.Children.Add(sb);
            }
            col.Children.Add(styleRow);
            syncVisual();

            Button bNext = MakePillButton("下一步  →", true, 46, 36);
            bNext.FontSize = 15;
            bNext.HorizontalAlignment = HorizontalAlignment.Center;
            bNext.Click += delegate { ShowStage(3); };
            col.Children.Add(bNext);
            PrepareAndAnimateStagger(bNext, 3, 0);

            return col;
        }

        // =========================================================================
        // Stage 3: Interactive Double-Click Blank Desktop Gesture Lesson
        // =========================================================================
        private UIElement BuildStage3DoubleClickLesson()
        {
            StackPanel col = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Width = 820 };

            UIElement hdr = BuildStageHeader("学会一个超爽手势：双击空白处隐/显图标", "请直接在下方桌面练习区「空白处双击鼠标左键」试试看效果");
            col.Children.Add(hdr);
            PrepareAndAnimateStagger(hdr, 0, 0);

            // Interactive Miniature Desktop Sandbox
            Border deskFrame = new Border
            {
                Width = 640,
                Height = 254,
                CornerRadius = new CornerRadius(18),
                BorderThickness = new Thickness(1.5),
                BorderBrush = ThemeManager.Brush(Color.FromRgb(0xCB, 0xD5, 0xE1)),
                ClipToBounds = true,
                Cursor = Cursors.Hand,
                Margin = new Thickness(0, 4, 0, 14)
            };
            LinearGradientBrush wallBrush = new LinearGradientBrush(
                Color.FromRgb(0x25, 0x63, 0xEB),
                Color.FromRgb(0x4F, 0x46, 0xE5),
                new Point(0, 0), new Point(1, 1));
            wallBrush.Freeze();
            deskFrame.Background = wallBrush;

            Grid deskCanvasGrid = new Grid();

            // Simulated Top Dock Pill
            Border miniDock = new Border
            {
                Width = 220,
                Height = 20,
                CornerRadius = new CornerRadius(10),
                Background = ThemeManager.Brush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)),
                BorderBrush = ThemeManager.Brush(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 12, 0, 0),
                IsHitTestVisible = false
            };
            deskCanvasGrid.Children.Add(miniDock);

            // Simulated 4 Desktop Icons Column
            StackPanel iconsCol = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(24, 24, 0, 0),
                Opacity = _practiceIconsHidden ? 0.0 : 1.0
            };
            ScaleTransform iconsScale = new ScaleTransform(_practiceIconsHidden ? 0.85 : 1.0, _practiceIconsHidden ? 0.85 : 1.0);
            iconsCol.RenderTransformOrigin = new Point(0.5, 0.5);
            iconsCol.RenderTransform = iconsScale;

            string[] demoIcons = new string[] { "explorer", "browser", "terminal", "studio" };
            string[] demoLabels = new string[] { "此电脑", "浏览器", "工作区", "素材包" };
            for (int row = 0; row < 2; row++)
            {
                StackPanel rPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
                for (int c = 0; c < 2; c++)
                {
                    int idx = row * 2 + c;
                    StackPanel item = new StackPanel { Width = 62, Margin = new Thickness(0, 0, 10, 0), HorizontalAlignment = HorizontalAlignment.Center };
                    UIElement tile = VectorIcons.BuildAppTile(demoIcons[idx], "", 34);
                    if (tile is FrameworkElement) ((FrameworkElement)tile).HorizontalAlignment = HorizontalAlignment.Center;
                    item.Children.Add(tile);
                    item.Children.Add(new TextBlock
                    {
                        Text = demoLabels[idx],
                        FontSize = 10.5,
                        Foreground = Brushes.White,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(0, 4, 0, 0)
                    });
                    rPanel.Children.Add(item);
                }
                iconsCol.Children.Add(rPanel);
            }
            deskCanvasGrid.Children.Add(iconsCol);

            // Pulsing Target Ring on Blank Area
            StackPanel targetGuide = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 10, 74, 0),
                IsHitTestVisible = false
            };
            Grid ringBox = new Grid { Width = 68, Height = 68, HorizontalAlignment = HorizontalAlignment.Center };
            Ellipse pulseRing = new Ellipse
            {
                Width = 62,
                Height = 62,
                Stroke = ThemeManager.Brush(Color.FromArgb(0xB0, 0x60, 0xA5, 0xFA)),
                StrokeThickness = 2,
                Fill = ThemeManager.Brush(Color.FromArgb(0x20, 0x60, 0xA5, 0xFA))
            };
            ScaleTransform pulseScale = new ScaleTransform(1.0, 1.0);
            pulseRing.RenderTransformOrigin = new Point(0.5, 0.5);
            pulseRing.RenderTransform = pulseScale;
            pulseScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.92, 1.12, TimeSpan.FromSeconds(1.1)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
            pulseScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.92, 1.12, TimeSpan.FromSeconds(1.1)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
            ringBox.Children.Add(pulseRing);
            ringBox.Children.Add(new TextBlock
            {
                Text = "双击",
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
            targetGuide.Children.Add(ringBox);

            TextBlock targetHintTxt = new TextBlock
            {
                Text = _practiceIconsHidden ? "再次双击空白处即可恢复图标" : "请在这里双击鼠标左键试试看",
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 10, 0, 0)
            };
            targetGuide.Children.Add(targetHintTxt);
            deskCanvasGrid.Children.Add(targetGuide);

            // Ripple Layer
            Canvas rippleLayer = new Canvas { IsHitTestVisible = false };
            deskCanvasGrid.Children.Add(rippleLayer);

            deskFrame.Child = deskCanvasGrid;
            col.Children.Add(deskFrame);
            PrepareAndAnimateStagger(deskFrame, 1, 0);

            // Celebration badge + Next CTA + Real Desktop quick sync
            TextBlock learnedBadge = new TextBlock
            {
                Text = _practicedDoubleClick
                    ? "✓ 太棒了！你已掌握「双击空白处隐/显图标」"
                    : "提示：开启后在真实桌面空白处双击也会即刻隐藏满屏图标，再双击即恢复",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Brush(_practicedDoubleClick ? _pal.Success : _pal.TextMuted),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 14)
            };
            col.Children.Add(learnedBadge);

            StackPanel helperRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 20)
            };
            CheckBox chkEnableDbl = new CheckBox
            {
                Content = "开启双击桌面空白处隐/显图标",
                IsChecked = _cfg.EnableDesktopDoubleClickHide,
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                FontSize = 12.5,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 16, 0)
            };
            chkEnableDbl.Checked += delegate
            {
                _cfg.EnableDesktopDoubleClickHide = true;
                _cfg.Save();
                if (_opts.ApplyDoubleClickHide != null) _opts.ApplyDoubleClickHide(true);
            };
            chkEnableDbl.Unchecked += delegate
            {
                _cfg.EnableDesktopDoubleClickHide = false;
                _cfg.Save();
                if (_opts.ApplyDoubleClickHide != null) _opts.ApplyDoubleClickHide(false);
            };
            helperRow.Children.Add(chkEnableDbl);

            Button bTestReal = MakePillButton("同步试切当前真实桌面图标", false, 32, 14);
            bTestReal.FontSize = 12;
            bTestReal.Click += delegate
            {
                if (_opts.ToggleRealDesktopIcons != null) _opts.ToggleRealDesktopIcons();
            };
            helperRow.Children.Add(bTestReal);
            col.Children.Add(helperRow);
            PrepareAndAnimateStagger(helperRow, 2, 0);

            Button bNext = MakePillButton(_practicedDoubleClick ? "已学会，下一步  →" : "跳过练习，下一步  →", _practicedDoubleClick, 46, 36);
            bNext.FontSize = 15;
            bNext.HorizontalAlignment = HorizontalAlignment.Center;
            bNext.Click += delegate { ShowStage(4); };
            col.Children.Add(bNext);
            PrepareAndAnimateStagger(bNext, 3, 0);

            // Handle actual Double Click inside Miniature Desktop Sandbox
            deskFrame.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ClickCount != 2) return;
                Point pt = e.GetPosition(deskCanvasGrid);

                // Spawn Expanding Ripple at Double-Click Point
                Ellipse rip = new Ellipse
                {
                    Width = 34,
                    Height = 34,
                    Stroke = Brushes.White,
                    StrokeThickness = 2,
                    Fill = ThemeManager.Brush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)),
                    Opacity = 0.9
                };
                ScaleTransform rst = new ScaleTransform(0.4, 0.4);
                rip.RenderTransformOrigin = new Point(0.5, 0.5);
                rip.RenderTransform = rst;
                Canvas.SetLeft(rip, pt.X - 17);
                Canvas.SetTop(rip, pt.Y - 17);
                rippleLayer.Children.Add(rip);

                CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                DoubleAnimation rFade = new DoubleAnimation(0.9, 0.0, TimeSpan.FromMilliseconds(460)) { EasingFunction = ease };
                rFade.Completed += delegate { rippleLayer.Children.Remove(rip); };
                rip.BeginAnimation(UIElement.OpacityProperty, rFade);
                rst.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.4, 2.8, TimeSpan.FromMilliseconds(460)) { EasingFunction = ease });
                rst.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.4, 2.8, TimeSpan.FromMilliseconds(460)) { EasingFunction = ease });

                // Toggle Miniature Icons smoothly
                _practiceIconsHidden = !_practiceIconsHidden;
                iconsCol.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(_practiceIconsHidden ? 0.0 : 1.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
                iconsScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(_practiceIconsHidden ? 0.85 : 1.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
                iconsScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(_practiceIconsHidden ? 0.85 : 1.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });

                _practicedDoubleClick = true;
                _cfg.EnableDesktopDoubleClickHide = true;
                _cfg.Save();
                chkEnableDbl.IsChecked = true;
                if (_opts.ApplyDoubleClickHide != null) _opts.ApplyDoubleClickHide(true);

                targetHintTxt.Text = _practiceIconsHidden ? "已收起图标！再次双击空白处即可恢复" : "已恢复显示！随时双击空白处自由切换";
                learnedBadge.Text = "✓ 太棒了！你已掌握「双击空白处隐/显图标」";
                learnedBadge.Foreground = ThemeManager.Brush(_pal.Success);
                ApplyPillButtonStyle(bNext, true);
                bNext.Content = "已学会，下一步  →";
            };

            return col;
        }

        // =========================================================================
        // Stage 4: Startup Auto-Launch Choice
        // =========================================================================
        private UIElement BuildStage4AutoStart()
        {
            StackPanel col = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Width = 840 };

            UIElement hdr = BuildStageHeader("是否需要开机时自动静默启动？", "后台直连 EXE 静默加载，无开机弹窗打扰，静默内存仅约 2 MB");
            col.Children.Add(hdr);
            PrepareAndAnimateStagger(hdr, 0, 0);

            Grid cardsGrid = new Grid { Margin = new Thickness(0, 8, 0, 28) };
            cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border cardYes = null;
            Border cardNo = null;
            TextBlock badgeYes = null;
            TextBlock badgeNo = null;

            Action syncVisual = delegate
            {
                StyleChoiceCard(cardYes, _autoStartChoice);
                StyleChoiceCard(cardNo, !_autoStartChoice);
                badgeYes.Text = _autoStartChoice ? "✓ 已开启开机静默自启动" : "点击设为开机静默启动";
                badgeYes.Foreground = ThemeManager.Brush(_autoStartChoice ? _pal.Success : _pal.TextMuted);
                badgeNo.Text = !_autoStartChoice ? "✓ 已选择手动启动" : "点击改为手动启动";
                badgeNo.Foreground = ThemeManager.Brush(!_autoStartChoice ? _pal.Brand : _pal.TextMuted);
            };

            cardYes = BuildInteractiveChoiceCard(
                "开启开机自启动（推荐）",
                "开机直接进入托盘静默运行，悬浮交互坞、文件夹透明、双击隐图标时刻待命。",
                null,
                out badgeYes,
                delegate
                {
                    _autoStartChoice = true;
                    if (_opts.SetAutoStart != null) _opts.SetAutoStart(true);
                    syncVisual();
                });
            Grid.SetColumn(cardYes, 0);
            cardsGrid.Children.Add(cardYes);

            cardNo = BuildInteractiveChoiceCard(
                "暂不自启，手动打开",
                "仅当你需要时通过桌面「HOPEdesktop」快捷方式启动，也可随时在主界面首页开启。",
                null,
                out badgeNo,
                delegate
                {
                    _autoStartChoice = false;
                    if (_opts.SetAutoStart != null) _opts.SetAutoStart(false);
                    syncVisual();
                });
            Grid.SetColumn(cardNo, 2);
            cardsGrid.Children.Add(cardNo);

            syncVisual();
            col.Children.Add(cardsGrid);
            PrepareAndAnimateStagger(cardsGrid, 1, 0);

            Button bDone = MakePillButton("完成定制  →", true, 46, 36);
            bDone.FontSize = 15;
            bDone.HorizontalAlignment = HorizontalAlignment.Center;
            bDone.Click += delegate { ShowStage(5); };
            col.Children.Add(bDone);
            PrepareAndAnimateStagger(bDone, 2, 0);

            return col;
        }

        // =========================================================================
        // Stage 5: Final Completion Summary & Actions
        // =========================================================================
        private UIElement BuildStage5Summary()
        {
            RunFinalPolishOnce();

            StackPanel col = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Width = 860 };

            Border okIcon = new Border
            {
                Width = 68,
                Height = 68,
                CornerRadius = new CornerRadius(34),
                Background = ThemeManager.Brush(Color.FromArgb(0x20, _pal.Success.R, _pal.Success.G, _pal.Success.B)),
                BorderBrush = ThemeManager.Brush(_pal.Success),
                BorderThickness = new Thickness(1.5),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 18)
            };
            okIcon.Child = VectorIcons.BuildNavIcon("check", 28, ThemeManager.Brush(_pal.Success));
            col.Children.Add(okIcon);
            PrepareAndAnimateStagger(okIcon, 0, 0);

            UIElement hdr = BuildStageHeader("一切准备就绪，欢迎使用 HOPEdesktop 3.0", "你的核心桌面设定已即时生效，也可随时在全新极简主界面中调整");
            col.Children.Add(hdr);
            PrepareAndAnimateStagger(hdr, 1, 0);

            // 4 Summary Badges
            Grid sumGrid = new Grid { Margin = new Thickness(0, 8, 0, 30) };
            for (int i = 0; i < 4; i++) sumGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            bool autoStartNow = (_opts.GetAutoStart != null) ? _opts.GetAutoStart() : _autoStartChoice;
            UIElement b1 = BuildSummaryBadge("原生任务栏", _cfg.HideNativeTaskbar ? "已极简隐藏" : "智能全透保留", _cfg.HideNativeTaskbar);
            UIElement b2 = BuildSummaryBadge("桌面时间", _cfg.EnableDesktopWidget ? ("已开启 · " + (_cfg.DesktopWidgetStyle ?? "Cover")) : "已关闭避让壁纸", _cfg.EnableDesktopWidget);
            UIElement b3 = BuildSummaryBadge("双击隐图标", _cfg.EnableDesktopDoubleClickHide ? "已启用守护" : "未启用", _cfg.EnableDesktopDoubleClickHide);
            UIElement b4 = BuildSummaryBadge("开机自启动", autoStartNow ? "已开启静默自启" : "手动启动", autoStartNow);

            UIElement[] badges = new UIElement[] { b1, b2, b3, b4 };
            for (int i = 0; i < badges.Length; i++)
            {
                if (badges[i] is FrameworkElement)
                {
                    ((FrameworkElement)badges[i]).Margin = new Thickness(i == 0 ? 0 : 6, 0, i == 3 ? 0 : 6, 0);
                }
                Grid.SetColumn(badges[i], i);
                sumGrid.Children.Add(badges[i]);
            }
            col.Children.Add(sumGrid);
            PrepareAndAnimateStagger(sumGrid, 2, 0);

            // Two Main Action Buttons
            StackPanel ctaRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Button bDesktop = MakePillButton("收起工坊 · 立即欣赏新桌面", true, 48, 30);
            bDesktop.FontSize = 14.5;
            bDesktop.Margin = new Thickness(0, 0, 14, 0);
            bDesktop.Click += delegate { CloseSmooth(_opts.OnFinishToDesktop); };
            ctaRow.Children.Add(bDesktop);

            Button bStudio = MakePillButton("进入全新 v3.0 极简主界面", false, 48, 28);
            bStudio.FontSize = 14.5;
            bStudio.Click += delegate { CloseSmooth(_opts.OnFinishToStudio); };
            ctaRow.Children.Add(bStudio);

            col.Children.Add(ctaRow);
            PrepareAndAnimateStagger(ctaRow, 3, 0);

            return col;
        }

        private void RunFinalPolishOnce()
        {
            if (_finalPolished) return;
            _finalPolished = true;
            _cfg.DesktopInitialized = true;
            _cfg.Save();
            if (_opts.ApplyFinalPolish != null)
            {
                try { _opts.ApplyFinalPolish(); } catch { }
            }
        }

        private void SkipAndFinish()
        {
            RunFinalPolishOnce();
            CloseSmooth(_opts.OnFinishToStudio);
        }

        private void CloseSmooth(Action afterClose)
        {
            if (_isClosing) return;
            _isClosing = true;
            StopStageTimers();
            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseIn };
            DoubleAnimation fade = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease };
            fade.Completed += delegate
            {
                Close();
                if (afterClose != null) afterClose();
            };
            _rootBackdrop.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        // =========================================================================
        // Visual Builders & Helpers (Zero Shader Effects on Text!)
        // =========================================================================
        private UIElement BuildStageHeader(string titleText, string subText)
        {
            StackPanel hdr = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 22) };
            hdr.Children.Add(new TextBlock
            {
                Text = titleText,
                FontSize = 31,
                FontWeight = FontWeights.Bold,
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center
            });
            hdr.Children.Add(new TextBlock
            {
                Text = subText,
                FontSize = 14.5,
                Foreground = ThemeManager.Brush(_pal.TextSecondary),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 8, 0, 0)
            });
            return hdr;
        }

        private Border BuildHeroBrandBadge(double size)
        {
            Border b = new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(size * 0.28),
                Background = new LinearGradientBrush(_pal.Brand, _pal.Brand3, new Point(0, 0), new Point(1, 1)),
                ClipToBounds = true
            };
            try
            {
                string png = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets\\hope_icon.png");
                if (File.Exists(png))
                {
                    BitmapImage bi = new BitmapImage();
                    bi.BeginInit();
                    bi.UriSource = new Uri(png);
                    bi.DecodePixelWidth = 160;
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.EndInit();
                    bi.Freeze();
                    Image img = new Image { Source = bi, Stretch = Stretch.UniformToFill };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    b.Child = img;
                    return b;
                }
            }
            catch { }
            b.Child = VectorIcons.BuildNavIcon("sparkles", size * 0.45, Brushes.White);
            return b;
        }

        private UIElement BuildMiniDesktopIllustration(bool withBottomTaskbar)
        {
            Border frame = new Border
            {
                Height = 112,
                CornerRadius = new CornerRadius(10),
                Background = new LinearGradientBrush(
                    _pal.IsLight ? Color.FromRgb(0xDF, 0xEC, 0xFE) : Color.FromRgb(0x16, 0x20, 0x38),
                    _pal.IsLight ? Color.FromRgb(0xE9, 0xE7, 0xFD) : Color.FromRgb(0x23, 0x1A, 0x42),
                    new Point(0, 0), new Point(1, 1)),
                BorderBrush = ThemeManager.Brush(_pal.Border),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 12),
                ClipToBounds = true
            };
            Grid g = new Grid();
            Border topPill = new Border
            {
                Width = 140,
                Height = 14,
                CornerRadius = new CornerRadius(7),
                Background = ThemeManager.Brush(_pal.IsLight ? Color.FromArgb(0xDD, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0xCC, 0x1E, 0x29, 0x3B)),
                BorderBrush = ThemeManager.Brush(_pal.Brand2),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 10, 0, 0)
            };
            g.Children.Add(topPill);

            if (withBottomTaskbar)
            {
                Border botBar = new Border
                {
                    Height = 14,
                    Background = ThemeManager.Brush(Color.FromArgb(0x88, _pal.TextMuted.R, _pal.TextMuted.G, _pal.TextMuted.B)),
                    VerticalAlignment = VerticalAlignment.Bottom
                };
                g.Children.Add(botBar);
            }
            else
            {
                TextBlock cleanLbl = new TextBlock
                {
                    Text = "底部无遮挡 · 纯净视野",
                    FontSize = 10.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = ThemeManager.Brush(_pal.TextSecondary),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 0, 10)
                };
                g.Children.Add(cleanLbl);
            }

            frame.Child = g;
            return frame;
        }

        private Border CreateLayeredCard(Thickness padding, double radius, bool clickable)
        {
            Border card = new Border
            {
                CornerRadius = new CornerRadius(radius),
                BorderThickness = new Thickness(1.5),
                BorderBrush = ThemeManager.Brush(_pal.BorderStrong),
                Background = ThemeManager.Brush(_pal.BgSurface),
                Padding = padding,
                Cursor = clickable ? Cursors.Hand : Cursors.Arrow
            };
            return card;
        }

        private Border BuildInteractiveChoiceCard(string title, string desc, UIElement previewArt, out TextBlock statusBadge, Action onClick)
        {
            Border card = CreateLayeredCard(new Thickness(20, 18, 20, 18), 16, true);
            ScaleTransform st = new ScaleTransform(1.0, 1.0);
            card.RenderTransformOrigin = new Point(0.5, 0.5);
            card.RenderTransform = st;

            StackPanel body = new StackPanel();
            if (previewArt != null) body.Children.Add(previewArt);

            body.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 15.5,
                FontWeight = FontWeights.Bold,
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                TextWrapping = TextWrapping.Wrap
            });
            body.Children.Add(new TextBlock
            {
                Text = desc,
                FontSize = 12.5,
                Foreground = ThemeManager.Brush(_pal.TextSecondary),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 20,
                Margin = new Thickness(0, 8, 0, 14)
            });

            statusBadge = new TextBlock
            {
                Text = "",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold
            };
            body.Children.Add(statusBadge);
            card.Child = body;

            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            card.MouseEnter += delegate
            {
                st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.015, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
                st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.015, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
            };
            card.MouseLeave += delegate
            {
                st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
                st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
            };
            card.MouseLeftButtonUp += delegate
            {
                if (onClick != null) onClick();
            };
            return card;
        }

        private void StyleChoiceCard(Border card, bool selected)
        {
            if (card == null) return;
            card.BorderThickness = new Thickness(selected ? 2 : 1);
            card.BorderBrush = ThemeManager.Brush(selected ? _pal.Brand : Color.FromRgb(0xE2, 0xE8, 0xF0));
            card.Background = ThemeManager.Brush(selected
                ? Color.FromRgb(0xF4, 0xF8, 0xFF)
                : Colors.White);
        }

        private UIElement BuildSummaryBadge(string label, string val, bool active)
        {
            Border card = new Border
            {
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(1),
                BorderBrush = ThemeManager.Brush(active ? _pal.Brand2 : _pal.Border),
                Background = ThemeManager.Brush(_pal.BgSurface),
                Padding = new Thickness(14, 14, 14, 14)
            };
            StackPanel sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 11.5,
                Foreground = ThemeManager.Brush(_pal.TextMuted)
            });
            sp.Children.Add(new TextBlock
            {
                Text = val,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Brush(active ? _pal.Success : _pal.TextPrimary),
                Margin = new Thickness(0, 6, 0, 0),
                TextWrapping = TextWrapping.Wrap
            });
            card.Child = sp;
            return card;
        }

        private Button MakeStyleChip(string text)
        {
            Button btn = new Button
            {
                Content = text,
                FontSize = 12,
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(0, 0, 8, 0),
                Cursor = Cursors.Hand,
                Background = ThemeManager.Brush(_pal.BgSurface),
                BorderBrush = ThemeManager.Brush(_pal.Border),
                BorderThickness = new Thickness(1)
            };
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(14));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            btn.Template = tpl;
            return btn;
        }

        private Button MakePillButton(string text, bool primary, double height, double padX)
        {
            Button btn = new Button
            {
                Content = text,
                Height = height,
                Padding = new Thickness(padX, 0, padX, 0),
                FontSize = 13.5,
                Cursor = Cursors.Hand
            };
            ApplyPillButtonStyle(btn, primary);

            ScaleTransform st = new ScaleTransform(1.0, 1.0);
            btn.RenderTransformOrigin = new Point(0.5, 0.5);
            btn.RenderTransform = st;
            btn.PreviewMouseLeftButtonDown += delegate
            {
                st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.97, TimeSpan.FromMilliseconds(70)));
                st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.97, TimeSpan.FromMilliseconds(70)));
            };
            btn.PreviewMouseLeftButtonUp += delegate
            {
                st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(120)));
                st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(120)));
            };
            btn.MouseLeave += delegate
            {
                st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(120)));
                st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(120)));
            };
            return btn;
        }

        private void ApplyPillButtonStyle(Button btn, bool primary)
        {
            Brush bg = primary
                ? (Brush)new LinearGradientBrush(_pal.Brand, _pal.Brand3, new Point(0, 0), new Point(1, 0))
                : ThemeManager.Brush(_pal.BgSurface);
            Brush bdr = primary ? ThemeManager.Brush(_pal.Brand2) : ThemeManager.Brush(_pal.BorderStrong);
            Brush fg = primary ? Brushes.White : ThemeManager.Brush(_pal.TextPrimary);

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(btn.Height / 2.0));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            bd.SetValue(Border.BackgroundProperty, bg);
            bd.SetValue(Border.BorderBrushProperty, bdr);
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            Trigger hov = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hov.Setters.Add(new Setter(Border.OpacityProperty, 0.90, "bd"));
            tpl.Triggers.Add(hov);
            btn.Template = tpl;
            btn.Foreground = fg;
            btn.FontWeight = primary ? FontWeights.SemiBold : FontWeights.Medium;
        }
    }
}
