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
    partial class SettingsWindow : Form
    {
        static readonly string[] StatWeaponNames = new string[] { "Hammer", "Axe", "Sword", "Chain Blades", "War Pike", "Repeaters", "Aether Strikers" };
        static readonly string[] StatWeaponIcons = new string[] { "RecruitsHammer", "RecruitsAxe", "RecruitsSword", "RecruitsChainBlades", "RecruitsWarPike", "RecruitsRepeaters", "RecruitsStrikers" };

        Image StatTabIcon(string key)
        {
            for (int i = 0; i < HuntStats.Weapons.Length; i++)
                if (HuntStats.Weapons[i] == key) return BsImage("weapons/generic/" + StatWeaponIcons[i] + ".png");
            return null;
        }
        static readonly string[] StatRowGroups = new string[]
        {
            "Damage", "Damage", "Damage", "Damage", "Damage", "Damage",
            "Combat Effects", "Combat Effects", "Combat Effects", "Combat Effects", "Combat Effects",
            "Hunt Performance", "Hunt Performance", "Hunt Performance", "Hunt Performance", "Hunt Performance", "Hunt Performance", "Hunt Performance",
            "Hunt Performance", "Hunt Performance", "Hunt Performance", "Hunt Performance"
        };
        static readonly string[][] StatRowKeys = new string[][]
        {
            new string[] { "damage" },
            new string[] { "biggest_hit" },
            new string[] { "part_damage" },
            new string[] { "core_damage" },
            new string[] { "stagger_damage" },
            new string[] { "wound_damage" },
            new string[] { "parts_broken" },
            new string[] { "interrupts" },
            new string[] { "staggers" },
            new string[] { "wounds" },
            new string[] { "procs" },
            new string[] { "kills" },
            new string[] { "most_slain" },
            new string[] { "most_weapon" },
            new string[] { "fauna_kills" },
            new string[] { "gatherables" },
            new string[] { "patrol_chests" },
            new string[] { "perfect_dodges" },
            new string[] { "heal_received" },
            new string[] { "damage_taken" },
            new string[] { "deaths" },
            new string[] { "bounties" }
        };
        static readonly string[] StatNames = new string[]
        {
            "Total Damage Dealt", "Biggest Hit", "Part Damage", "Core Damage", "Stagger Damage", "Wound Damage",
            "Parts Broken", "Interrupts", "Staggers", "Wounds", "Status Effects Inflicted",
            "Behemoths Slain", "Most Slain Behemoth", "Most Used Weapon", "Fauna Slain", "Gatherables Collected", "Patrol Chests Opened", "Perfect Dodges", "Healing Received", "Damage Taken", "Deaths", "Bounties Completed"
        };
        static readonly string[] StatKeys = AllStatKeys();

        string KillName(string journalId)
        {
            return behemothNames.Name(journalId) ?? journalId;
        }

        Dictionary<string, double> KillsByBehemoth()
        {
            Dictionary<string, double> result = new Dictionary<string, double>();
            foreach (KeyValuePair<string, double> kv in stats.Kills(statsTab))
            {
                string name = BehemothNames.JournalId(kv.Key) ?? "Other";
                double cur;
                result.TryGetValue(name, out cur);
                result[name] = cur + kv.Value;
            }
            return result;
        }

        bool killsOpen;

        string MostUsedWeapon()
        {
            string best = null;
            double bestCount = 0;
            for (int i = 0; i < HuntStats.Weapons.Length; i++)
            {
                double c = stats.Value(HuntStats.Weapons[i], "kills");
                if (c > bestCount) { best = StatWeaponNames[i]; bestCount = c; }
            }
            return best == null ? "-" : best;
        }

        string MostSlain()
        {
            Dictionary<string, double> kills = KillsByBehemoth();
            string best = null;
            double bestCount = 0;
            foreach (string n in BehemothNames.JournalOrder)
            {
                double c;
                if (kills.TryGetValue(n, out c) && c > bestCount) { best = n; bestCount = c; }
            }
            return best == null ? "-" : KillName(best) + " (" + FormatStat(bestCount) + ")";
        }

        bool IsTextStat(string key) { return key == "most_weapon" || key == "most_slain"; }

        string StatText(string tab, string key)
        {
            if (key == "most_slain") return MostSlain();
            if (key == "most_weapon") return MostUsedWeapon();
            return FormatStat(stats.Value(tab, key));
        }

        static string[] AllStatKeys()
        {
            List<string> keys = new List<string>();
            foreach (string[] row in StatRowKeys) keys.AddRange(row);
            return keys.ToArray();
        }

        static readonly string[] ProcKeys = new string[] { "procs_blaze", "procs_frost", "procs_shock", "procs_terra" };
        static readonly string[] ProcNames = new string[] { "Blaze", "Frost", "Shock", "Terra" };

        string ProcsTip(string tab)
        {
            StringBuilder sb = new StringBuilder("Status Effects");
            for (int i = 0; i < ProcKeys.Length; i++)
            {
                sb.Append("\n");
                sb.Append(ProcNames[i]).Append("\t").Append(FormatStat(stats.Value(tab, ProcKeys[i])));
            }
            return sb.ToString();
        }

        string BiggestTip()
        {
            List<KeyValuePair<double, string>> hits = new List<KeyValuePair<double, string>>();
            foreach (string w in stats.Tabs())
            {
                double v = stats.Value(w, "biggest_hit");
                if (v > 0) hits.Add(new KeyValuePair<double, string>(v, StatTabName(w)));
            }
            if (hits.Count == 0) return null;
            hits.Sort(delegate(KeyValuePair<double, string> a, KeyValuePair<double, string> b) { return b.Key.CompareTo(a.Key); });
            StringBuilder sb = new StringBuilder("Biggest Hit");
            foreach (KeyValuePair<double, string> h in hits) sb.Append("\n").Append(h.Value).Append("\t").Append(FormatStat(h.Key));
            return sb.ToString();
        }

        void UpdateStatsNav()
        {
            if (section != StatsPage) return;
            if (IsHandleCreated) BeginInvoke((MethodInvoker)delegate { ShowSection(StatsPage); });
            else ShowSection(StatsPage);
        }

        void AddStatsIntro()
        {
            Label what = MakeLabel("Lifetime stats per weapon. Starts next hunt.", FBody, FontStyle.Regular, CText);
            what.Tag = "wrap";
            what.Margin = new Padding(Px(4), 0, 0, Px(16));
            list.Controls.Add(what);
            Button on = MakeButton("Turn On Hunt Stats", Px(170));
            on.ForeColor = CText;
            on.FlatAppearance.BorderColor = CGold;
            on.Margin = new Padding(0, 0, 0, Px(12));
            on.Click += delegate
            {
                SettingDef d = FindDef("hunt_stats");
                if (d == null) return;
                Change(d, "true");
                SaveNow();
            };
            list.Controls.Add(on);
        }

        bool LoadStats()
        {
            bool renamed = behemothNames.Refresh();
            try { return stats.Refresh() || renamed; }
            catch (Exception e)
            {
                if (Log != null) Log("Couldn't read hunt-stats.ini: " + e.Message);
                return false;
            }
        }

        static string StatTabName(string key)
        {
            if (key == "All") return "Lifetime";
            for (int i = 0; i < HuntStats.Weapons.Length; i++) if (HuntStats.Weapons[i] == key) return StatWeaponNames[i];
            if (string.Equals(key, "Unknown", StringComparison.OrdinalIgnoreCase)) return "Unknown Weapon";
            return key;
        }

        bool HasStats(string tab)
        {
            foreach (string k in StatKeys) if (stats.Value(tab, k) > 0) return true;
            return false;
        }

        void AddStatsPage()
        {
            LoadStats();
            statsCanvas = NewStatsCanvas();
            FillStatsCanvas(statsCanvas);
            list.Controls.Add(statsCanvas);
        }

        void ResetStats()
        {
            DialogResult r = Ask("Reset all stats?\n\nThis can't be undone.", "Reset Stats", MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (r != DialogResult.Yes) return;
            try
            {
                if (!stats.Reset())
                {
                    SetStatus("Hunt stats are being saved by the game. Try again in a moment", false);
                    return;
                }
                statsTab = "All";
                ShowSection(StatsPage);
                SetStatus("Hunt stats reset", false);
                if (Log != null) Log("Hunt stats were reset from the settings window");
            }
            catch (Exception e)
            {
                SetStatus("Could not reset the stats: " + e.Message, false);
            }
        }

        static string ShortStat(double v)
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            double a = Math.Abs(v);
            if (a >= 999950000) return (v / 1e9).ToString("0.#", c) + "B";
            if (a >= 999950) return (v / 1e6).ToString("0.#", c) + "M";
            if (a >= 10000) return (v / 1e3).ToString("0.#", c) + "K";
            return FormatStat(v);
        }

        static string FormatStat(double v)
        {
            return Math.Round(v).ToString("#,0", CultureInfo.InvariantCulture);
        }

        void RefreshStats(bool force)
        {
            if (!KeyOn("hunt_stats")) return;
            if (!LoadStats() && !force) return;
            if (statsCanvas == null || statsCanvas.IsDisposed) { ShowSection(StatsPage); return; }
            RedrawStats();
        }

        StatsCanvas NewStatsCanvas()
        {
            StatsCanvas sc = new StatsCanvas(this);
            sc.TabClick = delegate(string key)
            {
                if (statsTab == key) return;
                statsTab = key;
                RedrawStats();
            };
            sc.KillsClick = delegate
            {
                killsOpen = !killsOpen;
                RedrawStats();
            };
            return sc;
        }

        void RedrawStats()
        {
            if (statsCanvas == null || statsCanvas.IsDisposed) return;
            FillStatsCanvas(statsCanvas);
            LayoutRows();
        }

        void FillStatsCanvas(StatsCanvas sc)
        {
            List<string> keys = new List<string>();
            keys.Add("All");
            keys.AddRange(stats.Tabs());
            if (!keys.Contains(statsTab)) statsTab = "All";
            sc.Clear();
            foreach (string k in keys) sc.AddTab(k, StatTabName(k), StatTabIcon(k), k == statsTab);
            string group = null;
            bool killsPending = false;
            for (int i = 0; i < StatRowKeys.Length; i++)
            {
                if (StatRowGroups[i] != group)
                {
                    if (killsPending) { AddKillItems(sc); killsPending = false; }
                    sc.AddHeading(StatRowGroups[i].ToUpperInvariant(), FHead, group == null);
                    group = StatRowGroups[i];
                }
                string key = StatRowKeys[i][0];
                if (key == "most_weapon" && statsTab != "All") continue;
                bool isKills = key == "kills";
                string title = isKills ? StatNames[i] + (killsOpen ? "  \u25BE" : "  \u25B8") : StatNames[i];
                string tip = key == "procs" ? ProcsTip(statsTab) : key == "biggest_hit" ? BiggestTip() : null;
                double num = IsTextStat(key) ? double.NaN : stats.Value(statsTab, key);
                sc.AddStat(key, title, StatText(statsTab, key), num, StatColor(key), tip, isKills, isKills && killsOpen);
                if (isKills && killsOpen) killsPending = true;
            }
            if (killsPending) AddKillItems(sc);
            if (!HasStats(statsTab))
                sc.AddNote(statsTab == "All"
                    ? "No stats yet."
                    : "No stats yet for " + StatTabName(statsTab) + ".");
        }

        void AddKillItems(StatsCanvas sc)
        {
            Dictionary<string, double> kills = KillsByBehemoth();
            List<string> names = new List<string>();
            foreach (string n in BehemothNames.JournalOrder) if (kills.ContainsKey(n)) names.Add(n);
            if (kills.ContainsKey("Other")) names.Add("Other");
            if (names.Count == 0) { sc.AddKillNone("No behemoth kills recorded yet."); return; }
            string best = null;
            foreach (string n in names) if (n != "Other" && (best == null || kills[n] > kills[best])) best = n;
            foreach (string n in names) sc.AddKill(KillName(n), FormatStat(kills[n]), n == "Other" ? null : BsImage("behemoths/" + n + ".png"), n == best);
        }

        class ScItem
        {
            public int Kind;
            public string Key, Text, Value, Tip, Shown, ShownTip;
            public double Num = double.NaN;
            public float Pt;
            public Color Color;
            public Image Pic;
            public bool On, Clickable, First;
            public Rectangle Bounds, NameRect, ValueRect;
        }

        class StatsCanvas : Control
        {
            const int KTab = 0, KHead = 1, KStat = 2, KKill = 3, KNone = 4, KNote = 5;
            const TextFormatFlags OneLine = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            const TextFormatFlags Wrap = TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak;

            readonly SettingsWindow win;
            readonly List<ScItem> items = new List<ScItem>();
            ScItem hot, down;
            string tip;
            public Action<string> TabClick;
            public Action KillsClick;

            public StatsCanvas(SettingsWindow win)
            {
                this.win = win;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                SetStyle(ControlStyles.Selectable, false);
                BackColor = CBg;
                Margin = Padding.Empty;
            }

            public void Clear()
            {
                items.Clear();
                hot = null;
                down = null;
                Cursor = Cursors.Default;
                if (tip != null) { tip = null; win.HideChipTip(); }
            }

            ScItem Add(int kind, string key, string text)
            {
                ScItem it = new ScItem();
                it.Kind = kind;
                it.Key = key;
                it.Text = text;
                items.Add(it);
                return it;
            }

            public void AddTab(string key, string text, Image pic, bool on)
            {
                ScItem it = Add(KTab, key, text);
                it.Pic = pic;
                it.On = on;
                it.Clickable = true;
            }

            public void AddHeading(string text, float pt, bool first)
            {
                ScItem it = Add(KHead, null, text);
                it.Pt = pt;
                it.First = first;
            }

            public void AddStat(string key, string title, string value, double num, Color c, string tipText, bool clickable, bool on)
            {
                ScItem it = Add(KStat, key, title);
                it.Value = value;
                it.Num = num;
                it.Color = c;
                it.Tip = tipText;
                it.Clickable = clickable;
                it.On = on;
            }

            public void AddKill(string name, string value, Image pic, bool top)
            {
                ScItem it = Add(KKill, null, name);
                it.Value = value;
                it.Pic = pic;
                it.On = top;
            }

            public void AddKillNone(string text) { Add(KNone, null, text); }

            public void AddNote(string text) { Add(KNote, null, text); }

            static Size Measure(string text, Font f) { return TextRenderer.MeasureText(text, f, new Size(int.MaxValue, int.MaxValue), OneLine); }

            static Size MeasureWrap(string text, Font f, int w) { return TextRenderer.MeasureText(text, f, new Size(Math.Max(1, w), int.MaxValue), Wrap); }

            Font NameFont(ScItem it) { return Ui.UiFont(FSmall, FontStyle.Bold); }

            Font ValueFont(ScItem it) { return Ui.UiFont(double.IsNaN(it.Num) ? FTitle : FStat, FontStyle.Bold); }

            void FitValue(ScItem it, Font f, int maxW)
            {
                it.Shown = it.Value;
                it.ShownTip = it.Tip;
                if (double.IsNaN(it.Num)) return;
                string full = FormatStat(it.Num);
                if (TextRenderer.MeasureText(full, f).Width <= maxW) { it.Shown = full; return; }
                it.Shown = ShortStat(it.Num);
                if (it.Clickable) return;
                it.ShownTip = it.Tip == null ? full : full + "\n" + it.Tip;
            }

            public void LayoutAt(int w)
            {
                w = Math.Max(Px(300), w);
                int y = 0, gap = Px(8), i = 0;
                while (i < items.Count)
                {
                    ScItem it = items[i];
                    if (it.Kind == KTab)
                    {
                        int tg = Px(8), th = Px(32), tabW = Math.Max(Px(60), (w - 3 * tg) / 4), col = 0;
                        for (; i < items.Count && items[i].Kind == KTab; i++)
                        {
                            if (col == 4) { col = 0; y += th + tg; }
                            items[i].Bounds = new Rectangle(col * (tabW + tg), y, tabW, th);
                            col++;
                        }
                        y += th + Px(16);
                        continue;
                    }
                    if (it.Kind == KHead)
                    {
                        if (!it.First) y += Px(16);
                        int h = Measure(it.Text, Ui.UiFont(it.Pt, FontStyle.Bold)).Height;
                        it.Bounds = new Rectangle(0, y, w, h);
                        it.NameRect = new Rectangle(Px(4), y, w - Px(4), h);
                        y += h + Px(8);
                        i++;
                        continue;
                    }
                    if (it.Kind == KStat)
                    {
                        int cols = Math.Max(1, (w + gap) / (Px(150) + gap));
                        int side = Math.Max(Px(90), (w - (cols - 1) * gap) / cols);
                        int end = i;
                        while (end < items.Count && items[end].Kind == KStat) end++;
                        int tileH = 0;
                        Size[] ns = new Size[end - i], vs = new Size[end - i];
                        for (int k = i; k < end; k++)
                        {
                            ScItem t = items[k];
                            Font vf = ValueFont(t);
                            FitValue(t, vf, side - Px(24));
                            ns[k - i] = MeasureWrap(t.Text, NameFont(t), side - Px(24));
                            vs[k - i] = double.IsNaN(t.Num) ? MeasureWrap(t.Shown, vf, side - Px(24)) : Measure(t.Shown, vf);
                            tileH = Math.Max(tileH, ns[k - i].Height + vs[k - i].Height + Px(12) + Px(24));
                        }
                        tileH = Math.Min(side, Math.Max(Px(64), tileH));
                        int col = 0;
                        for (int k = i; k < end; k++)
                        {
                            if (col == cols) { col = 0; y += tileH + gap; }
                            ScItem t = items[k];
                            int x = col * (side + gap);
                            t.Bounds = new Rectangle(x, y, side, tileH);
                            Size n = ns[k - i], v = vs[k - i];
                            t.NameRect = new Rectangle(x + (side - n.Width) / 2, y + Px(12), n.Width, n.Height);
                            t.ValueRect = new Rectangle(x + (side - v.Width) / 2, y + tileH - v.Height - Px(12), v.Width, v.Height);
                            col++;
                        }
                        y += tileH + gap;
                        i = end;
                        continue;
                    }
                    if (it.Kind == KKill)
                    {
                        int kw = w - Px(24), cols = Math.Max(1, (kw + gap) / (Px(200) + gap));
                        int cw = (kw - (cols - 1) * gap) / cols, ch = Px(56), col = 0;
                        for (; i < items.Count && items[i].Kind == KKill; i++)
                        {
                            if (col == cols) { col = 0; y += ch + gap; }
                            items[i].Bounds = new Rectangle(Px(24) + col * (cw + gap), y, cw, ch);
                            col++;
                        }
                        y += ch + gap;
                        continue;
                    }
                    int left = it.Kind == KNone ? Px(24) : Px(4);
                    if (it.Kind == KNote) y += Px(4);
                    int tw = Math.Max(Px(100), w - Px(4) - left);
                    Size s = MeasureWrap(it.Text, Ui.UiFont(FSmall), tw);
                    it.Bounds = new Rectangle(left, y, tw, s.Height);
                    y += s.Height + (it.Kind == KNone ? Px(8) : Px(4));
                    i++;
                }
                Size want = new Size(w, Math.Max(1, y));
                if (Size != want) Size = want;
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(CBg);
                Rectangle clip = win.ShownPart(this, e.ClipRectangle);
                foreach (ScItem it in items)
                {
                    if (!it.Bounds.IntersectsWith(clip)) continue;
                    switch (it.Kind)
                    {
                        case KTab: PaintTab(g, it); break;
                        case KHead:
                            TextRenderer.DrawText(g, it.Text, Ui.UiFont(it.Pt, FontStyle.Bold), it.NameRect.Location, CGold, OneLine);
                            break;
                        case KStat: PaintStat(g, it); break;
                        case KKill: PaintKill(g, it); break;
                        default:
                            TextRenderer.DrawText(g, it.Text, Ui.UiFont(FSmall), it.Bounds, CSub, Wrap);
                            break;
                    }
                }
            }

            static void PaintCardAt(Graphics g, Rectangle b, int radius, Color fill, Color edge)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath path = RoundedRect(new Rectangle(b.X, b.Y, b.Width - 1, b.Height - 1), radius))
                {
                    using (SolidBrush f = new SolidBrush(fill)) g.FillPath(f, path);
                    using (Pen p = new Pen(edge)) g.DrawPath(p, path);
                }
            }

            void PaintTab(Graphics g, ScItem it)
            {
                bool isHot = it == hot;
                Color baseFill = it.On ? CGoldBg : CBtn, edge = it.On ? CGold : CBorder;
                Color fill = !isHot ? baseFill : it.On ? Mix(baseFill, Color.White, 0.06) : CBtnHover;
                if (isHot && it == down && (Control.MouseButtons & MouseButtons.Left) != 0)
                    fill = Mix(fill, Color.White, 0.12);
                Rectangle r = it.Bounds;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath path = RoundedRect(new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), RMd))
                {
                    using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, path);
                    using (Pen pen = new Pen(edge)) g.DrawPath(pen, path);
                }
                Font f = Ui.UiFont(FBody, it.On ? FontStyle.Bold : FontStyle.Regular);
                Color tc = CText;
                int ts = TextRenderer.MeasureText(g, it.Text, f, new Size(Px(1000), r.Height), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
                int iw = it.Pic != null && Px(28) + ts <= r.Width - Px(16) ? Px(28) : 0;
                int x = r.X + Math.Max(Px(8), (r.Width - (iw + ts)) / 2);
                if (iw > 0)
                {
                    int s = Px(20);
                    DrawFit(g, it.Pic, new Rectangle(x, r.Y + (r.Height - s) / 2, s, s), null);
                }
                TextRenderer.DrawText(g, it.Text, f, new Rectangle(x + iw, r.Y, Math.Max(1, r.Right - x - iw - Px(8)), r.Height), tc,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | OneLine | TextFormatFlags.EndEllipsis);
            }

            void PaintKill(Graphics g, ScItem it)
            {
                Rectangle r = it.Bounds;
                PaintCardAt(g, r, RMd, CRow, it.On ? CGold : CBorder);
                int s = Px(40), tx = r.X + Px(8) + s + Px(8), half = r.Height / 2;
                if (it.Pic != null) DrawFit(g, it.Pic, new Rectangle(r.X + Px(8), r.Y + (r.Height - s) / 2, s, s), null);
                int tw = Math.Max(1, r.Right - tx - Px(8));
                TextRenderer.DrawText(g, it.Text, Ui.UiFont(FSmall), new Rectangle(tx, r.Y, tw, half), CSub, OneLine | TextFormatFlags.Bottom | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, it.Value, Ui.UiFont(FBody, FontStyle.Bold), new Rectangle(tx, r.Y + half, tw, half), CGold, OneLine | TextFormatFlags.EndEllipsis);
            }

            void PaintStat(Graphics g, ScItem it)
            {
                Color fill = it.On ? CGoldBg : CRow;
                if (it == hot && it.Clickable) fill = Mix(fill, Color.White, 0.06);
                PaintCardAt(g, it.Bounds, RLg, fill, it.On ? CGold : CBorder);
                Font nf = NameFont(it), vf = ValueFont(it);
                TextRenderer.DrawText(g, it.Text, nf, it.NameRect, CSub, Wrap | TextFormatFlags.HorizontalCenter);
                TextFormatFlags vflags = double.IsNaN(it.Num) ? Wrap | TextFormatFlags.HorizontalCenter : OneLine | TextFormatFlags.HorizontalCenter;
                TextRenderer.DrawText(g, it.Shown, vf, it.ValueRect, it.Color, vflags);
            }

            ScItem HitAt(Point pt)
            {
                foreach (ScItem it in items)
                    if ((it.Kind == KTab || it.Kind == KStat) && it.Bounds.Contains(pt)) return it;
                return null;
            }

            void SetHot(ScItem it)
            {
                if (it == hot) return;
                if (hot != null && (hot.Kind == KTab || hot.Clickable)) Invalidate(hot.Bounds);
                hot = it;
                if (hot != null && (hot.Kind == KTab || hot.Clickable)) Invalidate(hot.Bounds);
                Cursor = it != null && it.Clickable ? Cursors.Hand : Cursors.Default;
                tip = it == null ? null : it.Kind == KStat ? it.ShownTip : null;
                win.HideChipTip();
                if (tip == null) return;
                bool shortened = tip != it.Tip;
                win.ShowChipTipSoon(this, it.Bounds, tip, shortened && it.Tip == null);
                if (shortened) win.chipTipColor = it.Color;
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                SetHot(HitAt(e.Location));
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                SetHot(null);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left) return;
                ScItem it = HitAt(e.Location);
                SetHot(it);
                down = it != null && it.Clickable ? it : null;
                if (down != null && down.Kind == KTab) Invalidate(down.Bounds);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (e.Button != MouseButtons.Left) return;
                ScItem d = down;
                down = null;
                if (d == null) return;
                if (d.Kind == KTab) Invalidate(d.Bounds);
                ScItem at = HitAt(e.Location);
                SetHot(at);
                if (at != d) return;
                if (d.Kind == KTab)
                {
                    string key = d.Key;
                    if (TabClick != null) win.BeginInvoke((MethodInvoker)delegate { if (!IsDisposed) TabClick(key); });
                }
                else if (KillsClick != null) win.BeginInvoke((MethodInvoker)delegate { if (!IsDisposed) KillsClick(); });
            }
        }

        internal const string BuildPage = "Build Search";
        const string BuildSettings = "Build Search Settings";
        int bsExtra;
    }
}
