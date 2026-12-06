using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace AuraBarStudio
{
    public class CommunityBoardView
    {
        private readonly AppConfig _cfg;
        private ThemePalette _pal;
        private readonly Action<string> _toast;
        private readonly Action _requestReRender;

        private CommunityBoardData _cached;
        private bool _isLoading = false;
        private bool _authorMode = false;
        private string _adminToken = "";
        private string _filter = "All"; // All | 问题反馈 | 功能建议 | 已答复

        public CommunityBoardView(AppConfig cfg, ThemePalette pal, Action<string> toast, Action requestReRender)
        {
            _cfg = cfg;
            _pal = pal;
            _toast = toast;
            _requestReRender = requestReRender;
            _cached = CommunityEngine.LoadLocal(null);
        }

        public void UpdatePalette(ThemePalette pal)
        {
            _pal = pal;
        }

        public UIElement BuildView()
        {
            StackPanel col = new StackPanel();

            // Card 1: Post Composer
            StackPanel comp = new StackPanel();

            Grid metaRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            metaRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
            metaRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            TextBox nickBox = new TextBox
            {
                Text = _cfg.CommunityNickname ?? "热心用户",
                FontSize = 12,
                Padding = new Thickness(10, 7, 10, 7),
                Background = ThemeManager.Brush(_pal.BgSurface2),
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                BorderBrush = ThemeManager.Brush(_pal.BorderStrong),
                BorderThickness = new Thickness(1)
            };
            nickBox.LostFocus += delegate
            {
                _cfg.CommunityNickname = nickBox.Text;
                _cfg.Save();
            };
            Grid.SetColumn(nickBox, 0);
            metaRow.Children.Add(nickBox);

            WrapPanel catRow = new WrapPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            string selectedCat = "使用交流";
            string[] cats = new string[] { "功能建议", "问题反馈", "使用交流", "买断核验" };
            List<Button> catBtns = new List<Button>();
            for (int i = 0; i < cats.Length; i++)
            {
                string ck = cats[i];
                Button cb = MakeBtn(ck, ck == selectedCat);
                cb.FontSize = 11.5;
                cb.Margin = new Thickness(0, 0, 6, 4);
                catBtns.Add(cb);
                catRow.Children.Add(cb);
            }
            for (int i = 0; i < catBtns.Count; i++)
            {
                int idx = i;
                catBtns[idx].Click += delegate
                {
                    selectedCat = cats[idx];
                    for (int k = 0; k < catBtns.Count; k++)
                    {
                        ApplyBtnStyle(catBtns[k], k == idx);
                    }
                    if (_toast != null) _toast("已选择分类：" + selectedCat);
                };
            }
            Grid.SetColumn(catRow, 1);
            metaRow.Children.Add(catRow);
            comp.Children.Add(metaRow);

            TextBox msgBox = new TextBox
            {
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                MinHeight = 76,
                MaxHeight = 140,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                FontSize = 12.5,
                Padding = new Thickness(10, 8, 10, 8),
                Background = ThemeManager.Brush(_pal.BgSurface2),
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                BorderBrush = ThemeManager.Brush(_pal.BorderStrong),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 8)
            };
            comp.Children.Add(msgBox);

            WrapPanel postActions = new WrapPanel();
            Button bPublish = MakeBtn("发布留言", true);
            bPublish.Margin = new Thickness(0, 0, 8, 4);
            bPublish.Click += delegate
            {
                string nick = nickBox.Text;
                _cfg.CommunityNickname = nick;
                _cfg.Save();
                string content = msgBox.Text;
                string apiUrl = _cfg.CommunityApiUrl;
                Dispatcher ui = Dispatcher.CurrentDispatcher;
                Thread t = new Thread(new ThreadStart(delegate
                {
                    string info;
                    bool ok = CommunityEngine.PublishPost(apiUrl, nick, selectedCat, content, null, out info);
                    if (ok) _cached = CommunityEngine.FetchPosts(apiUrl);
                    ui.BeginInvoke(new Action(delegate
                    {
                        if (_toast != null) _toast(info);
                        if (ok && _requestReRender != null) _requestReRender();
                    }));
                }));
                t.IsBackground = true;
                t.Start();
            };
            postActions.Children.Add(bPublish);

            Button bInsertMc = MakeBtn("附带本机设备码（用于买断/反馈）", false);
            bInsertMc.Margin = new Thickness(0, 0, 8, 4);
            bInsertMc.Click += delegate
            {
                string mc = SecurityGuard.GetMachineCode();
                msgBox.Text = (msgBox.Text ?? "") + (string.IsNullOrEmpty(msgBox.Text) ? "" : "\n") + "[设备码: " + mc + " | 系统: " + OsCompatEngine.OsDisplayName + "]";
                msgBox.CaretIndex = msgBox.Text.Length;
            };
            postActions.Children.Add(bInsertMc);

            Button bRefresh = MakeBtn(_isLoading ? "同步中..." : "刷新留言列表", false);
            bRefresh.IsEnabled = !_isLoading;
            bRefresh.Margin = new Thickness(0, 0, 0, 4);
            bRefresh.Click += delegate { RefreshBoardAsync(); };
            postActions.Children.Add(bRefresh);
            comp.Children.Add(postActions);

            col.Children.Add(MakeCard("1. 交流留言板 · 提问建议与设备码核验", comp));

            // Card 2: Cloud Sync & Author Reply Mode
            StackPanel syncCol = new StackPanel();
            syncCol.Children.Add(new TextBlock
            {
                Text = _cached.StatusMessage ?? "本地留言本模式",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Brush(_cached.IsCloud ? _pal.Success : _pal.TextSecondary),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });

            Grid urlRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            urlRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            urlRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBox urlBox = new TextBox
            {
                Text = _cfg.CommunityApiUrl ?? "",
                FontSize = 12,
                Padding = new Thickness(10, 6, 10, 6),
                Background = ThemeManager.Brush(_pal.BgSurface2),
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                BorderBrush = ThemeManager.Brush(_pal.BorderStrong),
                BorderThickness = new Thickness(1)
            };
            Grid.SetColumn(urlBox, 0);
            urlRow.Children.Add(urlBox);

            Button bSaveUrl = MakeBtn("绑定云端接口并同步", false);
            bSaveUrl.Margin = new Thickness(8, 0, 0, 0);
            bSaveUrl.Click += delegate
            {
                _cfg.CommunityApiUrl = (urlBox.Text ?? "").Trim();
                _cfg.Save();
                RefreshBoardAsync();
            };
            Grid.SetColumn(bSaveUrl, 1);
            urlRow.Children.Add(bSaveUrl);
            syncCol.Children.Add(urlRow);

            WrapPanel authorRow = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            CheckBox cbAuthor = new CheckBox
            {
                Content = "开启「开发者作者答复模式」（可在下方逐条官方回复用户留言）",
                IsChecked = _authorMode,
                FontSize = 12,
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 2, 12, 2)
            };
            cbAuthor.Checked += delegate { _authorMode = true; if (_requestReRender != null) _requestReRender(); };
            cbAuthor.Unchecked += delegate { _authorMode = false; if (_requestReRender != null) _requestReRender(); };
            authorRow.Children.Add(cbAuthor);

            if (_authorMode && !string.IsNullOrEmpty(_cfg.CommunityApiUrl))
            {
                TextBox tokBox = new TextBox
                {
                    Width = 170,
                    Text = _adminToken,
                    FontSize = 11.5,
                    Padding = new Thickness(8, 4, 8, 4),
                    Background = ThemeManager.Brush(_pal.BgSurface2),
                    Foreground = ThemeManager.Brush(_pal.TextPrimary),
                    BorderBrush = ThemeManager.Brush(_pal.BorderStrong),
                    BorderThickness = new Thickness(1),
                    ToolTip = "Cloudflare Worker ADMIN_TOKEN"
                };
                tokBox.TextChanged += delegate { _adminToken = tokBox.Text; };
                authorRow.Children.Add(tokBox);
            }
            syncCol.Children.Add(authorRow);

            col.Children.Add(MakeCard("2. 云端互通配置与作者答复权限（支持免费 Cloudflare Worker / GitHub Issues）", syncCol));

            // Card 3: Posts Feed
            StackPanel feedCol = new StackPanel();
            WrapPanel filterRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            string[] fls = new string[] { "All", "问题反馈", "功能建议", "已答复" };
            string[] flNames = new string[] { "全部留言", "问题反馈", "功能建议", "已获官方答复" };
            for (int i = 0; i < fls.Length; i++)
            {
                string fk = fls[i];
                Button fb = MakeBtn(flNames[i], _filter == fk);
                fb.Margin = new Thickness(0, 0, 8, 4);
                fb.Click += delegate { _filter = fk; if (_requestReRender != null) _requestReRender(); };
                filterRow.Children.Add(fb);
            }
            feedCol.Children.Add(filterRow);

            List<CommunityPost> posts = _cached != null && _cached.Posts != null ? _cached.Posts : new List<CommunityPost>();
            int shown = 0;
            for (int i = 0; i < posts.Count; i++)
            {
                CommunityPost post = posts[i];
                if (_filter == "问题反馈" && post.Category != "问题反馈") continue;
                if (_filter == "功能建议" && post.Category != "功能建议") continue;
                if (_filter == "已答复" && string.IsNullOrEmpty(post.AuthorReply)) continue;
                feedCol.Children.Add(BuildPostCard(post));
                shown++;
            }

            if (shown == 0)
            {
                feedCol.Children.Add(new TextBlock
                {
                    Text = "当前筛选暂无留言，欢迎抢占沙发写下第一条建议或反馈！",
                    FontSize = 12,
                    Foreground = ThemeManager.Brush(_pal.TextMuted),
                    Margin = new Thickness(0, 8, 0, 8)
                });
            }

            col.Children.Add(MakeCard("3. 留言与开发者官方答复墙", feedCol));
            return col;
        }

        private Border BuildPostCard(CommunityPost post)
        {
            Border card = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                BorderBrush = ThemeManager.Brush(post.Pinned ? _pal.Brand2 : _pal.Border),
                Background = ThemeManager.Brush(_pal.BgSurface2),
                Padding = new Thickness(14, 12, 14, 12),
                Margin = new Thickness(0, 0, 0, 10)
            };

            StackPanel s = new StackPanel();
            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            StackPanel left = new StackPanel { Orientation = Orientation.Horizontal };
            left.Children.Add(new TextBlock
            {
                Text = post.Author ?? "匿名用户",
                FontSize = 12.5,
                FontWeight = FontWeights.Bold,
                Foreground = ThemeManager.Brush(post.Pinned ? _pal.Accent : _pal.TextPrimary)
            });
            Border tag = new Border
            {
                CornerRadius = new CornerRadius(5),
                Background = ThemeManager.Brush(Color.FromArgb(0x22, _pal.Brand.R, _pal.Brand.G, _pal.Brand.B)),
                Padding = new Thickness(6, 1.5, 6, 1.5),
                Margin = new Thickness(8, 0, 0, 0)
            };
            tag.Child = new TextBlock { Text = post.Category ?? "交流", FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = ThemeManager.Brush(_pal.Brand) };
            left.Children.Add(tag);
            hdr.Children.Add(left);

            hdr.Children.Add(new TextBlock
            {
                Text = post.CreatedAtIso ?? "",
                FontSize = 10.5,
                Foreground = ThemeManager.Brush(_pal.TextMuted),
                HorizontalAlignment = HorizontalAlignment.Right
            });
            s.Children.Add(hdr);

            s.Children.Add(new TextBlock
            {
                Text = post.Content ?? "",
                FontSize = 12.5,
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 19
            });

            if (!string.IsNullOrEmpty(post.AuthorReply))
            {
                Border rep = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Background = ThemeManager.Brush(Color.FromArgb(0x16, _pal.Accent.R, _pal.Accent.G, _pal.Accent.B)),
                    BorderBrush = ThemeManager.Brush(Color.FromArgb(0x55, _pal.Accent.R, _pal.Accent.G, _pal.Accent.B)),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(10, 8, 10, 8),
                    Margin = new Thickness(0, 8, 0, 0)
                };
                StackPanel rs = new StackPanel();
                rs.Children.Add(new TextBlock
                {
                    Text = "开发者官方答复" + (string.IsNullOrEmpty(post.RepliedAtIso) ? "" : " · " + post.RepliedAtIso),
                    FontSize = 10.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = ThemeManager.Brush(_pal.Accent)
                });
                rs.Children.Add(new TextBlock
                {
                    Text = post.AuthorReply,
                    FontSize = 12,
                    Foreground = ThemeManager.Brush(_pal.TextPrimary),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 3, 0, 0)
                });
                rep.Child = rs;
                s.Children.Add(rep);
            }

            if (_authorMode)
            {
                Grid rRow = new Grid { Margin = new Thickness(0, 8, 0, 0) };
                rRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                TextBox rBox = new TextBox
                {
                    Text = post.AuthorReply ?? "",
                    FontSize = 11.5,
                    Padding = new Thickness(8, 5, 8, 5),
                    Background = ThemeManager.Brush(_pal.BgSurface),
                    Foreground = ThemeManager.Brush(_pal.TextPrimary),
                    BorderBrush = ThemeManager.Brush(_pal.BorderStrong),
                    BorderThickness = new Thickness(1)
                };
                Grid.SetColumn(rBox, 0);
                rRow.Children.Add(rBox);

                Button bReply = MakeBtn("发送官方答复", true);
                bReply.FontSize = 11;
                bReply.Margin = new Thickness(8, 0, 0, 0);
                bReply.Click += delegate
                {
                    string repTxt = rBox.Text;
                    string pid = post.Id;
                    string apiUrl = _cfg.CommunityApiUrl;
                    string tok = _adminToken;
                    Dispatcher ui = Dispatcher.CurrentDispatcher;
                    Thread t = new Thread(new ThreadStart(delegate
                    {
                        string info;
                        bool ok = CommunityEngine.ReplyToPost(apiUrl, pid, repTxt, tok, null, out info);
                        if (ok) _cached = CommunityEngine.FetchPosts(apiUrl);
                        ui.BeginInvoke(new Action(delegate
                        {
                            if (_toast != null) _toast(info);
                            if (ok && _requestReRender != null) _requestReRender();
                        }));
                    }));
                    t.IsBackground = true;
                    t.Start();
                };
                Grid.SetColumn(bReply, 1);
                rRow.Children.Add(bReply);
                s.Children.Add(rRow);
            }

            card.Child = s;
            return card;
        }

        private void RefreshBoardAsync()
        {
            if (_isLoading) return;
            _isLoading = true;
            string apiUrl = _cfg.CommunityApiUrl;
            Dispatcher ui = Dispatcher.CurrentDispatcher;
            Thread t = new Thread(new ThreadStart(delegate
            {
                CommunityBoardData fresh = CommunityEngine.FetchPosts(apiUrl);
                ui.BeginInvoke(new Action(delegate
                {
                    _isLoading = false;
                    _cached = fresh;
                    if (_toast != null) _toast(fresh.StatusMessage);
                    if (_requestReRender != null) _requestReRender();
                }));
            }));
            t.IsBackground = true;
            t.Start();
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
            col.Children.Add(new TextBlock
            {
                Text = headerTitle,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Brush(_pal.TextPrimary),
                Margin = new Thickness(0, 0, 0, 10)
            });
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
                Cursor = Cursors.Hand
            };
            ApplyBtnStyle(btn, primary);
            return btn;
        }

        private void ApplyBtnStyle(Button btn, bool primary)
        {
            btn.FontWeight = primary ? FontWeights.SemiBold : FontWeights.Medium;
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
            bd.SetValue(Border.PaddingProperty, new Thickness(10, 6, 10, 6));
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
        }
    }
}
