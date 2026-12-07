using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;

namespace DauntlessCompanion
{
    class HuntStats
    {
        public static readonly string[] Weapons = new string[] { "Hammer", "Axe", "Sword", "ChainBlades", "WarPike", "Repeaters", "AetherStrikers" };
        const string KillsSection = "Behemoths";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        readonly string dataDir, path;
        DateTime stamp = DateTime.MinValue;
        Dictionary<string, Dictionary<string, double>> data = Empty();

        public HuntStats(string dir)
        {
            dataDir = dir;
            path = Path.Combine(dir, "hunt-stats.ini");
        }

        static Dictionary<string, Dictionary<string, double>> Empty()
        {
            return new Dictionary<string, Dictionary<string, double>>(StringComparer.OrdinalIgnoreCase);
        }

        void Clear()
        {
            data = Empty();
            stamp = DateTime.MinValue;
        }

        public bool Refresh()
        {
            string p = path;
            if (!File.Exists(p) && File.Exists(p + ".bak")) p = p + ".bak";
            if (!File.Exists(p))
            {
                bool had = stamp != DateTime.MinValue;
                Clear();
                return had;
            }
            DateTime t = File.GetLastWriteTimeUtc(p);
            if (t == stamp) return false;
            Dictionary<string, Dictionary<string, double>> fresh = Empty();
            Dictionary<string, double> cur = null;
            List<string> lines = new List<string>();
            using (FileStream fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader sr = new StreamReader(fs))
            {
                string ln;
                while ((ln = sr.ReadLine()) != null) lines.Add(ln);
            }
            foreach (string raw in lines)
            {
                string s = raw.Trim();
                if (s == "" || s.StartsWith(";") || s.StartsWith("#")) continue;
                if (s.StartsWith("[") && s.EndsWith("]"))
                {
                    string name = s.Substring(1, s.Length - 2).Trim();
                    if (!fresh.TryGetValue(name, out cur))
                    {
                        cur = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                        fresh[name] = cur;
                    }
                    continue;
                }
                int eq = s.IndexOf('=');
                if (cur == null || eq < 0) continue;
                double v;
                if (double.TryParse(s.Substring(eq + 1).Trim(), NumberStyles.Float, Inv, out v))
                    cur[s.Substring(0, eq).Trim()] = v;
            }
            data = fresh;
            stamp = t;
            return true;
        }

        public double Value(string tab, string key)
        {
            if (key == "damage")
                return Value(tab, "core_damage") + Value(tab, "part_damage") + Value(tab, "stagger_damage") + Value(tab, "wound_damage");
            double total = 0;
            foreach (KeyValuePair<string, Dictionary<string, double>> w in data)
            {
                if (tab != "All" && !string.Equals(w.Key, tab, StringComparison.OrdinalIgnoreCase)) continue;
                double v;
                if (!w.Value.TryGetValue(key, out v)) continue;
                if (key == "biggest_hit") total = Math.Max(total, v);
                else total += v;
            }
            return total;
        }

        public List<string> Tabs()
        {
            List<string> tabs = new List<string>(Weapons);
            List<string> extra = new List<string>();
            foreach (string w in data.Keys)
            {
                bool known = false;
                foreach (string k in Weapons) if (string.Equals(k, w, StringComparison.OrdinalIgnoreCase)) known = true;
                if (!known && !string.Equals(w, KillsSection, StringComparison.OrdinalIgnoreCase)) extra.Add(w);
            }
            extra.Sort(StringComparer.OrdinalIgnoreCase);
            tabs.AddRange(extra);
            return tabs;
        }

        public Dictionary<string, double> Kills(string tab)
        {
            Dictionary<string, double> result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            bool all = tab == "All";
            string prefix = all ? "kill_" : "wkill_";
            foreach (KeyValuePair<string, Dictionary<string, double>> w in data)
            {
                if (!all && !string.Equals(w.Key, tab, StringComparison.OrdinalIgnoreCase)) continue;
                foreach (KeyValuePair<string, double> kv in w.Value)
                {
                    if (!kv.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || kv.Value <= 0) continue;
                    string id = kv.Key.Substring(prefix.Length);
                    double cur;
                    result.TryGetValue(id, out cur);
                    result[id] = cur + kv.Value;
                }
            }
            return result;
        }

        public bool Reset()
        {
            string lockPath = path + ".lock";
            try { if (File.Exists(lockPath) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(lockPath)).TotalSeconds > 30) File.Delete(lockPath); } catch { }
            long now = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            string mine = path + ".overlay.lk";
            File.WriteAllText(mine, now.ToString(Inv));
            bool locked = false;
            for (int i = 0; i < 20 && !locked; i++)
            {
                try { File.Move(mine, lockPath); locked = true; }
                catch (IOException) { Thread.Sleep(25); }
            }
            if (!locked)
            {
                try { File.Delete(mine); } catch { }
                return false;
            }
            try
            {
                string resetPath = Path.Combine(dataDir, "hunt-stats-reset.txt");
                long last = 0;
                try { if (File.Exists(resetPath)) long.TryParse(File.ReadAllText(resetPath).Trim(), out last); } catch { }
                if (now <= last) now = last + 1;
                File.WriteAllText(resetPath, now.ToString(Inv));
                if (File.Exists(path)) File.Delete(path);
                if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
            }
            finally
            {
                try { File.Delete(lockPath); } catch (Exception fail) { Diag.Fail("removing hunt-stats.ini.lock", fail); }
            }
            Clear();
            return true;
        }

        public static void CleanLeftovers(string dir)
        {
            try
            {
                if (!Directory.Exists(dir)) return;
                foreach (string pattern in new string[] { "hunt-stats.ini.*.tmp", "hunt-stats.ini.*.lk" })
                    foreach (string f in Directory.GetFiles(dir, pattern))
                        if ((DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalMinutes > 10) File.Delete(f);
            }
            catch (Exception e) { Diag.Fail("cleaning old hunt stats temp files", e); }
        }
    }
}
