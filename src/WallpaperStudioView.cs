using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace AuraBarStudio
{
    public class WallpaperStudioView
    {
        private readonly AppConfig _cfg;
        private ThemePalette _pal;
        private readonly Action<string> _toast;
        private readonly Action _requestReRender;
        private readonly Action _onFeatureUsed;
        private readonly Action _openProModal;

        private int _resPresetIndex = 0; // 0=4K Cover (3840x2160), 1=4K KeepAspect, 2=2K QHD (2560x1440)
        private string _galleryFilter = "All"; // All | 4K | Fav
        private bool _isProcessing = false;

        private ProgressBar _progBar;
        private TextBlock _progText;

        public WallpaperStudioView(AppConfig cfg, ThemePalette pal, Action<string> toast, Action requestReRender, Action onFeatureUsed, Action openProModal)
        {
            _cfg = cfg;
            _pal = pal;
            _toast = toast;
            _requestReRender = requestReRender;
            _onFeatureUsed = onFeatureUsed;
            _openProModal = openProModal;
        }

        public void UpdatePalette(ThemePalette pal)
        {
            _pal = pal;
        }

        public UIElement BuildView()
        {
            StackPanel col = new StackPanel();

            // Card 1: 4K Upscaler & Import Workbench
            StackPanel wb = new StackPanel();

            // Quota Status Strip (20 Free 4K Credits -> ¥3 Lifetime Pro)
            UsageVaultState vst = MonetizationEngine.LoadState();
            int freeLeft = MonetizationEngine.GetRemainingFree4K(vst);
            Border quotaBar = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = ThemeManager.Brush(_pal.BgSurface2),
                BorderBrush = ThemeManager.Brush(vst.IsPro4KUnlocked ? _pal.Success : _pal.BorderStrong),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 0, 0, 10)
            };
            Grid qGrid = new Grid();
            qGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            qGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock qTxt = new TextBlock
            {
                Text = vst.IsPro4KUnlocked
                    ? "尊享无限次 Pro 4K（已永久激活，无限制畅享高清重绘）"
                    : string.Format("免费 4K 超分额度：剩余 {0} / {1} 次（支持 ¥3 买断永久无限次）", freeLeft, MonetizationEngine.Free4KLimit),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Brush(vst.IsPro4KUnlocked ? _pal.Success : (freeLeft > 0 ? _pal.TextPrimary : _pal.Danger)),
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetColumn(qTxt, 0);
            qGrid.Children.Add(qTxt);

            if (!vst.IsPro4KUnlocked)
            {
                Button bUnlockPro = MakeBtn("¥3 解锁 4K 无限次", true);
                bUnlockPro.FontSize = 11.5;
                bUnlockPro.Margin = new Thickness(8, 0, 0, 0);
                bUnlockPro.Click += delegate { if (_openProModal != null) _openProModal(); };
                Grid.SetColumn(bUnlockPro, 1);
                qGrid.Children.Add(bUnlockPro);
            }
            quotaBar.Child = qGrid;
            wb.Children.Add(quotaBar);

            // Drop Zone
            Border dropBox = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1.5),
                BorderBrush = ThemeManager.Brush(_pal.Brand2),
                Background = ThemeManager.Brush(_pal.BgSurface2),
                Padding = new Thickness(16, 14, 16, 14),
                Margin = new Thickness(0, 0, 0, 12),
                AllowDrop = true
            };
            dropBox.DragOver += delegate(object s, DragEventArgs e)
            {
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            dropBox.Drop += delegate(object s, DragEventArgs e)
            {
                if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0)
                {
                    StartImportPipeline(files[0], true);
                }
            };

            Grid dropGrid = new Grid();
            dropGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            dropGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border icoWrap = new Border
            {
                Width = 42,
                Height = 42,
                CornerRadius = new CornerRadius(11),
                Background = new LinearGradientBrush(_pal.Brand, _pal.Brand3, new Point(0, 0), new Point(1, 1)),
                Margin = new Thickness(0, 0, 14, 0)
            };
            icoWrap.Child = VectorIcons.BuildNavIcon("wand", 20, Brushes.White);
            ((FrameworkElement)icoWrap.Child).HorizontalAlignment = HorizontalAlignment.Center;
            ((FrameworkElement)icoWrap.Child).VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(icoWrap, 0);
            dropGrid.Children.Add(icoWrap);

            StackPanel dropTxt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            dropTxt.Children.Add(new TextBlock
            {
                Text = "免费本地 4K 超分重绘引擎 · 拖入任意图片或点击下方导入",
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Brush(_pal.TextPrimary)
            });
            dropTxt.Children.Add(new TextBlock
            {
                Text = "多阶 2x 双三次超分 + 边缘锐化与自然色彩增强，无需联网或付费，处理后自动锁存本地 4K 保险库",
                FontSize = 11.5,
                Foreground = ThemeManager.Brush(_pal.TextSecondary),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0)
            });
            Grid.SetColumn(dropTxt, 1);
            dropGrid.Children.Add(dropTxt);
            dropBox.Child = dropGrid;
            wb.Children.Add(dropBox);

            // Enhancement Preset Row
            wb.Children.Add(new TextBlock { Text = "4K 画质增强算法预设", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = ThemeManager.Brush(_pal.TextSecondary), Margin = new Thickness(0, 0, 0, 6) });
            WrapPanel presetRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            string[] pKeys = new string[] { "Natural4K", "CrispLandscape", "AnimeClean" };
            string[] pLabels = new string[] { "自然高清 4K（均衡推荐）", "锐利风光 4K（超清细节）", "动漫插画 4K（纯净护线条）" };
            for (int i = 0; i < pKeys.Length; i++)
            {
                string pk = pKeys[i];
                Button pb = MakeBtn(pLabels[i], (_cfg.WallpaperDefaultPreset ?? "Natural4K") == pk);
                pb.Margin = new Thickness(0, 0, 8, 4);
                pb.Click += delegate
                {
                    _cfg.WallpaperDefaultPreset = pk;
                    _cfg.Save();
                    if (_requestReRender != null) _requestReRender();
                };
                presetRow.Children.Add(pb);
            }
            wb.Children.Add(presetRow);

            // Output Resolution Mode
            wb.Children.Add(new TextBlock { Text = "输出分辨率与比例策略", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = ThemeManager.Brush(_pal.TextSecondary), Margin = new Thickness(0, 0, 0, 6) });
            WrapPanel resRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            string[] rLabels = new string[] { "4K 全屏铺满 (3840×2160)", "4K 保持原图比例 (长边 3840)", "2K 轻量化 (2560×1440)" };
            for (int i = 0; i < rLabels.Length; i++)
            {
                int ri = i;
                Button rb = MakeBtn(rLabels[i], _resPresetIndex == ri);
                rb.Margin = new Thickness(0, 0, 8, 4);
                rb.Click += delegate
                {
                    _resPresetIndex = ri;
                    if (_requestReRender != null) _requestReRender();
                };
                resRow.Children.Add(rb);
            }
            wb.Children.Add(resRow);

            // Fit Mode Row
            wb.Children.Add(new TextBlock { Text = "桌面契合模式", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = ThemeManager.Brush(_pal.TextSecondary), Margin = new Thickness(0, 0, 0, 6) });
            WrapPanel fitRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            string[] fKeys = new string[] { "Fill", "Fit", "Stretch", "Center", "Span" };
            string[] fLabels = new string[] { "填充 (推荐)", "适应", "拉伸", "居中", "跨区" };
            for (int i = 0; i < fKeys.Length; i++)
            {
                string fk = fKeys[i];
                Button fb = MakeBtn(fLabels[i], (_cfg.ActiveWallpaperFit ?? "Fill") == fk);
                fb.Margin = new Thickness(0, 0, 8, 4);
                fb.Click += delegate
                {
                    _cfg.ActiveWallpaperFit = fk;
                    _cfg.Save();
                    string activeVault = WallpaperEngine.GetActiveVaultWallpaperPath();
                    if (File.Exists(activeVault))
                    {
                        WallpaperEngine.ApplyWallpaper(activeVault, fk, _cfg, _cfg.ActiveWallpaperId);
                        if (_toast != null) _toast("已切换壁纸契合方式：" + fk);
                    }
                    if (_requestReRender != null) _requestReRender();
                };
                fitRow.Children.Add(fb);
            }
            wb.Children.Add(fitRow);

            // Auto-apply toggle + Action buttons
            wb.Children.Add(MakeToggleRow("4K 高清转换完成后自动一键设为桌面壁纸", _cfg.WallpaperAutoApplyAfter4K, delegate(bool v)
            {
                _cfg.WallpaperAutoApplyAfter4K = v;
                _cfg.Save();
            }));

            WrapPanel actRow = new WrapPanel { Margin = new Thickness(0, 8, 0, 6) };
            Button bUpload4K = MakeBtn("选择图片并免费升级 4K 高清", true);
            bUpload4K.Margin = new Thickness(0, 0, 8, 6);
            bUpload4K.IsEnabled = !_isProcessing;
            bUpload4K.Click += delegate { BrowseAndImport(true); };
            actRow.Children.Add(bUpload4K);

            Button bGrabCurrent = MakeBtn("导入当前桌面壁纸并升级 4K", false);
            bGrabCurrent.Margin = new Thickness(0, 0, 8, 6);
            bGrabCurrent.IsEnabled = !_isProcessing;
            bGrabCurrent.Click += delegate
            {
                string cur = WallpaperEngine.GetCurrentSystemWallpaperPath();
                if (string.IsNullOrEmpty(cur) || !File.Exists(cur))
                {
                    if (_toast != null) _toast("未能读取到当前系统桌面壁纸路径，请手动选择图片。");
                    return;
                }
                StartImportPipeline(cur, true);
            };
            actRow.Children.Add(bGrabCurrent);

            Button bOrig = MakeBtn("仅入库原图（不超分）", false);
            bOrig.Margin = new Thickness(0, 0, 8, 6);
            bOrig.IsEnabled = !_isProcessing;
            bOrig.Click += delegate { BrowseAndImport(false); };
            actRow.Children.Add(bOrig);
            wb.Children.Add(actRow);

            _progBar = new ProgressBar
            {
                Height = 7,
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Foreground = ThemeManager.Brush(_pal.Accent),
                Background = ThemeManager.Brush(_pal.BgSurface2),
                BorderThickness = new Thickness(0),
                Margin = new Thickness(0, 4, 0, 4),
                Visibility = _isProcessing ? Visibility.Visible : Visibility.Collapsed
            };
            wb.Children.Add(_progBar);

            _progText = new TextBlock
            {
                Text = _isProcessing ? "正在后台进行 4K 图像超分..." : "支持 JPG / PNG / BMP / WEBP / TIFF；原文件不会被修改或占用。",
                FontSize = 11.5,
                Foreground = ThemeManager.Brush(_pal.TextMuted)
            };
            wb.Children.Add(_progText);

            col.Children.Add(MakeCard("1. 免费本地 4K 高清壁纸重绘工作台", wb));

            // Card 2: Boot Guard & Vault Protection
            StackPanel guardCol = new StackPanel();
            string activeVaultFile = WallpaperEngine.GetActiveVaultWallpaperPath();
            string sysCur = WallpaperEngine.GetCurrentSystemWallpaperPath();
            bool vaultOk = File.Exists(activeVaultFile);
            bool runGuardOk = WallpaperEngine.IsBootGuardRegistryEnabled();

            Border statusBox = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = ThemeManager.Brush(_pal.BgSurface2),
                BorderBrush = ThemeManager.Brush(_pal.Border),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 10)
            };
            StackPanel stStack = new StackPanel();
            stStack.Children.Add(new TextBlock
            {
                Text = string.Format("保险库守护文件：{0}  |  开机静默校验项：{1}",
                    vaultOk ? "已锁存就绪" : "尚未锁定壁纸（点击任意壁纸设为主壁纸即可）",
                    runGuardOk ? "已写入开机 Run 守护" : "未写入开机 Run"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Brush(vaultOk && runGuardOk ? _pal.Success : _pal.TextPrimary),
                TextWrapping = TextWrapping.Wrap
            });
            stStack.Children.Add(new TextBlock
            {
                Text = "当前系统壁纸：" + (string.IsNullOrEmpty(sysCur) ? "（未检测到）" : sysCur),
                FontSize = 11,
                Foreground = ThemeManager.Brush(_pal.TextMuted),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 4, 0, 0)
            });
            statusBox.Child = stStack;
            guardCol.Children.Add(statusBox);

            guardCol.Children.Add(MakeToggleRow("每次开机自动校验并守护桌面壁纸（独立 --restore-wallpaper 防丢失/防崩溃进程）", _cfg.WallpaperBootGuard, delegate(bool v)
            {
                _cfg.WallpaperBootGuard = v;
                _cfg.Save();
                WallpaperEngine.SetBootGuardRegistryEnabled(v);
                if (_toast != null) _toast(v ? "已启用开机壁纸防丢失与防崩溃守护！" : "已关闭开机壁纸守护");
                if (_requestReRender != null) _requestReRender();
            }));

            WrapPanel guardBtns = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            Button bHealNow = MakeBtn("立即校验并固化当前壁纸", false);
            bHealNow.Margin = new Thickness(0, 0, 8, 4);
            bHealNow.Click += delegate
            {
                bool ok = WallpaperEngine.VerifyAndRestoreWallpaper(_cfg, true);
                if (_toast != null) _toast(ok ? "壁纸校验与保险库刷新成功，重启也不会丢失！" : "壁纸库暂无可守护图像，请先在下方导入或生成一张 4K 壁纸。");
                if (_requestReRender != null) _requestReRender();
            };
            guardBtns.Children.Add(bHealNow);

            Button bOpenVault = MakeBtn("打开本地壁纸保险库文件夹", false);
            bOpenVault.Margin = new Thickness(0, 0, 8, 4);
            bOpenVault.Click += delegate
            {
                try { Process.Start("explorer.exe", WallpaperEngine.GetVaultDirectory()); } catch { }
            };
            guardBtns.Children.Add(bOpenVault);
            guardCol.Children.Add(guardBtns);

            col.Children.Add(MakeCard("2. 开机壁纸防丢失 · 防崩溃本地保险库", guardCol));

            // Card 3: Gallery
            WallpaperLibraryStore store = WallpaperLibraryStore.Load();
            StackPanel libCol = new StackPanel();

            WrapPanel filterRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            string[] flKeys = new string[] { "All", "4K", "Fav" };
            string[] flLabels = new string[] { "全部壁纸 (" + store.Items.Count + ")", "仅看 4K 高清", "已收藏" };
            for (int i = 0; i < flKeys.Length; i++)
            {
                string fk = flKeys[i];
                Button fb = MakeBtn(flLabels[i], _galleryFilter == fk);
                fb.Margin = new Thickness(0, 0, 8, 4);
                fb.Click += delegate
                {
                    _galleryFilter = fk;
                    if (_requestReRender != null) _requestReRender();
                };
                filterRow.Children.Add(fb);
            }
            libCol.Children.Add(filterRow);

            List<WallpaperEntry> filtered = new List<WallpaperEntry>();
            for (int i = 0; i < store.Items.Count; i++)
            {
                WallpaperEntry item = store.Items[i];
                if (_galleryFilter == "4K" && !item.Is4K) continue;
                if (_galleryFilter == "Fav" && !item.Favorite) continue;
                filtered.Add(item);
            }

            if (filtered.Count == 0)
            {
                Border empty = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Background = ThemeManager.Brush(_pal.BgSurface2),
                    Padding = new Thickness(20, 22, 20, 22)
                };
                empty.Child = new TextBlock
                {
                    Text = "壁纸库中暂时没有匹配的图片。上方拖入任意照片或截图，即可免费转为 4K 高清并永久存库！",
                    FontSize = 12.5,
                    Foreground = ThemeManager.Brush(_pal.TextMuted),
                    TextWrapping = TextWrapping.Wrap,
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                libCol.Children.Add(empty);
            }
            else
            {
                WrapPanel gallery = new WrapPanel();
                for (int i = 0; i < filtered.Count; i++)
                {
                    gallery.Children.Add(BuildWallpaperCard(filtered[i], store));
                }
                libCol.Children.Add(gallery);
            }

            col.Children.Add(MakeCard("3. 我的专属 4K 壁纸库", libCol));
            return col;
        }

        private Border BuildWallpaperCard(WallpaperEntry entry, WallpaperLibraryStore store)
        {
            bool isActive = (_cfg.ActiveWallpaperId == entry.Id);
            Border card = new Border
            {
                Width = 252,
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(isActive ? 1.8 : 1),
                BorderBrush = ThemeManager.Brush(isActive ? _pal.Accent : _pal.BorderStrong),
                Background = ThemeManager.Brush(_pal.BgSurface2),
                Margin = new Thickness(0, 0, 12, 12),
                ClipToBounds = true
            };

            StackPanel stack = new StackPanel();

            // Preview area
            Grid thumbBox = new Grid { Height = 138, Background = ThemeManager.Brush(_pal.BgCanvas), ClipToBounds = true };
            string imgSrcPath = (!string.IsNullOrEmpty(entry.ThumbPath) && File.Exists(entry.ThumbPath)) ? entry.ThumbPath : entry.VaultPath;
            try
            {
                BitmapImage bi = new BitmapImage();
                bi.BeginInit();
                bi.UriSource = new Uri(imgSrcPath);
                bi.DecodePixelWidth = 320;
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.EndInit();
                bi.Freeze();
                Image img = new Image { Source = bi, Stretch = Stretch.UniformToFill };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                thumbBox.Children.Add(img);
            }
            catch { }

            // Badges overlay
            StackPanel badges = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(8, 8, 8, 0)
            };
            badges.Children.Add(MakeBadge(entry.Is4K ? "4K UHD" : "原图", entry.Is4K ? _pal.Brand : _pal.TextMuted));
            if (isActive)
            {
                Border actB = MakeBadge("当前桌面", _pal.Success);
                actB.Margin = new Thickness(6, 0, 0, 0);
                badges.Children.Add(actB);
            }
            thumbBox.Children.Add(badges);
            stack.Children.Add(thumbBox);

            // Metadata & Actions
            StackPanel meta = new StackPanel { Margin = new Thickness(10, 9, 10, 10) };
            meta.Children.Add(new TextBlock
            {
                Text = string.IsNullOrEmpty(entry.Title) ? "未命名壁纸" : entry.Title,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            meta.Children.Add(new TextBlock
            {
                Text = string.Format("{0}×{1} → {2}×{3}  ·  {4} KB", entry.OrigWidth, entry.OrigHeight, entry.FinalWidth, entry.FinalHeight, entry.FileSizeKb),
                FontSize = 10.5,
                Foreground = ThemeManager.Brush(_pal.TextMuted),
                Margin = new Thickness(0, 2, 0, 8)
            });

            WrapPanel ops = new WrapPanel();
            Button bUse = MakeBtn(isActive ? "再次刷新应用" : "一键设为壁纸", !isActive);
            bUse.FontSize = 11.5;
            bUse.Margin = new Thickness(0, 0, 6, 4);
            bUse.Click += delegate
            {
                bool ok = WallpaperEngine.ApplyWallpaper(entry.VaultPath, _cfg.ActiveWallpaperFit, _cfg, entry.Id);
                if (_cfg.WallpaperBootGuard) WallpaperEngine.SetBootGuardRegistryEnabled(true);
                if (_toast != null) _toast(ok ? ("已一键应用壁纸「" + entry.Title + "」并写入防丢失守护！") : "应用壁纸失败，请检查文件权限。");
                if (ok && _onFeatureUsed != null) _onFeatureUsed();
                if (_requestReRender != null) _requestReRender();
            };
            ops.Children.Add(bUse);

            if (!entry.Is4K)
            {
                Button bUp4K = MakeBtn("升至 4K", false);
                bUp4K.FontSize = 11.5;
                bUp4K.Margin = new Thickness(0, 0, 6, 4);
                bUp4K.IsEnabled = !_isProcessing;
                bUp4K.Click += delegate { StartImportPipeline(entry.VaultPath, true); };
                ops.Children.Add(bUp4K);
            }

            Button bFav = MakeBtn(entry.Favorite ? "已收藏 ★" : "收藏", false);
            bFav.FontSize = 11.5;
            bFav.Margin = new Thickness(0, 0, 6, 4);
            bFav.Click += delegate
            {
                entry.Favorite = !entry.Favorite;
                store.Save();
                if (_requestReRender != null) _requestReRender();
            };
            ops.Children.Add(bFav);

            Button bDel = MakeBtn("删除", false);
            bDel.FontSize = 11.5;
            bDel.Margin = new Thickness(0, 0, 0, 4);
            bDel.Click += delegate
            {
                store.Items.Remove(entry);
                store.Save();
                try { if (!string.IsNullOrEmpty(entry.VaultPath) && File.Exists(entry.VaultPath)) File.Delete(entry.VaultPath); } catch { }
                try { if (!string.IsNullOrEmpty(entry.ThumbPath) && File.Exists(entry.ThumbPath)) File.Delete(entry.ThumbPath); } catch { }
                if (_cfg.ActiveWallpaperId == entry.Id)
                {
                    _cfg.ActiveWallpaperId = "";
                    _cfg.Save();
                }
                if (_toast != null) _toast("已从壁纸库删除「" + entry.Title + "」");
                if (_requestReRender != null) _requestReRender();
            };
            ops.Children.Add(bDel);

            meta.Children.Add(ops);
            stack.Children.Add(meta);
            card.Child = stack;
            return card;
        }

        private void BrowseAndImport(bool upscaleTo4K)
        {
            OpenFileDialog dlg = new OpenFileDialog
            {
                Title = upscaleTo4K ? "选择要免费升级 4K 高清的壁纸图片" : "选择要导入壁纸库的原图",
                Filter = "图片文件 (*.jpg;*.jpeg;*.png;*.bmp;*.webp;*.tif;*.tiff)|*.jpg;*.jpeg;*.png;*.bmp;*.webp;*.tif;*.tiff|所有文件 (*.*)|*.*"
            };
            if (dlg.ShowDialog() == true)
            {
                StartImportPipeline(dlg.FileName, upscaleTo4K);
            }
        }

        private void StartImportPipeline(string sourcePath, bool upscaleTo4K)
        {
            if (_isProcessing) return;
            if (upscaleTo4K && !MonetizationEngine.CanUse4KUpscale())
            {
                if (_toast != null) _toast("免费 20 次 4K 超分额度已用完，¥3 买断即可永久无限次使用！");
                if (_openProModal != null) _openProModal();
                return;
            }
            _isProcessing = true;

            int tw = 3840;
            int th = 2160;
            bool coverCrop = true;
            if (_resPresetIndex == 1) { tw = 3840; th = 2160; coverCrop = false; }
            else if (_resPresetIndex == 2) { tw = 2560; th = 1440; coverCrop = true; }

            string preset = _cfg.WallpaperDefaultPreset ?? "Natural4K";
            string fit = _cfg.ActiveWallpaperFit ?? "Fill";
            bool autoApply = _cfg.WallpaperAutoApplyAfter4K;
            Dispatcher uiDisp = Dispatcher.CurrentDispatcher;

            if (_progBar != null) { _progBar.Visibility = Visibility.Visible; _progBar.Value = 8; }
            if (_progText != null) _progText.Text = "正在准备 4K 超分管线...";

            Thread t = new Thread(new ThreadStart(delegate
            {
                try
                {
                    WallpaperEntry entry = WallpaperEngine.ImportAndProcess(sourcePath, upscaleTo4K, tw, th, coverCrop, preset, fit, delegate(int pct, string msg)
                    {
                        uiDisp.BeginInvoke(new Action(delegate
                        {
                            if (_progBar != null) _progBar.Value = pct;
                            if (_progText != null) _progText.Text = msg;
                        }));
                    });

                    if (upscaleTo4K && entry != null)
                    {
                        MonetizationEngine.ConsumeOneFree4KCredit();
                        try { GC.Collect(1, GCCollectionMode.Optimized); } catch { }
                    }

                    bool applied = false;
                    if (autoApply && entry != null)
                    {
                        applied = WallpaperEngine.ApplyWallpaper(entry.VaultPath, fit, _cfg, entry.Id);
                        if (_cfg.WallpaperBootGuard) WallpaperEngine.SetBootGuardRegistryEnabled(true);
                    }

                    uiDisp.BeginInvoke(new Action(delegate
                    {
                        _isProcessing = false;
                        if (_toast != null)
                        {
                            string info = string.Format("已完成！输出 {0}×{1}{2}",
                                entry.FinalWidth, entry.FinalHeight,
                                applied ? " 并已一键设为桌面壁纸（含开机守护）" : " 并存入本地壁纸库");
                            _toast(info);
                        }
                        if (_onFeatureUsed != null) _onFeatureUsed();
                        if (_requestReRender != null) _requestReRender();
                    }));
                }
                catch (Exception ex)
                {
                    uiDisp.BeginInvoke(new Action(delegate
                    {
                        _isProcessing = false;
                        if (_progText != null) _progText.Text = "处理失败：" + ex.Message;
                        if (_toast != null) _toast("壁纸处理失败：" + ex.Message);
                        if (_requestReRender != null) _requestReRender();
                    }));
                }
            }));
            t.IsBackground = true;
            t.Start();
        }

        private Border MakeBadge(string text, Color bgCol)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(6),
                Background = ThemeManager.Brush(Color.FromArgb(0xDC, bgCol.R, bgCol.G, bgCol.B)),
                Padding = new Thickness(7, 2.5, 7, 2.5)
            };
            b.Child = new TextBlock { Text = text, FontSize = 10, FontWeight = FontWeights.Bold, Foreground = Brushes.White };
            return b;
        }

        private Border MakeCard(string headerTitle, UIElement body)
        {
            Border card = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                BorderBrush = ThemeManager.Brush(_pal.Border),
                Background = ThemeManager.Brush(_pal.BgSurface),
                Padding = new Thickness(16, 14, 16, 14),
                Margin = new Thickness(0, 0, 0, 12)
            };
            StackPanel col = new StackPanel();
            if (!string.IsNullOrEmpty(headerTitle))
            {
                col.Children.Add(new TextBlock
                {
                    Text = headerTitle,
                    FontSize = 14,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = ThemeManager.Brush(_pal.TextPrimary),
                    Margin = new Thickness(0, 0, 0, 10)
                });
            }
            col.Children.Add(body);
            card.Child = col;
            return card;
        }

        private Button MakeBtn(string text, bool primary)
        {
            Button btn = new Button
            {
                Content = text,
                FontSize = 12,
                FontWeight = primary ? FontWeights.SemiBold : FontWeights.Medium,
                Cursor = Cursors.Hand
            };
            Brush bg = primary
                ? (Brush)new LinearGradientBrush(_pal.Brand, _pal.Brand3, new Point(0, 0), new Point(1, 1))
                : ThemeManager.Brush(_pal.BgSurface2);
            Brush fg = primary ? Brushes.White : ThemeManager.Brush(_pal.TextPrimary);
            Brush bdr = primary ? ThemeManager.Brush(_pal.Brand2) : ThemeManager.Brush(_pal.BorderStrong);

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            bd.SetValue(Border.PaddingProperty, new Thickness(11, 6, 11, 6));
            bd.SetValue(Border.BackgroundProperty, bg);
            bd.SetValue(Border.BorderBrushProperty, bdr);
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            Trigger hov = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hov.Setters.Add(new Setter(Border.OpacityProperty, 0.86, "bd"));
            tpl.Triggers.Add(hov);
            btn.Template = tpl;
            btn.Foreground = fg;
            return btn;
        }

        private UIElement MakeToggleRow(string label, bool val, Action<bool> onChanged)
        {
            CheckBox cb = new CheckBox
            {
                Content = label,
                IsChecked = val,
                FontSize = 12.5,
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                Margin = new Thickness(0, 4, 0, 4)
            };
            cb.Checked += delegate { if (onChanged != null) onChanged(true); };
            cb.Unchecked += delegate { if (onChanged != null) onChanged(false); };
            return cb;
        }
    }
}
