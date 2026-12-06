using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace AuraBarStudio
{
    public class FocusLockWindow : Window
    {
        private readonly AppConfig _cfg;
        private readonly Action<FocusRecord> _onSessionRecorded;
        private readonly Action _onConfigChanged;

        private Grid _bgLayer;
        private Border _dimOverlay;
        private Image _bgImage;
        private MediaElement _bgVideo;
        private bool _videoFailed;

        private Border _mainCard;
        private TextBlock _topDateText;
        private TextBlock _topClockText;
        private StackPanel _topHeaderPanel;

        private System.Windows.Shapes.Path _ringTrackPath;
        private System.Windows.Shapes.Path _ringArcPath;
        private Canvas _ringOverlayCanvas;
        private Ellipse _ringTipDot;
        private Ellipse _cardBreathingHalo;
        private ScaleTransform _countdownScale;
        private TextBlock _categoryMicroText;
        private TextBlock _countdownText;
        private TextBlock _stateSubText;
        private TextBox _taskInputBox;
        private StackPanel _categoryChipsPanel;
        private StackPanel _durationChipsPanel;
        private Border _bottomControlBar;
        private Button _btnTogglePause;

        private DispatcherTimer _frameTimer;
        private DispatcherTimer _idleTimer;
        private int _totalPlannedSeconds;
        private double _remainingExactSeconds;
        private double _elapsedExactSeconds;
        private int _lastDisplayedSec = -1;
        private DateTime _lastFrameUtc = DateTime.UtcNow;
        private bool _isRunning;
        private bool _isCompleted;
        private bool _isClosing;
        private bool _sessionSaved;
        private bool _pickingMedia;
        private string _activeCategory;
        private DateTime _sessionStartLocal;
        private DateTime _lastMouseMoveUtc = DateTime.UtcNow;
        private Point _lastMousePos = new Point(-999, -999);
        private bool _controlsDimmed;

        public FocusLockWindow(
            AppConfig cfg,
            int plannedMinutes,
            string initialTask,
            string initialCategory,
            Action<FocusRecord> onSessionRecorded,
            Action onConfigChanged)
        {
            _cfg = cfg;
            _onSessionRecorded = onSessionRecorded;
            _onConfigChanged = onConfigChanged;

            int mins = Math.Max(1, Math.Min(180, plannedMinutes > 0 ? plannedMinutes : _cfg.FocusDefaultMinutes));
            _totalPlannedSeconds = mins * 60;
            _remainingExactSeconds = _totalPlannedSeconds;
            _elapsedExactSeconds = 0;
            _lastDisplayedSec = _totalPlannedSeconds;
            _lastFrameUtc = DateTime.UtcNow;
            _isRunning = true;
            _sessionStartLocal = DateTime.Now;
            _activeCategory = string.IsNullOrEmpty(initialCategory) ? (_cfg.FocusLastCategory ?? "深度工作") : initialCategory;
            string taskTitle = string.IsNullOrEmpty(initialTask) ? (_cfg.FocusLastTask ?? "深度专注") : initialTask;

            Title = "格致灵栏 · 沉浸专注锁屏";
            WindowStyle = WindowStyle.None;
            WindowState = WindowState.Maximized;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            Background = Brushes.Black;
            Opacity = 0;

            BuildScreenLayout(taskTitle);
            ApplyBackgroundVisual();
            RefreshCountdownAndRing(true);

            Loaded += delegate
            {
                DoubleAnimation fadeIn = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(420));
                fadeIn.EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut };
                BeginAnimation(UIElement.OpacityProperty, fadeIn);
                _lastFrameUtc = DateTime.UtcNow;
                try { Activate(); Focus(); } catch { }
            };

            MouseMove += OnUserMouseMoved;
            KeyDown += OnLockKeyDown;

            _frameTimer = new DispatcherTimer();
            _frameTimer.Interval = TimeSpan.FromMilliseconds(30);
            _frameTimer.Tick += OnFrameTick;
            _frameTimer.Start();

            _idleTimer = new DispatcherTimer();
            _idleTimer.Interval = TimeSpan.FromMilliseconds(450);
            _idleTimer.Tick += OnIdleCheckTick;
            _idleTimer.Start();

            Closed += delegate
            {
                CleanupMediaAndTimers();
            };
        }

        private void BuildScreenLayout(string initialTask)
        {
            Grid root = new Grid();
            root.ClipToBounds = true;

            // Layer 0: Living Background (Ambient / Image / Video)
            _bgLayer = new Grid();
            root.Children.Add(_bgLayer);

            // Layer 1: Cinematic vignette dim overlay
            _dimOverlay = new Border();
            _dimOverlay.IsHitTestVisible = false;
            root.Children.Add(_dimOverlay);

            // Layer 2: Top macOS Lock-Screen Clock Header
            _topHeaderPanel = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 34, 0, 0)
            };
            _topDateText = new TextBlock
            {
                FontSize = 14,
                FontWeight = FontWeights.Medium,
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Opacity = 0.82
            };
            _topClockText = new TextBlock
            {
                FontSize = 42,
                FontWeight = FontWeights.Light,
                FontFamily = new FontFamily("Segoe UI Light, Segoe UI"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 0),
                Opacity = 0.90
            };
            _topHeaderPanel.Children.Add(_topDateText);
            _topHeaderPanel.Children.Add(_topClockText);
            root.Children.Add(_topHeaderPanel);

            // Layer 3: Soft breathing glow halo behind the StandBy Card
            _cardBreathingHalo = new Ellipse
            {
                Width = 540,
                Height = 540,
                Fill = new RadialGradientBrush(Color.FromArgb(0x3D, 0x7D, 0xD3, 0xFC), Colors.Transparent),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
                Opacity = 0.25
            };
            DoubleAnimation haloBreath = new DoubleAnimation(0.22, 0.52, TimeSpan.FromSeconds(5.5))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            _cardBreathingHalo.BeginAnimation(UIElement.OpacityProperty, haloBreath);
            root.Children.Add(_cardBreathingHalo);

            // Centerpiece Apple StandBy Glassmorphic Countdown Card
            _mainCard = new Border
            {
                Width = 486,
                CornerRadius = new CornerRadius(42),
                BorderThickness = new Thickness(1.0),
                Padding = new Thickness(34, 30, 34, 28),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _mainCard.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 48,
                ShadowDepth = 12,
                Opacity = 0.36
            };

            StackPanel cardCol = new StackPanel();
            cardCol.HorizontalAlignment = HorizontalAlignment.Center;

            // Circular Silky Progress Ring (248x248)
            Grid ringBox = new Grid
            {
                Width = 248,
                Height = 248,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 18)
            };

            _ringTrackPath = new System.Windows.Shapes.Path
            {
                StrokeThickness = 4.2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            EllipseGeometry trackGeo = new EllipseGeometry(new Point(124, 124), 112, 112);
            _ringTrackPath.Data = trackGeo;
            ringBox.Children.Add(_ringTrackPath);

            LinearGradientBrush arcGrad = new LinearGradientBrush();
            arcGrad.StartPoint = new Point(0, 0);
            arcGrad.EndPoint = new Point(1, 1);
            arcGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0x7D, 0xD3, 0xFC), 0.0));
            arcGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0xA5, 0xB4, 0xFC), 0.55));
            arcGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0x6E, 0xE7, 0xB7), 1.0));
            arcGrad.Freeze();

            _ringArcPath = new System.Windows.Shapes.Path
            {
                Stroke = arcGrad,
                StrokeThickness = 5.6,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            _ringArcPath.Effect = new DropShadowEffect
            {
                Color = Color.FromRgb(0x7D, 0xD3, 0xFC),
                BlurRadius = 16,
                ShadowDepth = 0,
                Opacity = 0.55
            };
            ringBox.Children.Add(_ringArcPath);

            _ringOverlayCanvas = new Canvas
            {
                Width = 248,
                Height = 248,
                IsHitTestVisible = false
            };
            _ringTipDot = new Ellipse
            {
                Width = 10,
                Height = 10,
                Fill = new SolidColorBrush(Color.FromRgb(0xE0, 0xF2, 0xFE)),
                Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(0x7D, 0xD3, 0xFC),
                    BlurRadius = 12,
                    ShadowDepth = 0,
                    Opacity = 0.90
                }
            };
            _ringOverlayCanvas.Children.Add(_ringTipDot);
            ringBox.Children.Add(_ringOverlayCanvas);

            StackPanel centerStats = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _categoryMicroText = new TextBlock
            {
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Opacity = 0.72,
                Margin = new Thickness(0, 0, 0, 4)
            };
            centerStats.Children.Add(_categoryMicroText);

            _countdownScale = new ScaleTransform(1.0, 1.0);
            _countdownText = new TextBlock
            {
                FontSize = 64,
                FontWeight = FontWeights.Light,
                FontFamily = new FontFamily("Segoe UI Variable Display Light, Segoe UI Light, Segoe UI"),
                HorizontalAlignment = HorizontalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _countdownScale
            };
            centerStats.Children.Add(_countdownText);

            _stateSubText = new TextBlock
            {
                FontSize = 12,
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Opacity = 0.78,
                Margin = new Thickness(0, 4, 0, 0)
            };
            centerStats.Children.Add(_stateSubText);

            ringBox.Children.Add(centerStats);
            cardCol.Children.Add(ringBox);

            // Focus Task Input Pill
            Border taskWrap = new Border
            {
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(0, 0, 0, 12),
                Width = 360
            };
            taskWrap.Tag = "taskPill";
            StackPanel taskRow = new StackPanel { Orientation = Orientation.Horizontal };
            FrameworkElement spark = VectorIcons.BuildNavIcon("sparkles", 14, new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8)));
            spark.VerticalAlignment = VerticalAlignment.Center;
            spark.Margin = new Thickness(0, 0, 8, 0);
            taskRow.Children.Add(spark);

            _taskInputBox = new TextBox
            {
                Text = initialTask,
                FontSize = 13.5,
                FontWeight = FontWeights.Medium,
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Width = 308,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "点击修改当前专注事项名称，将自动记录进本周报告"
            };
            _taskInputBox.TextChanged += delegate
            {
                _cfg.FocusLastTask = _taskInputBox.Text != null ? _taskInputBox.Text.Trim() : "";
            };
            taskRow.Children.Add(_taskInputBox);
            taskWrap.Child = taskRow;
            cardCol.Children.Add(taskWrap);

            // Quick Category Tags
            _categoryChipsPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 10)
            };
            RebuildCategoryChips();
            cardCol.Children.Add(_categoryChipsPanel);

            // Quick Duration Presets
            _durationChipsPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            int[] presetMins = new int[] { 15, 25, 45, 60 };
            for (int i = 0; i < presetMins.Length; i++)
            {
                int pm = presetMins[i];
                Button db = MakeGlassChipButton(pm + " 分钟", delegate
                {
                    SetFocusDurationMinutes(pm);
                });
                db.Margin = new Thickness(4, 0, 4, 0);
                _durationChipsPanel.Children.Add(db);
            }
            cardCol.Children.Add(_durationChipsPanel);

            _mainCard.Child = cardCol;
            root.Children.Add(_mainCard);

            // Layer 4: Floating Bottom Controls (Auto-Fades after 3s idle while running)
            _bottomControlBar = new Border
            {
                CornerRadius = new CornerRadius(18),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 8, 12, 8),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 32)
            };

            StackPanel btnRow = new StackPanel { Orientation = Orientation.Horizontal };

            _btnTogglePause = MakeBarActionButton("暂停专注", true, delegate
            {
                if (_isCompleted)
                {
                    CloseSmoothly();
                    return;
                }
                _isRunning = !_isRunning;
                _lastFrameUtc = DateTime.UtcNow;
                _btnTogglePause.Content = _isRunning ? "暂停专注" : "继续专注";
                RefreshCountdownAndRing(true);
            });
            btnRow.Children.Add(_btnTogglePause);

            Button bPlus5 = MakeBarActionButton("+5 分钟", false, delegate
            {
                if (_isCompleted) return;
                _totalPlannedSeconds += 300;
                _remainingExactSeconds += 300.0;
                RefreshCountdownAndRing(true);
            });
            bPlus5.Margin = new Thickness(8, 0, 0, 0);
            btnRow.Children.Add(bPlus5);

            Button bPickImg = MakeBarActionButton("选图片背景", false, delegate { PickBackgroundMedia(false); });
            bPickImg.Margin = new Thickness(8, 0, 0, 0);
            btnRow.Children.Add(bPickImg);

            Button bPickVid = MakeBarActionButton("选视频背景", false, delegate { PickBackgroundMedia(true); });
            bPickVid.Margin = new Thickness(8, 0, 0, 0);
            btnRow.Children.Add(bPickVid);

            Button bAmbient = MakeBarActionButton("氛围光切换", false, delegate
            {
                _cfg.FocusBgMode = "Ambient";
                if (_cfg.FocusAmbientTheme == "MidnightDeep") _cfg.FocusAmbientTheme = "AuroraWhite";
                else if (_cfg.FocusAmbientTheme == "AuroraWhite") _cfg.FocusAmbientTheme = "WarmAmber";
                else _cfg.FocusAmbientTheme = "MidnightDeep";
                _cfg.Save();
                if (_onConfigChanged != null) _onConfigChanged();
                ApplyBackgroundVisual();
            });
            bAmbient.Margin = new Thickness(8, 0, 0, 0);
            btnRow.Children.Add(bAmbient);

            Button bFinish = MakeBarActionButton("结束并退出 (Esc)", false, delegate
            {
                FinishAndClose();
            });
            bFinish.Margin = new Thickness(8, 0, 0, 0);
            btnRow.Children.Add(bFinish);

            _bottomControlBar.Child = btnRow;
            root.Children.Add(_bottomControlBar);

            Content = root;
        }

        private void RebuildCategoryChips()
        {
            if (_categoryChipsPanel == null) return;
            _categoryChipsPanel.Children.Clear();
            string[] cats = FocusManager.PresetCategories;
            for (int i = 0; i < cats.Length; i++)
            {
                string c = cats[i];
                bool active = string.Equals(_activeCategory, c, StringComparison.Ordinal);
                Button chip = MakeCategoryChip(c, active, delegate
                {
                    _activeCategory = c;
                    _cfg.FocusLastCategory = c;
                    _cfg.Save();
                    RebuildCategoryChips();
                    RefreshCountdownAndRing(false);
                });
                chip.Margin = new Thickness(3, 0, 3, 0);
                _categoryChipsPanel.Children.Add(chip);
            }
        }

        private bool IsLightLockTheme()
        {
            return _cfg.FocusBgMode == "Ambient" && _cfg.FocusAmbientTheme == "AuroraWhite";
        }

        private void ApplyBackgroundVisual()
        {
            _bgLayer.Children.Clear();
            _bgImage = null;
            if (_bgVideo != null)
            {
                try { _bgVideo.Stop(); _bgVideo.Source = null; } catch { }
                _bgVideo = null;
            }
            _videoFailed = false;

            bool useMedia = false;
            if (_cfg.FocusBgMode == "Video" && !string.IsNullOrEmpty(_cfg.FocusBgPath) && File.Exists(_cfg.FocusBgPath))
            {
                useMedia = TryAttachVideoBackground(_cfg.FocusBgPath);
            }
            else if (_cfg.FocusBgMode == "Image" && !string.IsNullOrEmpty(_cfg.FocusBgPath) && File.Exists(_cfg.FocusBgPath))
            {
                useMedia = TryAttachImageBackground(_cfg.FocusBgPath);
            }

            if (!useMedia)
            {
                AttachAmbientGradientBackground();
            }

            bool light = IsLightLockTheme();
            byte dimAlpha = (byte)(useMedia ? Math.Min(230, Math.Max(40, (int)(_cfg.FocusBgDimOpacity * 2.55))) : (light ? 12 : 45));
            _dimOverlay.Background = new SolidColorBrush(Color.FromArgb(dimAlpha, 0x04, 0x07, 0x12));

            // Style glass card & text colors cleanly
            if (light)
            {
                _mainCard.Background = new SolidColorBrush(Color.FromArgb(0xC8, 0xFF, 0xFF, 0xFF));
                _mainCard.BorderBrush = new SolidColorBrush(Color.FromArgb(0xD8, 0xCB, 0xD5, 0xE1));
                _topDateText.Foreground = new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x55));
                _topClockText.Foreground = new SolidColorBrush(Color.FromRgb(0x0F, 0x17, 0x2A));
                _categoryMicroText.Foreground = new SolidColorBrush(Color.FromRgb(0x25, 0x63, 0xEB));
                _countdownText.Foreground = new SolidColorBrush(Color.FromRgb(0x0F, 0x17, 0x2A));
                _stateSubText.Foreground = new SolidColorBrush(Color.FromRgb(0x47, 0x55, 0x69));
                _ringTrackPath.Stroke = new SolidColorBrush(Color.FromArgb(0x2A, 0x0F, 0x17, 0x2A));
                _taskInputBox.Foreground = new SolidColorBrush(Color.FromRgb(0x0F, 0x17, 0x2A));
                _taskInputBox.CaretBrush = new SolidColorBrush(Color.FromRgb(0x25, 0x63, 0xEB));
                _bottomControlBar.Background = new SolidColorBrush(Color.FromArgb(0xC2, 0x0F, 0x17, 0x2A));
                _bottomControlBar.BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF));
            }
            else
            {
                _mainCard.Background = new SolidColorBrush(Color.FromArgb(0x9A, 0x0B, 0x10, 0x22));
                _mainCard.BorderBrush = new SolidColorBrush(Color.FromArgb(0x3C, 0xFF, 0xFF, 0xFF));
                _topDateText.Foreground = Brushes.White;
                _topClockText.Foreground = Brushes.White;
                _categoryMicroText.Foreground = new SolidColorBrush(Color.FromRgb(0x7D, 0xD3, 0xFC));
                _countdownText.Foreground = Brushes.White;
                _stateSubText.Foreground = new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1));
                _ringTrackPath.Stroke = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));
                _taskInputBox.Foreground = Brushes.White;
                _taskInputBox.CaretBrush = new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8));
                _bottomControlBar.Background = new SolidColorBrush(Color.FromArgb(0x88, 0x0D, 0x13, 0x26));
                _bottomControlBar.BorderBrush = new SolidColorBrush(Color.FromArgb(0x3A, 0xFF, 0xFF, 0xFF));
            }

            UpdateTaskPillColors(light);
            RebuildCategoryChips();
        }

        private void UpdateTaskPillColors(bool light)
        {
            Border taskWrap = _taskInputBox != null && _taskInputBox.Parent is StackPanel
                ? ((StackPanel)_taskInputBox.Parent).Parent as Border
                : null;
            if (taskWrap != null)
            {
                taskWrap.Background = new SolidColorBrush(light ? Color.FromArgb(0x20, 0x0F, 0x17, 0x2A) : Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
                taskWrap.BorderBrush = new SolidColorBrush(light ? Color.FromArgb(0x35, 0x0F, 0x17, 0x2A) : Color.FromArgb(0x32, 0xFF, 0xFF, 0xFF));
            }
        }

        private bool TryAttachImageBackground(string path)
        {
            try
            {
                BitmapImage bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(path, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();

                _bgImage = new Image
                {
                    Source = bmp,
                    Stretch = Stretch.UniformToFill
                };
                if (_cfg.FocusBgBlurRadius > 0)
                {
                    _bgImage.Effect = new BlurEffect { Radius = _cfg.FocusBgBlurRadius };
                }
                _bgLayer.Children.Add(_bgImage);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private bool TryAttachVideoBackground(string path)
        {
            try
            {
                _bgVideo = new MediaElement
                {
                    LoadedBehavior = MediaState.Manual,
                    UnloadedBehavior = MediaState.Stop,
                    Stretch = Stretch.UniformToFill,
                    IsMuted = _cfg.FocusVideoMute,
                    Source = new Uri(path, UriKind.Absolute)
                };
                if (_cfg.FocusBgBlurRadius > 0)
                {
                    _bgVideo.Effect = new BlurEffect { Radius = _cfg.FocusBgBlurRadius };
                }
                _bgVideo.MediaEnded += delegate
                {
                    try
                    {
                        if (_bgVideo != null && !_videoFailed)
                        {
                            _bgVideo.Position = TimeSpan.Zero;
                            _bgVideo.Play();
                        }
                    }
                    catch { }
                };
                _bgVideo.MediaFailed += delegate
                {
                    _videoFailed = true;
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _bgLayer.Children.Clear();
                        AttachAmbientGradientBackground();
                    }));
                };
                _bgLayer.Children.Add(_bgVideo);
                _bgVideo.Play();
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void AttachAmbientGradientBackground()
        {
            string mode = _cfg.FocusAmbientTheme ?? "MidnightDeep";
            Color c1 = Color.FromRgb(0x04, 0x07, 0x13);
            Color c2 = Color.FromRgb(0x0E, 0x16, 0x33);
            Color orbA = Color.FromArgb(0x55, 0x38, 0xBD, 0xF8);
            Color orbB = Color.FromArgb(0x50, 0x63, 0x66, 0xF1);

            if (mode == "AuroraWhite")
            {
                c1 = Color.FromRgb(0xE8, 0xF0, 0xFA);
                c2 = Color.FromRgb(0xF6, 0xF8, 0xFC);
                orbA = Color.FromArgb(0x55, 0x38, 0xBD, 0xF8);
                orbB = Color.FromArgb(0x45, 0x81, 0x8C, 0xF8);
            }
            else if (mode == "WarmAmber")
            {
                c1 = Color.FromRgb(0x14, 0x09, 0x05);
                c2 = Color.FromRgb(0x28, 0x13, 0x0D);
                orbA = Color.FromArgb(0x55, 0xF5, 0x9E, 0x0B);
                orbB = Color.FromArgb(0x4A, 0xEC, 0x48, 0x99);
            }

            Border baseGrad = new Border
            {
                Background = new LinearGradientBrush(c1, c2, new Point(0, 0), new Point(1, 1))
            };
            _bgLayer.Children.Add(baseGrad);

            // Living breathing glow orbs
            Ellipse e1 = new Ellipse
            {
                Width = 680,
                Height = 680,
                Fill = new RadialGradientBrush(orbA, Colors.Transparent),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(-140, -160, 0, 0),
                IsHitTestVisible = false
            };
            TranslateTransform t1 = new TranslateTransform(0, 0);
            e1.RenderTransform = t1;
            t1.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(90, TimeSpan.FromSeconds(14))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever
            });
            t1.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(60, TimeSpan.FromSeconds(11))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever
            });
            _bgLayer.Children.Add(e1);

            Ellipse e2 = new Ellipse
            {
                Width = 640,
                Height = 640,
                Fill = new RadialGradientBrush(orbB, Colors.Transparent),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, -140, -160),
                IsHitTestVisible = false
            };
            TranslateTransform t2 = new TranslateTransform(0, 0);
            e2.RenderTransform = t2;
            t2.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-80, TimeSpan.FromSeconds(16))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever
            });
            _bgLayer.Children.Add(e2);
        }

        private void PickBackgroundMedia(bool video)
        {
            _pickingMedia = true;
            try
            {
                OpenFileDialog dlg = new OpenFileDialog();
                dlg.Title = video ? "选择专注锁屏循环视频" : "选择专注锁屏壁纸图片";
                dlg.Filter = video
                    ? "视频文件|*.mp4;*.wmv;*.mov;*.avi;*.mkv|所有文件|*.*"
                    : "图片文件|*.jpg;*.jpeg;*.png;*.bmp;*.webp|所有文件|*.*";
                if (dlg.ShowDialog(this) == true && !string.IsNullOrEmpty(dlg.FileName))
                {
                    _cfg.FocusBgMode = video ? "Video" : "Image";
                    _cfg.FocusBgPath = dlg.FileName;
                    _cfg.Save();
                    if (_onConfigChanged != null) _onConfigChanged();
                    ApplyBackgroundVisual();
                }
            }
            finally
            {
                _pickingMedia = false;
                _lastMouseMoveUtc = DateTime.UtcNow;
            }
        }

        private void SetFocusDurationMinutes(int minutes)
        {
            _totalPlannedSeconds = Math.Max(1, Math.Min(180, minutes)) * 60;
            _remainingExactSeconds = _totalPlannedSeconds;
            _elapsedExactSeconds = 0;
            _lastDisplayedSec = _totalPlannedSeconds;
            _lastFrameUtc = DateTime.UtcNow;
            _isCompleted = false;
            _isRunning = true;
            _cfg.FocusDefaultMinutes = minutes;
            _cfg.Save();
            if (_onConfigChanged != null) _onConfigChanged();
            if (_btnTogglePause != null) _btnTogglePause.Content = "暂停专注";
            RefreshCountdownAndRing(true);
        }

        private void OnFrameTick(object sender, EventArgs e)
        {
            DateTime now = DateTime.UtcNow;
            double dt = Math.Max(0.0, Math.Min(0.25, (now - _lastFrameUtc).TotalSeconds));
            _lastFrameUtc = now;

            UpdateTopClock();

            if (_isRunning && !_isCompleted)
            {
                _remainingExactSeconds = Math.Max(0.0, _remainingExactSeconds - dt);
                _elapsedExactSeconds += dt;
                if (_remainingExactSeconds <= 0.001)
                {
                    _remainingExactSeconds = 0;
                    _isRunning = false;
                    _isCompleted = true;
                    OnFocusCompleted();
                }
            }

            int dispSec = (int)Math.Ceiling(_remainingExactSeconds);
            bool secChanged = (dispSec != _lastDisplayedSec);
            if (secChanged)
            {
                _lastDisplayedSec = dispSec;
            }
            RefreshCountdownAndRing(secChanged);
        }

        private void OnFocusCompleted()
        {
            try { SystemSounds.Asterisk.Play(); } catch { }
            if (_btnTogglePause != null) _btnTogglePause.Content = "完成并退出";
            _mainCard.BorderBrush = new SolidColorBrush(Color.FromRgb(0x6E, 0xE7, 0xB7));
            ShowSecondaryControls(true);
            SaveCurrentSessionIfNeeded(true);
        }

        private void CloseSmoothly()
        {
            if (_isClosing) return;
            _isClosing = true;
            DoubleAnimation fadeOut = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(220));
            fadeOut.EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut };
            fadeOut.Completed += delegate
            {
                try { Close(); } catch { }
            };
            BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }

        private void FinishAndClose()
        {
            SaveCurrentSessionIfNeeded(_isCompleted);
            CloseSmoothly();
        }

        private void SaveCurrentSessionIfNeeded(bool completed)
        {
            if (_sessionSaved) return;
            int elapsedRounded = (int)Math.Round(_elapsedExactSeconds);
            if (!completed && elapsedRounded < 60) return;

            _sessionSaved = true;
            FocusRecord rec = new FocusRecord();
            rec.Id = Guid.NewGuid().ToString("N");
            rec.TaskName = (_taskInputBox != null && !string.IsNullOrEmpty(_taskInputBox.Text))
                ? _taskInputBox.Text.Trim()
                : (_cfg.FocusLastTask ?? "深度专注");
            rec.Category = _activeCategory ?? "深度工作";
            rec.StartTimeIso = _sessionStartLocal.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            rec.DurationSeconds = Math.Max(60, elapsedRounded);
            rec.DurationMinutes = Math.Max(1, (int)Math.Round(rec.DurationSeconds / 60.0));
            rec.Completed = completed;
            rec.Note = completed ? "锁屏专注完整达成" : "锁屏提前结束记录";

            _cfg.FocusLastTask = rec.TaskName;
            _cfg.FocusLastCategory = rec.Category;
            _cfg.Save();

            FocusManager.AddRecord(rec);
            if (_onSessionRecorded != null)
            {
                _onSessionRecorded(rec);
            }
        }

        private void UpdateTopClock()
        {
            DateTime now = DateTime.Now;
            string[] cnDays = new string[] { "星期日", "星期一", "星期二", "星期三", "星期四", "星期五", "星期六" };
            if (_topDateText != null)
            {
                _topDateText.Text = string.Format("{0:yyyy年M月d日} · {1}", now, cnDays[(int)now.DayOfWeek]);
            }
            if (_topClockText != null)
            {
                _topClockText.Text = now.ToString("HH:mm");
            }
        }

        private void RefreshCountdownAndRing(bool updateDigitsWithBreath)
        {
            if (updateDigitsWithBreath)
            {
                int totalSec = Math.Max(0, (int)Math.Ceiling(_remainingExactSeconds));
                int mins = totalSec / 60;
                int secs = totalSec % 60;
                _countdownText.Text = string.Format("{0:00}:{1:00}", mins, secs);

                SineEase ease = new SineEase { EasingMode = EasingMode.EaseOut };
                _countdownText.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.76, 1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
                if (_countdownScale != null)
                {
                    _countdownScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.986, 1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
                    _countdownScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.986, 1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
                }
            }

            _categoryMicroText.Text = "DEEP FOCUS  ·  " + (_activeCategory ?? "深度工作");

            if (_isCompleted)
            {
                _stateSubText.Text = "本次专注圆满完成 · 已自动记入专注记录 ✓";
            }
            else if (_isRunning)
            {
                _stateSubText.Text = "轻柔专注中 · 按 Esc 可随时保存并退出";
            }
            else
            {
                _stateSubText.Text = "已暂停 · 点击下方继续计时";
            }

            double progress = _totalPlannedSeconds > 0
                ? Math.Max(0.0, Math.Min(1.0, _remainingExactSeconds / _totalPlannedSeconds))
                : 0.0;
            UpdateRingArcGeometry(progress);
        }

        private void UpdateRingArcGeometry(double ratio)
        {
            if (_ringArcPath == null) return;
            if (ratio <= 0.002)
            {
                _ringArcPath.Data = null;
                if (_ringTipDot != null) _ringTipDot.Opacity = 0;
                return;
            }
            double angleDeg = Math.Max(0.5, Math.Min(359.8, ratio * 360.0));
            double cx = 124.0;
            double cy = 124.0;
            double r = 112.0;

            double startRad = -Math.PI / 2.0;
            double endRad = startRad + angleDeg * Math.PI / 180.0;

            Point pStart = new Point(cx + r * Math.Cos(startRad), cy + r * Math.Sin(startRad));
            Point pEnd = new Point(cx + r * Math.Cos(endRad), cy + r * Math.Sin(endRad));

            PathFigure pf = new PathFigure();
            pf.StartPoint = pStart;
            ArcSegment arc = new ArcSegment();
            arc.Point = pEnd;
            arc.Size = new Size(r, r);
            arc.IsLargeArc = angleDeg > 180.0;
            arc.SweepDirection = SweepDirection.Clockwise;
            pf.Segments.Add(arc);

            PathGeometry pg = new PathGeometry();
            pg.Figures.Add(pf);
            _ringArcPath.Data = pg;

            if (_ringTipDot != null)
            {
                _ringTipDot.Opacity = 0.95;
                Canvas.SetLeft(_ringTipDot, pEnd.X - 5.0);
                Canvas.SetTop(_ringTipDot, pEnd.Y - 5.0);
            }
        }

        private void OnUserMouseMoved(object sender, MouseEventArgs e)
        {
            Point pt = e.GetPosition(this);
            if (Math.Abs(pt.X - _lastMousePos.X) + Math.Abs(pt.Y - _lastMousePos.Y) < 3.0) return;
            _lastMousePos = pt;
            _lastMouseMoveUtc = DateTime.UtcNow;
            if (_controlsDimmed)
            {
                ShowSecondaryControls(true);
            }
        }

        private void OnIdleCheckTick(object sender, EventArgs e)
        {
            if (_pickingMedia || !_isRunning || _isCompleted)
            {
                if (_controlsDimmed) ShowSecondaryControls(true);
                return;
            }
            if ((DateTime.UtcNow - _lastMouseMoveUtc).TotalSeconds >= 3.2 && !_controlsDimmed)
            {
                ShowSecondaryControls(false);
            }
        }

        private void ShowSecondaryControls(bool visible)
        {
            _controlsDimmed = !visible;
            double targetBar = visible ? 1.0 : 0.0;
            double targetHeader = visible ? 1.0 : 0.25;
            DoubleAnimation daBar = new DoubleAnimation(targetBar, TimeSpan.FromMilliseconds(260));
            DoubleAnimation daHdr = new DoubleAnimation(targetHeader, TimeSpan.FromMilliseconds(260));
            if (_bottomControlBar != null)
            {
                _bottomControlBar.BeginAnimation(UIElement.OpacityProperty, daBar);
                _bottomControlBar.IsHitTestVisible = visible;
            }
            if (_topHeaderPanel != null)
            {
                _topHeaderPanel.BeginAnimation(UIElement.OpacityProperty, daHdr);
            }
        }

        private void OnLockKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                FinishAndClose();
            }
        }

        private Button MakeCategoryChip(string text, bool active, Action onClick)
        {
            bool light = IsLightLockTheme();
            Button btn = new Button
            {
                Content = text,
                FontSize = 11,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                Cursor = Cursors.Hand,
                Foreground = active
                    ? Brushes.White
                    : new SolidColorBrush(light ? Color.FromRgb(0x33, 0x41, 0x55) : Color.FromRgb(0xCB, 0xD5, 0xE1))
            };
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            bd.SetValue(Border.PaddingProperty, new Thickness(9, 4, 9, 4));
            bd.SetValue(Border.BackgroundProperty, active
                ? (Brush)new SolidColorBrush(Color.FromRgb(0x25, 0x63, 0xEB))
                : new SolidColorBrush(light ? Color.FromArgb(0x16, 0x0F, 0x17, 0x2A) : Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF)));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            btn.Template = tpl;
            btn.Click += delegate { if (onClick != null) onClick(); };
            return btn;
        }

        private Button MakeGlassChipButton(string text, Action onClick)
        {
            bool light = IsLightLockTheme();
            Button btn = new Button
            {
                Content = text,
                FontSize = 11,
                Cursor = Cursors.Hand,
                Foreground = new SolidColorBrush(light ? Color.FromRgb(0x47, 0x55, 0x69) : Color.FromRgb(0x94, 0xA3, 0xB8))
            };
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            bd.SetValue(Border.BorderBrushProperty, new SolidColorBrush(light ? Color.FromArgb(0x2A, 0x0F, 0x17, 0x2A) : Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)));
            bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            bd.SetValue(Border.PaddingProperty, new Thickness(9, 3, 9, 3));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            Trigger hov = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hov.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(light ? Color.FromArgb(0x18, 0x0F, 0x17, 0x2A) : Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)), "bd"));
            tpl.Triggers.Add(hov);
            btn.Template = tpl;
            btn.Click += delegate { if (onClick != null) onClick(); };
            return btn;
        }

        private Button MakeBarActionButton(string text, bool primary, Action onClick)
        {
            Button btn = new Button
            {
                Content = text,
                FontSize = 12,
                FontWeight = primary ? FontWeights.SemiBold : FontWeights.Medium,
                Cursor = Cursors.Hand,
                Foreground = Brushes.White
            };
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(11));
            bd.SetValue(Border.PaddingProperty, new Thickness(12, 6, 12, 6));
            bd.SetValue(Border.BackgroundProperty, primary
                ? (Brush)new LinearGradientBrush(Color.FromRgb(0x25, 0x63, 0xEB), Color.FromRgb(0x0E, 0xA5, 0xE9), new Point(0, 0), new Point(1, 1))
                : new SolidColorBrush(Color.FromArgb(0x2A, 0xFF, 0xFF, 0xFF)));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            Trigger hov = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hov.Setters.Add(new Setter(Border.OpacityProperty, 0.86, "bd"));
            tpl.Triggers.Add(hov);
            btn.Template = tpl;
            btn.Click += delegate { if (onClick != null) onClick(); };
            return btn;
        }

        private void CleanupMediaAndTimers()
        {
            try { if (_frameTimer != null) _frameTimer.Stop(); } catch { }
            try { if (_idleTimer != null) _idleTimer.Stop(); } catch { }
            try
            {
                if (_bgVideo != null)
                {
                    _bgVideo.Stop();
                    _bgVideo.Close();
                    _bgVideo.Source = null;
                }
            }
            catch { }
            try
            {
                if (_bgImage != null)
                {
                    _bgImage.Source = null;
                }
            }
            catch { }
            if (_cfg.AutoTrimOnHide)
            {
                try { TaskbarEngine.TrimSelf(); } catch { }
            }
        }
    }
}
