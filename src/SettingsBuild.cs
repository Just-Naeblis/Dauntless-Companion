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
        static string NavLabel(string section)
        {
            if (section == StatsPage) return "Hunt Stats";
            if (section == BuildPage) return "Find Builds";
            return section;
        }

        int BuildsShown()
        {
            foreach (SettingDef d in defs)
            {
                if (d.Key != "build_count") continue;
                double v;
                if (double.TryParse(Value(d), NumberStyles.Float, Inv, out v)) return Math.Max(1, Math.Min(25, (int)Math.Round(v)));
            }
            return 5;
        }
        string bsType = "Axe", bsWeapon = "", bsBond;
        readonly Dictionary<string, string[]> bsTypeMemory = new Dictionary<string, string[]>();
        string bsLantern = "", bsOmnicell = "";
        readonly string[] bsParts = new string[] { "", "", "" };
        readonly string[] bsArmour = new string[] { "", "", "", "" };
        void SyncOwned()
        {
            BsOwned.Refresh();
            BuildSearch.OwnedOnly = KeyOn("owned_only");
            BuildSearch.FixedArmour = bsArmour;
        }

        bool bsAllRanks
        {
            get
            {
                SettingDef d = FindDef("cell_ranks");
                return d != null && SettingSchema.Normalize(d, Value(d)) == "all";
            }
        }
        string BsRanksText(BsPerk p, int width, int current)
        {
            List<string> rows = new List<string>();
            int[] ranks = bsAllRanks ? new int[] { 1, 2, 3, 4, 5, 6 } : new int[] { 3, 6 };
            foreach (int r in ranks)
            {
                string t = p.RankText(r);
                if (string.IsNullOrEmpty(t)) continue;
                rows.Add(BsWrap("+" + r + (r == current ? " (yours)" : "") + ": " + t, width));
            }
            return string.Join("\n\n", rows.ToArray());
        }
        readonly Dictionary<string, int> bsReq = new Dictionary<string, int>();
        readonly Dictionary<string, int> bsAuto = new Dictionary<string, int>();
        readonly Dictionary<string, int> bsAutoWeapon = new Dictionary<string, int>();
        readonly Dictionary<string, int> bsAutoArmor = new Dictionary<string, int>();

        void UpdateAutoPerks()
        {
            bsAuto.Clear();
            bsAutoWeapon.Clear();
            bsAutoArmor.Clear();
            BsWeapon w = BuildSearch.FindWeapon(bsWeapon);
            BsWeapon bond = string.IsNullOrEmpty(bsBond) ? null : BuildSearch.FindWeapon(bsBond);
            List<string> given = new List<string>();
            if (w != null) given.AddRange(w.Perks);
            if (w != null && w.Legendary && bond != null) given.AddRange(bond.Perks);
            List<string> armorGiven = new List<string>();
            for (int pc = 0; pc < bsArmour.Length; pc++)
            {
                if (string.IsNullOrEmpty(bsArmour[pc])) continue;
                foreach (BsArmour a in BuildSearch.Armours)
                    if (a.Piece == BuildSearch.Pieces[pc] && a.Name == bsArmour[pc]) { if (!string.IsNullOrEmpty(a.Perk)) armorGiven.Add(a.Perk); break; }
            }
            foreach (string p in given) AddAuto(bsAutoWeapon, p);
            foreach (string p in armorGiven) AddAuto(bsAutoArmor, p);
            foreach (string p in given) AddAuto(bsAuto, p);
            foreach (string p in armorGiven) AddAuto(bsAuto, p);
            foreach (KeyValuePair<string, int> kv in bsAuto)
            {
                int u;
                if (!bsReq.TryGetValue(kv.Key, out u)) continue;
                u = Math.Min(u, 2 - kv.Value);
                if (u <= 0) bsReq.Remove(kv.Key); else bsReq[kv.Key] = u;
            }
        }

        static void AddAuto(Dictionary<string, int> d, string perk)
        {
            int v;
            d.TryGetValue(perk, out v);
            d[perk] = Math.Min(2, v + 1);
        }

        static string GivesText(string who, Dictionary<string, int> d)
        {
            if (d.Count == 0) return "";
            List<string> parts = new List<string>();
            foreach (KeyValuePair<string, int> kv in d) parts.Add("+" + (kv.Value * 3) + " " + kv.Key);
            return " (" + who + " gives " + string.Join(", ", parts.ToArray()) + ")";
        }

        int AutoOf(string perk) { int v; bsAuto.TryGetValue(perk, out v); return v; }
        string AutoFrom(string perk)
        {
            bool wp = bsAutoWeapon.ContainsKey(perk), ar = bsAutoArmor.ContainsKey(perk);
            return wp && ar ? "weapon and armor" : ar ? "armor" : "weapon";
        }

        int UserOf(string perk) { int v; bsReq.TryGetValue(perk, out v); return v; }
        int TotalOf(string perk) { return Math.Min(2, AutoOf(perk) + UserOf(perk)); }

        Dictionary<string, int> BuildReq()
        {
            Dictionary<string, int> req = new Dictionary<string, int>();
            foreach (KeyValuePair<string, int> kv in bsAuto) req[kv.Key] = TotalOf(kv.Key);
            foreach (KeyValuePair<string, int> kv in bsReq) req[kv.Key] = TotalOf(kv.Key);
            return req;
        }
        readonly Dictionary<string, FbItem> bsChips = new Dictionary<string, FbItem>();
        FlowLayoutPanel bsResults;
        volatile int bsGen;
        Dictionary<string, int> bsRoom;
        int bsRoomGen = -1;
        volatile int bsResultGen;
        int bsShownGen;

        class BsItem
        {
            public string Name, Text;
            public BsItem(string name, string text) { Name = name; Text = text; }
            public override string ToString() { return Text; }
        }

        void ClearBuildSearch()
        {
            bsReq.Clear();
            bsWeapon = "";
            bsBond = null;
            bsLantern = "";
            bsOmnicell = "";
            for (int i = 0; i < bsParts.Length; i++) bsParts[i] = "";
            for (int i = 0; i < bsArmour.Length; i++) bsArmour[i] = "";
            bsTypeMemory.Clear();
            RefreshSection();
        }

        void SetFindButtons()
        {
            findCanvas.SetBtnEnabled(bsReq.Count > 0);
            bsClearAll.Enabled = bsReq.Count > 0 || !string.IsNullOrEmpty(bsWeapon) || !string.IsNullOrEmpty(bsBond) || !string.IsNullOrEmpty(bsLantern) || !string.IsNullOrEmpty(bsOmnicell)
                || Array.Exists(bsParts, s => !string.IsNullOrEmpty(s)) || Array.Exists(bsArmour, s => !string.IsNullOrEmpty(s));
        }

        void ClearBuildPerks()
        {
            bsReq.Clear();
            RefreshSection();
        }

        static string BsFamily(BsWeapon w)
        {
            if (w == null || string.IsNullOrEmpty(w.Icon)) return "";
            int k = w.Icon.LastIndexOf('/');
            return k < 0 ? "" : w.Icon.Substring(0, k).ToLowerInvariant();
        }

        static BsWeapon BsSibling(BsWeapon w, string type)
        {
            string fam = BsFamily(w);
            if (fam == "") return null;
            foreach (BsWeapon o in BuildSearch.Weapons)
                if (o.Type == type && o.Legendary == w.Legendary && o.Exotic == w.Exotic && o.Element == w.Element && BsFamily(o) == fam) return o;
            return null;
        }

        void UpdateBuildNav()
        {
            if (section != BuildPage) return;
            if (IsHandleCreated) BeginInvoke((MethodInvoker)delegate { RefreshSection(); });
            else ShowSection(BuildPage);
        }

        static string BsSlotName(string s)
        {
            return string.IsNullOrEmpty(s) ? "none" : s;
        }

        class DarkColors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return CPanel; } }
            public override Color ImageMarginGradientBegin { get { return CPanel; } }
            public override Color ImageMarginGradientMiddle { get { return CPanel; } }
            public override Color ImageMarginGradientEnd { get { return CPanel; } }
            public override Color MenuBorder { get { return CGold; } }
            public override Color MenuItemBorder { get { return CBtnHover; } }
            public override Color MenuItemSelected { get { return CBtnHover; } }
            public override Color MenuItemSelectedGradientBegin { get { return CBtnHover; } }
            public override Color MenuItemSelectedGradientEnd { get { return CBtnHover; } }
            public override Color SeparatorDark { get { return CBorder; } }
            public override Color SeparatorLight { get { return CBorder; } }
        }

        class DarkMenuRenderer : ToolStripProfessionalRenderer
        {
            public DarkMenuRenderer() : base(new DarkColors()) { RoundedEdges = false; }
            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = e.Item.ForeColor;
                base.OnRenderItemText(e);
            }
            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
            {
                Rectangle a = e.ArrowRectangle;
                float s = Ui.PxF(14f);
                DrawGlyph(e.Graphics, e.Direction == ArrowDirection.Down ? "chevron-down" : e.Direction == ArrowDirection.Up ? "chevron-up" : "chevron-right", new RectangleF(a.X + (a.Width - s) / 2f, a.Y + (a.Height - s) / 2f, s, s), CText);
            }
        }

        void OpenListDrop(Control anchor, List<BsItem> items, string current, int width, Action<string> picked)
        {
            if (DropJustClosed(anchor)) return;
            ListBox lb = new ListBox();
            lb.BorderStyle = BorderStyle.None;
            lb.DrawMode = DrawMode.OwnerDrawFixed;
            lb.IntegralHeight = false;
            lb.ItemHeight = Px(26);
            lb.BackColor = CPanel;
            lb.ForeColor = CText;
            lb.Font = Ui.UiFont(FBody);
            int widest = Px(width);
            int currentIndex = -1;
            Font bold = Ui.UiFont(FBody, FontStyle.Bold);
            foreach (BsItem it in items)
            {
                if (it.Name == current) currentIndex = lb.Items.Count;
                lb.Items.Add(it);
                widest = Math.Max(widest, TextRenderer.MeasureText(it.Text, bold).Width + Px(40));
            }
            int hot = -1;
            lb.DrawItem += delegate(object o, DrawItemEventArgs e)
            {
                if (e.Index < 0) return;
                BsItem it = (BsItem)lb.Items[e.Index];
                bool on = e.Index == hot || (e.State & DrawItemState.Selected) != 0;
                using (SolidBrush fill = new SolidBrush(on ? CBtnHover : e.Index == currentIndex ? CGoldBg : CPanel)) e.Graphics.FillRectangle(fill, e.Bounds);
                Rectangle tr = new Rectangle(e.Bounds.X + Px(12), e.Bounds.Y, e.Bounds.Width - Px(16), e.Bounds.Height);
                TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
                bool isCur = e.Index == currentIndex;
                TextRenderer.DrawText(e.Graphics, it.Text, Ui.UiFont(FBody, isCur ? FontStyle.Bold : FontStyle.Regular), tr, CText, flags);
            };
            lb.MouseMove += delegate(object o, MouseEventArgs e)
            {
                int i = lb.IndexFromPoint(e.Location);
                if (i == hot) return;
                int old = hot;
                hot = i;
                if (old >= 0 && old < lb.Items.Count) lb.Invalidate(lb.GetItemRectangle(old));
                if (hot >= 0 && hot < lb.Items.Count) lb.Invalidate(lb.GetItemRectangle(hot));
            };
            lb.HandleCreated += delegate { try { SetWindowTheme(lb.Handle, "DarkMode_Explorer", null); } catch { } };
            int h = Math.Min(items.Count * lb.ItemHeight, Px(440));
            lb.Size = new Size(widest + Dpi.ScrollBarW(Ui.MonitorDpi), h);

            ToolStripControlHost host = new ToolStripControlHost(lb);
            host.AutoSize = false;
            host.Margin = Padding.Empty;
            host.Padding = Padding.Empty;
            host.Size = lb.Size;
            ToolStripDropDown dd = new ToolStripDropDown();
            dd.Padding = new Padding(1);
            dd.BackColor = CGold;
            dd.Items.Add(host);
            Action<int> choose = delegate(int i)
            {
                if (i < 0 || i >= lb.Items.Count) return;
                BsItem it = (BsItem)lb.Items[i];
                dd.Close();
                if (it.Name == current) return;
                string name = it.Name;
                BeginInvoke((MethodInvoker)delegate { picked(name); });
            };
            lb.MouseUp += delegate(object o, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) choose(lb.IndexFromPoint(e.Location));
            };
            lb.KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) choose(lb.SelectedIndex);
            };
            dd.Closed += delegate { if (openDrop == dd) openDrop = null; BeginInvoke((MethodInvoker)delegate { dd.Dispose(); }); };
            if (currentIndex >= 0 && !string.IsNullOrEmpty(current)) lb.TopIndex = Math.Max(0, currentIndex - 3);
            openDrop = dd;
            dd.Show(anchor, new Point(0, anchor.Height));
            RoundPopup(dd);
            FollowAnchor(dd, anchor, lb);
            lb.Focus();
        }

        static readonly Dictionary<string, Image> bsIcons = new Dictionary<string, Image>();

        Image BsIcon(string type)
        {
            return string.IsNullOrEmpty(type) ? null : BsImage("cells/" + type + ".png");
        }

        Image BsImage(string rel)
        {
            return BsImageAt(ModPaths.Root(), rel);
        }

        static Image BsImageAt(string modDir, string rel)
        {
            Image img;
            if (string.IsNullOrEmpty(rel)) return null;
            if (bsIcons.TryGetValue(rel, out img)) return img;
            img = null;
            try
            {
                string path = System.IO.Path.Combine(modDir, "assets", rel.Replace('/', System.IO.Path.DirectorySeparatorChar));
                if (!File.Exists(path)) throw new FileNotFoundException("file not found", path);
                using (MemoryStream ms = new MemoryStream(File.ReadAllBytes(path)))
                using (Image raw = Image.FromStream(ms))
                {
                    Bitmap bmp = new Bitmap(raw.Width, raw.Height, PixelFormat.Format32bppPArgb);
                    using (Graphics g = Graphics.FromImage(bmp)) g.DrawImage(raw, 0, 0, raw.Width, raw.Height);
                    img = bmp;
                }
            }
            catch (Exception fail) { Diag.Fail("loading assets\\" + rel.Replace('/', '\\'), fail); img = null; }
            bsIcons[rel] = img;
            return img;
        }

        static bool IsRecruit(string name)
        {
            return name != null && name.StartsWith("Recruit's", StringComparison.Ordinal);
        }

        static string ArmourEffect(BsArmour a)
        {
            return a == null || string.IsNullOrEmpty(a.Effect) ? "" : "Unique Effect:\n" + BsWrap(a.Effect, 70);
        }

        static string ArmourTip(BsArmour a)
        {
            string fx = ArmourEffect(a);
            return "Perk: " + (string.IsNullOrEmpty(a.Perk) ? "None" : a.Perk + " +3") + (fx == "" ? "" : "\n\n" + fx);
        }

        void RoundPopup(ToolStripDropDown d)
        {
            if (d == null || !d.IsHandleCreated) return;
            try { int edge = CGold.R | (CGold.G << 8) | (CGold.B << 16); DwmSetWindowAttribute(d.Handle, 34, ref edge, 4); } catch { }
            bool ok = false;
            try { int pref = 2; ok = DwmSetWindowAttribute(d.Handle, 33, ref pref, 4) == 0; } catch { }
            if (!ok) try { SetWindowRgn(d.Handle, CreateRoundRectRgn(0, 0, d.Width + 1, d.Height + 1, Px(16), Px(16)), true); } catch { }
        }

        Image ElemImage(string e)
        {
            return BsImage("elements/" + (string.IsNullOrEmpty(e) ? "Neutral" : e) + ".png");
        }

        static string ArmourGroup(BsArmour a)
        {
            return string.IsNullOrEmpty(a.Strength) ? "Neutral" : a.Strength;
        }

        FlowLayoutPanel TileFlow(int tileW, int gap, out int cols, out int rowW)
        {
            Rectangle win = RectangleToScreen(ClientRectangle);
            int fitW = win.Width - Px(24) - Px(14) - gap - Dpi.ScrollBarW(Ui.MonitorDpi) - Px(2);
            cols = Math.Max(2, Math.Min(5, (fitW + gap) / (tileW + gap)));
            rowW = cols * (tileW + gap) - gap;
            FlowLayoutPanel flow = new FlowLayoutPanel();
            flow.FlowDirection = FlowDirection.LeftToRight;
            flow.WrapContents = true;
            flow.AutoScroll = true;
            flow.BackColor = CPanel;
            flow.Padding = new Padding(Px(12), Px(12), Px(4), 0);
            flow.HandleCreated += delegate { try { SetWindowTheme(flow.Handle, "DarkMode_Explorer", null); } catch { } };
            return flow;
        }

        void ShowTileDrop(Control anchor, ToolStripDropDown dd, FlowLayoutPanel flow, int contentH, int rowW, int gap, Control scrollTo)
        {
            if (flow.Controls.Count > 0) flow.SetFlowBreak(flow.Controls[flow.Controls.Count - 1], true);
            Control end = new Control();
            end.Size = new Size(1, Px(4));
            end.Margin = Padding.Empty;
            flow.Controls.Add(end);
            contentH += end.Height;
            flow.AutoScrollMinSize = new Size(0, contentH);
            Rectangle win = RectangleToScreen(ClientRectangle);
            Point under = anchor.PointToScreen(new Point(0, anchor.Height));
            int roomBelow = win.Bottom - Px(8) - under.Y, roomAbove = anchor.PointToScreen(Point.Empty).Y - win.Top - Px(8);
            bool above = roomBelow < Math.Min(contentH, Px(300)) && roomAbove > roomBelow;
            int maxH = Math.Max(Px(160), Math.Min(Px(520), above ? roomAbove : roomBelow));
            int sb = contentH > maxH ? Dpi.ScrollBarW(Ui.MonitorDpi) : 0;
            flow.Size = new Size(rowW + flow.Padding.Horizontal + gap + sb, Math.Min(contentH, maxH));
            ToolStripControlHost host = new ToolStripControlHost(flow);
            host.AutoSize = false;
            host.Margin = Padding.Empty;
            host.Padding = Padding.Empty;
            host.Size = flow.Size;
            dd.Padding = new Padding(1);
            dd.BackColor = CGold;
            dd.Items.Add(host);
            dd.Closed += delegate { HideChipTip(); if (openDrop == dd) openDrop = null; BeginInvoke((MethodInvoker)delegate { dd.Dispose(); }); };
            int popW = flow.Width + 2, popH = flow.Height + 2;
            int px = Math.Max(win.Left + Px(8), Math.Min(under.X, win.Right - Px(8) - popW));
            int py = above ? anchor.PointToScreen(Point.Empty).Y - popH : under.Y;
            openDrop = dd;
            dd.Show(new Point(px, py));
            RoundPopup(dd);
            if (scrollTo != null) flow.AutoScrollPosition = new Point(0, Math.Max(0, scrollTo.Top - Px(12)));
            else BeginInvoke((MethodInvoker)delegate { if (!flow.IsDisposed) flow.AutoScrollPosition = Point.Empty; });
            FollowAnchor(dd, anchor, flow);
            flow.Focus();
        }

        void OpenArmourDrop(Control anchor, List<BsArmour> armour, string current, Action<string> picked)
        {
            if (DropJustClosed(anchor)) return;
            int tileW = Px(116), tileH = Px(150), gap = Px(8);
            int cols, rowW;
            FlowLayoutPanel flow = TileFlow(tileW, gap, out cols, out rowW);
            ToolStripDropDown dd = new ToolStripDropDown();
            WeaponTile currentTile = null;
            int contentH = flow.Padding.Vertical;
            List<string> keys = new List<string>(BuildSearch.Elements);
            keys.Add("Neutral");
            foreach (BsArmour a in armour) if (!keys.Contains(ArmourGroup(a))) keys.Add(ArmourGroup(a));
            foreach (string key in keys)
            {
                List<BsArmour> group = new List<BsArmour>();
                foreach (BsArmour a in armour) if (ArmourGroup(a) == key) group.Add(a);
                if (group.Count == 0) continue;
                Label head = MakeLabel(key.ToUpperInvariant(), FTag, FontStyle.Bold, GroupColor(key));
                head.AutoSize = false;
                head.Size = new Size(rowW, Px(20));
                head.Margin = new Padding(Px(4), contentH > flow.Padding.Vertical ? Px(8) : 0, 0, Px(8));
                flow.Controls.Add(head);
                contentH += head.Height + head.Margin.Vertical;
                foreach (BsArmour a in group)
                {
                    WeaponTile t = new WeaponTile();
                    string name = a.Name;
                    t.Caption = a.Name;
                    t.Pic = BsImage(a.Icon);
                    t.Elem = ElemImage(a.Strength);
                    t.Aff = a.Strength ?? "";
                    t.SlotA = BsIcon(a.Slot);
                    t.Current = a.Name == current;
                    t.Size = new Size(tileW, tileH);
                    t.Margin = new Padding(0, 0, gap, gap);
                    WeaponTile tipTile = t;
                    string tipText = ArmourTip(a);
                    Image[] tipSlots = new Image[] { t.SlotA };
                    t.MouseEnter += delegate { ShowChipTipSoon(tipTile, tipText, tipSlots); };
                    t.MouseLeave += delegate { HideChipTip(); };
                    t.Click += delegate
                    {
                        dd.Close();
                        if (name == current) return;
                        BeginInvoke((MethodInvoker)delegate { picked(name); });
                    };
                    if (t.Current) currentTile = t;
                    flow.Controls.Add(t);
                }
                contentH += ((group.Count + cols - 1) / cols) * (tileH + gap);
            }
            ShowTileDrop(anchor, dd, flow, contentH, rowW, gap, currentTile);
        }

        static Color GroupColor(string key)
        {
            if (key == "Neutral") return CText;
            return Array.IndexOf(BuildSearch.Elements, key) >= 0 ? AffinityColor(key) : CGold;
        }

        static List<KeyValuePair<string, List<BsWeapon>>> WeaponGroups(List<BsWeapon> weapons)
        {
            List<KeyValuePair<string, List<BsWeapon>>> groups = new List<KeyValuePair<string, List<BsWeapon>>>();
            List<string> keys = new List<string>();
            keys.Add("Legendary");
            keys.AddRange(BuildSearch.Elements);
            keys.Add("Neutral");
            foreach (string key in keys)
            {
                List<BsWeapon> g = new List<BsWeapon>();
                foreach (BsWeapon w in weapons)
                {
                    string k = w.Legendary ? "Legendary" : (w.Element == "" ? "Neutral" : w.Element);
                    if (k == key) g.Add(w);
                }
                if (g.Count > 0) groups.Add(new KeyValuePair<string, List<BsWeapon>>(key, g));
            }
            foreach (BsWeapon w in weapons)
            {
                if (w.Legendary || w.Element == "" || keys.Contains(w.Element)) continue;
                bool found = false;
                foreach (KeyValuePair<string, List<BsWeapon>> kv in groups) if (kv.Key == w.Element) { kv.Value.Add(w); found = true; break; }
                if (!found) { List<BsWeapon> g = new List<BsWeapon>(); g.Add(w); groups.Add(new KeyValuePair<string, List<BsWeapon>>(w.Element, g)); }
            }
            return groups;
        }

        static string PlainEffect(BsWeapon w)
        {
            if (w == null || string.IsNullOrEmpty(w.Effect)) return "";
            string t = w.Effect.Trim();
            if (w.Legendary && t.StartsWith("Legendary Ability:", StringComparison.OrdinalIgnoreCase)) t = t.Substring("Legendary Ability:".Length).Trim();
            return t;
        }

        static string EffectText(BsWeapon w, int width)
        {
            string plain = PlainEffect(w);
            if (plain == "") return "";
            List<string> lines = new List<string>();
            foreach (string part in plain.Split('\n')) if (part.Trim() != "") lines.Add(BsWrap(part.Trim(), width));
            return string.Join("\n", lines.ToArray());
        }

        static string EffectsTip(BsWeapon w, BsWeapon bond)
        {
            if (w == null) return "";
            StringBuilder sb = new StringBuilder();
            if (w.Legendary)
            {
                if (EffectText(w, 70) != "") sb.Append("\n\nLegendary Effect:\n" + EffectText(w, 70));
                if (bond != null && EffectText(bond, 70) != "") sb.Append("\n\nUnique Effect (" + bond.Name + "):\n" + EffectText(bond, 70));
            }
            else if (EffectText(w, 70) != "") sb.Append("\n\nUnique Effect:\n" + EffectText(w, 70));
            return sb.ToString();
        }

        static string WeaponTip(BsWeapon w, BsWeapon bond)
        {
            if (w == null) return "";
            List<string> perks = new List<string>();
            foreach (string p in w.Perks) perks.Add(p + " +3");
            if (bond != null && w.Legendary) foreach (string p in bond.Perks) perks.Add(p + " +3 (bond)");
            string fx = EffectsTip(w, w.Legendary ? bond : null).Trim('\n');
            if (fx == "") fx = "Unique Effect:\nNone";
            return "Perk: " + (perks.Count == 0 ? "None" : string.Join(", ", perks.ToArray())) + "\n\n" + fx;
        }

        static string Opposite(string el)
        {
            switch (el ?? "")
            {
                case "Blaze": return "Frost";
                case "Frost": return "Blaze";
                case "Shock": return "Terra";
                case "Terra": return "Shock";
                case "Radiant": return "Umbral";
                case "Umbral": return "Radiant";
            }
            return "";
        }

        static string TypeIcon(string type)
        {
            foreach (BsWeapon w in BuildSearch.Weapons)
                if (w.Type == type && w.Name.StartsWith("Recruit's") && !string.IsNullOrEmpty(w.Icon)) return w.Icon;
            return "";
        }

        string SlotGearTip(BsGear g)
        {
            return g == null ? null : g.Name + (g.Desc != "" ? "\n\n" + BsWrap(g.Desc, 60) : "");
        }

        class WeaponTile : Control
        {
            public BsWeapon Weapon;
            public string Caption = "";
            public string Aff = "";
            public Image Pic, Elem, SlotA, SlotB;
            public bool Current;
            bool hover;

            public WeaponTile()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                BackColor = CPanel;
                Font = Ui.UiFont(FSmall);
                Cursor = Cursors.Hand;
                Size = new Size(Px(116), Px(150));
            }

            protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(CPanel);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                using (GraphicsPath path = RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), RMd))
                using (SolidBrush b = new SolidBrush(Current ? (hover ? Mix(CGoldBg, Color.White, 0.06) : CGoldBg) : hover ? CBtnHover : CBtn))
                using (Pen p = new Pen(Current ? CGold : CBorder))
                {
                    g.FillPath(b, path);
                    g.DrawPath(p, path);
                }
                DrawFit(g, Pic, new Rectangle((Width - Px(72)) / 2, Px(8), Px(72), Px(72)), null);
                DrawFit(g, Elem, new Rectangle(Width - Px(28), Px(8), Px(20), Px(20)), null);
                Font f = Ui.UiFont(FSmall, Current ? FontStyle.Bold : FontStyle.Regular);
                if (Weapon == null && Pic != null)
                    TextRenderer.DrawText(g, Caption, f, new Rectangle(Px(8), Px(84), Width - Px(16), Px(32)), AffinityColor(Aff),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                else if (Weapon == null)
                    TextRenderer.DrawText(g, Caption, f, new Rectangle(Px(8), 0, Width - Px(16), Height), CText,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                else
                    TextRenderer.DrawText(g, Weapon.Name, f, new Rectangle(Px(8), Px(84), Width - Px(16), Px(32)), AffinityColor(Weapon.Element ?? ""),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                int y = Height - Px(28);
                if (SlotA != null && SlotB == null && Weapon == null) DrawFit(g, SlotA, new Rectangle((Width - Px(20)) / 2, y, Px(20), Px(20)), null);
                else DrawFit(g, SlotA, new Rectangle(Width / 2 - Px(24), y, Px(20), Px(20)), null);
                DrawFit(g, SlotB, new Rectangle(Width / 2 + Px(4), y, Px(20), Px(20)), null);
            }
        }

        void OpenWeaponDrop(Control anchor, List<BsWeapon> weapons, string current, Action<string> picked)
        {
            if (DropJustClosed(anchor)) return;
            int tileW = Px(116), tileH = Px(150), gap = Px(8);
            int cols, rowW;
            FlowLayoutPanel flow = TileFlow(tileW, gap, out cols, out rowW);
            ToolStripDropDown dd = new ToolStripDropDown();
            WeaponTile currentTile = null;
            int contentH = flow.Padding.Vertical;
            foreach (KeyValuePair<string, List<BsWeapon>> grp in WeaponGroups(weapons))
            {
                List<BsWeapon> group = grp.Value;
                Label head = MakeLabel(grp.Key.ToUpperInvariant(), FTag, FontStyle.Bold, GroupColor(grp.Key));
                head.AutoSize = false;
                head.Size = new Size(rowW, Px(20));
                head.Margin = new Padding(Px(4), contentH > flow.Padding.Vertical ? Px(8) : 0, 0, Px(8));
                flow.Controls.Add(head);
                contentH += head.Height + head.Margin.Vertical;
                foreach (BsWeapon w in group)
                {
                    WeaponTile t = new WeaponTile();
                    t.Weapon = w;
                    t.Pic = BsImage(w.Icon);
                    t.Elem = ElemImage(w.Element);
                    t.SlotA = BsIcon(w.Slot1);
                    t.SlotB = BsIcon(w.Slot2);
                    t.Current = w.Name == current;
                    t.Size = new Size(tileW, tileH);
                    t.Margin = new Padding(0, 0, gap, gap);
                    string tip = WeaponTip(w, null);
                    WeaponTile tipTile = t;
                    string tipText = tip;
                    Image[] tipSlots = new Image[] { t.SlotA, t.SlotB };
                    t.MouseEnter += delegate { ShowChipTipSoon(tipTile, tipText, tipSlots); };
                    t.MouseLeave += delegate { HideChipTip(); };
                    string name = w.Name;
                    t.Click += delegate
                    {
                        dd.Close();
                        if (name == current) return;
                        BeginInvoke((MethodInvoker)delegate { picked(name); });
                    };
                    if (t.Current) currentTile = t;
                    flow.Controls.Add(t);
                }
                contentH += ((group.Count + cols - 1) / cols) * (tileH + gap);
            }
            ShowTileDrop(anchor, dd, flow, contentH, rowW, gap, currentTile);
        }

        Control lastDropAnchor;
        int lastDropClosed;

        bool DropJustClosed(Control anchor)
        {
            bool skip = anchor == lastDropAnchor && unchecked(Environment.TickCount - lastDropClosed) < 400;
            if (skip) lastDropAnchor = null;
            return skip;
        }

        void FollowAnchor(ToolStripDropDown dd, Control anchor, Control keys)
        {
            dd.AutoClose = false;
            Point a0 = anchor.PointToScreen(Point.Empty);
            int dx = dd.Left - a0.X, dy = dd.Top - a0.Y;
            const MouseButtons anyButton = MouseButtons.Left | MouseButtons.Right | MouseButtons.Middle;
            bool wasDown = (Control.MouseButtons & anyButton) != 0;
            Timer t = new Timer();
            t.Interval = 15;
            t.Tick += delegate
            {
                if (dd.IsDisposed || !dd.Visible) { t.Stop(); return; }
                if (anchor.IsDisposed || !anchor.IsHandleCreated || !Visible || WindowState == FormWindowState.Minimized) { dd.Close(); return; }
                bool down = (Control.MouseButtons & anyButton) != 0;
                if (down && !wasDown && !dd.Bounds.Contains(Control.MousePosition))
                {
                    if ((Control.MouseButtons & MouseButtons.Left) != 0 && anchor.RectangleToScreen(anchor.ClientRectangle).Contains(Control.MousePosition))
                    {
                        lastDropAnchor = anchor;
                        lastDropClosed = Environment.TickCount;
                    }
                    dd.Close();
                    return;
                }
                wasDown = down;
                Point a = anchor.PointToScreen(Point.Empty);
                Rectangle win = RectangleToScreen(ClientRectangle);
                int y = Math.Max(win.Top, Math.Min(a.Y + dy, win.Bottom - dd.Height));
                Point want = new Point(a.X + dx, y);
                if (dd.Location != want) dd.Location = want;
            };
            dd.Closed += delegate { t.Stop(); t.Dispose(); };
            keys.KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) dd.Close(); };
            t.Start();
        }

        void OpenGearDrop(Control anchor, List<BsGear> gear, string none, string current, Action<string> picked, bool noNone = false)
        {
            if (DropJustClosed(anchor)) return;
            int tileW = Px(116), tileH = Px(124), gap = Px(8);
            int cols, rowW;
            FlowLayoutPanel flow = TileFlow(tileW, gap, out cols, out rowW);
            ToolStripDropDown dd = new ToolStripDropDown();
            WeaponTile currentTile = null;
            List<BsGear> all = new List<BsGear>();
            if (!noNone) all.Add(null);
            all.AddRange(gear);
            if (all.Count < cols) { cols = Math.Max(1, all.Count); rowW = cols * (tileW + gap) - gap; }
            foreach (BsGear g in all)
            {
                WeaponTile t = new WeaponTile();
                string id = g != null ? g.Id : "";
                t.Caption = g != null ? g.Name : none;
                t.Pic = g != null ? BsImage(g.Icon) : null;
                t.Current = id == (current ?? "");
                t.Size = new Size(tileW, tileH);
                t.Margin = new Padding(0, 0, gap, gap);
                if (g != null && g.Desc != "")
                {
                    WeaponTile tipTile = t;
                    string tipText = g.Name + "\n\n" + BsWrap(g.Desc, 60);
                    t.MouseEnter += delegate { ShowChipTipSoon(tipTile, tipText); };
                    t.MouseLeave += delegate { HideChipTip(); };
                }
                t.Click += delegate
                {
                    dd.Close();
                    if (id == (current ?? "")) return;
                    BeginInvoke((MethodInvoker)delegate { picked(id); });
                };
                if (t.Current) currentTile = t;
                flow.Controls.Add(t);
            }
            int contentH = flow.Padding.Vertical + ((all.Count + cols - 1) / cols) * (tileH + gap);
            ShowTileDrop(anchor, dd, flow, contentH, rowW, gap, currentTile);
        }

        static FlowLayoutPanel MakeFlow()
        {
            FlowLayoutPanel f = new FlowLayoutPanel();
            f.Tag = "flow";
            f.FlowDirection = FlowDirection.LeftToRight;
            f.WrapContents = true;
            f.AutoSize = true;
            f.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            f.BackColor = CBg;
            f.Margin = new Padding(0, 0, 0, Px(4));
            return f;
        }

        void AddBuildPage()
        {
            HideChipTip();
            string dataPath = System.IO.Path.Combine(ModPaths.Data(), "build-data.txt");
            if (!BuildSearch.Load(dataPath))
            {
                Label err = MakeLabel(BuildSearch.Error ?? "No build data found.", FBody, FontStyle.Regular, CText);
                err.Tag = "wrap";
                list.Controls.Add(err);
                return;
            }
            findCanvas = new FindCanvas(this);
            findCanvas.ChipClick = ChipClicked;
            findCanvas.IsFolded = delegate(string h) { return collapsedFind.Contains(h); };
            findCanvas.ToggleFold = delegate(string h) { ToggleFindFold(h); LayoutRows(); };
            list.Controls.Add(findCanvas);
            float headPt = FHead;
            findCanvas.AddHeading("Equipment", headPt, true, true);
            if (Array.IndexOf(BuildSearch.WeaponTypes, bsType) < 0) bsType = BuildSearch.WeaponTypes[0];
            Action<string> pickType = delegate(string name)
            {
                if (name == bsType) return;
                string[] keep = new string[2 + bsParts.Length];
                keep[0] = bsWeapon; keep[1] = bsBond;
                for (int i = 0; i < bsParts.Length; i++) keep[2 + i] = bsParts[i];
                bsTypeMemory[bsType] = keep;
                string oldType = bsType;
                bsType = name;
                BsWeapon oldW = null, oldB = null;
                foreach (BsWeapon o in BuildSearch.Weapons)
                {
                    if (o.Type != oldType) continue;
                    if (o.Name == bsWeapon) oldW = o;
                    if (o.Name == bsBond) oldB = o;
                }
                BsWeapon newW = oldW != null ? BsSibling(oldW, name) : null;
                BsWeapon newB = newW != null && newW.Legendary && oldB != null ? BsSibling(oldB, name) : null;
                string[] back;
                bool remembered = bsTypeMemory.TryGetValue(name, out back);
                if (newW != null)
                {
                    bsWeapon = newW.Name;
                    bsBond = newB != null ? newB.Name : null;
                }
                else if (remembered && oldW == null)
                {
                    bsWeapon = back[0]; bsBond = back[1];
                }
                else
                {
                    bsWeapon = null;
                    bsBond = null;
                }
                for (int i = 0; i < bsParts.Length; i++) bsParts[i] = remembered ? back[2 + i] ?? "" : "";
                RefreshSection();
            };
            List<BsGear> typeGear = new List<BsGear>();
            foreach (string t in BuildSearch.WeaponTypes)
            {
                BsGear tg = new BsGear();
                tg.Id = t;
                tg.Name = t == "Repeater" ? "Repeaters" : t;
                tg.Icon = TypeIcon(t);
                typeGear.Add(tg);
            }
            string typeIcon = TypeIcon(bsType);
            AddFindSlot("Weapon Type", bsType == "Repeater" ? "Repeaters" : bsType, typeIcon != "" ? BsImage(typeIcon) : null, false, null,
                delegate(Control a) { OpenGearDrop(a, typeGear, "", bsType, pickType, true); });

            BsWeapon cur = null;
            List<BsWeapon> typeWeapons = new List<BsWeapon>();
            foreach (BsWeapon w in BuildSearch.Weapons) if (w.Type == bsType && !IsRecruit(w.Name)) typeWeapons.Add(w);
            foreach (BsWeapon w in typeWeapons) if (w.Name == bsWeapon) cur = w;
            if (cur == null)
            {
                bsWeapon = "";
                bsBond = null;
            }
            Action<string> pickWeapon = delegate(string name)
            {
                bsWeapon = name;
                bsBond = null;
                RefreshSection();
            };
            FbItem weaponSlot = AddFindSlot("Weapon", cur != null ? cur.Name : "Any weapon", cur != null ? BsImage(cur.Icon) : null, cur == null,
                cur != null ? WeaponTip(cur, null) : null, delegate(Control a) { OpenWeaponDrop(a, typeWeapons, bsWeapon, pickWeapon); }, cur != null ? new Image[] { BsIcon(cur.Slot1), BsIcon(cur.Slot2) } : null);
            if (cur != null) weaponSlot.Elem = ElemImage(cur.Element);
            if (cur != null) weaponSlot.Aff = cur.Element ?? "";
            ClearWith(weaponSlot, cur != null, pickWeapon);

            if (cur != null && cur.Legendary)
            {
                List<BsWeapon> bondWeapons = new List<BsWeapon>();
                BsWeapon bondCur = null;
                foreach (BsWeapon w in BuildSearch.Weapons)
                {
                    if (w.Type != cur.Type || w.Legendary || w.Exotic || w.Element != cur.Bond || IsRecruit(w.Name)) continue;
                    bondWeapons.Add(w);
                    if (w.Name == bsBond) bondCur = w;
                }
                if (bondCur == null) bsBond = null;
                Action<string> pickBond = delegate(string name)
                {
                    bsBond = name == "" ? null : name;
                    RefreshSection();
                };
                FbItem bondSlot = AddFindSlot("Bond Weapon", bondCur != null ? bondCur.Name : "No bond", bondCur != null ? BsImage(bondCur.Icon) : null, bondCur == null,
                    bondCur != null ? WeaponTip(bondCur, null) : null, delegate(Control a) { OpenWeaponDrop(a, bondWeapons, bsBond ?? "", pickBond); });
                if (bondCur != null) bondSlot.Elem = ElemImage(bondCur.Element);
                if (bondCur != null) bondSlot.Aff = bondCur.Element ?? "";
                ClearWith(bondSlot, bondCur != null, pickBond);
            }

            List<BsGear> lanterns = LanternChoices();
            BsGear lanCur = BuildSearch.FindGear(lanterns, bsLantern);
            Action<string> pickLantern = delegate(string id)
            {
                bsLantern = id;
                RefreshSection();
            };
            ClearWith(AddFindSlot("Lantern", lanCur != null ? lanCur.Name : "Any Lantern", lanCur != null ? BsImage(lanCur.Icon) : null,
                lanCur == null, SlotGearTip(lanCur), delegate(Control a) { OpenGearDrop(a, lanterns, "Any Lantern", bsLantern, pickLantern, true); }), lanCur != null, pickLantern);

            findCanvas.AddHeading("Modifications", headPt, false, true);
            BsGear omniCur = BuildSearch.FindGear(BuildSearch.Omnicells, bsOmnicell);
            Action<string> pickOmni = delegate(string id)
            {
                bsOmnicell = id;
                RefreshSection();
            };
            ClearWith(AddFindSlot("Omnicell", omniCur != null ? omniCur.Name : "No Omnicell", omniCur != null ? BsImage(omniCur.Icon) : null,
                omniCur == null, SlotGearTip(omniCur), delegate(Control a) { OpenGearDrop(a, BuildSearch.Omnicells, "No Omnicell", bsOmnicell, pickOmni, true); }), omniCur != null, pickOmni);
            for (int pi = 0; pi < PartCount(bsType); pi++)
            {
                int slot = pi;
                List<BsGear> partChoices = PartsFor(bsType, slot, cur != null ? cur.Name : "");
                bsParts[slot] = FixPart(partChoices, bsParts[slot]);
                BsGear partCur = BuildSearch.FindGear(partChoices, bsParts[slot]);
                string partNone = "No " + PartLabel(slot, bsType);
                Action<string> pickPart = delegate(string id)
                {
                    bsParts[slot] = id;
                    RefreshSection();
                };
                ClearWith(AddFindSlot(PartLabel(slot, bsType), partCur != null ? partCur.Name : partNone, partCur != null ? BsImage(partCur.Icon) : null,
                    partCur == null, SlotGearTip(partCur), delegate(Control a) { OpenGearDrop(a, partChoices, partNone, bsParts[slot], pickPart, true); }), partCur != null && !ExoticParts.ContainsKey(partCur.Id), pickPart);
            }

            findCanvas.AddHeading("Armor", headPt, false, true);
            for (int pc = 0; pc < 4; pc++)
            {
                int piece = pc;
                string pieceName = BuildSearch.Pieces[pc];
                List<BsArmour> pieceArmour = new List<BsArmour>();
                foreach (BsArmour a in BuildSearch.Armours) if (a.Piece == pieceName && !IsRecruit(a.Name)) pieceArmour.Add(a);
                pieceArmour.Sort(delegate(BsArmour x, BsArmour y) { return string.Compare(x.Name, y.Name, StringComparison.OrdinalIgnoreCase); });
                BsArmour armCur = null;
                foreach (BsArmour a in pieceArmour) if (a.Name == bsArmour[pc]) { armCur = a; break; }
                if (armCur == null) bsArmour[pc] = "";
                string armNone = "Any " + pieceName;
                Action<string> pickArmour = delegate(string name)
                {
                    bsArmour[piece] = name ?? "";
                    RefreshSection();
                };
                FbItem armSlot = AddFindSlot(pieceName, armCur != null ? armCur.Name : armNone, armCur != null ? BsImage(armCur.Icon) : null, armCur == null, null,
                    delegate(Control a) { OpenArmourDrop(a, pieceArmour, bsArmour[piece], pickArmour); });
                if (armCur != null)
                {
                    armSlot.Aff = armCur.Strength ?? "";
                    armSlot.Elem = ElemImage(armCur.Strength);
                    armSlot.Tip = ArmourTip(armCur);
                    armSlot.TipImages = new Image[] { BsIcon(armCur.Slot) };
                }
                ClearWith(armSlot, armCur != null, pickArmour);
            }

            findCanvas.AddHeading("Perks", headPt, false);
            findCanvas.AddPicked("Clear Perks", null,
                delegate { ClearBuildPerks(); SetStatus("Perks cleared", false, false, true); }, bsReq.Count > 0);
            UpdateAutoPerks();
            SetFindButtons();
            bsChips.Clear();
            for (int ti = 0; ti < BuildSearch.Types.Length; ti++)
            {
                string type = BuildSearch.Types[ti];
                findCanvas.AddColHead(type, BsIcon(type), ti);
                List<BsPerk> perks = new List<BsPerk>();
                foreach (BsPerk p in BuildSearch.Perks) if (p.Type == type) perks.Add(p);
                perks.Sort(delegate(BsPerk x, BsPerk y) { return string.Compare(x.Name, y.Name, StringComparison.OrdinalIgnoreCase); });
                foreach (BsPerk p in perks) AddFindChip(p, ti);
            }
            findCanvas.AddHeading("Builds", headPt, false);
            bsResults = new FlowLayoutPanel();
            bsResults.Tag = "buildresults";
            BufferControl(bsResults);
            bsResults.FlowDirection = FlowDirection.TopDown;
            bsResults.WrapContents = false;
            bsResults.AutoSize = true;
            bsResults.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            bsResults.BackColor = CBg;
            bsResults.Margin = new Padding(0);
            list.Controls.Add(bsResults);
            RunBuildSearch();
        }

        ToolTip chipTip;
        Timer chipTipTimer;
        Control chipTipFor;
        ToolStripDropDown openDrop;
        string chipTipText;
        bool chipTipCell;
        Color chipTipColor;
        string chipTipBadges;
        Image[] chipTipImages;
        Rectangle chipTipRect;
        readonly Font cellTipFont = Ui.UiFont(FBody);
        readonly Font cellTipBold = Ui.UiFont(FBody, FontStyle.Bold);

        Size ChipTipSize(string text)
        {
            text = text ?? "";
            if (chipTipImages != null)
            {
                bool noText = text.Trim() == "";
                Size ts = noText ? Size.Empty : TextRenderer.MeasureText(text, tipFont);
                int gapH = noText ? 0 : tipFont.Height;
                int n = chipTipImages.Length;
                return new Size(Math.Max(ts.Width, n * Px(28) + (n - 1) * Px(8)), ts.Height + gapH + Px(28));
            }
            if (!chipTipCell && text.IndexOf('\t') >= 0) return TableTip(null, text, Rectangle.Empty);
            if (!chipTipCell) return TextRenderer.MeasureText(text, tipFont);
            int nl = text.IndexOf('\n');
            string head = nl < 0 ? text : text.Substring(0, nl);
            string body = nl < 0 ? "" : text.Substring(nl + 1);
            Size h = TextRenderer.MeasureText(head, TipHeadFont());
            if (!string.IsNullOrEmpty(chipTipBadges)) h = new Size(Math.Max(h.Width, MiniBadgesWidth(chipTipBadges)), h.Height + Px(4) + Px(16) + Px(8));
            Size b = body == "" ? Size.Empty : TextRenderer.MeasureText(body, cellTipFont);
            return new Size(Math.Max(h.Width, b.Width), h.Height + b.Height);
        }

        Font TipHeadFont() { return chipTipColor.IsEmpty ? cellTipBold : Ui.UiFont(FStat, FontStyle.Bold); }

        Size TableTip(Graphics g, string text, Rectangle r)
        {
            string[] lines = text.Split('\n');
            Font tf = chipTipColor.IsEmpty ? Ui.UiFont(FTitle, FontStyle.Bold) : TipHeadFont();
            Font rf = Ui.UiFont(FTitle, FontStyle.Bold);
            bool titled = lines[0].IndexOf('\t') < 0;
            int first = titled ? 1 : 0, rows = lines.Length - first;
            int nameW = 0, valW = 0, lh = rf.Height, th = titled ? tf.Height + Px(8) : 0;
            for (int i = first; i < lines.Length; i++)
            {
                string[] p = lines[i].Split('\t');
                nameW = Math.Max(nameW, TextRenderer.MeasureText(p[0], rf).Width);
                if (p.Length > 1) valW = Math.Max(valW, TextRenderer.MeasureText(p[1], rf).Width);
            }
            int w = nameW + Px(24) + valW;
            if (titled) w = Math.Max(w, TextRenderer.MeasureText(lines[0], tf).Width);
            Size s = new Size(w, th + rows * lh + (rows - 1) * Px(4));
            if (g == null) return s;
            int x = r.X + (r.Width - s.Width) / 2, y = r.Y + (r.Height - s.Height) / 2;
            if (titled)
            {
                TextRenderer.DrawText(g, lines[0], tf, new Rectangle(x, y, s.Width, tf.Height), chipTipColor.IsEmpty ? CGold : chipTipColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
                y += th;
            }
            for (int i = first; i < lines.Length; i++)
            {
                string[] p = lines[i].Split('\t');
                TextRenderer.DrawText(g, p[0], rf, new Point(x, y), CText, TextFormatFlags.NoPrefix);
                if (p.Length > 1) TextRenderer.DrawText(g, p[1], rf, new Rectangle(x, y, s.Width, lh), CGold, TextFormatFlags.Right | TextFormatFlags.NoPrefix);
                y += lh + Px(4);
            }
            return s;
        }

        void EnsureChipTip()
        {
            if (chipTip != null) return;
            chipTip = new ToolTip();
            chipTip.OwnerDraw = true;
            chipTip.UseAnimation = false;
            chipTip.UseFading = false;
            chipTip.Popup += delegate(object o, PopupEventArgs e)
            {
                Size t = ChipTipSize(chipTipText);
                e.ToolTipSize = new Size(t.Width + Px(24), t.Height + Px(24));
            };
            chipTip.Draw += delegate(object o, DrawToolTipEventArgs e)
            {
                Rectangle r = e.Bounds;
                try
                {
                    IntPtr hdc = e.Graphics.GetHdc();
                    IntPtr tipWnd = WindowFromDC(hdc);
                    e.Graphics.ReleaseHdc(hdc);
                    if (tipWnd != IntPtr.Zero) SetWindowRgn(tipWnd, CreateRoundRectRgn(0, 0, r.Width + 1, r.Height + 1, Px(16), Px(16)), false);
                }
                catch { }
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush fill = new SolidBrush(CPanel)) e.Graphics.FillRectangle(fill, r);
                using (GraphicsPath path = RoundedRect(new Rectangle(0, 0, r.Width - 1, r.Height - 1), RMd))
                using (Pen edge = new Pen(CBorder))
                    e.Graphics.DrawPath(edge, path);
                if (chipTipImages != null)
                {
                    string it = e.ToolTipText ?? "";
                    int iy = r.Y + Px(12);
                    if (it.Trim() != "")
                    {
                        Size ts = TextRenderer.MeasureText(it, tipFont);
                        TextRenderer.DrawText(e.Graphics, it, tipFont, new Rectangle(r.X, iy, r.Width, ts.Height), CText,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
                        iy += ts.Height + tipFont.Height;
                    }
                    e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    int n = chipTipImages.Length;
                    int ix = r.X + (r.Width - (n * Px(28) + (n - 1) * Px(8))) / 2;
                    foreach (Image img in chipTipImages)
                    {
                        DrawFit(e.Graphics, img, new Rectangle(ix, iy, Px(28), Px(28)), null);
                        ix += Px(28) + Px(8);
                    }
                    return;
                }
                if (!chipTipCell && (e.ToolTipText ?? "").IndexOf('\t') >= 0)
                {
                    TableTip(e.Graphics, e.ToolTipText, r);
                    return;
                }
                if (!chipTipCell && (e.ToolTipText ?? "").IndexOf('\u0001') >= 0)
                {
                    string[] lines = e.ToolTipText.Split('\n');
                    Size all = TextRenderer.MeasureText(e.ToolTipText, tipFont);
                    int lh = all.Height / lines.Length, ly = r.Y + (r.Height - all.Height) / 2;
                    foreach (string line in lines)
                    {
                        if (line.StartsWith("\u0001"))
                        {
                            string rest = line.Substring(1);
                            int ic = Px(16), rw = TextRenderer.MeasureText(rest, tipFont).Width;
                            int lx = r.X + (r.Width - ic - Px(4) - rw) / 2;
                            DrawGlyph(e.Graphics, "alert-circle", new RectangleF(lx, ly + (lh - ic) / 2, ic, ic), CDanger);
                            TextRenderer.DrawText(e.Graphics, rest, tipFont, new Point(lx + ic + Px(4), ly), CText, TextFormatFlags.NoPrefix);
                        }
                        else TextRenderer.DrawText(e.Graphics, line, tipFont, new Rectangle(r.X, ly, r.Width, lh), CText,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
                        ly += lh;
                    }
                    return;
                }
                if (!chipTipCell)
                {
                    TextRenderer.DrawText(e.Graphics, e.ToolTipText, tipFont, r, CText,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                    return;
                }
                string tt = e.ToolTipText ?? "";
                int nl = tt.IndexOf('\n');
                string head = nl < 0 ? tt : tt.Substring(0, nl);
                string body = nl < 0 ? "" : tt.Substring(nl + 1);
                Size hs = TextRenderer.MeasureText(head, TipHeadFont());
                Size bs = body == "" ? Size.Empty : TextRenderer.MeasureText(body, cellTipFont);
                int hh = string.IsNullOrEmpty(chipTipBadges) ? hs.Height : hs.Height + Px(4) + Px(16) + Px(8);
                int top = r.Y + (r.Height - hh - bs.Height) / 2;
                if (string.IsNullOrEmpty(chipTipBadges))
                    TextRenderer.DrawText(e.Graphics, head, TipHeadFont(), new Rectangle(r.X, top, r.Width, hs.Height), chipTipColor.IsEmpty ? CText : chipTipColor,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
                else
                {
                    TextRenderer.DrawText(e.Graphics, head, TipHeadFont(), new Rectangle(r.X, top, r.Width, hs.Height), chipTipColor.IsEmpty ? CText : chipTipColor,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
                    int gw = MiniBadgesWidth(chipTipBadges);
                    DrawMiniBadges(e.Graphics, chipTipBadges, r.X + (r.Width - gw) / 2, top + hs.Height + Px(4) + Px(8));
                    hs = new Size(hs.Width, hh);
                }
                if (body != "")
                    TextRenderer.DrawText(e.Graphics, body, cellTipFont, new Rectangle(r.X, top + hs.Height, r.Width, bs.Height), CText,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
            };
            chipTipTimer = new Timer();
            chipTipTimer.Interval = 350;
            chipTipTimer.Tick += delegate { chipTipTimer.Stop(); ShowChipTipNow(); };
        }

        void ShowChipTipSoon(Control chip, string text, bool cell = false)
        {
            EnsureChipTip();
            if (chipTipFor != null && chipTipFor != chip && !chipTipFor.IsDisposed) chipTip.Hide(chipTipFor);
            chipTipFor = chip;
            chipTipText = text;
            chipTipCell = cell;
            chipTipColor = Color.Empty;
            chipTipBadges = null;
            chipTipImages = null;
            chipTipRect = Rectangle.Empty;
            chipTipTimer.Stop();
            chipTipTimer.Start();
        }

        void ShowChipTipSoon(Control host, Rectangle rect, string text, bool cell)
        {
            ShowChipTipSoon(host, text, cell);
            chipTipRect = rect;
        }

        void ShowChipTipSoon(Control host, Rectangle rect, string text, Image[] images)
        {
            ShowChipTipSoon(host, text, images);
            chipTipRect = rect;
        }

        void ShowChipTipSoon(Control chip, string text, Image[] images)
        {
            ShowChipTipSoon(chip, text);
            List<Image> keep = new List<Image>();
            if (images != null) foreach (Image img in images) if (img != null) keep.Add(img);
            chipTipImages = keep.Count == 0 ? null : keep.ToArray();
        }

        void ShowChipTipNow()
        {
            Control chip = chipTipFor;
            if (chip == null || chip.IsDisposed || !chip.IsHandleCreated) return;
            Rectangle cr = chipTipRect.IsEmpty ? chip.ClientRectangle : chipTipRect;
            if (!cr.Contains(chip.PointToClient(Cursor.Position))) return;
            Size t = ChipTipSize(chipTipText);
            int w = t.Width + Px(24), h = t.Height + Px(24);
            int x = cr.X + (cr.Width - w) / 2, y = cr.Y - h - Px(8);
            Rectangle wa = Screen.FromControl(chip).WorkingArea;
            Point at = chip.PointToScreen(new Point(x, y));
            if (at.Y < wa.Top) y = cr.Bottom + Px(8);
            if (at.X < wa.Left) x += wa.Left - at.X;
            else if (at.X + w > wa.Right) x -= at.X + w - wa.Right;
            chipTip.Show(chipTipText, chip, x, y);
        }

        void HideChipTip()
        {
            if (chipTipTimer != null) chipTipTimer.Stop();
            if (chipTip != null && chipTipFor != null && !chipTipFor.IsDisposed) chipTip.Hide(chipTipFor);
            chipTipFor = null;
        }

        static string BsWrap(string text, int width)
        {
            if ((text ?? "").IndexOf('\n') >= 0)
            {
                List<string> parts = new List<string>();
                foreach (string line in text.Split('\n')) parts.Add(BsWrap(line, width));
                return string.Join("\n", parts);
            }
            StringBuilder sb = new StringBuilder();
            int lineLen = 0;
            foreach (string word in (text ?? "").Split(' '))
            {
                if (word == "") continue;
                if (lineLen > 0 && lineLen + 1 + word.Length > width) { sb.Append('\n'); lineLen = 0; }
                else if (lineLen > 0) { sb.Append(' '); lineLen++; }
                sb.Append(word);
                lineLen += word.Length;
            }
            return sb.ToString();
        }

        void RunBuildSearch()
        {
            BsOwned.Refresh();
            bsExtra = 0;
            bsGen++;
            RefreshBuilds();
        }

        void RefreshBuilds()
        {
            RefreshBuilds(false);
        }

        void RefreshBuilds(bool append)
        {
            if (bsResults == null || bsResults.IsDisposed) return;
            SyncOwned();
            BsWeapon w = BuildSearch.FindWeapon(bsWeapon);
            BsWeapon bond = string.IsNullOrEmpty(bsBond) ? null : BuildSearch.FindWeapon(bsBond);
            Dictionary<string, int> want = BuildReq();
            int gen = ++bsResultGen;
            if (bsReq.Count == 0)
            {
                ShowBuilds(append, w, bond, want, new List<BsResult>(), 0);
                return;
            }
            int max = Math.Min(100, BuildsShown() + bsExtra);
            string type = bsType;
            int pageGen = bsGen;
            Func<bool> stop = delegate { return gen != bsResultGen || pageGen != bsGen; };
            System.Threading.ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                int total = 0;
                List<BsResult> found;
                try
                {
                    if (w != null) found = BuildSearch.Search(w, bond, want, max, false, stop, out total);
                    else found = BuildSearch.SearchAny(type, want, max, false, stop, out total);
                }
                catch (Exception fail) { Diag.Fail("searching for builds", fail); return; }
                if (stop()) return;
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (gen != bsResultGen || bsResults == null || bsResults.IsDisposed) return;
                        ShowBuilds(append, w, bond, want, found, total);
                    });
                }
                catch { }
            });
        }

        void ShowBuilds(bool append, BsWeapon w, BsWeapon bond, Dictionary<string, int> want, List<BsResult> found, int total)
        {
            bsShownGen = bsResultGen;
            int keepY = -content.AutoScrollPosition.Y;
            HoldRender();
            try
            {
                RefreshBuildsCore(append, keepY, w, bond, want, found, total);
            }
            finally
            {
                ReleaseRender();
            }
        }

        void RefreshBuildsCore(bool append, int keepY, BsWeapon w, BsWeapon bond, Dictionary<string, int> want, List<BsResult> found, int total)
        {
            if (chipTipFor != null && bsResults.Contains(chipTipFor)) HideChipTip();
            bsResults.SuspendLayout();
            try
            {
                int have = 0;
                if (append)
                {
                    for (int ci = bsResults.Controls.Count - 1; ci >= 0; ci--)
                    {
                        Control oc = bsResults.Controls[ci];
                        if ("buildcard".Equals(oc.Tag)) have++;
                        else { bsResults.Controls.RemoveAt(ci); oc.Dispose(); }
                    }
                }
                else
                {
                    Control[] old = new Control[bsResults.Controls.Count];
                    bsResults.Controls.CopyTo(old, 0);
                    bsResults.Controls.Clear();
                    foreach (Control c in old) c.Dispose();
                }
                string note = null;
                if (bsReq.Count == 0) note = "Pick a perk to see builds.";
                else if (total == 0) note = w != null
                    ? "No combination can fit all selected perks with this weapon. Try lowering a perk to +3 or choosing a weapon with different cell slots."
                    : "No combination can fit all selected perks with any " + bsType + ". Try lowering a perk to +3.";
                if (note != null)
                {
                    Label nl = MakeLabel(note, FSmall, FontStyle.Regular, CSub);
                    nl.Margin = new Padding(Px(4), 0, 0, Px(8));
                    bsResults.Controls.Add(nl);
                }
                for (int i = have; i < found.Count; i++) bsResults.Controls.Add(MakeBuildCard(i + 1, found[i], w ?? found[i].Weapon, w != null ? bond : null, null));
                RefreshPinButtons();
                if (total > found.Count)
                {
                    FlowLayoutPanel moreBar = MakeFlow();
                    moreBar.Margin = new Padding(0, 0, 0, Px(4));
                    int step = Math.Min(Math.Min(BuildsShown(), 100 - found.Count), total - found.Count);
                    if (found.Count < 100)
                    {
                        int cardsGen = bsResultGen;
                        Button more = MakeButton("Show " + step + " More", 0);
                        more.Size = new Size(TextRenderer.MeasureText(more.Text, more.Font).Width + Px(24), Px(32));
                        more.ForeColor = CText;
                        more.FlatAppearance.BorderColor = CGold;
                        more.Click += delegate
                        {
                            if (cardsGen != bsResultGen) return;
                            bsExtra += BuildsShown();
                            BeginInvoke((MethodInvoker)delegate { RefreshBuilds(true); });
                        };
                        moreBar.Controls.Add(more);
                    }
                    Label count = MakeLabel("Showing the best " + found.Count + " of " + total.ToString("#,0", Inv) + " builds.", FSmall, FontStyle.Regular, CSub);
                    count.Margin = new Padding(Px(12), Px(8), 0, 0);
                    moreBar.Controls.Add(count);
                    bsResults.Controls.Add(moreBar);
                }
            }
            finally
            {
                bsResults.ResumeLayout();
            }

            if (findCanvas != null && !findCanvas.IsDisposed)
            {
                List<string> picked = new List<string>();
                foreach (KeyValuePair<string, int> kv in want) picked.Add(kv.Key + " +" + (kv.Value * 3));
                findCanvas.SetPicked(bsReq.Count == 0 ? "No perks selected" + GivesText("Weapon", bsAutoWeapon) + GivesText("Armor", bsAutoArmor)
                    : picked.Count + (picked.Count == 1 ? " perk: " : " perks: ") + string.Join(", ", picked.ToArray())
                        + "   |   " + total.ToString("#,0", Inv) + (total == 1 ? " build" : " builds") + " found below");
            }
            if (!append) UpdateChipLimits(w, bond);
            if (!loading)
            {
                LayoutRows();
                content.PerformLayout();
                content.AutoScrollPosition = new Point(0, keepY);
            }
        }

        bool Fits(string perk, int level)
        {
            SyncOwned();
            BsWeapon w = BuildSearch.FindWeapon(bsWeapon);
            BsWeapon bond = string.IsNullOrEmpty(bsBond) ? null : BuildSearch.FindWeapon(bsBond);
            Dictionary<string, int> test = BuildReq();
            test[perk] = Math.Max(level, TotalOf(perk));
            return CanFit(w, bond, bsType, test, null);
        }

        static bool CanFit(BsWeapon w, BsWeapon bond, string type, Dictionary<string, int> req, Func<bool> stop)
        {
            int t;
            if (w != null) BuildSearch.Search(w, bond, req, 0, true, stop, out t);
            else BuildSearch.SearchAny(type, req, 0, true, stop, out t);
            return t > 0;
        }

        void UpdateChipLimits(BsWeapon w, BsWeapon bond)
        {
            SyncOwned();
            int gen = ++bsGen;
            Dictionary<string, int> req = BuildReq();
            Dictionary<string, int> mine = new Dictionary<string, int>(bsReq);
            List<string> names = new List<string>(bsChips.Keys);
            string wtype = bsType;
            Func<bool> stale = delegate { return gen != bsGen; };
            System.Threading.ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                Dictionary<string, int> room = new Dictionary<string, int>();
                try
                {
                    foreach (string name in names)
                    {
                        if (gen != bsGen) return;
                        int have;
                        req.TryGetValue(name, out have);
                        int best = 0;
                        if (have < 2)
                        {
                            Dictionary<string, int> test = new Dictionary<string, int>(req);
                            test[name] = have + 1;
                            if (CanFit(w, bond, wtype, test, stale))
                            {
                                best = 1;
                                if (have == 0)
                                {
                                    test = new Dictionary<string, int>(req);
                                    test[name] = 2;
                                    if (CanFit(w, bond, wtype, test, stale)) best = 2;
                                }
                            }
                        }
                        room[name] = best;
                    }
                }
                catch (Exception fail) { Diag.Fail("working out which perks still fit", fail); return; }
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (gen != bsGen) return;
                        bsRoom = room;
                        bsRoomGen = gen;
                        foreach (KeyValuePair<string, int> kv in room)
                        {
                            FbItem chip;
                            if (!bsChips.TryGetValue(kv.Key, out chip)) continue;
                            bool picked = mine.ContainsKey(kv.Key) || chip.Level > 0;
                            chip.Hint = picked ? 0 : kv.Value;
                            chip.Blocked = !picked && kv.Value == 0;
                        }
                        if (findCanvas != null && !findCanvas.IsDisposed) findCanvas.Invalidate();
                    });
                }
                catch { }
            });
        }

        class TileCell { public string SlotType, Perk; }

        Image BsTypeIconForPerkOrSlot(string name)
        {
            BsPerk p = BuildSearch.FindPerk(name);
            return BsIcon(p != null ? p.Type : name);
        }

        BuildTile MakeArmourTile(BsGroup g, int piece, BsResult r)
        {
            BsArmour a = g.Pieces[0];
            BuildTile t = new BuildTile();
            t.Icon = BsTypeIconForPerkOrSlot;
            t.Pic = BsImage(a.Icon);
            t.Title = a.Name;
            t.Affinity = a.Strength ?? "";
            t.ArmourElems = !string.IsNullOrEmpty(a.Strength);
            t.ElemA = ElemImage(a.Strength);
            t.ElemB = string.IsNullOrEmpty(a.Weakness) ? null : BsImage("elements/" + a.Weakness + ".png");
            t.PerkText = a.Perk == "" ? "No perk" : "+3 " + a.Perk;
            foreach (string[] spot in r.CellSpots)
                if (spot[0] == BuildSearch.Pieces[piece]) { TileCell c = new TileCell(); c.SlotType = spot[1]; c.Perk = spot[2]; t.Cells.Add(c); }
            t.Own = BsOwned.State(BuildSearch.ArmourId(a));
            return t;
        }

        static readonly string[] PartCats = new string[] { "part", "part2", "part3" };
        static readonly string[] ShareSlots = new string[] { "weapon", "bond", "part", "part2", "part3", "head", "chest", "arms", "legs", "lantern", "omnicell" };
        static readonly string[] SharePieces = new string[] { "head", "chest", "arms", "legs" };

        static int PartCount(string type) { return type == "Repeater" ? 3 : 2; }

        static string PartLabel(int i, string type)
        {
            bool rep = type == "Repeater";
            return i == 0 ? (rep ? "Chamber" : "Special") : i == 1 ? (rep ? "Grip" : "Mod") : "Mod";
        }

        static readonly Dictionary<string, string> ExoticParts = new Dictionary<string, string>
        {
            { "PART_DP_GRIP_EXOTIC_BOMBS", "Twin Suns" },
            { "PART_DP_RECEIVER_EXOTIC_BOMBS", "Twin Suns" },
            { "PART_EB_SPECIAL_CROWBEAR_EXOTIC", "The Hunger" },
            { "PART_IH_SPECIAL_SALLY_EXOTIC", "Molten Edict" },
            { "PART_MS_SPECIAL_BEAM", "The Godhand" },
        };

        static List<BsGear> PartsFor(string type, int i, string weapon)
        {
            List<BsGear> normal = new List<BsGear>(), locked = new List<BsGear>();
            foreach (BsGear g in BuildSearch.Parts)
            {
                if (g.Type != type || g.Cat != PartCats[i]) continue;
                string owner;
                if (!ExoticParts.TryGetValue(g.Id, out owner)) normal.Add(g);
                else if (owner == weapon) locked.Add(g);
            }
            return locked.Count > 0 ? locked : normal;
        }

        static string FixPart(List<BsGear> choices, string id)
        {
            foreach (BsGear g in choices) if (g.Id == id) return id;
            foreach (BsGear g in choices) if (ExoticParts.ContainsKey(g.Id)) return g.Id;
            return "";
        }

        static List<BsGear> LanternChoices()
        {
            List<BsGear> found = new List<BsGear>();
            foreach (BsGear g in BuildSearch.Lanterns) if (g.Slot != "") found.Add(g);
            return found;
        }

        static string GetPart(SavedBuild b, int i) { return i == 0 ? b.Part1 : i == 1 ? b.Part2 : b.Part3; }

        static void SetPart(SavedBuild b, int i, string id)
        {
            if (i == 0) b.Part1 = id;
            else if (i == 1) b.Part2 = id;
            else b.Part3 = id;
        }

        static string GearTip(BsGear g)
        {
            return g.Name + (g.Desc != "" ? "\n\n" + BsWrap(g.Desc, 60) : "") + "\n\nClick to change.";
        }

        void FillLanternTile(BuildTile t, string id)
        {
            BsGear g = BuildSearch.FindGear(BuildSearch.Lanterns, id);
            t.Pic = g != null ? BsImage(g.Icon) : null;
            if (t.Pic == null) t.Pic = BsImage("lanterns/Lantern.png");
            t.Title = g != null ? g.Name : "Any Lantern";
            t.PerkText = g != null ? "Lantern" : "Click to pick a lantern";
            t.Own = g != null ? BsOwned.State(g.Id) : 0;
            t.Tip = g != null ? GearTip(g) : "Any lantern with an " + BuildSearch.LanternSlot + " slot works";
        }

        BuildTile MakeGearTile(CardCanvas card, string label, List<BsGear> choices, string none, SavedBuild b, int part)
        {
            BuildTile t = new BuildTile();
            t.NoCells = true;
            t.Small = true;
            t.Badge = label;
            t.Anchor = card.NewAnchor();
            List<BsGear> src = part < 0 ? BuildSearch.Omnicells : BuildSearch.Parts;
            MethodInvoker fill = delegate
            {
                BsGear g = BuildSearch.FindGear(src, part < 0 ? b.Omnicell : GetPart(b, part));
                t.Pic = g != null ? BsImage(g.Icon) : null;
                t.Title = g != null ? g.Name : none;
                t.Own = g != null ? BsOwned.State(g.Id) : 0;
                t.Tip = g != null ? GearTip(g) : null;
                card.Invalidate(t.Bounds);
            };
            fill();
            Action<string> pick = delegate(string id)
            {
                if (id == ((part < 0 ? b.Omnicell : GetPart(b, part)) ?? "")) return;
                if (part < 0) b.Omnicell = id;
                else SetPart(b, part, id);
                fill();
                LoadoutChanged(b);
            };
            t.Open = delegate(Control anchor) { OpenGearDrop(anchor, choices, none, part < 0 ? b.Omnicell : GetPart(b, part), pick, true); };
            t.Clear = pick;
            return t;
        }

        void LoadoutChanged(SavedBuild b)
        {
            if (SavedBuilds().Contains(b)) SaveSavedBuilds();
            SavedBuild pinned = ReadPinned(ModPaths.Root());
            if (pinned != null && pinned.Key == b.Key && (!SavedBuilds().Contains(b) || pinned.Name == b.Name))
            {
                pinned.Lantern = b.Lantern;
                pinned.Omnicell = b.Omnicell;
                pinned.Part1 = b.Part1;
                pinned.Part2 = b.Part2;
                pinned.Part3 = b.Part3;
                SetPinned(pinned);
            }
        }

        void OpenShareMenu(Control anchor, CardCanvas card, SavedBuild b, string name)
        {
            HideChipTip();
            ContextMenuStrip m = new ContextMenuStrip();
            m.Renderer = new DarkMenuRenderer();
            m.ShowImageMargin = false;
            m.BackColor = CPanel;
            m.Font = Ui.UiFont(FBody);
            ToolStripItem link = m.Items.Add("Copy Build Link");
            ToolStripItem shot = m.Items.Add("Copy Build Card Screenshot");
            foreach (ToolStripItem it in m.Items) { it.ForeColor = CText; it.Padding = new Padding(Px(4), Px(4), Px(4), Px(4)); }
            link.Click += delegate { CopyBuildLink(b, name); };
            shot.Click += delegate { BeginInvoke((MethodInvoker)delegate { CopyCardScreenshot(card); }); };
            m.Closed += delegate { if (openDrop == m) openDrop = null; BeginInvoke((MethodInvoker)delegate { m.Dispose(); }); };
            openDrop = m;
            m.Show(anchor, new Point(anchor.Width - m.PreferredSize.Width, anchor.Height));
            RoundPopup(m);
        }

        void CopyBuildLink(SavedBuild b, string name)
        {
            if (BuildSearch.ShareId("W|" + b.Weapon) == "") { SetStatus("Can't make a build link for " + b.Weapon + ": the launcher has no item id for it", false); return; }
            List<string> missing = new List<string>();
            string code = ShareCode(b, name, missing);
            try { Clipboard.SetText(code); }
            catch (Exception e) { SetStatus("Could not copy the build link: " + e.Message, false); return; }
            SetStatus(missing.Count == 0 ? "Build link copied. The launcher's Builds import reads it." : "Build link copied without: " + string.Join(", ", missing.ToArray()), false);
        }

        void CopyCardScreenshot(CardCanvas card)
        {
            try
            {
                using (Bitmap bmp = card.Snapshot()) Clipboard.SetImage(bmp);
                SetStatus("Build card screenshot copied", false);
            }
            catch (Exception e) { SetStatus("Could not copy the screenshot: " + e.Message, false); }
        }

        static string Js(string s)
        {
            StringBuilder sb = new StringBuilder("\"");
            s = s ?? "";
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '"') sb.Append("\\\"");
                else if (c == '\\') sb.Append("\\\\");
                else if (c == '\b') sb.Append("\\b");
                else if (c == '\f') sb.Append("\\f");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c < 0x20) sb.Append("\\u" + ((int)c).ToString("x4"));
                else if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { sb.Append(c); sb.Append(s[++i]); }
                else if (char.IsSurrogate(c)) sb.Append("\\u" + ((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }

        static List<string[]> SpotList(string spots)
        {
            List<string[]> found = new List<string[]>();
            foreach (string part in (spots ?? "").Split(';'))
            {
                string[] f = part.Split('/');
                if (f.Length >= 3) found.Add(f);
            }
            return found;
        }

        static string ShareCode(SavedBuild b, string name, List<string> missing)
        {
            BsWeapon w = BuildSearch.FindWeapon(b.Weapon);
            Dictionary<string, string> slots = new Dictionary<string, string>();
            foreach (string k in ShareSlots) slots[k] = "";
            Func<string, string, string> idOf = delegate(string key, string shown)
            {
                if (string.IsNullOrEmpty(shown)) return "";
                string v = BuildSearch.ShareId(key);
                if (v == "") missing.Add(shown);
                return v;
            };
            slots["weapon"] = idOf("W|" + b.Weapon, b.Weapon);
            if (b.Bond != "" && w != null && w.Legendary) slots["bond"] = idOf("W|" + b.Bond, b.Bond);
            for (int i = 0; i < 3; i++)
            {
                BsGear g = BuildSearch.FindGear(BuildSearch.Parts, GetPart(b, i));
                if (g != null && w != null && g.Type == w.Type && i < PartCount(w.Type)) slots[PartCats[i]] = g.Id;
            }
            string[] names = new string[] { b.Head, b.Torso, b.Arms, b.Legs };
            for (int pc = 0; pc < 4; pc++) slots[SharePieces[pc]] = idOf("A|" + BuildSearch.Pieces[pc] + "|" + names[pc], names[pc]);
            if (BuildSearch.FindGear(BuildSearch.Lanterns, b.Lantern) != null) slots["lantern"] = b.Lantern;
            if (BuildSearch.FindGear(BuildSearch.Omnicells, b.Omnicell) != null) slots["omnicell"] = b.Omnicell;

            List<string[]> spots = SpotList(b.Spots);
            Func<string, string> cellOf = delegate(string perk)
            {
                if (string.IsNullOrEmpty(perk)) return "";
                string v = BuildSearch.ShareId("C|" + perk);
                if (v == "") missing.Add("+3 " + perk);
                return v;
            };
            List<KeyValuePair<string, List<string>>> cells = new List<KeyValuePair<string, List<string>>>();
            List<string[]> ws = new List<string[]>();
            foreach (string[] f in spots) if (f[0] == "Weapon") ws.Add(f);
            List<string> wc = new List<string>();
            if (w != null)
                foreach (string type in new string[] { w.Slot1, w.Slot2 })
                {
                    if (string.IsNullOrEmpty(type)) continue;
                    string[] hit = null;
                    foreach (string[] f in ws) if (f[1] == type) { hit = f; break; }
                    if (hit == null && ws.Count > 0) hit = ws[0];
                    if (hit != null) ws.Remove(hit);
                    wc.Add(hit != null ? cellOf(hit[2]) : "");
                }
            cells.Add(new KeyValuePair<string, List<string>>("weapon", wc));
            string[] wheres = new string[] { "Head", "Torso", "Arms", "Legs", "Lantern" };
            string[] keys = new string[] { "head", "chest", "arms", "legs", "lantern" };
            for (int i = 0; i < wheres.Length; i++)
            {
                List<string> one = new List<string>();
                foreach (string[] f in spots) if (f[0] == wheres[i]) { one.Add(cellOf(f[2])); break; }
                cells.Add(new KeyValuePair<string, List<string>>(keys[i], one));
            }

            StringBuilder j = new StringBuilder();
            j.Append("{\"format\":\"dauntless-forever-build-v2\",\"build\":{\"name\":").Append(Js(name)).Append(",\"notes\":").Append(Js(b.Notes)).Append(",\"version\":\"1.14.7\",\"slots\":{");
            for (int i = 0; i < ShareSlots.Length; i++) j.Append(i > 0 ? "," : "").Append(Js(ShareSlots[i])).Append(':').Append(Js(slots[ShareSlots[i]]));
            j.Append("},\"cells\":{");
            for (int i = 0; i < cells.Count; i++)
            {
                j.Append(i > 0 ? "," : "").Append(Js(cells[i].Key)).Append(":[");
                for (int c = 0; c < cells[i].Value.Count; c++) j.Append(c > 0 ? "," : "").Append(Js(cells[i].Value[c]));
                j.Append(']');
            }
            j.Append("}}}");
            if (Encoding.UTF8.GetByteCount(j.ToString()) % 3 == 0) j.Append(' ');
            return "DFB2." + Convert.ToBase64String(Encoding.UTF8.GetBytes(j.ToString()));
        }

        static string JStr(Dictionary<string, object> o, string key)
        {
            object v;
            if (o == null || !o.TryGetValue(key, out v) || v == null) return "";
            return v as string ?? "";
        }

        static SavedBuild ParseShare(string text, List<string> missing, out string error)
        {
            error = null;
            text = (text ?? "").Trim();
            if (text.Length > 100000) { error = "That build link is too long to be a real build."; return null; }
            object root;
            try
            {
                if (text.StartsWith("DFB2."))
                {
                    string b64 = Regex.Replace(text.Substring(5), "\\s", "").Replace('-', '+').Replace('_', '/');
                    while (b64.Length % 4 != 0) b64 += "=";
                    root = Json.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(b64)));
                }
                else if (text.StartsWith("{")) root = Json.Parse(text);
                else { error = "Copy a build link (DFB2.) first, then press Import Build."; return null; }
            }
            catch { error = "That build link is damaged or incomplete."; return null; }
            Dictionary<string, object> top = root as Dictionary<string, object>;
            object inner;
            Dictionary<string, object> build = top != null && top.TryGetValue("build", out inner) && inner is Dictionary<string, object> ? (Dictionary<string, object>)inner : top;
            object so, co;
            Dictionary<string, object> slots = build != null && build.TryGetValue("slots", out so) ? so as Dictionary<string, object> : null;
            if (slots == null) { error = "That isn't a build link."; return null; }
            Dictionary<string, List<string>> cells = new Dictionary<string, List<string>>();
            if (build.TryGetValue("cells", out co))
            {
                Dictionary<string, object> cd = co as Dictionary<string, object>;
                List<object> cl = co as List<object>;
                if (cd != null)
                    foreach (KeyValuePair<string, object> kv in cd)
                    {
                        List<string> one = new List<string>();
                        List<object> arr = kv.Value as List<object>;
                        if (arr != null) foreach (object x in arr) one.Add(x as string ?? "");
                        cells[kv.Key] = one;
                    }
                else if (cl != null)
                {
                    string[] map = new string[] { "weapon", "weapon", "head", "chest", "arms", "legs" };
                    for (int i = 0; i < cl.Count && i < map.Length; i++)
                    {
                        if (!cells.ContainsKey(map[i])) cells[map[i]] = new List<string>();
                        cells[map[i]].Add(cl[i] as string ?? "");
                    }
                }
            }
            Func<string, int, string> cellAt = delegate(string key, int i)
            {
                List<string> one;
                return cells.TryGetValue(key, out one) && i < one.Count ? one[i] : "";
            };
            Func<string, string> perkOf = delegate(string id)
            {
                if (string.IsNullOrEmpty(id)) return "";
                string k = BuildSearch.ShareName(id);
                if (k != null && k.StartsWith("C|")) return k.Substring(2);
                missing.Add(id);
                return "";
            };

            SavedBuild b = new SavedBuild();
            string wk = BuildSearch.ShareName(JStr(slots, "weapon"));
            BsWeapon w = wk != null && wk.StartsWith("W|") ? BuildSearch.FindWeapon(wk.Substring(2)) : null;
            if (w == null) { error = JStr(slots, "weapon") == "" ? "That build has no weapon." : "That build's weapon isn't in the mod's build data."; return null; }
            b.Weapon = w.Name;
            string bk = BuildSearch.ShareName(JStr(slots, "bond"));
            BsWeapon bw = bk != null && bk.StartsWith("W|") ? BuildSearch.FindWeapon(bk.Substring(2)) : null;
            if (bw != null && (bw.Type != w.Type || bw.Legendary || bw.Exotic || bw.Element != w.Bond || IsRecruit(bw.Name))) bw = null;
            if (bw != null && w.Legendary) b.Bond = bw.Name;
            else if (JStr(slots, "bond") != "" && w.Legendary) missing.Add(JStr(slots, "bond"));

            List<string> spots = new List<string>();
            string[] wTypes = new string[] { w.Slot1, w.Slot2 };
            int wi = 0;
            foreach (string type in wTypes)
            {
                if (string.IsNullOrEmpty(type)) continue;
                spots.Add("Weapon/" + type + "/" + perkOf(cellAt("weapon", wi)));
                wi++;
            }
            string[] pieceNames = new string[4];
            for (int pc = 0; pc < 4; pc++)
            {
                string id = JStr(slots, SharePieces[pc]);
                string k = BuildSearch.ShareName(id);
                string prefix = "A|" + BuildSearch.Pieces[pc] + "|";
                pieceNames[pc] = k != null && k.StartsWith(prefix) ? k.Substring(prefix.Length) : "";
                if (pieceNames[pc] == "" && id != "") missing.Add(id);
                BsArmour a = null;
                foreach (BsArmour x in BuildSearch.Armours) if (x.Piece == BuildSearch.Pieces[pc] && x.Name == pieceNames[pc]) { a = x; break; }
                if (a != null && a.Slot != "") spots.Add(a.Piece + "/" + a.Slot + "/" + perkOf(cellAt(SharePieces[pc], 0)));
            }
            b.Head = pieceNames[0]; b.Torso = pieceNames[1]; b.Arms = pieceNames[2]; b.Legs = pieceNames[3];

            BsGear lan = BuildSearch.FindGear(BuildSearch.Lanterns, JStr(slots, "lantern"));
            if (lan != null) b.Lantern = lan.Id;
            else if (JStr(slots, "lantern") != "") missing.Add(JStr(slots, "lantern"));
            string lanSlot = lan != null ? lan.Slot : BuildSearch.LanternSlot;
            if (lanSlot != "") spots.Add("Lantern/" + lanSlot + "/" + perkOf(cellAt("lantern", 0)));
            BsGear omni = BuildSearch.FindGear(BuildSearch.Omnicells, JStr(slots, "omnicell"));
            if (omni != null) b.Omnicell = omni.Id;
            else if (JStr(slots, "omnicell") != "") missing.Add(JStr(slots, "omnicell"));
            for (int i = 0; i < 3; i++)
            {
                string id = JStr(slots, PartCats[i]);
                BsGear g = BuildSearch.FindGear(BuildSearch.Parts, id);
                if (g != null && g.Type == w.Type) SetPart(b, i, g.Id);
                else if (id != "") missing.Add(id);
            }
            b.Spots = string.Join(";", spots.ToArray());
            string nm = JStr(build, "name").Replace("\r", " ").Replace("\n", " ").Trim();
            b.Name = nm == "" ? "Imported Build" : (nm.Length > 60 ? nm.Substring(0, 60) : nm);
            b.Notes = JStr(build, "notes").Replace("\r\n", "\n").Replace("\r", "\n");
            if (b.Notes.Length > 2000) b.Notes = b.Notes.Substring(0, 2000);
            return b;
        }

        void ImportBuild()
        {
            string text = "";
            try { text = Clipboard.GetText(); } catch (Exception fail) { Diag.Fail("reading the clipboard", fail); }
            List<string> missing = new List<string>();
            string error;
            SavedBuild b = ParseShare(text, missing, out error);
            if (b == null) { SetStatus(error, false); return; }
            b.Name = UniqueBuildName(b.Name);
            List<SavedBuild> cur = SavedBuilds();
            cur.Insert(0, b);
            if (!SaveSavedBuilds()) { cur.Remove(b); return; }
            List<string> shownMissing = new List<string>();
            foreach (string m in missing)
            {
                if (shownMissing.Count == 5) { shownMissing.Add("and " + (missing.Count - 5) + " more"); break; }
                shownMissing.Add(m.Length > 40 ? m.Substring(0, 40) + "..." : m);
            }
            SetStatus(missing.Count == 0 ? "Imported \"" + b.Name + "\"" : "Imported \"" + b.Name + "\" without: " + string.Join(", ", shownMissing.ToArray()), false);
            BeginInvoke((MethodInvoker)delegate { RefreshSection(); });
        }

        void ImportToFind()
        {
            string text = "";
            try { text = Clipboard.GetText(); } catch (Exception fail) { Diag.Fail("reading the clipboard", fail); }
            List<string> missing = new List<string>();
            string error;
            SavedBuild b = ParseShare(text, missing, out error);
            if (b == null) { SetStatus(error, false); return; }
            BsWeapon w = BuildSearch.FindWeapon(b.Weapon);
            if (w == null) { SetStatus("That build's weapon isn't in the mod's build data.", false); return; }
            BsWeapon bond = w.Legendary && !string.IsNullOrEmpty(b.Bond) ? BuildSearch.FindWeapon(b.Bond) : null;
            string[] partIds = new string[] { b.Part1, b.Part2, b.Part3 };
            bsTypeMemory.Clear();
            bsType = w.Type;
            bsWeapon = w.Name;
            bsBond = bond != null ? bond.Name : null;
            bsArmour[0] = b.Head ?? "";
            bsArmour[1] = b.Torso ?? "";
            bsArmour[2] = b.Arms ?? "";
            bsArmour[3] = b.Legs ?? "";
            bsLantern = BuildSearch.FindGear(LanternChoices(), b.Lantern ?? "") != null ? b.Lantern : "";
            bsOmnicell = b.Omnicell ?? "";
            for (int i = 0; i < bsParts.Length; i++)
                bsParts[i] = i < PartCount(w.Type) && i < partIds.Length ? FixPart(PartsFor(w.Type, i, w.Name), partIds[i] ?? "") : "";
            bsReq.Clear();
            foreach (string spot in (b.Spots ?? "").Split(';'))
            {
                string[] bits = spot.Split(new char[] { '/' }, 3);
                if (bits.Length < 3 || bits[2] == "") continue;
                int n;
                bsReq.TryGetValue(bits[2], out n);
                bsReq[bits[2]] = Math.Min(2, n + 1);
            }
            List<string> shownMissing = new List<string>();
            foreach (string m in missing)
            {
                if (shownMissing.Contains(m)) continue;
                if (shownMissing.Count == 5) { shownMissing.Add("and more"); break; }
                shownMissing.Add(m.Length > 40 ? m.Substring(0, 40) + "..." : m);
            }
            UpdateAutoPerks();
            RefreshSection();
            SetStatus(missing.Count == 0 ? "Imported \"" + b.Name + "\"" : "Imported \"" + b.Name + "\" without: " + string.Join(", ", shownMissing.ToArray()), false, false, missing.Count == 0);
        }

        static Dictionary<string, object> JObj(Dictionary<string, object> o, string key)
        {
            object v;
            return o != null && o.TryGetValue(key, out v) ? v as Dictionary<string, object> : null;
        }

        static Dictionary<string, object> JFirst(Dictionary<string, object> o, string key)
        {
            Dictionary<string, object> hit = key != "" ? JObj(o, key) : null;
            if (hit == null && o != null) foreach (object v in o.Values) { hit = v as Dictionary<string, object>; if (hit != null) break; }
            return hit;
        }

        static List<object> JList(Dictionary<string, object> o, string key)
        {
            object v;
            return o != null && o.TryGetValue(key, out v) ? v as List<object> : null;
        }

        void LoadEquipped()
        {
            BsOwned.Refresh(true);
            List<string> missing = new List<string>();
            string error;
            try { error = ReadEquipped(missing); }
            catch (Exception fail) { Diag.Fail("checking equipped gear", fail); error = "Couldn't read your equipped gear."; }
            if (error != null) { SetStatus(error, false); return; }
            List<string> shownMissing = new List<string>();
            foreach (string m in missing)
            {
                if (shownMissing.Contains(m)) continue;
                if (shownMissing.Count == 5) { shownMissing.Add("and more"); break; }
                shownMissing.Add(m.Length > 40 ? m.Substring(0, 40) + "..." : m);
            }
            UpdateAutoPerks();
            RefreshSection();
            SetStatus(missing.Count == 0 ? "Loaded equipped build" : "Loaded equipped build without: " + string.Join(", ", shownMissing.ToArray()), false, false, missing.Count == 0);
        }

        class EquippedGear
        {
            public BsWeapon Weapon, Bond;
            public string[] Armour = new string[4];
            public BsGear Lantern, Omnicell;
            public string[] Parts;
            public Dictionary<string, List<string>> Cells = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            public string CellAt(string slot, int i)
            {
                List<string> one;
                return Cells.TryGetValue(slot, out one) && i < one.Count ? one[i] : "";
            }
        }

        string ReadEquipped(List<string> missing)
        {
            string error;
            EquippedGear e = ReadEquippedGear(missing, out error);
            if (e == null) return error;
            Dictionary<string, int> req = new Dictionary<string, int>();
            foreach (List<string> perks in e.Cells.Values)
                foreach (string perk in perks)
                {
                    if (perk == "") continue;
                    int n;
                    req.TryGetValue(perk, out n);
                    req[perk] = Math.Min(2, n + 1);
                }
            BsWeapon w = e.Weapon;
            bsTypeMemory.Clear();
            bsType = w.Type;
            bsWeapon = w.Name;
            bsBond = e.Bond != null ? e.Bond.Name : null;
            for (int pc = 0; pc < 4; pc++) bsArmour[pc] = e.Armour[pc];
            bsLantern = e.Lantern != null && e.Lantern.Slot != "" ? e.Lantern.Id : "";
            bsOmnicell = e.Omnicell != null ? e.Omnicell.Id : "";
            for (int i = 0; i < bsParts.Length; i++) bsParts[i] = e.Parts[i];
            bsReq.Clear();
            foreach (KeyValuePair<string, int> kv in req) bsReq[kv.Key] = kv.Value;
            return null;
        }

        void SaveEquipped()
        {
            BsOwned.Refresh(true);
            List<string> missing = new List<string>();
            string error;
            EquippedGear e = null;
            try { e = ReadEquippedGear(missing, out error); }
            catch (Exception fail) { Diag.Fail("checking equipped gear", fail); error = "Couldn't read your equipped gear."; }
            if (e == null) { SetStatus(error, false); return; }
            BsWeapon w = e.Weapon;
            SavedBuild b = new SavedBuild();
            b.Weapon = w.Name;
            b.Bond = e.Bond != null && w.Legendary ? e.Bond.Name : "";
            List<string> spots = new List<string>();
            int wi = 0;
            foreach (string type in new string[] { w.Slot1, w.Slot2 })
            {
                if (string.IsNullOrEmpty(type)) continue;
                spots.Add("Weapon/" + type + "/" + e.CellAt("weapon", wi));
                wi++;
            }
            string[] slotNames = new string[] { "helmet", "chest", "arms", "legs" };
            for (int pc = 0; pc < 4; pc++)
            {
                BsArmour a = null;
                foreach (BsArmour x in BuildSearch.Armours) if (x.Piece == BuildSearch.Pieces[pc] && x.Name == e.Armour[pc]) { a = x; break; }
                if (a != null && a.Slot != "") spots.Add(a.Piece + "/" + a.Slot + "/" + e.CellAt(slotNames[pc], 0));
            }
            b.Head = e.Armour[0]; b.Torso = e.Armour[1]; b.Arms = e.Armour[2]; b.Legs = e.Armour[3];
            string lanSlot = e.Lantern != null ? e.Lantern.Slot : BuildSearch.LanternSlot;
            if (lanSlot != "") spots.Add("Lantern/" + lanSlot + "/" + e.CellAt("lantern", 0));
            b.Spots = string.Join(";", spots.ToArray());
            b.Lantern = e.Lantern != null ? e.Lantern.Id : "";
            b.Omnicell = e.Omnicell != null ? e.Omnicell.Id : "";
            b.Part1 = e.Parts.Length > 0 ? e.Parts[0] : "";
            b.Part2 = e.Parts.Length > 1 ? e.Parts[1] : "";
            b.Part3 = e.Parts.Length > 2 ? e.Parts[2] : "";
            SavedBuild had = FindSaved(b.Key);
            if (had != null) { SetStatus("Your equipped build is already saved as \"" + had.Name + "\"", false); return; }
            b.Name = NextBuildName();
            List<SavedBuild> cur = SavedBuilds();
            cur.Insert(0, b);
            if (!SaveSavedBuilds()) { cur.Remove(b); return; }
            List<string> shownMissing = new List<string>();
            foreach (string m in missing)
            {
                if (shownMissing.Contains(m)) continue;
                if (shownMissing.Count == 5) { shownMissing.Add("and more"); break; }
                shownMissing.Add(m.Length > 40 ? m.Substring(0, 40) + "..." : m);
            }
            SetStatus(missing.Count == 0 ? "Saved equipped build as \"" + b.Name + "\"" : "Saved equipped build as \"" + b.Name + "\" without: " + string.Join(", ", shownMissing.ToArray()), false, false, missing.Count == 0);
            BeginInvoke((MethodInvoker)delegate { RefreshSection(); });
        }

        EquippedGear ReadEquippedGear(List<string> missing, out string error)
        {
            error = null;
            string path = BsOwned.StatePath();
            if (path == null) { error = "Couldn't find the game's save file."; return null; }
            string text;
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader sr = new StreamReader(fs, Encoding.UTF8, true)) text = sr.ReadToEnd();
            Dictionary<string, object> root = Json.Parse(text) as Dictionary<string, object>;
            Dictionary<string, object> player = JFirst(JObj(root, "players"), Json.Text(root, "lastPlayer"));
            if (player == null) { error = "No player found in the game's save file."; return null; }
            string charId = "";
            List<object> chars = JList(player, "characters");
            if (chars != null && chars.Count > 0) charId = Json.Text(chars[0] as Dictionary<string, object>, "id");
            Dictionary<string, object> mine = JFirst(JObj(player, "loadouts"), charId);
            List<object> list = JList(mine, "loadouts");
            if (list == null || list.Count == 0) { error = "No equipped gear found in the game's save file."; return null; }
            int active = (int)Json.Num(mine, "active_index");
            Dictionary<string, object> eq = null;
            foreach (object x in list)
            {
                Dictionary<string, object> d = x as Dictionary<string, object>;
                if (d != null && d.ContainsKey("slot_index") && (int)Json.Num(d, "slot_index") == active) { eq = d; break; }
            }
            if (eq == null && active >= 0 && active < list.Count) eq = list[active] as Dictionary<string, object>;
            if (eq == null) { error = "No equipped gear found in the game's save file."; return null; }

            Dictionary<string, string> cat = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            List<object> inst = JList(JFirst(JObj(player, "inventory"), charId), "instancedItems");
            if (inst != null) foreach (object x in inst)
            {
                Dictionary<string, object> d = x as Dictionary<string, object>;
                string iid = Json.Text(d, "instanceId"), cid = Json.Text(d, "catalogId");
                if (iid != "" && cid != "") cat[iid] = cid;
            }
            Func<string, string> idOf = delegate(string slot)
            {
                Dictionary<string, object> s = JObj(eq, slot);
                string iid = s != null ? Json.Text(s, "instance_id") : Json.Text(eq, slot);
                string c;
                return iid != "" && cat.TryGetValue(iid, out c) ? c : iid;
            };
            Func<string, Dictionary<string, object>> dataOf = delegate(string slot)
            {
                string raw = Json.Text(JObj(eq, slot), "instance_data");
                if (raw == "") return null;
                try { return Json.Parse(raw) as Dictionary<string, object>; }
                catch { return null; }
            };

            string wid = idOf("weapon");
            string wk = BuildSearch.ShareName(wid);
            BsWeapon w = wk != null && wk.StartsWith("W|") ? BuildSearch.FindWeapon(wk.Substring(2)) : null;
            if (w == null) { error = wid == "" ? "No weapon equipped in the game's save." : "Your equipped weapon isn't in the mod's build data."; return null; }

            string[] slots = new string[] { "helmet", "chest", "arms", "legs" };
            string[] armour = new string[4];
            for (int pc = 0; pc < 4; pc++)
            {
                string id = idOf(slots[pc]);
                string k = BuildSearch.ShareName(id);
                string prefix = "A|" + BuildSearch.Pieces[pc] + "|";
                armour[pc] = k != null && k.StartsWith(prefix) ? k.Substring(prefix.Length) : "";
                if (armour[pc] == "" && id != "") missing.Add(id);
            }

            string lid = idOf("lantern");
            BsGear lan = BuildSearch.FindGear(BuildSearch.Lanterns, lid);
            if (lan == null && lid != "") missing.Add(lid);
            string oid = idOf("player_role");
            BsGear omni = BuildSearch.FindGear(BuildSearch.Omnicells, oid);
            if (omni == null && oid != "") missing.Add(oid);

            List<object> subs = JList(dataOf("weapon"), "SubTypeMetadataArray");
            List<string> partIds = new List<string>();
            List<string> bondIds = new List<string>();
            if (subs != null)
            {
                List<Dictionary<string, object>> ordered = new List<Dictionary<string, object>>();
                foreach (object x in subs)
                {
                    Dictionary<string, object> d = x as Dictionary<string, object>;
                    if (d == null) continue;
                    if (Json.Text(d, "ItemSubType").EndsWith("_" + wid, StringComparison.OrdinalIgnoreCase)) ordered.Insert(0, d);
                    else ordered.Add(d);
                }
                foreach (Dictionary<string, object> d in ordered)
                {
                    List<object> eparts = JList(d, "EquippedItemParts");
                    if (eparts != null) foreach (object p in eparts)
                    {
                        string pid = Json.Text(p as Dictionary<string, object>, "WeaponPartId");
                        if (pid == "") continue;
                        if (pid.StartsWith("WP_", StringComparison.OrdinalIgnoreCase)) bondIds.Add(pid);
                        else partIds.Add(pid);
                    }
                }
            }
            BsWeapon bond = null;
            if (w.Legendary)
            {
                string sid = idOf("subweapon");
                if (sid != "") bondIds.Add(sid);
                string unknown = "";
                foreach (string bid in bondIds)
                {
                    if (bid.Equals(wid, StringComparison.OrdinalIgnoreCase)) continue;
                    string bk = BuildSearch.ShareName(bid);
                    BsWeapon bw = bk != null && bk.StartsWith("W|") ? BuildSearch.FindWeapon(bk.Substring(2)) : null;
                    if (bw != null && bw.Type == w.Type && bw.Name != w.Name) { bond = bw; break; }
                    if (bw == null && unknown == "") unknown = bid;
                }
                if (bond == null && unknown != "") missing.Add(unknown);
            }
            string[] parts = new string[bsParts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i] = "";
                if (i >= PartCount(w.Type)) continue;
                List<BsGear> choices = PartsFor(w.Type, i, w.Name);
                foreach (string pid in partIds) if (BuildSearch.FindGear(choices, pid) != null) { parts[i] = pid; break; }
                parts[i] = FixPart(choices, parts[i]);
            }

            EquippedGear gear = new EquippedGear();
            List<string> cellSlots = new List<string>();
            cellSlots.Add("weapon");
            cellSlots.AddRange(slots);
            cellSlots.Add("lantern");
            foreach (string slot in cellSlots)
            {
                List<string> perks = new List<string>();
                gear.Cells[slot] = perks;
                List<object> cells = JList(dataOf(slot), "EquippedCells");
                if (cells == null) continue;
                foreach (object x in cells)
                {
                    string cid = Json.Text(x as Dictionary<string, object>, "CellID");
                    if (cid == "" || cid == "None") { perks.Add(""); continue; }
                    string k = BuildSearch.ShareName(cid);
                    if (k == null || !k.StartsWith("C|")) { missing.Add(cid); perks.Add(""); continue; }
                    perks.Add(k.Substring(2));
                }
            }

            gear.Weapon = w;
            gear.Bond = bond;
            gear.Armour = armour;
            gear.Lantern = lan;
            gear.Omnicell = omni;
            gear.Parts = parts;
            return gear;
        }

        void ChipClicked(FbItem chip, MouseButtons button)
        {
            string name = chip.Key;
            int auto = AutoOf(name), mine = UserOf(name);
            if (button == MouseButtons.Left)
            {
                if (mine == 0)
                {
                    if (auto >= 2) return;
                    int best;
                    if (bsRoom != null && bsRoomGen == bsGen && bsRoom.TryGetValue(name, out best))
                    {
                        if (best <= 0) return;
                        mine = best;
                    }
                    else if (Fits(name, 2)) mine = 2 - auto;
                    else if (auto == 0 && Fits(name, 1)) mine = 1;
                    else return;
                }
                else mine--;
            }
            else if (button == MouseButtons.Right)
            {
                if (mine == 0) return;
                mine = 0;
            }
            else return;
            if (mine == 0) bsReq.Remove(name);
            else bsReq[name] = mine;
            chip.Level = TotalOf(name);
            if (findCanvas != null && !findCanvas.IsDisposed)
            {
                findCanvas.Invalidate(chip.Bounds);
                SetFindButtons();
            }
            RunBuildSearch();
        }

        FbItem AddFindSlot(string title, string caption, Image pic, bool empty, string tip, Action<Control> open, Image[] tipImages = null)
        {
            FbItem it = findCanvas.AddSlot(title, caption, pic, empty);
            it.Tip = string.IsNullOrEmpty(tip) ? null : tip;
            it.TipImages = tipImages;
            it.Open = open;
            return it;
        }

        static FbItem ClearWith(FbItem it, bool has, Action<string> pick)
        {
            if (has) it.Clear = pick;
            return it;
        }

        void AddFindChip(BsPerk p, int group)
        {
            string name = p.Name;
            FbItem chip = findCanvas.AddChip(name, group);
            chip.Level = TotalOf(name);
            chip.Tip = name + "\n\n" + BsWrap(p.Desc, 70) + "\n\n" + BsRanksText(p, 70, 0)
                + (AutoOf(name) > 0 ? "\n\nYour " + (AutoFrom(name)) + " already gives +" + (AutoOf(name) * 3) + "." : "");
            chip.CellTip = true;
            bsChips[name] = chip;
        }
    }
}
