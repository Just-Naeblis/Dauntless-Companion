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
        const string SavedPage = "Saved Builds";

        internal class SavedBuild
        {
            public string Name = "", Weapon = "", Bond = "", Head = "", Torso = "", Arms = "", Legs = "", Spots = "", Notes = "";
            public string Lantern = "", Omnicell = "", Part1 = "", Part2 = "", Part3 = "";
            public bool Collapsed;
            public string Key { get { return Weapon + "|" + Bond + "|" + Head + "|" + Torso + "|" + Arms + "|" + Legs + "|" + Spots; } }
            public SavedBuild Clone() { return (SavedBuild)MemberwiseClone(); }
        }

        List<SavedBuild> bsSaved;
        DateTime bsSavedStamp;
        readonly Dictionary<SavedBuild, string> pinRenames = new Dictionary<SavedBuild, string>();
        Timer savedSaveTimer;

        List<SavedBuild> SavedBuilds()
        {
            if (bsSaved == null)
            {
                try { bsSaved = ReadSection(SavedPathIn(ModPaths.Root()), "[build]"); NoteSavedStamp(); }
                catch (Exception e)
                {
                    SetStatus("Could not read saved-builds.txt, so nothing was changed: " + e.Message, false);
                    return new List<SavedBuild>();
                }
            }
            return bsSaved;
        }

        internal static List<SavedBuild> ReadSection(string path, string header)
        {
            List<SavedBuild> list = new List<SavedBuild>();
            if (!File.Exists(path)) return list;
            SavedBuild cur = null;
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line == "" || line.StartsWith(";")) continue;
                if (line.StartsWith("["))
                {
                    string h = line.Split(']')[0].Replace(" ", "").Replace("\t", "") + "]";
                    if (string.Equals(h, header, StringComparison.OrdinalIgnoreCase)) { cur = new SavedBuild(); list.Add(cur); }
                    else cur = null;
                    continue;
                }
                int eq = line.IndexOf('=');
                if (cur == null || eq < 0) continue;
                string k = line.Substring(0, eq).Trim().ToLowerInvariant(), v = line.Substring(eq + 1).Trim();
                if (k == "name") cur.Name = v;
                else if (k == "weapon") cur.Weapon = v;
                else if (k == "bond") cur.Bond = v;
                else if (k == "head") cur.Head = v;
                else if (k == "torso") cur.Torso = v;
                else if (k == "arms") cur.Arms = v;
                else if (k == "legs") cur.Legs = v;
                else if (k == "cells") cur.Spots = v;
                else if (k == "notes")
                {
                    string rv = raw.Substring(raw.IndexOf('=') + 1);
                    if (rv.StartsWith(" ")) rv = rv.Substring(1);
                    cur.Notes = UnescapeNotes(rv);
                }
                else if (k == "collapsed") cur.Collapsed = v == "true";
                else if (k == "lantern") cur.Lantern = v;
                else if (k == "omnicell") cur.Omnicell = v;
                else if (k == "parts")
                {
                    string[] ps = v.Split(',');
                    cur.Part1 = ps.Length > 0 ? ps[0].Trim() : "";
                    cur.Part2 = ps.Length > 1 ? ps[1].Trim() : "";
                    cur.Part3 = ps.Length > 2 ? ps[2].Trim() : "";
                }
            }
            return list;
        }

        internal static void WriteSavedFile(string path, List<SavedBuild> builds, SavedBuild pinned)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            StringBuilder sb = new StringBuilder();
            sb.Append("; Dauntless Companion - builds saved with the star on Find Builds.\r\n");
            sb.Append("; [pinned] is the build pinned on screen. Unpinning or the Clear Bars key removes it.\r\n");
            foreach (SavedBuild b in builds) AppendBuild(sb, "[build]", b);
            if (pinned != null) AppendBuild(sb, "[pinned]", pinned);
            SafeFile.Write(path, sb.ToString());
        }

        static void AppendBuild(StringBuilder sb, string header, SavedBuild b)
        {
            sb.Append("\r\n" + header + "\r\n");
            sb.Append("name = " + b.Name + "\r\n");
            sb.Append("weapon = " + b.Weapon + "\r\n");
            sb.Append("bond = " + b.Bond + "\r\n");
            sb.Append("head = " + b.Head + "\r\n");
            sb.Append("torso = " + b.Torso + "\r\n");
            sb.Append("arms = " + b.Arms + "\r\n");
            sb.Append("legs = " + b.Legs + "\r\n");
            sb.Append("cells = " + b.Spots + "\r\n");
            sb.Append("lantern = " + b.Lantern + "\r\n");
            sb.Append("omnicell = " + b.Omnicell + "\r\n");
            sb.Append("parts = " + b.Part1 + "," + b.Part2 + "," + b.Part3 + "\r\n");
            sb.Append("notes = " + EscapeNotes(b.Notes) + "\r\n");
            sb.Append("collapsed = " + (b.Collapsed ? "true" : "false") + "\r\n");
        }

        bool SaveSavedBuilds()
        {
            if (bsSaved == null)
            {
                SetStatus("Could not read saved-builds.txt, so your builds weren't changed", false);
                return false;
            }
            try
            {
                string path = SavedPathIn(ModPaths.Root());
                WriteSavedFile(path, bsSaved, ReadPinnedFrom(path));
                NoteSavedStamp();
                ApplyPinRenames();
                return true;
            }
            catch (Exception e)
            {
                SetStatus("Could not save your builds: " + e.Message, false);
                return false;
            }
        }

        internal static string SavedPathIn(string modDir)
        {
            return System.IO.Path.Combine(modDir, "data", "saved-builds.txt");
        }

        static SavedBuild ReadPinnedFrom(string path)
        {
            List<SavedBuild> list = ReadSection(path, "[pinned]");
            return list.Count > 0 ? list[0] : null;
        }

        static SavedBuild ReadPinned(string modDir)
        {
            try { return ReadPinnedFrom(SavedPathIn(modDir)); }
            catch { return null; }
        }

        static void WritePinned(string modDir, SavedBuild pinned)
        {
            string path = SavedPathIn(modDir);
            List<SavedBuild> builds = ReadSection(path, "[build]");
            if (pinned == null && ReadPinnedFrom(path) == null) return;
            WriteSavedFile(path, builds, pinned);
        }

        void NoteSavedStamp()
        {
            try { bsSavedStamp = File.GetLastWriteTimeUtc(SavedPathIn(ModPaths.Root())); } catch { }
        }

        void ReloadSavedIfChanged()
        {
            if (bsSaved == null || (savedSaveTimer != null && savedSaveTimer.Enabled)) return;
            DateTime onDisk;
            try { onDisk = File.GetLastWriteTimeUtc(SavedPathIn(ModPaths.Root())); } catch { return; }
            if (onDisk == bsSavedStamp) return;
            bsSaved = null;
            pinRenames.Clear();
            if (section == SavedPage || section == BuildPage) RefreshSection();
        }

        void ApplyPinRenames()
        {
            if (pinRenames.Count == 0) return;
            SavedBuild pinned = ReadPinned(ModPaths.Root());
            foreach (KeyValuePair<SavedBuild, string> kv in pinRenames)
            {
                if (pinned != null && pinned.Key == kv.Key.Key && pinned.Name == kv.Value && kv.Value != kv.Key.Name)
                {
                    pinned.Name = kv.Key.Name;
                    pinRenames.Clear();
                    SetPinned(pinned);
                    return;
                }
            }
            pinRenames.Clear();
        }

        bool NameTaken(SavedBuild self, string name)
        {
            foreach (SavedBuild b in SavedBuilds()) if (b != self && b.Key == self.Key && b.Name == name) return true;
            return false;
        }

        readonly List<CardCanvas> pinCards = new List<CardCanvas>();

        void SetPinned(SavedBuild b)
        {
            try
            {
                WritePinned(ModPaths.Root(), b);
                NoteSavedStamp();
            }
            catch (Exception e) { SetStatus("Could not pin the build: " + e.Message, false); }
            RefreshPinButtons();
        }

        void RefreshPinButtons()
        {
            SavedBuild cur = ReadPinned(ModPaths.Root());
            string key = cur != null ? cur.Key : null;
            for (int i = pinCards.Count - 1; i >= 0; i--)
            {
                CardCanvas pc = pinCards[i];
                if (pc.IsDisposed) { pinCards.RemoveAt(i); continue; }
                pc.SetPin(cur != null && pc.PinKey == key && (pc.PinName == null || pc.PinName == cur.Name));
            }
        }

        public void UnpinAll()
        {
            SetPinned(null);
        }

        public static void UnpinInFile(string modDir)
        {
            try { WritePinned(modDir, null); }
            catch (Exception fail) { Diag.Fail("removing the pinned build from saved-builds.txt", fail); }
        }

        public static Bitmap RenderPinnedBuild(string modDir, double scale, string clearKey, int opacity)
        {
            if (!BuildSearch.Load(System.IO.Path.Combine(modDir, "data", "build-data.txt"))) return null;
            SavedBuild pin = ReadPinnedFrom(SavedPathIn(modDir));
            if (pin == null) return null;
            BsWeapon w = BuildSearch.FindWeapon(pin.Weapon);
            BsResult r = FromSaved(pin);
            List<string> where = new List<string>();
            List<string> names = new List<string>();
            List<Image> pics = new List<Image>();
            where.Add("Weapon");
            names.Add(pin.Weapon);
            BsWeapon bw = pin.Bond != "" ? BuildSearch.FindWeapon(pin.Bond) : null;
            int bondH = pin.Bond != "" ? (int)Math.Round(20 * scale) : 0;
            pics.Add(w != null ? BsImageAt(modDir, w.Icon) : null);
            for (int pc = 0; pc < 4; pc++)
            {
                BsArmour a = r.Parts[pc].Pieces[0];
                where.Add(BuildSearch.Pieces[pc]);
                names.Add(a.Name);
                pics.Add(BsImageAt(modDir, a.Icon));
            }
            where.Add("Lantern");
            BsGear pl = BuildSearch.FindGear(BuildSearch.Lanterns, pin.Lantern);
            names.Add(pl != null ? pl.Name : "Any Lantern");
            Image lp = pl != null ? BsImageAt(modDir, pl.Icon) : null;
            pics.Add(lp ?? BsImageAt(modDir, "lanterns/Lantern.png"));
            BsGear po = BuildSearch.FindGear(BuildSearch.Omnicells, pin.Omnicell);
            if (po != null) { where.Add("Omnicell"); names.Add(po.Name); pics.Add(BsImageAt(modDir, po.Icon)); }
            for (int i = 0; i < 3; i++)
            {
                BsGear pp = BuildSearch.FindGear(BuildSearch.Parts, GetPart(pin, i));
                if (pp != null && w != null && pp.Type == w.Type) { where.Add("Part" + i); names.Add(pp.Name); pics.Add(BsImageAt(modDir, pp.Icon)); }
            }

            Func<double, int> S = delegate(double v) { return (int)Math.Round(v * scale); };
            int width = S(300), pad = S(12), pic = S(36), cellH = S(21), rowGap = S(8), titleH = S(24);
            List<List<string[]>> cells = new List<List<string[]>>();
            int hintH = S(16);
            int height = pad + titleH + hintH + S(8);
            for (int i = 0; i < where.Count; i++)
            {
                List<string[]> mine = new List<string[]>();
                foreach (string[] spot in r.CellSpots) if (spot[0] == where[i]) mine.Add(spot);
                cells.Add(mine);
                height += Math.Max(pic, S(20) + (i == 0 ? bondH : 0) + cellH * mine.Count) + rowGap;
            }
            height += pad - rowGap;
            opacity = Math.Max(0, Math.Min(100, opacity));

            Bitmap bmp = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            using (Font titleFont = new Font("Segoe UI", S(15), FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font nameFont = new Font("Segoe UI", S(13), FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font cellFont = new Font("Segoe UI", S(12.5), FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font hintFont = new Font("Segoe UI", S(12.5), FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush white = new SolidBrush(CText))
            using (SolidBrush gold = new SolidBrush(CGold))
            using (SolidBrush dim = new SolidBrush(CSub))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                using (GraphicsPath path = RoundedRect(new Rectangle(0, 0, width - 1, height - 1), S(12)))
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(opacity * 255 / 100, CPanel)))
                using (Pen edge = new Pen(Color.FromArgb(Math.Min(170, opacity * 255 / 100), CBlockedText)))
                {
                    g.FillPath(bg, path);
                    g.DrawPath(edge, path);
                }
                StringFormat one = new StringFormat(StringFormatFlags.NoWrap);
                one.Trimming = StringTrimming.EllipsisCharacter;
                one.LineAlignment = StringAlignment.Center;
                g.DrawString(pin.Name, titleFont, white, new RectangleF(pad, pad, width - pad * 2, titleH), one);
                g.DrawString("Press " + clearKey + " to dismiss", hintFont, dim, new RectangleF(pad, pad + titleH, width - pad * 2, hintH), one);
                int y = pad + titleH + hintH + S(8);
                int tx = pad + pic + S(10), tw = width - tx - pad;
                for (int i = 0; i < where.Count; i++)
                {
                    int rowH = Math.Max(pic, S(20) + (i == 0 ? bondH : 0) + cellH * cells[i].Count);
                    if (pics[i] != null) g.DrawImage(pics[i], new Rectangle(pad, y + (rowH - pic) / 2, pic, pic));
                    {
                        string af = i == 0 && w != null ? w.Element : i >= 1 && i <= 4 ? r.Parts[i - 1].Pieces[0].Strength : "";
                        using (SolidBrush nb = new SolidBrush(string.IsNullOrEmpty(af) ? CText : AffinityColor(af)))
                            g.DrawString(names[i], nameFont, nb, new RectangleF(tx, y, tw, S(20)), one);
                    }
                    int cy = y + S(20);
                    if (i == 0 && bondH > 0)
                    {
                        Color wc = w != null && !string.IsNullOrEmpty(w.Element) ? AffinityColor(w.Element) : CText;
                        Color bc = bw != null && !string.IsNullOrEmpty(bw.Element) ? AffinityColor(bw.Element) : CText;
                        DrawGlyph(g, "corner-down-right", new RectangleF(tx + S(1), cy + bondH / 2f - S(10), S(16), S(16)), wc);
                        int bx = tx + S(19);
                        using (SolidBrush bb = new SolidBrush(bc))
                            g.DrawString(pin.Bond, nameFont, bb, new RectangleF(bx, cy, Math.Max(1, tx + tw - bx), bondH), one);
                        cy += bondH;
                    }
                    foreach (string[] spot in cells[i])
                    {
                        bool filled = spot[2] != "";
                        BsPerk pk = filled ? BuildSearch.FindPerk(spot[2]) : null;
                        Image icon = BsImageAt(modDir, "cells/" + (pk != null ? pk.Type : spot[1]) + ".png");
                        int ic = S(19);
                        if (icon != null)
                        {
                            if (filled) g.DrawImage(icon, new Rectangle(tx, cy + (cellH - ic) / 2, ic, ic));
                            else
                                using (ImageAttributes ia = new ImageAttributes())
                                {
                                    ColorMatrix cm = new ColorMatrix();
                                    cm.Matrix33 = 0.35f;
                                    ia.SetColorMatrix(cm);
                                    g.DrawImage(icon, new Rectangle(tx, cy + (cellH - ic) / 2, ic, ic), 0, 0, icon.Width, icon.Height, GraphicsUnit.Pixel, ia);
                                }
                        }
                        g.DrawString(filled ? "+3 " + spot[2] : "Empty " + BsSlotName(spot[1]) + " slot", cellFont, filled ? white : dim,
                            new RectangleF(tx + ic + S(6), cy, tw - ic - S(6), cellH), one);
                        cy += cellH;
                    }
                    y += rowH + rowGap;
                }
                one.Dispose();
            }
            return bmp;
        }

        static string EscapeNotes(string n)
        {
            return (n ?? "").Replace("\\", "\\\\").Replace("\r", "").Replace("\n", "\\n");
        }

        static string UnescapeNotes(string v)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < v.Length; i++)
            {
                if (v[i] == '\\' && i + 1 < v.Length)
                {
                    char c = v[++i];
                    sb.Append(c == 'n' ? '\n' : c);
                }
                else sb.Append(v[i]);
            }
            return sb.ToString();
        }

        static string NotesPreview(string n)
        {
            foreach (string line in (n ?? "").Split('\n')) if (line.Trim() != "") return line.Trim();
            return "No notes";
        }

        void SaveSavedBuildsSoon()
        {
            if (savedSaveTimer == null)
            {
                savedSaveTimer = new Timer();
                savedSaveTimer.Interval = 500;
                savedSaveTimer.Tick += delegate { savedSaveTimer.Stop(); SaveSavedBuilds(); };
            }
            savedSaveTimer.Stop();
            savedSaveTimer.Start();
        }

        static SavedBuild ToSaved(BsResult r, BsWeapon w, BsWeapon bond)
        {
            SavedBuild b = new SavedBuild();
            b.Weapon = w.Name;
            b.Bond = bond != null && w.Legendary ? bond.Name : "";
            b.Head = r.Parts[0].Pieces[0].Name;
            b.Torso = r.Parts[1].Pieces[0].Name;
            b.Arms = r.Parts[2].Pieces[0].Name;
            b.Legs = r.Parts[3].Pieces[0].Name;
            List<string> spots = new List<string>();
            foreach (string[] spot in r.CellSpots) spots.Add(spot[0] + "/" + spot[1] + "/" + spot[2]);
            b.Spots = string.Join(";", spots.ToArray());
            return b;
        }

        static BsResult FromSaved(SavedBuild b)
        {
            BsResult r = new BsResult();
            string[] names = new string[] { b.Head, b.Torso, b.Arms, b.Legs };
            for (int pc = 0; pc < 4; pc++)
            {
                BsArmour found = null;
                foreach (BsArmour a in BuildSearch.Armours)
                    if (a.Piece == BuildSearch.Pieces[pc] && a.Name == names[pc]) { found = a; break; }
                if (found == null)
                {
                    found = new BsArmour();
                    found.Piece = BuildSearch.Pieces[pc]; found.Name = names[pc]; found.Perk = "";
                    found.Slot = ""; found.Strength = ""; found.Weakness = ""; found.Icon = "";
                }
                BsGroup g = new BsGroup();
                g.Perk = found.Perk; g.Slot = found.Slot;
                g.Pieces.Add(found);
                r.Parts[pc] = g;
            }
            foreach (string part in b.Spots.Split(';'))
            {
                string[] f = part.Split('/');
                if (f.Length < 3) continue;
                r.CellSpots.Add(new string[] { f[0], f[1], f[2] });
                if (f[2] != "") r.CellPerks.Add(f[2]); else r.Free++;
            }
            return r;
        }

        SavedBuild FindSaved(string key)
        {
            foreach (SavedBuild b in SavedBuilds()) if (b.Key == key) return b;
            return null;
        }

        string NextBuildName()
        {
            for (int n = 1; ; n++)
            {
                string name = "Build " + n;
                bool used = false;
                foreach (SavedBuild b in SavedBuilds()) if (string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase)) { used = true; break; }
                if (!used) return name;
            }
        }

        void AddSavedPage()
        {
            string dataPath = System.IO.Path.Combine(ModPaths.Data(), "build-data.txt");
            if (!BuildSearch.Load(dataPath))
            {
                Label err = MakeLabel(BuildSearch.Error ?? "No build data found.", FBody, FontStyle.Regular, CText);
                err.Tag = "wrap";
                list.Controls.Add(err);
                return;
            }
            FlowLayoutPanel holder = new FlowLayoutPanel();
            holder.Tag = "buildresults";
            BufferControl(holder);
            holder.FlowDirection = FlowDirection.TopDown;
            holder.WrapContents = false;
            holder.AutoSize = true;
            holder.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            holder.BackColor = CBg;
            holder.Margin = new Padding(0);
            holder.SuspendLayout();
            List<SavedBuild> saved = SavedBuilds();
            if (saved.Count == 0)
            {
                Label none = MakeLabel("No saved builds. Star one on Find Builds.", FBody, FontStyle.Regular, CText);
                none.Margin = new Padding(Px(4), 0, 0, Px(8));
                holder.Controls.Add(none);
            }
            foreach (SavedBuild b in saved)
            {
                BsWeapon w = BuildSearch.FindWeapon(b.Weapon);
                if (w == null)
                {
                    FlowLayoutPanel goneBar = MakeFlow();
                    goneBar.Margin = new Padding(0, 0, 0, Px(8));
                    Button del = MakeButton("Delete", 0);
                    del.Size = new Size(TextRenderer.MeasureText(del.Text, del.Font).Width + Px(24), Px(32));
                    del.Click += delegate
                    {
                        List<SavedBuild> cur = SavedBuilds();
                        int was = cur.IndexOf(b);
                        cur.Remove(b);
                        if (!SaveSavedBuilds()) { if (was >= 0) cur.Insert(was, b); return; }
                        BeginInvoke((MethodInvoker)delegate { RefreshSection(); });
                    };
                    goneBar.Controls.Add(del);
                    Label gone = MakeLabel(b.Name + ": the weapon \"" + b.Weapon + "\" isn't in the build data any more.", FSmall, FontStyle.Regular, CSub);
                    gone.Margin = new Padding(Px(12), Px(8), 0, 0);
                    goneBar.Controls.Add(gone);
                    holder.Controls.Add(goneBar);
                    continue;
                }
                BsWeapon bond = b.Bond == "" ? null : BuildSearch.FindWeapon(b.Bond);
                holder.Controls.Add(MakeBuildCard(0, FromSaved(b), w, bond, b));
            }
            RefreshPinButtons();
            holder.ResumeLayout(false);
            list.Controls.Add(holder);
        }

        class NoJumpPanel : Panel
        {
            protected override Point ScrollToControl(Control activeControl) { return AutoScrollPosition; }
        }

        bool OwnCounts(BsResult r, BsWeapon w, BsWeapon bond, out int have, out int all, out string tip)
        {
            have = 0; all = 0; tip = null;
            BsOwned.Refresh();
            if (!BsOwned.Known || r == null || w == null) return false;
            int itemsHave = 0, itemsAll = 0, cellsHave = 0, cellsAll = 0;
            List<string> items = new List<string>();
            items.Add(BuildSearch.WeaponId(w));
            if (bond != null && w.Legendary) items.Add(BuildSearch.WeaponId(bond));
            for (int pc = 0; pc < 4; pc++)
                if (r.Parts[pc] != null && r.Parts[pc].Pieces.Count > 0) items.Add(BuildSearch.ArmourId(r.Parts[pc].Pieces[0]));
            foreach (string id in items)
            {
                int st = BsOwned.State(id);
                if (st == 0) continue;
                itemsAll++;
                if (st > 0) itemsHave++;
            }
            Dictionary<string, int> used = new Dictionary<string, int>();
            foreach (string[] spot in r.CellSpots)
            {
                string id = BuildSearch.CellId(spot[2]);
                if (id == "") continue;
                int u;
                used.TryGetValue(id, out u);
                used[id] = ++u;
                cellsAll++;
                if (BsOwned.Count(id) >= u) cellsHave++;
            }
            if (itemsAll + cellsAll == 0) return false;
            have = itemsHave + cellsHave;
            all = itemsAll + cellsAll;
            tip = "You own " + itemsHave + " of " + itemsAll + " gear pieces" + (cellsAll > 0 ? " and " + cellsHave + " of " + cellsAll + " cells" : "");
            return true;
        }

        static int perkLineW;
        static double perkLineK;

        static int PerkLineW()
        {
            if (perkLineW > 0 && perkLineK == Ui.K) return perkLineW;
            int widest = 0;
            Font f = Ui.UiFont(FSmall);
            foreach (BsPerk p in BuildSearch.Perks) widest = Math.Max(widest, TextRenderer.MeasureText(p.Name, f).Width);
            perkLineW = Px(52) + Math.Max(Px(60), widest) + Px(4);
            perkLineK = Ui.K;
            return perkLineW;
        }

        string CopyName(string name)
        {
            return UniqueBuildName(name + " (Copy)");
        }

        string UniqueBuildName(string name)
        {
            for (int n = 1; ; n++)
            {
                string tail = n == 1 ? "" : " (" + n + ")";
                string head = name.Length + tail.Length > 60 ? name.Substring(0, Math.Max(0, 60 - tail.Length)) : name;
                string cand = head + tail;
                bool used = false;
                foreach (SavedBuild b in SavedBuilds()) if (string.Equals(b.Name, cand, StringComparison.OrdinalIgnoreCase)) { used = true; break; }
                if (!used) return cand;
            }
        }

        Image WeaponTypeIcon(string type)
        {
            string f = null;
            switch (type)
            {
                case "Hammer": f = "RecruitsHammer"; break;
                case "Axe": f = "RecruitsAxe"; break;
                case "Sword": f = "RecruitsSword"; break;
                case "Chain Blades": f = "RecruitsChainBlades"; break;
                case "War Pike": f = "RecruitsWarPike"; break;
                case "Repeater": f = "RecruitsRepeaters"; break;
                case "Aether Strikers": f = "RecruitsStrikers"; break;
            }
            return f == null ? null : BsImage("weapons/generic/" + f + ".png");
        }

        Control MakeBuildCard(int number, BsResult r, BsWeapon w, BsWeapon bond, SavedBuild saved)
        {
            BsOwned.Refresh();
            CardCanvas card = new CardCanvas(this);
            card.Title = saved != null ? saved.Name : "Build " + number;
            card.Info = r.Free == 1 ? "1 empty cell slot" : r.Free + " empty cell slots";
            int ownHave, ownAll;
            string ownTip;
            if (OwnCounts(r, w, bond, out ownHave, out ownAll, out ownTip))
            {
                card.RingHave = ownHave;
                card.RingAll = ownAll;
                card.RingTip = ownTip;
            }
            if (w != null)
            {
                card.TypeIcon = WeaponTypeIcon(w.Type);
                card.TypeTip = w.Type;
            }

            SavedBuild mine = saved != null ? saved : ToSaved(r, w, bond);
            if (saved == null)
            {
                mine.Lantern = bsLantern;
                mine.Omnicell = bsOmnicell;
                if (w.Type == bsType) { mine.Part1 = bsParts[0]; mine.Part2 = bsParts[1]; mine.Part3 = bsParts[2]; }
            }
            string key = mine.Key;
            CardBtn star = card.AddButton(CardCanvas.BStar, false);
            star.On = saved != null || FindSaved(key) != null;
            star.Tip = star.On ? "Delete Build" : "Save Build";
            star.Click = delegate
            {
                if (saved != null)
                {
                    List<SavedBuild> cur = SavedBuilds();
                    int was = cur.IndexOf(saved);
                    cur.Remove(saved);
                    if (!SaveSavedBuilds()) { if (was >= 0) cur.Insert(was, saved); return; }
                    BeginInvoke((MethodInvoker)delegate { RefreshSection(); });
                    return;
                }
                SavedBuild had = FindSaved(key);
                int copies = 0;
                foreach (SavedBuild sb in SavedBuilds()) if (sb.Key == key) copies++;
                if (copies > 1)
                {
                    SetStatus("This build is saved more than once. Delete the copy you want in Saved Builds.", false);
                    return;
                }
                if (had != null)
                {
                    List<SavedBuild> cur = SavedBuilds();
                    int was = cur.IndexOf(had);
                    cur.Remove(had);
                    if (!SaveSavedBuilds()) { if (was >= 0) cur.Insert(was, had); return; }
                    star.On = false;
                    star.Tip = "Save Build";
                }
                else
                {
                    mine.Name = NextBuildName();
                    List<SavedBuild> cur = SavedBuilds();
                    cur.Add(mine);
                    if (!SaveSavedBuilds()) { cur.Remove(mine); return; }
                    star.On = true;
                    star.Tip = "Delete Build";
                    SetStatus("Saved as \"" + mine.Name + "\" in Saved Builds", false, false, true);
                }
                card.Changed(star);
            };

            card.AddButton(CardCanvas.BPin, false).Click = delegate
            {
                SavedBuild curPin = ReadPinned(ModPaths.Root());
                if (curPin != null && curPin.Key == key && (saved == null || curPin.Name == saved.Name)) { SetPinned(null); return; }
                SavedBuild had = saved == null ? FindSaved(key) : null;
                SavedBuild p = (saved != null ? saved : had != null ? had : mine).Clone();
                p.Name = had != null ? had.Name : card.Title;
                SetPinned(p);
            };
            card.PinKey = key;
            card.PinName = saved != null ? saved.Name : null;
            pinCards.RemoveAll(delegate(CardCanvas c) { return c.IsDisposed; });
            pinCards.Add(card);

            CardBtn share = card.AddButton(CardCanvas.BShare, false);
            share.Tip = "Share";
            share.Anchor = card.NewAnchor();
            share.Click = delegate { OpenShareMenu(share.Anchor, card, mine, card.Title); };

            if (saved != null)
            {
                CardBtn dup = card.AddButton(CardCanvas.BCopy, true);
                dup.Tip = "Duplicate";
                dup.Click = delegate
                {
                    SavedBuild copy = saved.Clone();
                    copy.Name = CopyName(saved.Name);
                    List<SavedBuild> all = SavedBuilds();
                    int at = all.IndexOf(saved);
                    all.Insert(at < 0 ? all.Count : at + 1, copy);
                    if (!SaveSavedBuilds()) { all.Remove(copy); return; }
                    SetStatus("Duplicated as \"" + copy.Name + "\"", false);
                    BeginInvoke((MethodInvoker)delegate { RefreshSection(); });
                };

                TextBox rename = new TextBox();
                rename.BorderStyle = BorderStyle.None;
                rename.BackColor = CBtn;
                rename.ForeColor = CText;
                rename.Font = Ui.UiFont(FBody);
                rename.Width = Px(220);
                rename.MaxLength = 60;
                rename.Text = saved.Name;
                rename.TextChanged += delegate
                {
                    string n = rename.Text.Replace("\r", " ").Replace("\n", " ").Trim();
                    string name = n == "" ? "Unnamed Build" : n;
                    if (name == saved.Name) return;
                    if (NameTaken(saved, name)) { SetStatus("Another copy of this build is already named \"" + name + "\"", false); return; }
                    if (!pinRenames.ContainsKey(saved)) pinRenames[saved] = saved.Name;
                    saved.Name = name;
                    card.Title = saved.Name;
                    card.PinName = saved.Name;
                    card.Relayout();
                    SaveSavedBuildsSoon();
                };
                rename.Leave += delegate
                {
                    string n = rename.Text.Replace("\r", " ").Replace("\n", " ").Trim();
                    if ((n == "" ? "Unnamed Build" : n) != saved.Name) rename.Text = saved.Name;
                };
                rename.KeyDown += delegate(object o, KeyEventArgs e)
                {
                    if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; ActiveControl = null; SaveSavedBuilds(); }
                };
                card.Rename = rename;
                card.Controls.Add(rename);

                TextBox notes = new TextBox();
                notes.Multiline = true;
                notes.AcceptsReturn = true;
                notes.ScrollBars = ScrollBars.Vertical;
                notes.BorderStyle = BorderStyle.None;
                notes.BackColor = CBtn;
                notes.ForeColor = CText;
                notes.Font = Ui.UiFont(FBody);
                notes.MaxLength = 2000;
                notes.Size = new Size(Px(300), Px(56));
                notes.Text = (saved.Notes ?? "").Replace("\n", "\r\n");
                notes.HandleCreated += delegate { try { SetWindowTheme(notes.Handle, "DarkMode_Explorer", null); } catch { } };
                notes.TextChanged += delegate
                {
                    saved.Notes = notes.Text.Replace("\r\n", "\n").Replace("\r", "\n");
                    card.Preview = NotesPreview(saved.Notes);
                    SaveSavedBuildsSoon();
                };
                MouseEventHandler wheelPage = delegate(object o, MouseEventArgs e)
                {
                    if (o == notes && notes.Focused) return;
                    HandledMouseEventArgs he = e as HandledMouseEventArgs;
                    if (he != null) he.Handled = true;
                    SendMessage(content.Handle, 0x020A, (IntPtr)(e.Delta << 16), IntPtr.Zero);
                };
                rename.MouseWheel += wheelPage;
                notes.MouseWheel += wheelPage;
                card.Notes = notes;
                card.Controls.Add(notes);
                card.Preview = NotesPreview(saved.Notes);

                card.AddButton(CardCanvas.BChev, false).Click = delegate { card.Toggle(); };
                card.Collapsed = saved.Collapsed;
                card.Toggle = delegate
                {
                    card.Collapsed = !card.Collapsed;
                    saved.Collapsed = card.Collapsed;
                    SaveSavedBuilds();
                    card.Relayout();
                    LayoutRows();
                    content.PerformLayout();
                };
            }

            BuildTile wt = new BuildTile();
            wt.Icon = BsTypeIconForPerkOrSlot;
            wt.Pic = BsImage(w.Icon);
            wt.Title = w.Name;
            wt.Affinity = w.Element ?? "";
            wt.ElemA = ElemImage(w.Element);
            if (wt.ElemA != null && Opposite(w.Element) != "")
            {
                wt.ArmourElems = true;
                wt.ElemB = wt.ElemA;
                wt.ElemA = BsImage("elements/" + Opposite(w.Element) + ".png");
            }
            List<string> wPerks = new List<string>();
            foreach (string p in w.Perks) wPerks.Add("+3 " + p);
            if (bond != null && w.Legendary) foreach (string p in bond.Perks) wPerks.Add("+3 " + p);
            wt.PerkText = wPerks.Count == 0 ? (w.Legendary ? "No bond picked" : "No perk") : string.Join(", ", wPerks.ToArray());
            foreach (string[] spot in r.CellSpots)
                if (spot[0] == "Weapon") { TileCell c = new TileCell(); c.SlotType = spot[1]; c.Perk = spot[2]; wt.Cells.Add(c); }
            wt.Own = BsOwned.State(BuildSearch.WeaponId(w));

            BuildTile lt = new BuildTile();
            lt.Icon = BsTypeIconForPerkOrSlot;
            foreach (string[] spot in r.CellSpots)
                if (spot[0] == "Lantern") { TileCell c = new TileCell(); c.SlotType = spot[1]; c.Perk = spot[2]; lt.Cells.Add(c); }
            FillLanternTile(lt, mine.Lantern);
            lt.Anchor = card.NewAnchor();
            Action<string> pickLan = delegate(string id)
            {
                if (id == (mine.Lantern ?? "")) return;
                mine.Lantern = id;
                FillLanternTile(lt, id);
                card.Invalidate(lt.Bounds);
                LoadoutChanged(mine);
            };
            lt.Open = delegate(Control a) { OpenGearDrop(a, LanternChoices(), "Any Lantern", mine.Lantern, pickLan, true); };
            lt.Clear = pickLan;

            card.Grid.Add(wt);
            for (int pc = 0; pc < 4; pc++) card.Grid.Add(MakeArmourTile(r.Parts[pc], pc, r));
            card.Grid.Add(lt);

            card.Extras.Add(MakeGearTile(card, "Omnicell", BuildSearch.Omnicells, "No Omnicell", mine, -1));
            for (int pi = 0; pi < PartCount(w.Type); pi++)
            {
                List<BsGear> partChoices = PartsFor(w.Type, pi, w.Name);
                SetPart(mine, pi, FixPart(partChoices, GetPart(mine, pi)));
                card.Extras.Add(MakeGearTile(card, PartLabel(pi, w.Type), partChoices, "No " + PartLabel(pi, w.Type), mine, pi));
            }

            Dictionary<string, int> totals = new Dictionary<string, int>();
            List<string> order = saved != null ? new List<string>() : new List<string>(BuildReq().Keys);
            Action<string> add = delegate(string perk)
            {
                if (string.IsNullOrEmpty(perk)) return;
                int v;
                totals.TryGetValue(perk, out v);
                totals[perk] = v + 3;
                if (!order.Contains(perk)) order.Add(perk);
            };
            foreach (string p in w.Perks) add(p);
            if (bond != null && w.Legendary) foreach (string p in bond.Perks) add(p);
            for (int pc = 0; pc < 4; pc++) add(r.Parts[pc].Pieces[0].Perk);
            foreach (string p in r.CellPerks) add(p);
            List<string> sorted = new List<string>();
            foreach (string p in order) if (totals.ContainsKey(p) && totals[p] >= 6) sorted.Add(p);
            foreach (string p in order) if (totals.ContainsKey(p) && totals[p] < 6) sorted.Add(p);
            foreach (string p in sorted)
            {
                int v = totals[p];
                CardPerk line = new CardPerk();
                line.Perk = p;
                line.Value = Math.Min(6, v);
                line.Over = Math.Max(0, v - 6);
                line.Icon = BsTypeIconForPerkOrSlot(p);
                BsPerk info = BuildSearch.FindPerk(p);
                if (info != null)
                    line.Tip = p + " +" + line.Value + "\n\n" + (bsAllRanks ? BsRanksText(info, 60, line.Value) : BsWrap(info.RankText(line.Value >= 6 ? 6 : 3), 60));
                card.Perks.Add(line);
            }
            return card;
        }
    }
}
