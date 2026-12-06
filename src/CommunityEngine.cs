using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Web.Script.Serialization;

namespace AuraBarStudio
{
    public class CommunityPost
    {
        public string Id { get; set; }
        public string Author { get; set; }
        public string Category { get; set; }
        public string Content { get; set; }
        public string CreatedAtIso { get; set; }
        public string AuthorReply { get; set; }
        public string RepliedAtIso { get; set; }
        public bool Pinned { get; set; }
    }

    public class CommunityBoardData
    {
        public List<CommunityPost> Posts { get; set; }
        public bool IsCloud { get; set; }
        public string StatusMessage { get; set; }

        public CommunityBoardData()
        {
            Posts = new List<CommunityPost>();
        }
    }

    public static class CommunityEngine
    {
        static CommunityEngine()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch { }
        }

        public static string GetLocalBoardPath()
        {
            return Path.Combine(AppConfig.GetConfigDirectory(), "community_board.json");
        }

        public static CommunityBoardData LoadLocal(string pathOverride)
        {
            string p = string.IsNullOrEmpty(pathOverride) ? GetLocalBoardPath() : pathOverride;
            try
            {
                if (File.Exists(p))
                {
                    string json = File.ReadAllText(p, Encoding.UTF8);
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    List<CommunityPost> list = ser.Deserialize<List<CommunityPost>>(json);
                    if (list != null)
                    {
                        return new CommunityBoardData
                        {
                            Posts = list,
                            IsCloud = false,
                            StatusMessage = "本地交互留言本已就绪（如需全网用户互通，下方填入免费 Cloudflare Worker 地址即可）"
                        };
                    }
                }
            }
            catch { }

            CommunityBoardData seeded = new CommunityBoardData
            {
                IsCloud = false,
                StatusMessage = "本地交互留言本已就绪（如需全网用户互通，下方填入免费 Cloudflare Worker 地址即可）"
            };
            seeded.Posts.Add(new CommunityPost
            {
                Id = "welcome_pinned",
                Author = "开发者 · 格致灵栏",
                Category = "官方公告",
                Content = "欢迎来到格致灵栏交流平台！无论是功能建议、Bug 反馈、壁纸心得，还是发送您的设备码核验 ¥3 永久 4K 买断，都可以直接在此留言，我会逐一查看并回复！",
                CreatedAtIso = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                AuthorReply = "提示：作者只需部署包内附带的 tools\\community_worker.js 到免费 Cloudflare Workers 并配置接口地址，所有用户即可实时看到彼此的留言与我的官方答复。",
                RepliedAtIso = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                Pinned = true
            });
            SaveLocal(seeded.Posts, p);
            return seeded;
        }

        public static void SaveLocal(List<CommunityPost> posts, string pathOverride)
        {
            try
            {
                string p = string.IsNullOrEmpty(pathOverride) ? GetLocalBoardPath() : pathOverride;
                string dir = Path.GetDirectoryName(p);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                string json = ser.Serialize(posts ?? new List<CommunityPost>());
                File.WriteAllText(p, json, Encoding.UTF8);
            }
            catch { }
        }

        public static CommunityBoardData FetchPosts(string apiUrl)
        {
            string url = (apiUrl ?? "").Trim().TrimEnd('/');
            if (string.IsNullOrEmpty(url) || (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            {
                return LoadLocal(null);
            }

            try
            {
                using (HttpClient hc = new HttpClient())
                {
                    hc.Timeout = TimeSpan.FromSeconds(6);
                    hc.DefaultRequestHeaders.UserAgent.ParseAdd("AuraBarStudio/2.0");

                    if (url.IndexOf("api.github.com/repos/", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        string ghUrl = url.EndsWith("/issues", StringComparison.OrdinalIgnoreCase) ? url : (url + "/issues?state=all&per_page=30");
                        string raw = hc.GetStringAsync(ghUrl).Result;
                        return ParseGitHubIssues(raw);
                    }

                    string postsUrl = url.EndsWith("/posts", StringComparison.OrdinalIgnoreCase) ? url : (url + "/posts");
                    string json = hc.GetStringAsync(postsUrl).Result;
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    List<CommunityPost> list = ser.Deserialize<List<CommunityPost>>(json);
                    if (list == null) list = new List<CommunityPost>();
                    return new CommunityBoardData
                    {
                        Posts = list,
                        IsCloud = true,
                        StatusMessage = "已连接全网云端留言板 · 共 " + list.Count + " 条实时互动"
                    };
                }
            }
            catch (Exception ex)
            {
                CommunityBoardData fallback = LoadLocal(null);
                fallback.StatusMessage = "云端同步暂不可用（已安全回退至本地缓存）：" + ex.Message;
                return fallback;
            }
        }

        private static CommunityBoardData ParseGitHubIssues(string raw)
        {
            CommunityBoardData res = new CommunityBoardData
            {
                IsCloud = true,
                StatusMessage = "已连接 GitHub Issues 公开交流墙"
            };
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                object[] arr = ser.Deserialize<object[]>(raw);
                if (arr != null)
                {
                    for (int i = 0; i < arr.Length; i++)
                    {
                        Dictionary<string, object> item = arr[i] as Dictionary<string, object>;
                        if (item == null || item.ContainsKey("pull_request")) continue;
                        Dictionary<string, object> user = item.ContainsKey("user") ? (item["user"] as Dictionary<string, object>) : null;
                        string author = (user != null && user.ContainsKey("login")) ? Convert.ToString(user["login"]) : "GitHub 用户";
                        string title = item.ContainsKey("title") ? Convert.ToString(item["title"]) : "";
                        string body = item.ContainsKey("body") ? Convert.ToString(item["body"]) : "";
                        string created = item.ContainsKey("created_at") ? Convert.ToString(item["created_at"]) : "";
                        if (created.Length >= 16) created = created.Substring(0, 16).Replace("T", " ");
                        int comments = item.ContainsKey("comments") ? Convert.ToInt32(item["comments"]) : 0;

                        res.Posts.Add(new CommunityPost
                        {
                            Id = Convert.ToString(item.ContainsKey("number") ? item["number"] : i),
                            Author = author,
                            Category = "GitHub 讨论",
                            Content = title + (string.IsNullOrEmpty(body) ? "" : ("\n" + body)),
                            CreatedAtIso = created,
                            AuthorReply = comments > 0 ? string.Format("GitHub 已有 {0} 条跟帖回复", comments) : "",
                            RepliedAtIso = "",
                            Pinned = false
                        });
                    }
                }
            }
            catch { }
            return res;
        }

        public static bool PublishPost(string apiUrl, string author, string category, string content, string localPathOverride, out string info)
        {
            string cleanText = (content ?? "").Trim();
            if (cleanText.Length < 2)
            {
                info = "留言内容至少需要 2 个字符。";
                return false;
            }
            string nick = string.IsNullOrEmpty(author) ? "热心用户" : author.Trim();
            string cat = string.IsNullOrEmpty(category) ? "使用交流" : category;
            string url = (apiUrl ?? "").Trim().TrimEnd('/');

            if (!string.IsNullOrEmpty(url) && (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            {
                if (url.IndexOf("api.github.com/", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    info = "GitHub Issues 模式请直接前往仓库网页发帖，或部署 Cloudflare Worker 支持客户端直接发帖。";
                    return false;
                }
                try
                {
                    using (HttpClient hc = new HttpClient())
                    {
                        hc.Timeout = TimeSpan.FromSeconds(6);
                        JavaScriptSerializer ser = new JavaScriptSerializer();
                        Dictionary<string, string> body = new Dictionary<string, string>();
                        body["author"] = nick;
                        body["category"] = cat;
                        body["content"] = cleanText;
                        StringContent sc = new StringContent(ser.Serialize(body), Encoding.UTF8, "application/json");
                        string postsUrl = url.EndsWith("/posts", StringComparison.OrdinalIgnoreCase) ? url : (url + "/posts");
                        HttpResponseMessage resp = hc.PostAsync(postsUrl, sc).Result;
                        if (!resp.IsSuccessStatusCode)
                        {
                            info = "云端发送失败（HTTP " + (int)resp.StatusCode + "）";
                            return false;
                        }
                        info = "已发布到全网云端留言板！";
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    info = "云端连接异常：" + ex.Message;
                    return false;
                }
            }

            CommunityBoardData local = LoadLocal(localPathOverride);
            local.Posts.Insert(0, new CommunityPost
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 8),
                Author = nick,
                Category = cat,
                Content = cleanText,
                CreatedAtIso = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                AuthorReply = "",
                RepliedAtIso = "",
                Pinned = false
            });
            // Keep pinned welcome post at top
            local.Posts.Sort(delegate(CommunityPost a, CommunityPost b)
            {
                if (a.Pinned != b.Pinned) return a.Pinned ? -1 : 1;
                return 0;
            });
            SaveLocal(local.Posts, localPathOverride);
            info = "留言已保存！";
            return true;
        }

        public static bool ReplyToPost(string apiUrl, string postId, string replyText, string adminToken, string localPathOverride, out string info)
        {
            string clean = (replyText ?? "").Trim();
            if (string.IsNullOrEmpty(clean))
            {
                info = "回复内容不能为空。";
                return false;
            }
            string url = (apiUrl ?? "").Trim().TrimEnd('/');

            if (!string.IsNullOrEmpty(url) && (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    using (HttpClient hc = new HttpClient())
                    {
                        hc.Timeout = TimeSpan.FromSeconds(6);
                        if (!string.IsNullOrEmpty(adminToken))
                        {
                            hc.DefaultRequestHeaders.Add("X-Admin-Token", adminToken.Trim());
                        }
                        JavaScriptSerializer ser = new JavaScriptSerializer();
                        Dictionary<string, string> body = new Dictionary<string, string>();
                        body["id"] = postId;
                        body["reply"] = clean;
                        StringContent sc = new StringContent(ser.Serialize(body), Encoding.UTF8, "application/json");
                        string replyUrl = url.EndsWith("/posts", StringComparison.OrdinalIgnoreCase)
                            ? (url.Substring(0, url.Length - 6) + "/reply")
                            : (url + "/reply");
                        HttpResponseMessage resp = hc.PostAsync(replyUrl, sc).Result;
                        if (!resp.IsSuccessStatusCode)
                        {
                            info = "作者答复失败（HTTP " + (int)resp.StatusCode + "，请核对管理员密钥）";
                            return false;
                        }
                        info = "官方答复已同步到云端！";
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    info = "云端答复异常：" + ex.Message;
                    return false;
                }
            }

            CommunityBoardData local = LoadLocal(localPathOverride);
            bool found = false;
            for (int i = 0; i < local.Posts.Count; i++)
            {
                if (local.Posts[i].Id == postId)
                {
                    local.Posts[i].AuthorReply = clean;
                    local.Posts[i].RepliedAtIso = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                    found = true;
                    break;
                }
            }
            if (!found)
            {
                info = "未找到对应留言。";
                return false;
            }
            SaveLocal(local.Posts, localPathOverride);
            info = "已发布官方答复！";
            return true;
        }
    }
}
