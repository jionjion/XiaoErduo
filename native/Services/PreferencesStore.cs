using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using static XiaoErduo.StoreIO;

namespace XiaoErduo
{
    internal sealed class PreferencesStore
    {
        private const string Bad = "偏好设置无效，请检查时间格式、时段重叠和数值范围。";
        private readonly string directory;
        private readonly string path;

        internal PreferencesStore(string root)
        {
            directory = root;
            path = Path.Combine(root, "preferences.json");
        }

        internal static int Minute(string text)
        {
            Require(text != null && Regex.IsMatch(text, @"\A(?:[01][0-9]|2[0-3]):[0-5][0-9]\z"), Bad);
            return int.Parse(text.Substring(0, 2)) * 60 + int.Parse(text.Substring(3));
        }

        private static void Validate(DesktopPreferences p)
        {
            Require(p != null && (p.interactionFrequency == "low" || p.interactionFrequency == "normal" ||
                p.interactionFrequency == "high"), Bad);
            Minute(p.quietStart);
            Minute(p.quietEnd);
            var b = p.breakReminder;
            Require(b != null && b.afterMinutes >= 10 && b.afterMinutes <= 180 &&
                b.resetAfterMinutes >= 1 && b.resetAfterMinutes <= 30, Bad);
            var r = p.routine;
            Require(r != null && r.returnAfterMinutes >= 1 && r.returnAfterMinutes <= 120 &&
                r.workdays != null && r.workdays.Count <= 7 && r.workdays.All(i => i >= 0 && i <= 6) &&
                r.workdays.Count == r.workdays.Distinct().Count() && r.periods != null &&
                r.periods.Count >= 1 && r.periods.Count <= 4, Bad);
            var periods = new List<Tuple<int, int>>();
            foreach (var item in r.periods)
            {
                Require(item != null, Bad);
                int start = Minute(item.start), end = Minute(item.end);
                Require(start != end, Bad);
                periods.Add(Tuple.Create(start, end < start ? end + 1440 : end));
            }
            periods.Sort((a, z) => a.Item1.CompareTo(z.Item1));
            for (int i = 1; i < periods.Count; i++)
                Require(periods[i].Item1 >= periods[i - 1].Item2, Bad);
            int first = -1, last = -1;
            foreach (var day in r.workdays.OrderBy(day => day))
                foreach (var period in periods)
                {
                    int start = day * 1440 + period.Item1;
                    if (first < 0) first = start;
                    Require(start >= last, Bad);
                    last = day * 1440 + period.Item2;
                }
            Require(last <= first + 7 * 1440, Bad);
        }

        private static DesktopPreferences Parse(string raw)
        {
            try
            {
                var json = Json();
                var obj = Fields(json.DeserializeObject(raw),
                    "launchAtLogin alwaysOnTop interactionFrequency quietNow quietEnabled quietStart quietEnd quietFullscreen",
                    "version routine breakReminder");
                Require(!obj.ContainsKey("version") || Equals(obj["version"], 1));
                Types(obj, "interactionFrequency quietStart quietEnd", flags: "launchAtLogin alwaysOnTop quietNow quietEnabled quietFullscreen");
                if (obj.ContainsKey("routine"))
                {
                    var r = Fields(obj["routine"], "enabled workdays periods bootGreeting returnGreeting returnAfterMinutes");
                    Types(r, numbers: "returnAfterMinutes", flags: "enabled bootGreeting returnGreeting");
                    Require(List(r["workdays"], 7).All(i => i is int));
                    foreach (object period in List(r["periods"], 4)) Types(Fields(period, "start end"), "start end");
                }
                if (obj.ContainsKey("breakReminder"))
                    Types(Fields(obj["breakReminder"], "enabled afterMinutes resetAfterMinutes"), numbers: "afterMinutes resetAfterMinutes", flags: "enabled");
                obj.Remove("version");
                var result = json.ConvertToType<DesktopPreferences>(obj);
                Validate(result);
                result.routine.workdays.Sort();
                return result;
            }
            catch (Exception ex) { throw new InvalidOperationException("偏好设置格式有误，已保留原文件，请检查 preferences.json。", ex); }
        }

        internal PreferencesSnapshot Snapshot()
        {
            return Guard(() => {
                EnsureDirectory(directory);
                var raw = Read(path);
                return new PreferencesSnapshot { value = raw == null ? new DesktopPreferences() : Parse(raw),
                    revision = Hash(raw ?? "preferences:missing") };
            });
        }

        internal void Save(DesktopPreferences value, string revision)
        {
            Validate(value);
            Locked(directory, "preferences", () => {
                string raw = Read(path);
                Require(Hash(raw ?? "preferences:missing") == revision, Conflict);
                if (raw != null) Parse(raw);
                var json = Json();
                var obj = (Dictionary<string, object>)json.DeserializeObject(json.Serialize(value));
                obj["version"] = 1;
                string data = json.Serialize(obj) + "\n";
                Parse(data);
                Write(path, data, raw);
                return true;
            });
        }
    }
}
