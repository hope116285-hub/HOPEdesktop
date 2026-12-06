using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace AuraBarStudio
{
    public class FocusRecord
    {
        public string Id { get; set; }
        public string TaskName { get; set; }
        public string Category { get; set; }
        public string StartTimeIso { get; set; }
        public int DurationSeconds { get; set; }
        public int DurationMinutes { get; set; }
        public bool Completed { get; set; }
        public string Note { get; set; }

        public FocusRecord()
        {
            Id = "";
            TaskName = "深度专注";
            Category = "深度工作";
            StartTimeIso = "";
            Note = "";
        }
    }

    public class CategoryStat
    {
        public string Category { get; set; }
        public int TotalMinutes { get; set; }
        public int SessionCount { get; set; }
        public double SharePct { get; set; }
    }

    public class WeeklyFocusSummary
    {
        public DateTime WeekStart { get; set; }
        public DateTime WeekEnd { get; set; }
        public string WeekRangeLabel { get; set; }
        public int TotalSeconds { get; set; }
        public int TotalMinutes { get; set; }
        public string FormattedTotal { get; set; }
        public int SessionCount { get; set; }
        public int CompletedCount { get; set; }
        public int ActiveDays { get; set; }
        public int LongestSessionMinutes { get; set; }
        public int[] DailyMinutes { get; set; }
        public List<CategoryStat> TopCategories { get; set; }
        public List<FocusRecord> WeekRecords { get; set; }
        public string NarrativeSummary { get; set; }

        public WeeklyFocusSummary()
        {
            DailyMinutes = new int[7];
            TopCategories = new List<CategoryStat>();
            WeekRecords = new List<FocusRecord>();
            WeekRangeLabel = "";
            FormattedTotal = "0 分钟";
            NarrativeSummary = "";
        }
    }

    public static class FocusManager
    {
        public static readonly string[] PresetCategories = new string[]
        {
            "深度工作",
            "学习阅读",
            "编程开发",
            "写作创作",
            "灵感设计"
        };

        public static string GetRecordsPath()
        {
            return System.IO.Path.Combine(AppConfig.GetConfigDirectory(), "focus_records.json");
        }

        public static List<FocusRecord> LoadRecords()
        {
            string path = GetRecordsPath();
            try
            {
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    List<FocusRecord> list = ser.Deserialize<List<FocusRecord>>(json);
                    if (list != null)
                    {
                        list.Sort(delegate(FocusRecord a, FocusRecord b)
                        {
                            return string.Compare(b.StartTimeIso ?? "", a.StartTimeIso ?? "", StringComparison.Ordinal);
                        });
                        return list;
                    }
                }
            }
            catch { }
            return new List<FocusRecord>();
        }

        public static void SaveRecords(List<FocusRecord> records)
        {
            try
            {
                string dir = AppConfig.GetConfigDirectory();
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                string json = ser.Serialize(records ?? new List<FocusRecord>());
                File.WriteAllText(GetRecordsPath(), json, new UTF8Encoding(false));
            }
            catch { }
        }

        public static void AddRecord(FocusRecord record)
        {
            if (record == null) return;
            if (string.IsNullOrEmpty(record.Id))
            {
                record.Id = Guid.NewGuid().ToString("N");
            }
            if (string.IsNullOrEmpty(record.StartTimeIso))
            {
                record.StartTimeIso = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            }
            if (record.DurationMinutes <= 0 && record.DurationSeconds > 0)
            {
                record.DurationMinutes = Math.Max(1, (int)Math.Round(record.DurationSeconds / 60.0));
            }
            if (string.IsNullOrEmpty(record.TaskName))
            {
                record.TaskName = "深度专注";
            }
            if (string.IsNullOrEmpty(record.Category))
            {
                record.Category = "深度工作";
            }

            List<FocusRecord> all = LoadRecords();
            all.Insert(0, record);
            SaveRecords(all);
        }

        public static void DeleteRecord(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            List<FocusRecord> all = LoadRecords();
            List<FocusRecord> kept = new List<FocusRecord>();
            for (int i = 0; i < all.Count; i++)
            {
                if (!string.Equals(all[i].Id, id, StringComparison.Ordinal))
                {
                    kept.Add(all[i]);
                }
            }
            SaveRecords(kept);
        }

        public static DateTime GetMondayOfWeek(DateTime dt)
        {
            int dow = (int)dt.DayOfWeek;
            int offset = (dow == 0) ? 6 : (dow - 1);
            return dt.Date.AddDays(-offset);
        }

        public static bool TryParseTimestamp(string iso, out DateTime dt)
        {
            if (!string.IsNullOrEmpty(iso))
            {
                if (DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out dt))
                {
                    return true;
                }
            }
            dt = DateTime.Now;
            return false;
        }

        public static string FormatMinutes(int totalMinutes)
        {
            if (totalMinutes <= 0) return "0 分钟";
            int hrs = totalMinutes / 60;
            int mins = totalMinutes % 60;
            if (hrs > 0 && mins > 0) return string.Format("{0} 小时 {1} 分钟", hrs, mins);
            if (hrs > 0) return string.Format("{0} 小时", hrs);
            return string.Format("{0} 分钟", mins);
        }

        public static WeeklyFocusSummary BuildWeeklySummary(List<FocusRecord> allRecords, DateTime referenceDate)
        {
            WeeklyFocusSummary sum = new WeeklyFocusSummary();
            sum.WeekStart = GetMondayOfWeek(referenceDate);
            sum.WeekEnd = sum.WeekStart.AddDays(6);
            sum.WeekRangeLabel = string.Format("{0:MM/dd} - {1:MM/dd}", sum.WeekStart, sum.WeekEnd);

            bool[] activeDayFlags = new bool[7];
            Dictionary<string, CategoryStat> catMap = new Dictionary<string, CategoryStat>(StringComparer.Ordinal);
            Dictionary<string, int> taskTotals = new Dictionary<string, int>(StringComparer.Ordinal);

            if (allRecords != null)
            {
                for (int i = 0; i < allRecords.Count; i++)
                {
                    FocusRecord r = allRecords[i];
                    if (r == null) continue;
                    DateTime stamp;
                    if (!TryParseTimestamp(r.StartTimeIso, out stamp)) continue;

                    DateTime day = stamp.Date;
                    if (day < sum.WeekStart || day > sum.WeekEnd) continue;

                    int dayIdx = (int)(day - sum.WeekStart).TotalDays;
                    if (dayIdx < 0 || dayIdx > 6) continue;

                    int mins = r.DurationMinutes > 0 ? r.DurationMinutes : Math.Max(1, (int)Math.Round(r.DurationSeconds / 60.0));
                    int secs = r.DurationSeconds > 0 ? r.DurationSeconds : (mins * 60);

                    sum.WeekRecords.Add(r);
                    sum.SessionCount++;
                    if (r.Completed) sum.CompletedCount++;
                    sum.TotalMinutes += mins;
                    sum.TotalSeconds += secs;
                    sum.DailyMinutes[dayIdx] += mins;
                    if (!activeDayFlags[dayIdx])
                    {
                        activeDayFlags[dayIdx] = true;
                        sum.ActiveDays++;
                    }
                    if (mins > sum.LongestSessionMinutes)
                    {
                        sum.LongestSessionMinutes = mins;
                    }

                    string cat = string.IsNullOrEmpty(r.Category) ? "深度工作" : r.Category;
                    CategoryStat cs;
                    if (!catMap.TryGetValue(cat, out cs))
                    {
                        cs = new CategoryStat { Category = cat, TotalMinutes = 0, SessionCount = 0 };
                        catMap[cat] = cs;
                    }
                    cs.TotalMinutes += mins;
                    cs.SessionCount++;

                    string task = string.IsNullOrEmpty(r.TaskName) ? "深度专注" : r.TaskName;
                    int prevTaskMins = 0;
                    taskTotals.TryGetValue(task, out prevTaskMins);
                    taskTotals[task] = prevTaskMins + mins;
                }
            }

            sum.FormattedTotal = FormatMinutes(sum.TotalMinutes);

            List<CategoryStat> catList = new List<CategoryStat>(catMap.Values);
            catList.Sort(delegate(CategoryStat a, CategoryStat b)
            {
                return b.TotalMinutes.CompareTo(a.TotalMinutes);
            });
            for (int i = 0; i < catList.Count; i++)
            {
                catList[i].SharePct = sum.TotalMinutes > 0
                    ? Math.Round(catList[i].TotalMinutes * 100.0 / sum.TotalMinutes, 1)
                    : 0;
            }
            sum.TopCategories = catList;

            if (sum.SessionCount == 0)
            {
                sum.NarrativeSummary = string.Format("本周（{0}）暂未记录专注时段。点击悬浮栏时钟或下方「进入锁屏专注倒计时」，即可沉浸计时并自动沉淀周报。", sum.WeekRangeLabel);
            }
            else
            {
                string[] cnDays = new string[] { "周一", "周二", "周三", "周四", "周五", "周六", "周日" };
                int bestDayIdx = 0;
                for (int d = 1; d < 7; d++)
                {
                    if (sum.DailyMinutes[d] > sum.DailyMinutes[bestDayIdx]) bestDayIdx = d;
                }

                string topTask = "";
                int topTaskMins = -1;
                foreach (KeyValuePair<string, int> kv in taskTotals)
                {
                    if (kv.Value > topTaskMins)
                    {
                        topTaskMins = kv.Value;
                        topTask = kv.Key;
                    }
                }
                string topCat = catList.Count > 0 ? catList[0].Category : "深度工作";

                sum.NarrativeSummary = string.Format(
                    "本周（{0}）共沉浸专注 {1}，累计完成 {2} 次专注（完整达成 {3} 次），活跃 {4} 天；最投入的一天是{5}（{6}），最长单次 {7} 分钟；主要聚焦于「{8} · {9}」。",
                    sum.WeekRangeLabel,
                    sum.FormattedTotal,
                    sum.SessionCount,
                    sum.CompletedCount,
                    sum.ActiveDays,
                    cnDays[bestDayIdx],
                    FormatMinutes(sum.DailyMinutes[bestDayIdx]),
                    sum.LongestSessionMinutes,
                    topCat,
                    topTask);
            }

            return sum;
        }
    }
}
