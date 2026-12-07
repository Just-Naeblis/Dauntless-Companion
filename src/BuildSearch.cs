using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace DauntlessCompanion
{
    class BsPerk
    {
        public string Name, Type, Desc;
        public string[] Ranks = new string[7];
        public string RankText(int r)
        {
            return r >= 1 && r <= 6 ? Ranks[r] : null;
        }
    }

    static class BsOwned
    {
        static HashSet<string> have;
        static Dictionary<string, int> qty;
        static DateTime stamp = DateTime.MinValue;
        static bool tried;

        static string statePath;

        public static string StatePath()
        {
            if (statePath != null && File.Exists(statePath)) return statePath;
            const string rel = "DauntlessForever\\versions\\1.14.7\\data\\state.json";
            List<string> roots = new List<string>();
            foreach (string v in new string[] { Environment.GetEnvironmentVariable("LOCALAPPDATA"), Environment.GetEnvironmentVariable("USERPROFILE") })
            {
                if (string.IsNullOrEmpty(v)) continue;
                int k = v.IndexOf("\\DauntlessForever\\", StringComparison.OrdinalIgnoreCase);
                if (k >= 0) roots.Add(v.Substring(0, k));
            }
            try
            {
                using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Shell Folders"))
                {
                    string v = key == null ? null : key.GetValue("Local AppData") as string;
                    if (!string.IsNullOrEmpty(v)) roots.Add(v);
                }
            }
            catch { }
            try
            {
                using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey("Volatile Environment"))
                {
                    string v = key == null ? null : key.GetValue("USERPROFILE") as string;
                    if (!string.IsNullOrEmpty(v)) roots.Add(Path.Combine(v, "AppData\\Local"));
                }
            }
            catch { }
            string hd = Environment.GetEnvironmentVariable("HOMEDRIVE"), hp = Environment.GetEnvironmentVariable("HOMEPATH");
            if (!string.IsNullOrEmpty(hd) && !string.IsNullOrEmpty(hp)) roots.Add(hd + hp + "\\AppData\\Local");
            roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            foreach (string r in roots)
            {
                try
                {
                    if (string.IsNullOrEmpty(r)) continue;
                    string p = Path.Combine(r, rel);
                    if (File.Exists(p)) { statePath = p; return p; }
                }
                catch { }
            }
            return null;
        }

        public static void Refresh() { Refresh(false); }

        public static void Refresh(bool force)
        {
            if (tried && !force) return;
            tried = true;
            try
            {
                string path = StatePath();
                if (path == null) { have = null; return; }
                DateTime t = File.GetLastWriteTimeUtc(path);
                if (have != null && t == stamp) return;
                string text;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader sr = new StreamReader(fs, Encoding.UTF8, true)) text = sr.ReadToEnd();
                Dictionary<string, object> root = Json.Parse(text) as Dictionary<string, object>;
                object po;
                Dictionary<string, object> players = root != null && root.TryGetValue("players", out po) ? po as Dictionary<string, object> : null;
                if (players == null || players.Count == 0) return;
                Dictionary<string, object> player = null;
                string last = Json.Text(root, "lastPlayer");
                if (last != "" && players.ContainsKey(last)) player = players[last] as Dictionary<string, object>;
                if (player == null) foreach (object v in players.Values) { player = v as Dictionary<string, object>; if (player != null) break; }
                if (player == null) return;
                object io;
                Dictionary<string, object> invs = player.TryGetValue("inventory", out io) ? io as Dictionary<string, object> : null;
                if (invs == null) return;
                string charId = "";
                object co;
                List<object> chars = player.TryGetValue("characters", out co) ? co as List<object> : null;
                if (chars != null && chars.Count > 0 && chars[0] is Dictionary<string, object>) charId = Json.Text((Dictionary<string, object>)chars[0], "id");
                Dictionary<string, object> inv = null;
                if (charId != "" && invs.ContainsKey(charId)) inv = invs[charId] as Dictionary<string, object>;
                if (inv == null) foreach (object v in invs.Values) { inv = v as Dictionary<string, object>; if (inv != null) break; }
                if (inv == null) return;
                HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, int> q = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                object lo;
                List<object> inst = inv.TryGetValue("instancedItems", out lo) ? lo as List<object> : null;
                if (inst != null) foreach (object x in inst)
                {
                    Dictionary<string, object> d = x as Dictionary<string, object>;
                    if (d != null) { string id = Json.Text(d, "catalogId"); if (id != "") { set.Add(id); int c; q.TryGetValue(id, out c); q[id] = c + 1; } }
                }
                List<object> stacked = inv.TryGetValue("stackedItems", out lo) ? lo as List<object> : null;
                if (stacked != null) foreach (object x in stacked)
                {
                    Dictionary<string, object> d = x as Dictionary<string, object>;
                    double n = d == null ? 0 : Json.Num(d, "quantity");
                    if (n > 0) { string id = Json.Text(d, "catalogId"); if (id != "") { set.Add(id); int c; q.TryGetValue(id, out c); q[id] = c + (int)Math.Min(n, 100000); } }
                }
                set.Add("WP_EB_TRAINING");
                set.Add("LT_BASIC");
                qty = q;
                have = set;
                stamp = t;
            }
            catch (Exception fail) { Diag.Fail("reading the game's save file for owned items", fail); }
        }

        public static bool Known { get { return have != null; } }

        public static int Count(string id)
        {
            Dictionary<string, int> d = qty;
            int c;
            if (d == null || string.IsNullOrEmpty(id) || !d.TryGetValue(id, out c)) return 0;
            return c;
        }

        public static int State(string id)
        {
            HashSet<string> h = have;
            if (h == null || string.IsNullOrEmpty(id)) return 0;
            if (h.Contains(id)) return 1;
            string k;
            List<string> all;
            if (BuildSearch.ShareNames.TryGetValue(id, out k) && BuildSearch.ShareVariants.TryGetValue(k, out all))
                foreach (string v in all) if (h.Contains(v)) return 1;
            return -1;
        }

        public static void OwnedFirst<T>(List<T> list, Func<T, string> id)
        {
            if (have == null || list.Count < 2) return;
            List<T> yes = new List<T>(), no = new List<T>();
            foreach (T x in list) (State(id(x)) > 0 ? yes : no).Add(x);
            if (yes.Count == 0 || no.Count == 0) return;
            list.Clear();
            list.AddRange(yes);
            list.AddRange(no);
        }
    }

    class BsWeapon
    {
        public string Type, Name, Slot1, Slot2, Bond, Element, Icon, Effect;
        public string[] Perks;
        public bool Exotic;
        public bool Legendary { get { return Bond != ""; } }
    }

    class BsArmour { public string Piece, Name, Perk, Slot, Strength, Weakness, Icon, Effect = ""; public bool Exotic; }

    class BsGear { public string Id, Name, Slot = "", Icon = "", Desc = "", Type = "", Cat = ""; }

    class BsGroup
    {
        public string Perk, Slot;
        public int PerkIdx, SlotIdx;
        public readonly List<BsArmour> Pieces = new List<BsArmour>();
    }

    class BsResult
    {
        public BsGroup[] Parts = new BsGroup[4];
        public int Free;
        public List<string> CellPerks = new List<string>();
        public List<string[]> CellSpots = new List<string[]>();
        public BsWeapon Weapon;
    }

    struct BsHit { public int H, T, A, L, Free; }

    static class BuildSearch
    {
        public static readonly string[] Types = new string[] { "Alacrity", "Brutality", "Finesse", "Fortitude", "Insight" };
        public static readonly string[] Pieces = new string[] { "Head", "Torso", "Arms", "Legs" };
        public static readonly string[] Elements = new string[] { "Blaze", "Frost", "Radiant", "Shock", "Terra", "Umbral" };
        public static readonly string[] WeaponTypes = new string[] { "Hammer", "Axe", "Sword", "Chain Blades", "War Pike", "Repeater", "Aether Strikers" };
        public static List<BsPerk> Perks = new List<BsPerk>();
        public static List<BsWeapon> Weapons = new List<BsWeapon>();
        public static List<BsArmour> Armours = new List<BsArmour>();
        public static string LanternSlot = "Insight";
        public static List<BsGear> Lanterns = new List<BsGear>();
        public static List<BsGear> Omnicells = new List<BsGear>();
        public static List<BsGear> Parts = new List<BsGear>();
        public static Dictionary<string, string> ShareIds = new Dictionary<string, string>();
        public static Dictionary<string, string> ShareNames = new Dictionary<string, string>();
        public static Dictionary<string, List<string>> ShareVariants = new Dictionary<string, List<string>>();
        public static string Error;
        static string loadedPath;
        static DateTime loadedStamp;

        public static bool Load(string path)
        {
            try
            {
                if (!File.Exists(path)) { Error = "build-data.txt is missing from the data folder."; return false; }
                DateTime stamp = File.GetLastWriteTimeUtc(path);
                if (path == loadedPath && stamp == loadedStamp && Perks.Count > 0) return true;
                List<BsPerk> perks = new List<BsPerk>();
                List<BsWeapon> weapons = new List<BsWeapon>();
                List<BsArmour> armours = new List<BsArmour>();
                string lantern = "Insight";
                List<BsGear> lanterns = new List<BsGear>(), omnicells = new List<BsGear>(), parts = new List<BsGear>();
                Dictionary<string, string> ids = new Dictionary<string, string>(), names = new Dictionary<string, string>();
                Dictionary<string, List<string>> variants = new Dictionary<string, List<string>>();
                foreach (string raw in File.ReadAllLines(path))
                {
                    if (raw.Length < 2 || raw.StartsWith(";")) continue;
                    string[] f = raw.Split('|');
                    if (f[0] == "P" && f.Length >= 10)
                    {
                        BsPerk p = new BsPerk();
                        p.Name = f[1]; p.Type = f[2]; p.Desc = f[3];
                        for (int r = 1; r <= 6; r++) p.Ranks[r] = f[3 + r].Replace("\\n", "\n");
                        perks.Add(p);
                    }
                    else if (f[0] == "W" && f.Length >= 9)
                    {
                        BsWeapon w = new BsWeapon();
                        w.Type = f[1]; w.Name = f[2]; w.Slot1 = f[3]; w.Slot2 = f[4];
                        w.Perks = f[5] == "" ? new string[0] : f[5].Split(',');
                        w.Bond = f[6]; w.Element = f[7]; w.Exotic = f[8] == "1";
                        w.Icon = f.Length >= 10 ? f[9] : "";
                        w.Effect = f.Length >= 11 ? f[10].Replace("\\n", "\n") : "";
                        weapons.Add(w);
                    }
                    else if (f[0] == "A" && f.Length >= 7)
                    {
                        BsArmour a = new BsArmour();
                        a.Piece = f[1]; a.Name = f[2]; a.Perk = f[4]; a.Slot = f[5]; a.Exotic = f[6] == "1";
                        a.Strength = f.Length >= 8 ? f[7] : "";
                        a.Weakness = f.Length >= 9 ? f[8] : "";
                        a.Icon = f.Length >= 10 ? f[9] : "";
                        a.Effect = f.Length >= 11 ? f[10].Replace("\\n", "\n") : "";
                        if (!a.Name.StartsWith("Krolachi ", StringComparison.Ordinal)) armours.Add(a);
                    }
                    else if (f[0] == "L" && f.Length >= 2) lantern = f[1];
                    else if (f[0] == "LT" && f.Length >= 6)
                    {
                        BsGear g = new BsGear();
                        g.Id = f[1]; g.Name = f[2]; g.Slot = f[3]; g.Icon = f[4]; g.Desc = f[5].Replace("\\n", "\n");
                        lanterns.Add(g);
                    }
                    else if (f[0] == "O" && f.Length >= 5)
                    {
                        BsGear g = new BsGear();
                        g.Id = f[1]; g.Name = f[2]; g.Icon = f[3]; g.Desc = f[4].Replace("\\n", "\n");
                        omnicells.Add(g);
                    }
                    else if (f[0] == "M" && f.Length >= 7)
                    {
                        BsGear g = new BsGear();
                        g.Id = f[1]; g.Type = f[2]; g.Cat = f[3]; g.Name = f[4]; g.Icon = f[5]; g.Desc = f[6].Replace("\\n", "\n");
                        parts.Add(g);
                    }
                    else if (f[0] == "I" && f.Length >= 4)
                    {
                        string k = f[1] == "W" && f.Length >= 5 ? "W|" + f[3] : f[1] == "A" && f.Length >= 5 ? "A|" + f[2] + "|" + f[3] : f[1] == "C" ? "C|" + f[2] : null;
                        string id = f[f.Length - 1];
                        if (k == null || id == "") continue;
                        ids[k] = id;
                        if (!names.ContainsKey(id)) names[id] = k;
                        List<string> vl;
                        if (!variants.TryGetValue(k, out vl)) { vl = new List<string>(); variants[k] = vl; }
                        vl.Add(id);
                    }
                }
                weapons.Sort(delegate(BsWeapon x, BsWeapon y) { return string.Compare(x.Name, y.Name, StringComparison.OrdinalIgnoreCase); });
                BuildIndexes(perks, weapons, lanterns, omnicells, parts);
                Perks = perks; Weapons = weapons; Armours = armours; LanternSlot = lantern;
                Lanterns = lanterns; Omnicells = omnicells; Parts = parts; ShareIds = ids; ShareNames = names; ShareVariants = variants;
                loadedPath = path; loadedStamp = stamp; Error = null;
                if (perks.Count == 0)
                {
                    Error = "build-data.txt has no perks. Each P line needs 10 fields.";
                    Diag.Fail("loading build-data.txt", new InvalidDataException(Error));
                }
                return perks.Count > 0;
            }
            catch (Exception e)
            {
                Error = "Couldn't read build-data.txt: " + e.Message;
                return false;
            }
        }

        static Dictionary<string, BsPerk> perkIndex;
        static Dictionary<string, BsWeapon> weaponIndex;
        static Dictionary<string, BsGear> lanternIndex, omnicellIndex, partIndex;

        static Dictionary<string, T> IndexBy<T>(List<T> list, Func<T, string> keyOf)
        {
            Dictionary<string, T> d = new Dictionary<string, T>();
            foreach (T item in list)
            {
                string k = keyOf(item);
                if (k != null && !d.ContainsKey(k)) d[k] = item;
            }
            return d;
        }

        static void BuildIndexes(List<BsPerk> perks, List<BsWeapon> weapons, List<BsGear> lanterns, List<BsGear> omnicells, List<BsGear> parts)
        {
            perkIndex = IndexBy<BsPerk>(perks, delegate(BsPerk x) { return x.Name; });
            weaponIndex = IndexBy<BsWeapon>(weapons, delegate(BsWeapon x) { return x.Name; });
            lanternIndex = IndexBy<BsGear>(lanterns, delegate(BsGear x) { return x.Id; });
            omnicellIndex = IndexBy<BsGear>(omnicells, delegate(BsGear x) { return x.Id; });
            partIndex = IndexBy<BsGear>(parts, delegate(BsGear x) { return x.Id; });
        }

        public static BsGear FindGear(List<BsGear> list, string id)
        {
            if (string.IsNullOrEmpty(id) || list == null) return null;
            Dictionary<string, BsGear> index = object.ReferenceEquals(list, Lanterns) ? lanternIndex
                : object.ReferenceEquals(list, Omnicells) ? omnicellIndex
                : object.ReferenceEquals(list, Parts) ? partIndex : null;
            BsGear hit;
            if (index != null) return index.TryGetValue(id, out hit) ? hit : null;
            foreach (BsGear g in list) if (g.Id == id) return g;
            return null;
        }

        public static string ShareId(string key)
        {
            string id;
            return ShareIds.TryGetValue(key, out id) ? id : "";
        }

        public static bool OwnedOnly;
        public static string[] FixedArmour = new string[4];

        public static string CellId(string perk) { return string.IsNullOrEmpty(perk) ? "" : ShareId("C|" + perk); }

        public static string WeaponId(BsWeapon w) { return w == null ? "" : ShareId("W|" + w.Name); }

        public static string ArmourId(BsArmour a) { return a == null ? "" : ShareId("A|" + a.Piece + "|" + a.Name); }

        public static string ShareName(string id)
        {
            string k;
            if (string.IsNullOrEmpty(id)) return null;
            if (ShareNames.TryGetValue(id, out k)) return k;
            string baseId = Regex.Replace(id, "_(UC|R)$", "_E");
            return ShareNames.TryGetValue(baseId, out k) ? k : null;
        }

        public static BsPerk FindPerk(string name)
        {
            if (name == null) return null;
            Dictionary<string, BsPerk> index = perkIndex;
            BsPerk hit;
            if (index != null) return index.TryGetValue(name, out hit) ? hit : null;
            foreach (BsPerk p in Perks) if (p.Name == name) return p;
            return null;
        }

        public static BsWeapon FindWeapon(string name)
        {
            if (name == null) return null;
            Dictionary<string, BsWeapon> index = weaponIndex;
            BsWeapon hit;
            if (index != null) return index.TryGetValue(name, out hit) ? hit : null;
            foreach (BsWeapon w in Weapons) if (w.Name == name) return w;
            return null;
        }

        static int TypeIndex(string t)
        {
            if (t == "Prismatic") return 5;
            for (int i = 0; i < Types.Length; i++) if (Types[i] == t) return i;
            return -1;
        }

        public static List<BsResult> Search(BsWeapon weapon, BsWeapon bond, Dictionary<string, int> req, int maxResults, bool stopAtFirst, Func<bool> stop, out int total)
        {
            total = 0;
            List<BsResult> results = new List<BsResult>();
            if (weapon == null || req.Count == 0) return results;
            bool own = OwnedOnly && BsOwned.Known;
            if (own && BsOwned.State(WeaponId(weapon)) < 0) return results;
            if (own && bond != null && weapon.Legendary && BsOwned.State(WeaponId(bond)) < 0) return results;

            List<string> names = new List<string>(req.Keys);
            int n = names.Count;
            int[] want = new int[n], type = new int[n], baseHave = new int[n], cap = new int[n];
            Dictionary<string, int> idx = new Dictionary<string, int>();
            for (int i = 0; i < n; i++)
            {
                idx[names[i]] = i;
                want[i] = req[names[i]];
                BsPerk p = FindPerk(names[i]);
                type[i] = p == null ? 0 : Math.Max(0, TypeIndex(p.Type));
                cap[i] = own ? BsOwned.Count(CellId(names[i])) : int.MaxValue;
            }
            List<string> extras = new List<string>(weapon.Perks);
            if (bond != null && weapon.Legendary) extras.AddRange(bond.Perks);
            foreach (string p in extras) { int k; if (idx.TryGetValue(p, out k)) baseHave[k]++; }

            int[] baseSlots = new int[6];
            List<string[]> slotList = new List<string[]>();
            foreach (string s in new string[] { weapon.Slot1, weapon.Slot2 })
            {
                int t = TypeIndex(s);
                if (t < 0) continue;
                baseSlots[t]++;
                slotList.Add(new string[] { "Weapon", s });
            }
            int lt = TypeIndex(LanternSlot);
            if (lt >= 0) { baseSlots[lt]++; slotList.Add(new string[] { "Lantern", LanternSlot }); }

            List<BsGroup>[] groups = new List<BsGroup>[4];
            for (int pc = 0; pc < 4; pc++)
            {
                groups[pc] = new List<BsGroup>();
                Dictionary<string, BsGroup> byKey = new Dictionary<string, BsGroup>();
                foreach (BsArmour a in Armours)
                {
                    if (a.Piece != Pieces[pc] || a.Name.StartsWith("Recruit's", StringComparison.Ordinal)) continue;
                    bool fixedPiece = FixedArmour != null && pc < FixedArmour.Length && !string.IsNullOrEmpty(FixedArmour[pc]);
                    if (fixedPiece && a.Name != FixedArmour[pc]) continue;
                    if (own && BsOwned.State(ArmourId(a)) < 0) continue;
                    int k;
                    string perk = idx.TryGetValue(a.Perk, out k) ? a.Perk : "";
                    string key = perk + "|" + a.Slot;
                    BsGroup g;
                    if (!byKey.TryGetValue(key, out g))
                    {
                        g = new BsGroup();
                        g.Perk = perk; g.Slot = a.Slot;
                        g.PerkIdx = perk == "" ? -1 : k;
                        g.SlotIdx = TypeIndex(a.Slot);
                        byKey[key] = g;
                        groups[pc].Add(g);
                    }
                    g.Pieces.Add(a);
                }
                if (groups[pc].Count == 0) return results;
                foreach (BsGroup og in groups[pc]) BsOwned.OwnedFirst(og.Pieces, ArmourId);
            }

            List<BsHit> hits = new List<BsHit>();
            int count = 0;
            int[] have = new int[n];
            int[] slots = new int[6];
            int[] need = new int[6];
            List<BsGroup> G0 = groups[0], G1 = groups[1], G2 = groups[2], G3 = groups[3];
            for (int h = 0; h < G0.Count; h++)
            for (int t = 0; t < G1.Count; t++)
            {
                if (stop != null && stop()) { total = 0; return results; }
                for (int a = 0; a < G2.Count; a++)
                for (int l = 0; l < G3.Count; l++)
                {
                    BsGroup gh = G0[h], gt = G1[t], ga = G2[a], gl = G3[l];
                    Array.Copy(baseHave, have, n);
                    Array.Copy(baseSlots, slots, 6);
                    Array.Clear(need, 0, 6);
                    if (gh.PerkIdx >= 0) have[gh.PerkIdx]++;
                    if (gt.PerkIdx >= 0) have[gt.PerkIdx]++;
                    if (ga.PerkIdx >= 0) have[ga.PerkIdx]++;
                    if (gl.PerkIdx >= 0) have[gl.PerkIdx]++;
                    if (gh.SlotIdx >= 0) slots[gh.SlotIdx]++;
                    if (gt.SlotIdx >= 0) slots[gt.SlotIdx]++;
                    if (ga.SlotIdx >= 0) slots[ga.SlotIdx]++;
                    if (gl.SlotIdx >= 0) slots[gl.SlotIdx]++;
                    int cells = 0;
                    bool lack = false;
                    for (int i = 0; i < n; i++)
                    {
                        int d = want[i] - have[i];
                        if (d > cap[i]) { lack = true; break; }
                        if (d > 0) { need[type[i]] += d; cells += d; }
                    }
                    if (lack) continue;
                    int over = 0;
                    for (int i = 0; i < 5; i++) if (need[i] > slots[i]) over += need[i] - slots[i];
                    if (over > slots[5]) continue;
                    int all = slots[0] + slots[1] + slots[2] + slots[3] + slots[4] + slots[5];
                    BsHit hit;
                    hit.H = h; hit.T = t; hit.A = a; hit.L = l; hit.Free = all - cells;
                    count++;
                    if (stopAtFirst) { total = 1; return results; }
                    if (maxResults > 0 && (hits.Count < maxResults || hit.Free > hits[hits.Count - 1].Free))
                    {
                        int at = hits.Count;
                        while (at > 0 && hits[at - 1].Free < hit.Free) at--;
                        hits.Insert(at, hit);
                        if (hits.Count > maxResults) hits.RemoveAt(hits.Count - 1);
                    }
                }
            }
            total = count;

            for (int r = 0; r < hits.Count && r < maxResults; r++)
            {
                BsHit hit = hits[r];
                BsResult res = new BsResult();
                res.Parts[0] = G0[hit.H]; res.Parts[1] = G1[hit.T]; res.Parts[2] = G2[hit.A]; res.Parts[3] = G3[hit.L];
                res.Free = hit.Free;
                Array.Copy(baseHave, have, n);
                List<string[]> spotsAt = new List<string[]>(slotList);
                for (int pc = 0; pc < 4; pc++)
                {
                    if (res.Parts[pc].PerkIdx >= 0) have[res.Parts[pc].PerkIdx]++;
                    if (res.Parts[pc].SlotIdx >= 0) spotsAt.Insert(spotsAt.Count - (lt >= 0 ? 1 : 0), new string[] { Pieces[pc], res.Parts[pc].Slot });
                }
                string[] filled = new string[spotsAt.Count];
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = 0; i < n; i++)
                    {
                        int d = want[i] - have[i];
                        while (d > 0)
                        {
                            int spot = -1;
                            for (int s = 0; s < spotsAt.Count && spot < 0; s++)
                            {
                                if (filled[s] != null) continue;
                                if (pass == 0 && spotsAt[s][1] == Types[type[i]]) spot = s;
                                if (pass == 1 && spotsAt[s][1] == "Prismatic") spot = s;
                            }
                            if (spot < 0) break;
                            filled[spot] = names[i];
                            have[i]++;
                            d--;
                        }
                    }
                }
                for (int s = 0; s < spotsAt.Count; s++)
                {
                    if (filled[s] != null) res.CellPerks.Add(filled[s]);
                    res.CellSpots.Add(new string[] { spotsAt[s][0], spotsAt[s][1], filled[s] ?? "" });
                }
                results.Add(res);
            }
            return results;
        }

        public static List<BsResult> SearchAny(string weaponType, Dictionary<string, int> req, int maxResults, bool stopAtFirst, Func<bool> stop, out int total)
        {
            total = 0;
            List<BsResult> results = new List<BsResult>();
            if (req.Count == 0) return results;
            List<string> keys = new List<string>();
            Dictionary<string, List<BsWeapon>> byKey = new Dictionary<string, List<BsWeapon>>();
            foreach (BsWeapon w in Weapons)
            {
                if (w.Type != weaponType || w.Name.StartsWith("Recruit's", StringComparison.Ordinal)) continue;
                if (OwnedOnly && BsOwned.Known && BsOwned.State(WeaponId(w)) < 0) continue;
                string[] s = new string[] { w.Slot1 ?? "", w.Slot2 ?? "" };
                Array.Sort(s, StringComparer.Ordinal);
                List<string> perks = new List<string>();
                foreach (string p in w.Perks) if (req.ContainsKey(p)) perks.Add(p);
                perks.Sort(StringComparer.Ordinal);
                string key = s[0] + "|" + s[1] + "|" + string.Join(",", perks.ToArray());
                List<BsWeapon> g;
                if (!byKey.TryGetValue(key, out g)) { g = new List<BsWeapon>(); byKey[key] = g; keys.Add(key); }
                g.Add(w);
            }
            List<BsResult> all = new List<BsResult>();
            foreach (string key in keys)
            {
                List<BsWeapon> g = byKey[key];
                BsOwned.OwnedFirst(g, WeaponId);
                if (stop != null && stop()) { total = 0; return results; }
                int t;
                List<BsResult> found = Search(g[0], null, req, maxResults, stopAtFirst, stop, out t);
                if (stopAtFirst && t > 0) { total = 1; return results; }
                total += t;
                foreach (BsResult r in found) { r.Weapon = g[0]; all.Add(r); }
            }
            int[] order = new int[all.Count];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            Array.Sort(order, (Comparison<int>)delegate(int x, int y)
            {
                int c = all[y].Free.CompareTo(all[x].Free);
                return c != 0 ? c : x.CompareTo(y);
            });
            for (int i = 0; i < order.Length && (maxResults <= 0 || i < maxResults); i++) results.Add(all[order[i]]);
            return results;
        }
    }
}
