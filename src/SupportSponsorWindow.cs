using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace AuraBarStudio
{
    public class SupportSponsorWindow : Window
    {
        private readonly ThemePalette _pal;
        private readonly Action _onChanged;
        private readonly int _totalUses;
        private readonly bool _isPreview;
        private readonly bool _startedFromBreadPrompt;
        private bool _userChoseWilling = false;
        private bool _decisionRecorded = false;
        private string _mode; // "bread_prompt" | "alipay_bread" | "pro_4k" | "zoom_qr" | "thank_you"
        private string _zoomSourcePath;
        private string _zoomTitle;
        private Color _zoomBrandColor;
        private string _zoomReturnMode = "alipay_bread";

        private Grid _animRoot;
        private ScaleTransform _winScale;
        private TranslateTransform _winSlide;
        private Border _topAccentBar;
        private TextBlock _hdrTitle;
        private TextBlock _hdrSub;
        private Border _hdrIconWrap;
        private Grid _bodyHost;
        private TranslateTransform _bodySlide;
        private bool _isClosing = false;

        private TextBox _keyBox;
        private TextBlock _feedbackTxt;

        public SupportSponsorWindow(ThemePalette pal, string initialMode, int totalUses, Action onChanged)
            : this(pal, initialMode, totalUses, onChanged, false)
        {
        }

        public SupportSponsorWindow(ThemePalette pal, string initialMode, int totalUses, Action onChanged, bool isPreview)
        {
            _pal = pal ?? ThemeManager.GetPalette("pure_white");
            _mode = string.IsNullOrEmpty(initialMode) ? "bread_prompt" : initialMode;
            _totalUses = Math.Max(1, totalUses);
            _onChanged = onChanged;
            _isPreview = isPreview;
            _startedFromBreadPrompt = (_mode == "bread_prompt");

            Title = "HOPEdesktop · 支持与赞助";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            // Enforce crisp hardware ClearType & high-quality bitmap sampling
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
            TextOptions.SetTextHintingMode(this, TextHintingMode.Fixed);
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);

            BuildShell();
            SwitchMode(_mode, false);

            Loaded += delegate { PlayEntranceAnimation(); };
            Closed += delegate
            {
                EnsureDecisionRecordedOnExit();
            };
        }

        private void EnsureDecisionRecordedOnExit()
        {
            if (_startedFromBreadPrompt && !_decisionRecorded && !_isPreview)
            {
                _decisionRecorded = true;
                MonetizationEngine.RecordBreadDecision(_userChoseWilling, false);
            }
        }

        private void BuildShell()
        {
            _animRoot = new Grid { Margin = new Thickness(24), Opacity = 0 };
            TransformGroup tg = new TransformGroup();
            _winScale = new ScaleTransform(0.93, 0.93);
            _winSlide = new TranslateTransform(0, 14);
            tg.Children.Add(_winScale);
            tg.Children.Add(_winSlide);
            _animRoot.RenderTransformOrigin = new Point(0.5, 0.5);
            _animRoot.RenderTransform = tg;

            // Layer 0: Dedicated DropShadow sibling layer (NO Effect on text/QR subtree -> razor-sharp HD rendering!)
            Border shadowLayer = new Border
            {
                Width = 528,
                CornerRadius = new CornerRadius(18),
                Background = ThemeManager.Brush(_pal.BgSurface),
                IsHitTestVisible = false,
                Effect = new DropShadowEffect
                {
                    Color = _pal.IsLight ? Color.FromRgb(0x1E, 0x29, 0x3B) : Colors.Black,
                    BlurRadius = 32,
                    ShadowDepth = 8,
                    Opacity = _pal.IsLight ? 0.14 : 0.44
                }
            };
            _animRoot.Children.Add(shadowLayer);

            // Layer 1: Crisp hardware-rendered content card (zero shader effects)
            Border contentCard = new Border
            {
                Width = 528,
                CornerRadius = new CornerRadius(18),
                BorderThickness = new Thickness(1),
                BorderBrush = ThemeManager.Brush(_pal.BorderStrong),
                Background = ThemeManager.Brush(_pal.BgSurface),
                ClipToBounds = true
            };
            contentCard.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.LeftButton == MouseButtonState.Pressed)
                {
                    try { DragMove(); } catch { }
                }
            };

            StackPanel shellStack = new StackPanel();

            // Top delicate pastel PCL2 accent stripe (3px)
            _topAccentBar = new Border { Height = 3.5 };
            shellStack.Children.Add(_topAccentBar);

            StackPanel inner = new StackPanel { Margin = new Thickness(24, 18, 24, 22) };

            // Gentle Header Row
            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 16) };
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _hdrIconWrap = new Border
            {
                Width = 40,
                Height = 40,
                CornerRadius = new CornerRadius(20),
                Background = ThemeManager.Brush(_pal.IsLight ? Color.FromRgb(0xFF, 0xF7, 0xED) : Color.FromRgb(0x2A, 0x1F, 0x14)),
                BorderBrush = ThemeManager.Brush(_pal.IsLight ? Color.FromRgb(0xFD, 0xE6, 0x8A) : Color.FromRgb(0x92, 0x40, 0x0E)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 12, 0)
            };
            Grid.SetColumn(_hdrIconWrap, 0);
            hdr.Children.Add(_hdrIconWrap);

            StackPanel hdrTitles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _hdrTitle = new TextBlock
            {
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Brush(_pal.TextPrimary)
            };
            _hdrSub = new TextBlock
            {
                FontSize = 11.5,
                Foreground = ThemeManager.Brush(_pal.TextMuted),
                Margin = new Thickness(0, 2, 0, 0)
            };
            hdrTitles.Children.Add(_hdrTitle);
            hdrTitles.Children.Add(_hdrSub);
            Grid.SetColumn(hdrTitles, 1);
            hdr.Children.Add(hdrTitles);

            Button bClose = MakeIconCloseButton();
            bClose.Click += delegate { SmoothClose(); };
            Grid.SetColumn(bClose, 2);
            hdr.Children.Add(bClose);

            inner.Children.Add(hdr);

            // Animated Body Host
            _bodyHost = new Grid();
            _bodySlide = new TranslateTransform(0, 0);
            _bodyHost.RenderTransform = _bodySlide;
            inner.Children.Add(_bodyHost);

            shellStack.Children.Add(inner);
            contentCard.Child = shellStack;
            _animRoot.Children.Add(contentCard);
            Content = _animRoot;
        }

        private void PlayEntranceAnimation()
        {
            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            _animRoot.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
            _winScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.93, 1.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
            _winScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.93, 1.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
            _winSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14.0, 0.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
        }

        private void SmoothClose()
        {
            if (_isClosing) return;
            _isClosing = true;
            EnsureDecisionRecordedOnExit();
            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseIn };
            DoubleAnimation fade = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease };
            fade.Completed += delegate { Close(); };
            _animRoot.BeginAnimation(UIElement.OpacityProperty, fade);
            _winScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
            _winScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
            _winSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8.0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
        }

        private void SwitchMode(string nextMode, bool animateBody)
        {
            _mode = nextMode;
            UpdateHeaderVisuals();
            _bodyHost.Children.Clear();

            UIElement content;
            if (_mode == "bread_prompt") content = BuildBreadPromptView();
            else if (_mode == "zoom_qr") content = BuildZoomQrView();
            else if (_mode == "thank_you") content = BuildThankYouView();
            else content = BuildPaymentView();

            _bodyHost.Children.Add(content);

            if (animateBody)
            {
                CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                _bodyHost.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
                _bodySlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10.0, 0.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            }
        }

        private void UpdateHeaderVisuals()
        {
            bool warm = (_mode == "bread_prompt" || _mode == "thank_you");
            LinearGradientBrush stripe = new LinearGradientBrush(
                warm ? Color.FromRgb(0xFC, 0xD3, 0x4D) : Color.FromRgb(0x60, 0xA5, 0xFA),
                warm ? Color.FromRgb(0xF5, 0x9E, 0x0B) : Color.FromRgb(0x81, 0x8C, 0xF8),
                new Point(0, 0.5), new Point(1, 0.5));
            stripe.Freeze();
            _topAccentBar.Background = stripe;

            Color iconBg = warm
                ? (_pal.IsLight ? Color.FromRgb(0xFF, 0xF7, 0xED) : Color.FromRgb(0x2D, 0x1F, 0x0E))
                : (_pal.IsLight ? Color.FromRgb(0xEF, 0xF6, 0xFF) : Color.FromRgb(0x16, 0x24, 0x42));
            Color iconBorder = warm
                ? (_pal.IsLight ? Color.FromRgb(0xFD, 0xE6, 0x8A) : Color.FromRgb(0x92, 0x40, 0x0E))
                : (_pal.IsLight ? Color.FromRgb(0xBF, 0xDB, 0xFE) : Color.FromRgb(0x1D, 0x4E, 0xD8));
            Color iconStroke = warm ? Color.FromRgb(0xD9, 0x77, 0x06) : _pal.Brand;

            _hdrIconWrap.Background = ThemeManager.Brush(iconBg);
            _hdrIconWrap.BorderBrush = ThemeManager.Brush(iconBorder);
            FrameworkElement glyph = VectorIcons.BuildNavIcon(_mode == "pro_4k" ? "key" : "heart", 18, ThemeManager.Brush(iconStroke));
            glyph.HorizontalAlignment = HorizontalAlignment.Center;
            glyph.VerticalAlignment = VerticalAlignment.Center;
            _hdrIconWrap.Child = glyph;

            if (_mode == "bread_prompt")
            {
                _hdrTitle.Text = "来自开发者的一封小信";
                _hdrSub.Text = "HOPEdesktop 原创桌面光感工坊";
            }
            else if (_mode == "pro_4k")
            {
                _hdrTitle.Text = "4K 高清超分 · ¥3 永久买断无限次";
                _hdrSub.Text = "一机一码永久激活 · 支持支付宝与微信扫码";
            }
            else if (_mode == "zoom_qr")
            {
                _hdrTitle.Text = _zoomTitle ?? "高清放大收款码";
                _hdrSub.Text = "请打开手机扫一扫 · 感谢您的每一份鼓励";
            }
            else if (_mode == "thank_you")
            {
                _hdrTitle.Text = "心意已收到 · 感谢支持";
                _hdrSub.Text = "祝您每天使用顺心，灵感源源不断";
            }
            else
            {
                _hdrTitle.Text = "赞赏支持 · 支付宝 / 微信支付";
                _hdrSub.Text = "完全自愿随心 · 您的支持将用于持续优化体验";
            }
        }

        private UIElement BuildBreadPromptView()
        {
            StackPanel stack = new StackPanel();

            // Gentle Pastel Milestone Pill + Celebration Subtitle
            Border pill = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = ThemeManager.Brush(_pal.IsLight ? Color.FromRgb(0xEF, 0xF6, 0xFF) : Color.FromRgb(0x14, 0x22, 0x3D)),
                BorderBrush = ThemeManager.Brush(_pal.IsLight ? Color.FromRgb(0xBF, 0xDB, 0xFE) : Color.FromRgb(0x1E, 0x3A, 0x8A)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 12)
            };
            StackPanel pillCol = new StackPanel();
            pillCol.Children.Add(new TextBlock
            {
                Text = string.Format("累计已使用 {0} 次功能 · 里程碑达成！", _totalUses),
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                Foreground = ThemeManager.Brush(_pal.IsLight ? Color.FromRgb(0x1D, 0x4E, 0xD8) : _pal.Brand2)
            });
            pillCol.Children.Add(new TextBlock
            {
                Text = string.Format("祝贺您与 HOPEdesktop 相伴走过 {0} 次美好体验，衷心感谢一路的信任与支持。", _totalUses),
                FontSize = 12,
                Foreground = ThemeManager.Brush(_pal.TextSecondary),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });
            pill.Child = pillCol;
            stack.Children.Add(pill);

            // PCL2 MyHint Style Personal Letter Card
            Border hintOuter = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = ThemeManager.Brush(_pal.IsLight ? Color.FromRgb(0xF8, 0xFA, 0xFC) : _pal.BgSurface2),
                BorderBrush = ThemeManager.Brush(_pal.Border),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 18),
                ClipToBounds = true
            };
            Grid hintGrid = new Grid();
            hintGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3.5) });
            hintGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border leftBar = new Border { Background = ThemeManager.Brush(Color.FromRgb(0xF5, 0x9E, 0x0B)) };
            Grid.SetColumn(leftBar, 0);
            hintGrid.Children.Add(leftBar);

            TextBlock letter = new TextBlock
            {
                Text = "“亲爱的用户，用了这么久，感觉本产品咋样，如果满意的话有劳您可以向我投喂一个面包吗”",
                FontSize = 13.5,
                FontWeight = FontWeights.Medium,
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 23,
                Margin = new Thickness(15, 13, 15, 13)
            };
            Grid.SetColumn(letter, 1);
            hintGrid.Children.Add(letter);
            hintOuter.Child = hintGrid;
            stack.Children.Add(hintOuter);

            // Warm Satin Primary Button + Gentle Secondary Choice
            Button bFeed = MakeSatinButton("投喂一个面包（支付宝 / 微信）", true, true);
            bFeed.Margin = new Thickness(0, 0, 0, 10);
            bFeed.Click += delegate
            {
                _userChoseWilling = true;
                SwitchMode("alipay_bread", true);
            };
            stack.Children.Add(bFeed);

            Button bLater = MakeSatinButton("下次再说", false, false);
            bLater.Click += delegate
            {
                if (!_isPreview && _startedFromBreadPrompt && !_decisionRecorded)
                {
                    _decisionRecorded = true;
                    MonetizationEngine.RecordBreadDecision(false, false);
                }
                if (_onChanged != null) _onChanged();
                SmoothClose();
            };
            stack.Children.Add(bLater);

            return stack;
        }

        private UIElement BuildPaymentView()
        {
            StackPanel stack = new StackPanel();

            // PCL2 Segmented Pill Track
            Border track = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = ThemeManager.Brush(_pal.BgSurface2),
                BorderBrush = ThemeManager.Brush(_pal.Border),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(4),
                Margin = new Thickness(0, 0, 0, 14)
            };
            Grid seg = new Grid();
            seg.ColumnDefinitions.Add(new ColumnDefinition());
            seg.ColumnDefinitions.Add(new ColumnDefinition());

            Button tBread = MakeSegmentedTab("投喂面包 · 随心赞赏", _mode == "alipay_bread");
            tBread.Margin = new Thickness(0, 0, 3, 0);
            tBread.Click += delegate { if (_mode != "alipay_bread") SwitchMode("alipay_bread", true); };
            Grid.SetColumn(tBread, 0);
            seg.Children.Add(tBread);

            Button tPro = MakeSegmentedTab("¥3 买断 4K 无限次", _mode == "pro_4k");
            tPro.Margin = new Thickness(3, 0, 0, 0);
            tPro.Click += delegate { if (_mode != "pro_4k") SwitchMode("pro_4k", true); };
            Grid.SetColumn(tPro, 1);
            seg.Children.Add(tPro);
            track.Child = seg;
            stack.Children.Add(track);

            // Side-by-side HD QR cards (clickable to zoom cleanly)
            Grid qrRow = new Grid { Margin = new Thickness(0, 0, 0, 8), HorizontalAlignment = HorizontalAlignment.Center };
            qrRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            qrRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border aliCard = BuildQrCard("assets\\alipay_qr.png", "支付宝扫码 · HOPE(**一)", Color.FromRgb(0x16, 0x77, 0xFF));
            aliCard.Margin = new Thickness(0, 0, 10, 0);
            Grid.SetColumn(aliCard, 0);
            qrRow.Children.Add(aliCard);

            Border wxCard = BuildQrCard("assets\\wechat_qr.png", "微信扫码 · HOPE(**一)", Color.FromRgb(0x07, 0xC1, 0x60));
            wxCard.Margin = new Thickness(10, 0, 0, 0);
            Grid.SetColumn(wxCard, 1);
            qrRow.Children.Add(wxCard);
            stack.Children.Add(qrRow);

            stack.Children.Add(new TextBlock
            {
                Text = _mode == "pro_4k"
                    ? "点击任意二维码可高清放大 · 支付 ¥3.00 后发送下方设备码给作者即可永久激活"
                    : "点击任意二维码可高清放大 · 每一份心意都是持续打磨的动力",
                FontSize = 11.5,
                Foreground = ThemeManager.Brush(_pal.TextMuted),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 12)
            });

            if (_mode == "alipay_bread")
            {
                Button bFed = MakeSatinButton("我已投喂一个面包 ❤️", true, true);
                bFed.Click += delegate
                {
                    if (!_isPreview)
                    {
                        _decisionRecorded = true;
                        MonetizationEngine.RecordBreadDecision(true, true);
                    }
                    if (_onChanged != null) _onChanged();
                    SwitchMode("thank_you", true);
                };
                stack.Children.Add(bFed);
            }
            else
            {
                UsageVaultState vst = MonetizationEngine.LoadState();
                string mc = SecurityGuard.GetMachineCode();

                if (vst.IsPro4KUnlocked)
                {
                    Border okCard = new Border
                    {
                        CornerRadius = new CornerRadius(10),
                        Background = ThemeManager.Brush(Color.FromArgb(0x1C, 0x10, 0xB9, 0x81)),
                        BorderBrush = ThemeManager.Brush(_pal.Success),
                        BorderThickness = new Thickness(1),
                        Padding = new Thickness(14, 10, 14, 10)
                    };
                    okCard.Child = new TextBlock
                    {
                        Text = "尊享「4K 高清无限次 Pro」已永久激活！感谢您对原创开发的支持。",
                        FontSize = 12.5,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = ThemeManager.Brush(_pal.Success),
                        TextWrapping = TextWrapping.Wrap,
                        HorizontalAlignment = HorizontalAlignment.Center
                    };
                    stack.Children.Add(okCard);
                    return stack;
                }

                // Machine Code Card
                Border mcRow = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Background = ThemeManager.Brush(_pal.BgSurface2),
                    BorderBrush = ThemeManager.Brush(_pal.Border),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(12, 9, 12, 9),
                    Margin = new Thickness(0, 0, 0, 10)
                };
                Grid mcg = new Grid();
                mcg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                mcg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                StackPanel mcInfo = new StackPanel();
                mcInfo.Children.Add(new TextBlock { Text = "本机设备识别码（发给作者或在交流留言区留言获取激活码）", FontSize = 10.5, Foreground = ThemeManager.Brush(_pal.TextMuted) });
                mcInfo.Children.Add(new TextBlock { Text = mc, FontSize = 15, FontWeight = FontWeights.Bold, Foreground = ThemeManager.Brush(_pal.Brand), Margin = new Thickness(0, 2, 0, 0) });
                Grid.SetColumn(mcInfo, 0);
                mcg.Children.Add(mcInfo);

                Button bCopy = MakeSatinButton("复制设备码", false, false);
                bCopy.VerticalAlignment = VerticalAlignment.Center;
                bCopy.Click += delegate
                {
                    try { Clipboard.SetText(mc); } catch { }
                    bCopy.Content = "已复制 ✓";
                    if (_feedbackTxt != null)
                    {
                        _feedbackTxt.Text = "设备码「" + mc + "」已复制到剪贴板，付款 ¥3 后发给作者即可获得永久激活码。";
                        _feedbackTxt.Foreground = ThemeManager.Brush(_pal.Success);
                    }
                };
                Grid.SetColumn(bCopy, 1);
                mcg.Children.Add(bCopy);
                mcRow.Child = mcg;
                stack.Children.Add(mcRow);

                // Activation key row
                Grid keyRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                keyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                keyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                _keyBox = new TextBox
                {
                    Text = "AURA-",
                    FontSize = 12.5,
                    Padding = new Thickness(10, 7, 10, 7),
                    Background = ThemeManager.Brush(_pal.BgSurface2),
                    Foreground = ThemeManager.Brush(_pal.TextPrimary),
                    BorderBrush = ThemeManager.Brush(_pal.BorderStrong),
                    BorderThickness = new Thickness(1)
                };
                Grid.SetColumn(_keyBox, 0);
                keyRow.Children.Add(_keyBox);

                Button bAct = MakeSatinButton("立即验证激活", true, false);
                bAct.Margin = new Thickness(8, 0, 0, 0);
                bAct.Click += delegate
                {
                    string msg;
                    bool ok = MonetizationEngine.TryActivatePro(_keyBox.Text, out msg);
                    if (_feedbackTxt != null)
                    {
                        _feedbackTxt.Text = msg;
                        _feedbackTxt.Foreground = ThemeManager.Brush(ok ? _pal.Success : _pal.Danger);
                    }
                    if (ok)
                    {
                        if (_onChanged != null) _onChanged();
                        SwitchMode("pro_4k", true);
                    }
                };
                Grid.SetColumn(bAct, 1);
                keyRow.Children.Add(bAct);
                stack.Children.Add(keyRow);

                _feedbackTxt = new TextBlock
                {
                    Text = string.Format("免费 4K 剩余 {0} / {1} 次 · 买断后永久不限次数畅享超分。", MonetizationEngine.GetRemainingFree4K(), MonetizationEngine.Free4KLimit),
                    FontSize = 11.5,
                    Foreground = ThemeManager.Brush(_pal.TextMuted),
                    TextWrapping = TextWrapping.Wrap
                };
                stack.Children.Add(_feedbackTxt);
            }

            return stack;
        }

        private UIElement BuildZoomQrView()
        {
            StackPanel stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            Border card = new Border
            {
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(1.5),
                BorderBrush = ThemeManager.Brush(_zoomBrandColor),
                Background = Brushes.White,
                Padding = new Thickness(14, 14, 14, 10),
                Margin = new Thickness(0, 0, 0, 14),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            StackPanel s = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            UIElement img = LoadCrispQrImage(_zoomSourcePath, 276, 338, _zoomBrandColor);
            s.Children.Add(img);
            s.Children.Add(new TextBlock
            {
                Text = _zoomTitle ?? "",
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Brush(_zoomBrandColor),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 0)
            });
            card.Child = s;
            stack.Children.Add(card);

            Button bBack = MakeSatinButton("← 返回双收款码视图", false, false);
            bBack.HorizontalAlignment = HorizontalAlignment.Center;
            bBack.Click += delegate { SwitchMode(_zoomReturnMode, true); };
            stack.Children.Add(bBack);
            return stack;
        }

        private UIElement BuildThankYouView()
        {
            StackPanel stack = new StackPanel();
            Border box = new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = ThemeManager.Brush(_pal.IsLight ? Color.FromRgb(0xF0, 0xFD, 0xF4) : Color.FromRgb(0x0B, 0x26, 0x1A)),
                BorderBrush = ThemeManager.Brush(_pal.IsLight ? Color.FromRgb(0xBB, 0xF7, 0xD0) : _pal.Success),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(18, 18, 18, 18),
                Margin = new Thickness(0, 0, 0, 16)
            };
            StackPanel sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = "非常感谢您的面包投喂！",
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                Foreground = ThemeManager.Brush(_pal.IsLight ? Color.FromRgb(0x04, 0x78, 0x57) : _pal.Success),
                HorizontalAlignment = HorizontalAlignment.Center
            });
            sp.Children.Add(new TextBlock
            {
                Text = string.Format("从第 1 次到第 {0} 次使用，您的支持是我们持续打磨极简流畅桌面体验的最大动力。祝您每天好心情！", _totalUses),
                FontSize = 12.5,
                Foreground = ThemeManager.Brush(_pal.TextSecondary),
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                LineHeight = 20,
                Margin = new Thickness(0, 8, 0, 0)
            });
            box.Child = sp;
            stack.Children.Add(box);

            Button bDone = MakeSatinButton("收下这份祝福 · 继续使用", true, false);
            bDone.Click += delegate { SmoothClose(); };
            stack.Children.Add(bDone);
            return stack;
        }

        private Border BuildQrCard(string relativePath, string caption, Color brandColor)
        {
            Border card = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1.2),
                BorderBrush = ThemeManager.Brush(Color.FromArgb(0x99, brandColor.R, brandColor.G, brandColor.B)),
                Background = Brushes.White,
                Padding = new Thickness(10, 10, 10, 8),
                Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            ScaleTransform st = new ScaleTransform(1.0, 1.0);
            card.RenderTransformOrigin = new Point(0.5, 0.5);
            card.RenderTransform = st;

            card.MouseEnter += delegate
            {
                CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.03, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
                st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.03, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
                card.BorderBrush = ThemeManager.Brush(brandColor);
            };
            card.MouseLeave += delegate
            {
                CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
                st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
                card.BorderBrush = ThemeManager.Brush(Color.FromArgb(0x99, brandColor.R, brandColor.G, brandColor.B));
            };
            card.MouseLeftButtonUp += delegate
            {
                _zoomReturnMode = (_mode == "pro_4k") ? "pro_4k" : "alipay_bread";
                _zoomSourcePath = relativePath;
                _zoomTitle = caption;
                _zoomBrandColor = brandColor;
                SwitchMode("zoom_qr", true);
            };

            StackPanel stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            stack.Children.Add(LoadCrispQrImage(relativePath, 184, 224, brandColor));
            stack.Children.Add(new TextBlock
            {
                Text = caption,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Brush(brandColor),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 6, 0, 0)
            });
            card.Child = stack;
            return card;
        }

        private UIElement LoadCrispQrImage(string relativePath, double w, double h, Color brandColor)
        {
            string fullPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, relativePath);
            if (File.Exists(fullPath))
            {
                try
                {
                    BitmapImage bi = new BitmapImage();
                    bi.BeginInit();
                    bi.UriSource = new Uri(fullPath);
                    bi.DecodePixelWidth = 380;
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.EndInit();
                    bi.Freeze();
                    Image img = new Image { Source = bi, Width = w, Height = h, Stretch = Stretch.Uniform };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    return img;
                }
                catch { }
            }
            Border b = new Border
            {
                Width = w,
                Height = h,
                CornerRadius = new CornerRadius(10),
                Background = ThemeManager.Brush(Color.FromArgb(0x14, brandColor.R, brandColor.G, brandColor.B)),
                BorderBrush = ThemeManager.Brush(brandColor),
                BorderThickness = new Thickness(1.2),
                Padding = new Thickness(12)
            };
            b.Child = new TextBlock
            {
                Text = "收款码占位\n" + relativePath,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Brush(brandColor),
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            return b;
        }

        private Button MakeIconCloseButton()
        {
            Button btn = new Button
            {
                Width = 30,
                Height = 30,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center
            };
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(15));
            bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            Trigger hov = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hov.Setters.Add(new Setter(Border.BackgroundProperty, ThemeManager.Brush(_pal.BgHover), "bd"));
            tpl.Triggers.Add(hov);
            btn.Template = tpl;
            btn.Content = VectorIcons.BuildNavIcon("close", 12, ThemeManager.Brush(_pal.TextMuted));
            return btn;
        }

        private Button MakeSegmentedTab(string text, bool active)
        {
            Button btn = new Button
            {
                Content = text,
                FontSize = 12,
                FontWeight = active ? FontWeights.SemiBold : FontWeights.Medium,
                Cursor = Cursors.Hand,
                Foreground = ThemeManager.Brush(active ? _pal.Brand : _pal.TextSecondary)
            };
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            bd.SetValue(Border.PaddingProperty, new Thickness(10, 7, 10, 7));
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(active ? 1 : 0));
            bd.SetValue(Border.BorderBrushProperty, ThemeManager.Brush(_pal.Border));
            bd.SetValue(Border.BackgroundProperty, active ? (Brush)ThemeManager.Brush(_pal.BgSurface) : Brushes.Transparent);
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            Trigger hov = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hov.Setters.Add(new Setter(Border.OpacityProperty, 0.85, "bd"));
            tpl.Triggers.Add(hov);
            btn.Template = tpl;
            return btn;
        }

        private Button MakeSatinButton(string text, bool primary, bool warmAmber)
        {
            Button btn = new Button
            {
                Content = text,
                FontSize = 12.5,
                FontWeight = primary ? FontWeights.SemiBold : FontWeights.Medium,
                Cursor = Cursors.Hand
            };
            Brush bg;
            Brush bdr;
            if (primary && warmAmber)
            {
                bg = new LinearGradientBrush(Color.FromRgb(0xF5, 0x9E, 0x0B), Color.FromRgb(0xEA, 0x58, 0x0C), new Point(0, 0), new Point(1, 0.8));
                bdr = ThemeManager.Brush(Color.FromRgb(0xD9, 0x77, 0x06));
            }
            else if (primary)
            {
                bg = new LinearGradientBrush(_pal.Brand, _pal.Brand3, new Point(0, 0), new Point(1, 0.8));
                bdr = ThemeManager.Brush(_pal.Brand);
            }
            else
            {
                bg = ThemeManager.Brush(_pal.BgSurface2);
                bdr = ThemeManager.Brush(_pal.BorderStrong);
            }

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            bd.SetValue(Border.PaddingProperty, new Thickness(14, 9, 14, 9));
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
            btn.Foreground = primary ? Brushes.White : ThemeManager.Brush(_pal.TextPrimary);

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
    }
}
