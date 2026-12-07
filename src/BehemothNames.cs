using System;
using System.Collections.Generic;
using System.IO;

namespace DauntlessCompanion
{
    class BehemothNames
    {
        public static readonly string[] JournalOrder = new string[]
        {
            "funguy", "amber", "host", "host_radiant", "sally", "sq_sally_terrogg", "glitter",
            "fulgar", "fulgar_alpha", "fulgar_umbral", "lerawr", "terramane", "wolf",
            "mcbeaver", "mcbeaver_frost", "mcbeaver_blaze", "lavaroller", "scissors",
            "paper", "paper_radiant", "paper_umbral", "thunderbird", "electroquill", "electroquill_umbral",
            "mcrollin", "habanero", "bullseye", "bullseye_blaze", "bugbear", "bugbear_blaze",
            "shadowcat", "mantis", "moonface", "crowbear", "rock", "sq_ice_rock", "snowflake", "shockmane",
            "randall", "armstrong", "mint", "salt"
        };

        readonly string path;
        Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        List<string[]> partNames = new List<string[]>();
        DateTime stamp = DateTime.MinValue;

        public BehemothNames(string path)
        {
            this.path = path;
        }

        public bool Refresh()
        {
            try
            {
                if (!File.Exists(path)) return false;
                DateTime now = File.GetLastWriteTimeUtc(path);
                if (stamp == now) return false;
                Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                List<string[]> parts = new List<string[]>();
                foreach (string line in File.ReadAllLines(path))
                {
                    string t = line.Trim();
                    if (t == "" || t.StartsWith("#")) continue;
                    int i = t.IndexOf('=');
                    if (i < 1) continue;
                    string value = t.Substring(i + 1);
                    int hash = value.IndexOf('#');
                    if (hash >= 0) value = value.Substring(0, hash);
                    value = value.Trim();
                    if (value == "") continue;
                    string[] key = t.Substring(0, i).Trim().Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (key.Length == 1) map[key[0].ToLowerInvariant()] = value;
                    else if (key.Length == 2) parts.Add(new string[] { key[0], key[1], value });
                }
                names = map;
                partNames = parts;
                stamp = now;
                return true;
            }
            catch (Exception fail) { Diag.Fail("reading behemoth-info.txt", fail); return false; }
        }

        public string Name(string id)
        {
            string v;
            if (names.TryGetValue(id, out v)) return v;
            foreach (string tok in id.Split('_'))
            {
                if (tok != "" && names.TryGetValue(tok, out v))
                {
                    if (id.EndsWith("_beta")) return "Lesser " + v;
                    if (id.EndsWith("_trials")) return v + " (Trials)";
                    return v;
                }
            }
            return null;
        }

        public string Part(string barId, string part)
        {
            if (string.IsNullOrEmpty(barId) || string.IsNullOrEmpty(part)) return null;
            foreach (string[] e in partNames)
            {
                if (!string.Equals(e[1], part, StringComparison.OrdinalIgnoreCase)) continue;
                if (e[0] == "*" || string.Equals(e[0], barId, StringComparison.OrdinalIgnoreCase) ||
                    barId.StartsWith(e[0] + "_", StringComparison.OrdinalIgnoreCase)) return e[2];
            }
            return null;
        }

        public static string JournalId(string id)
        {
            foreach (string j in JournalOrder) if (string.Equals(j, id, StringComparison.OrdinalIgnoreCase)) return j;
            foreach (string tok in id.Split('_'))
                foreach (string j in JournalOrder) if (string.Equals(j, tok, StringComparison.OrdinalIgnoreCase)) return j;
            return null;
        }
    }
}
