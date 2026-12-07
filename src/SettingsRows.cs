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
        class RcPart
        {
            public int Kind;
            public Rectangle Rel, Rect;
            public string Value, Text, Tip;
        }

        class RcItem
        {
            public int Kind;
            public string Text, Desc, ShownDesc;
            public bool First, GroupFirst;
            public SettingDef Def;
            public Action Click;
            public Rectangle Bounds;
            public Size EditorSize, TitleSize, DescSize;
            public Point EditorAt;
            public int DescW = -1, LabelY;
            public decimal Num;
            public readonly List<RcPart> Parts = new List<RcPart>();
        }

        class RowCanvas : Control
        {
            const int PTab = 1, PPreview = 2, PSeg = 3, PDrop = 4, PSwatch = 5, PHex = 6, PNumText = 7, PUp = 8, PDown = 9, PKey = 10, PButton = 11, PBadge = 12, PSwitch = 13, PReset = 14, PDesc = 15;
            const TextFormatFlags OneLine = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            const TextFormatFlags Wrap = TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak;
            static readonly Color NumDim = Mix(CSub, CBorder, 0.25);
            static readonly Color ArrowOff = Mix(CBorder, CSub, 0.5);
            static int hexH;
            static double hexK;

            readonly SettingsWindow win;
            readonly List<RcItem> items = new List<RcItem>();
            readonly List<Rectangle> groups = new List<Rectangle>();
            readonly Timer repeat = new Timer();
            RcItem downItem, editItem, dropItem, skipDrop, repeatItem;
            RcPart hotPart, downPart;
            TextBox edit;
            bool editHex;
            Control anchor;
            int repeatDir;
            string tip;

            public RowCanvas(SettingsWindow win)
            {
                this.win = win;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                SetStyle(ControlStyles.Selectable, false);
                BackColor = CBg;
                Margin = Padding.Empty;
                repeat.Tick += delegate
                {
                    if ((Control.MouseButtons & MouseButtons.Left) == 0) { StopRepeat(); return; }
                    repeat.Interval = 60;
                    Step(repeatItem, repeatDir);
                };
            }

            static int ArrowW { get { return Px(18); } }

            static int HexH
            {
                get
                {
                    if (hexH == 0 || hexK != Ui.K)
                        using (TextBox t = new TextBox())
                        {
                            t.BorderStyle = BorderStyle.FixedSingle;
                            t.Font = Ui.UiFont("Consolas", FBody, FontStyle.Regular);
                            hexH = t.PreferredHeight;
                            hexK = Ui.K;
                        }
                    return hexH;
                }
            }

            static Size Measure(string text, Font f)
            {
                return TextRenderer.MeasureText(text, f, new Size(int.MaxValue, int.MaxValue), OneLine);
            }

            static int TextW(string text, Font f)
            {
                return TextRenderer.MeasureText(text, f).Width;
            }

            public void AddTabs(string cur)
            {
                RcItem it = new RcItem();
                it.Kind = 0;
                it.Text = cur;
                for (int i = 0; i < SettingsTabs.Length; i++)
                {
                    RcPart p = new RcPart();
                    p.Kind = PTab;
                    p.Value = SettingsTabs[i];
                    p.Text = SettingsTabNames[i];
                    it.Parts.Add(p);
                }
                items.Add(it);
            }

            public void AddHeading(string page, string group, bool first)
            {
                RcItem it = new RcItem();
                it.Kind = 1;
                it.Text = group.ToUpperInvariant();
                it.First = first;
                string[] buttons = PreviewButtons(page, group);
                if (buttons != null)
                {
                    Font bf = Ui.UiFont(FSmall, FontStyle.Bold);
                    for (int i = 0; i + 1 < buttons.Length; i += 2)
                    {
                        RcPart p = new RcPart();
                        p.Kind = PPreview;
                        p.Text = buttons[i];
                        p.Value = buttons[i + 1];
                        p.Rel = new Rectangle(0, 0, TextW(p.Text, bf) + Px(24), Px(28));
                        it.Parts.Add(p);
                    }
                }
                items.Add(it);
            }

            public void AddSetting(SettingDef d, string desc)
            {
                string tags = "";
                string extra = d.Tags ?? "";
                bool tweak = d.Section == "Tweaks";
                foreach (char c in extra) if (c != 'H') tags += c;
                if (d.Restart && !tweak) tags += "R";
                if (extra.IndexOf('H') >= 0 && !tweak) tags += "H";
                RcItem it = NewRow(d.Label, desc, tags);
                it.Def = d;
                BuildEditor(it);
                RcPart r = Part(PReset, new Rectangle(0, 0, Px(28), Px(28)), null, null);
                r.Tip = "Reset to default";
                it.Parts.Add(r);
                items.Add(it);
            }

            public void AddButtonRow(string label, string desc, string button, Action click)
            {
                RcItem it = NewRow(label, desc, "");
                it.Click = click;
                RcPart p = new RcPart();
                p.Kind = PButton;
                p.Text = button;
                p.Rel = new Rectangle(0, 0, Px(80), Px(32));
                it.Parts.Add(p);
                it.EditorSize = p.Rel.Size;
                items.Add(it);
            }

            RcItem NewRow(string label, string desc, string tags)
            {
                RcItem it = new RcItem();
                it.Kind = 2;
                it.Text = label;
                it.Desc = desc ?? "";
                it.TitleSize = Measure(label, Ui.UiFont(FTitle, FontStyle.Bold));
                foreach (char c in tags)
                {
                    RcPart b = new RcPart();
                    b.Kind = PBadge;
                    b.Value = c.ToString();
                    b.Tip = TagTip(c);
                    b.Rel = new Rectangle(0, 0, TagWidth(TagText(c)), TagH);
                    it.Parts.Add(b);
                }
                RcPart dp = new RcPart();
                dp.Kind = PDesc;
                it.Parts.Add(dp);
                return it;
            }

            static RcPart Part(int kind, Rectangle rel, string value, string text)
            {
                RcPart p = new RcPart();
                p.Kind = kind;
                p.Rel = rel;
                p.Value = value;
                p.Text = text;
                return p;
            }

            void AddNumParts(RcItem it, int x, int y)
            {
                int w = Px(90), h = Px(30);
                it.Parts.Add(Part(PNumText, new Rectangle(x, y, w, h), null, null));
                it.Parts.Add(Part(PUp, new Rectangle(x + w - ArrowW - 1, y + 1, ArrowW, (h - 2) / 2), null, null));
                it.Parts.Add(Part(PDown, new Rectangle(x + w - ArrowW - 1, y + 1 + (h - 2) / 2, ArrowW, h - 2 - (h - 2) / 2), null, null));
            }

            void BuildEditor(RcItem it)
            {
                SettingDef d = it.Def;
                Font reg = Ui.UiFont(FBody), bold = Ui.UiFont(FBody, FontStyle.Bold);
                switch (d.Kind)
                {
                    case "choice":
                    {
                        if (d.Values == SettingSchema.OnOff)
                        {
                            RcPart sw = Part(PSwitch, new Rectangle(0, 0, Px(44), Px(24)), null, null);
                            it.Parts.Add(sw);
                            it.EditorSize = sw.Rel.Size;
                            break;
                        }
                        int cols = d.Key == "pinned_build_position" ? 2 : 0, cellW = Px(48);
                        foreach (string lb in d.Labels) cellW = Math.Max(cellW, TextW(lb, bold) + Px(24));
                        int x = SegPad;
                        for (int i = 0; i < d.Values.Length; i++)
                        {
                            Rectangle r = new Rectangle(x, SegPad, Math.Max(Px(48), TextW(d.Labels[i], reg) + Px(24)), Px(30));
                            if (cols > 0) r = new Rectangle(SegPad + (i % cols) * (cellW + SegGap), SegPad + (i / cols) * (Px(30) + SegGap), cellW, Px(30));
                            x += r.Width + SegGap;
                            it.Parts.Add(Part(PSeg, r, d.Values[i], d.Labels[i]));
                        }
                        it.EditorSize = new Size(x - SegGap + SegPad, Px(30) + SegPad * 2);
                        if (cols > 0)
                            it.EditorSize = new Size(cols * (cellW + SegGap) - SegGap + SegPad * 2,
                                ((d.Values.Length + cols - 1) / cols) * (Px(30) + SegGap) - SegGap + SegPad * 2);
                        break;
                    }
                    case "dropdown":
                    {
                        int w = Px(140);
                        foreach (string lb in d.Labels) w = Math.Max(w, TextW(lb, reg) + Px(44));
                        it.Parts.Add(Part(PDrop, new Rectangle(0, 0, w, Px(30)), null, null));
                        it.EditorSize = new Size(w, Px(30));
                        break;
                    }
                    case "color":
                    {
                        it.Parts.Add(Part(PSwatch, new Rectangle(0, 0, Px(36), Px(30)), null, null));
                        it.Parts.Add(Part(PHex, new Rectangle(Px(44), (Px(30) - HexH) / 2, Px(86), HexH), null, null));
                        it.EditorSize = new Size(Px(130), Px(30));
                        break;
                    }
                    case "num":
                    {
                        bool isAuto;
                        it.Num = ParseNum(d, win.Value(d), out isAuto);
                        if (!d.Auto)
                        {
                            AddNumParts(it, 0, 0);
                            it.EditorSize = new Size(Px(90), Px(30));
                            break;
                        }
                        int x = SegPad;
                        foreach (string mode in new string[] { "auto", "custom" })
                        {
                            string text = mode == "auto" ? "Auto" : "Custom";
                            int w = TextW(text, reg) + Px(24);
                            it.Parts.Add(Part(PSeg, new Rectangle(x, SegPad, w, Px(30)), mode, text));
                            x += w + SegGap;
                        }
                        int hostH = Px(30) + SegPad * 2;
                        int bx = x - SegGap + SegPad + Px(8);
                        AddNumParts(it, bx, (hostH - Px(30)) / 2);
                        it.EditorSize = new Size(bx + Px(90), hostH);
                        break;
                    }
                    case "key":
                    {
                        RcPart k = Part(PKey, new Rectangle(0, 0, Px(150), Px(32)), null, null);
                        k.Tip = "Click, then press a key. Esc cancels";
                        it.Parts.Add(k);
                        it.EditorSize = k.Rel.Size;
                        break;
                    }
                }
            }

            static decimal ParseNum(SettingDef d, string v, out bool isAuto)
            {
                v = (v ?? "").Trim();
                isAuto = d.Auto && string.Equals(v, "auto", StringComparison.OrdinalIgnoreCase);
                double num;
                if (isAuto || !double.TryParse(v, NumberStyles.Float, Inv, out num) || double.IsNaN(num))
                {
                    if (!double.TryParse(d.Def, NumberStyles.Float, Inv, out num)) num = d.Min;
                }
                num = Math.Max(d.Min, Math.Min(d.Max, num));
                return (decimal)Math.Round(num, d.Decimals);
            }

            bool NumAuto(RcItem it)
            {
                bool isAuto;
                decimal v = ParseNum(it.Def, win.Value(it.Def), out isAuto);
                if (!isAuto) it.Num = v;
                return isAuto;
            }

            static string NumText(RcItem it)
            {
                return it.Num.ToString(it.Def.Decimals > 0 ? "F" + it.Def.Decimals : "0", Inv);
            }

            Color CurColor(RcItem it)
            {
                Color? parsed = App.ParseColor(win.Value(it.Def));
                return parsed.HasValue ? parsed.Value : App.ParseColor(it.Def.Def).Value;
            }

            static RcPart Find(RcItem it, int kind)
            {
                foreach (RcPart p in it.Parts) if (p.Kind == kind) return p;
                return null;
            }

            static string TrimToLines(string text, Font f, int width, int maxH)
            {
                string[] words = text.Split(' ');
                int lo = 0, hi = words.Length;
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) / 2;
                    string t = string.Join(" ", words, 0, mid).TrimEnd('.', ',', ';', ':') + "...";
                    if (TextRenderer.MeasureText(t, f, new Size(width, int.MaxValue), Wrap).Height <= maxH) lo = mid;
                    else hi = mid - 1;
                }
                return lo == 0 ? "..." : string.Join(" ", words, 0, lo).TrimEnd('.', ',', ';', ':') + "...";
            }

            bool AtDefault(RcItem it)
            {
                SettingDef d = it.Def;
                if (d == null) return true;
                return string.Equals(SettingSchema.Normalize(d, win.Value(d)), SettingSchema.Normalize(d, win.DefaultOf(d)), StringComparison.OrdinalIgnoreCase);
            }

            public void LayoutAt(int w)
            {
                w = Math.Max(Px(300), w);
                Font descF = Ui.UiFont(FSmall);
                int lineH = Measure("Ag", descF).Height;
                int pad = Px(16);
                int y = 0;
                groups.Clear();
                int groupTop = -1;
                for (int idx = 0; idx < items.Count; idx++)
                {
                    RcItem it = items[idx];
                    if (it.Kind != 2 && groupTop >= 0)
                    {
                        groups.Add(new Rectangle(0, groupTop, w, y - groupTop));
                        groupTop = -1;
                    }
                    if (it.Kind == 0)
                    {
                        int n = Math.Max(1, it.Parts.Count), gap = Px(8);
                        int each = Math.Max(Px(40), (w - (n - 1) * gap) / n), x = 0;
                        for (int k = 0; k < it.Parts.Count; k++)
                        {
                            int tw = k == n - 1 ? Math.Max(Px(40), w - (n - 1) * (each + gap)) : each;
                            it.Parts[k].Rect = new Rectangle(x, y, tw, Px(32));
                            x += tw + gap;
                        }
                        it.Bounds = new Rectangle(0, y, w, Px(32));
                        y += Px(32) + Px(16);
                        continue;
                    }
                    if (it.Kind == 1)
                    {
                        if (!it.First) y += Px(16);
                        int lh = Measure(it.Text, Ui.UiFont(FHead, FontStyle.Bold)).Height;
                        int h = lh;
                        foreach (RcPart p in it.Parts) h = Math.Max(h, p.Rel.Height);
                        int bx = w;
                        for (int k = it.Parts.Count - 1; k >= 0; k--)
                        {
                            RcPart p = it.Parts[k];
                            p.Rect = new Rectangle(bx - p.Rel.Width, y, p.Rel.Width, p.Rel.Height);
                            bx = p.Rect.Left - Px(8);
                        }
                        it.Bounds = new Rectangle(0, y, w, h);
                        it.LabelY = y + h - lh;
                        y += h + Px(8);
                        continue;
                    }
                    it.GroupFirst = groupTop < 0;
                    if (groupTop < 0)
                    {
                        if (idx > 0 && items[idx - 1].Kind == 2) y += Px(16);
                        groupTop = y;
                    }
                    Size es = it.EditorSize;
                    int editorX = w - pad - es.Width;
                    int resetW = it.Def != null ? Px(28) + Px(8) : 0;
                    bool stack = editorX - resetW < pad + Px(120);
                    int textR = stack ? w - pad - resetW : editorX - resetW;
                    int dw = Math.Max(Px(120), textR - Px(24) - pad);
                    if (dw != it.DescW)
                    {
                        it.DescW = dw;
                        it.ShownDesc = it.Desc;
                        if (it.Desc == "") it.DescSize = Size.Empty;
                        else
                        {
                            it.DescSize = TextRenderer.MeasureText(it.Desc, descF, new Size(dw, int.MaxValue), Wrap);
                            if (it.DescSize.Height > lineH * 2)
                            {
                                it.ShownDesc = TrimToLines(it.Desc, descF, dw, lineH * 2);
                                it.DescSize = new Size(dw, lineH * 2);
                            }
                        }
                    }
                    int textH = it.TitleSize.Height + (it.DescSize.Height > 0 ? Px(4) + it.DescSize.Height : 0);
                    int rowH = stack ? textH + Px(8) + es.Height + Px(32) : Math.Max(textH + Px(32), es.Height + Px(32));
                    it.Bounds = new Rectangle(0, y, w, rowH);
                    int textY = stack ? y + (rowH - textH - Px(8) - es.Height) / 2 : y + (rowH - textH) / 2;
                    it.EditorAt = stack ? new Point(pad, textY + textH + Px(8)) : new Point(editorX, y + (rowH - es.Height) / 2);
                    it.LabelY = textY;
                    int tagX = pad + it.TitleSize.Width + Px(8);
                    foreach (RcPart p in it.Parts)
                    {
                        if (p.Kind == PBadge)
                        {
                            if (tagX + p.Rel.Width > textR - Px(8)) { p.Rect = Rectangle.Empty; tagX = textR; continue; }
                            p.Rect = new Rectangle(tagX, textY + (it.TitleSize.Height - p.Rel.Height) / 2, p.Rel.Width, p.Rel.Height);
                            tagX += p.Rel.Width + Px(4);
                        }
                        else if (p.Kind == PDesc)
                            p.Rect = it.ShownDesc != it.Desc ? new Rectangle(pad, textY + it.TitleSize.Height + Px(4), it.DescSize.Width, it.DescSize.Height) : Rectangle.Empty;
                        else if (p.Kind == PReset)
                            p.Rect = stack ? new Rectangle(w - pad - p.Rel.Width, textY + (it.TitleSize.Height - p.Rel.Height) / 2, p.Rel.Width, p.Rel.Height)
                                : new Rectangle(editorX - Px(8) - p.Rel.Width, y + (rowH - p.Rel.Height) / 2, p.Rel.Width, p.Rel.Height);
                        else
                            p.Rect = new Rectangle(it.EditorAt.X + p.Rel.X, it.EditorAt.Y + p.Rel.Y, p.Rel.Width, p.Rel.Height);
                    }
                    foreach (RcPart p in it.Parts)
                        if (p.Kind == PDesc) p.Tip = p.Rect.IsEmpty ? null : BsWrap(it.Desc, 60);
                    y += rowH;
                }
                if (groupTop >= 0) groups.Add(new Rectangle(0, groupTop, w, y - groupTop));
                Size want = new Size(w, Math.Max(1, y));
                if (Size != want) Size = want;
                PlaceFloaters();
                Invalidate();
            }

            void PlaceFloaters()
            {
                if (anchor != null && dropItem != null)
                {
                    RcPart p = Find(dropItem, PDrop);
                    if (p != null) anchor.Location = new Point(p.Rect.X, p.Rect.Bottom - 1);
                }
                if (edit != null && editItem != null) PlaceEdit();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(CBg);
                Rectangle clip = win.ShownPart(this, e.ClipRectangle);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                foreach (Rectangle gr in groups)
                {
                    if (!gr.IntersectsWith(clip)) continue;
                    using (GraphicsPath path = RoundedRect(new Rectangle(gr.X, gr.Y, gr.Width - 1, gr.Height - 1), RLg))
                    {
                        using (SolidBrush f = new SolidBrush(CRow)) g.FillPath(f, path);
                        using (Pen p = new Pen(CBorder)) g.DrawPath(p, path);
                    }
                }
                foreach (RcItem it in items)
                {
                    if (!it.Bounds.IntersectsWith(clip)) continue;
                    if (it.Kind == 0) PaintTabs(g, it);
                    else if (it.Kind == 1) PaintHeading(g, it);
                    else PaintRow(g, it);
                }
            }

            bool Hot(RcPart p) { return p == hotPart && p != null; }
            bool Down(RcPart p) { return p == downPart && p == hotPart && p != null && (Control.MouseButtons & MouseButtons.Left) != 0; }

            void PaintButton(Graphics g, RcPart p, string text, Font f, Color baseFill, Color baseEdge, Color tc)
            {
                bool hot = Hot(p);
                Color fill = !hot ? baseFill : baseFill.ToArgb() == CBtn.ToArgb() ? CBtnHover : Mix(baseFill, Color.White, 0.08);
                Color edge = baseEdge;
                if (Down(p)) fill = Mix(fill, Color.White, 0.12);
                Rectangle r = p.Rect;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath path = RoundedRect(new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), RMd))
                {
                    using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, path);
                    using (Pen pen = new Pen(edge)) g.DrawPath(pen, path);
                }
                TextRenderer.DrawText(g, text, f, new Rectangle(r.X + Px(8), r.Y, Math.Max(1, r.Width - Px(16)), r.Height), tc,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | OneLine | TextFormatFlags.EndEllipsis);
            }

            void PaintTabs(Graphics g, RcItem it)
            {
                foreach (RcPart p in it.Parts)
                {
                    bool on = p.Value == it.Text;
                    PaintButton(g, p, p.Text, Ui.UiFont(FBody, on ? FontStyle.Bold : FontStyle.Regular),
                        on ? CGoldBg : CBtn, on ? CGold : CBorder, CText);
                }
            }

            void PaintHeading(Graphics g, RcItem it)
            {
                TextRenderer.DrawText(g, it.Text, Ui.UiFont(FHead, FontStyle.Bold), new Point(Px(2), it.LabelY), CGold, OneLine);
                foreach (RcPart p in it.Parts)
                    PaintButton(g, p, p.Text, Ui.UiFont(FSmall, FontStyle.Bold), CBtn, CBorder, win.PreviewOn(p.Value) ? CText : ArrowOff);
            }

            void PaintRow(Graphics g, RcItem it)
            {
                Rectangle b = it.Bounds;
                int pad = Px(16);
                g.SmoothingMode = SmoothingMode.None;
                if (!it.GroupFirst)
                    using (Pen p = new Pen(CBorder)) g.DrawLine(p, b.X + pad, b.Y, b.Right - pad - 1, b.Y);
                TextRenderer.DrawText(g, it.Text, Ui.UiFont(FTitle, FontStyle.Bold), new Rectangle(b.X + pad, it.LabelY, it.DescW + Px(16), it.TitleSize.Height), CText, OneLine | TextFormatFlags.EndEllipsis);
                if (it.DescSize.Height > 0)
                    TextRenderer.DrawText(g, it.ShownDesc, Ui.UiFont(FSmall), new Rectangle(b.X + pad, it.LabelY + it.TitleSize.Height + Px(4), it.DescW, it.DescSize.Height), CSub, Wrap);
                foreach (RcPart p in it.Parts)
                {
                    if (p.Kind != PBadge || p.Rect.IsEmpty) continue;
                    char c = p.Value[0];
                    Color fg, bg;
                    TagColors(c, out fg, out bg);
                    DrawTag(g, TagText(c), p.Rect.X, p.Rect.Y + p.Rect.Height / 2, fg, bg);
                }
                if (it.Def == null)
                {
                    RcPart btn = Find(it, PButton);
                    if (btn != null) PaintButton(g, btn, btn.Text, Ui.UiFont(FBody), CBtn, CBorder, CText);
                    return;
                }
                if (!AtDefault(it)) PaintReset(g, Find(it, PReset));
                switch (it.Def.Kind)
                {
                    case "choice":
                        if (it.Def.Values == SettingSchema.OnOff) PaintSwitch(g, it, SettingSchema.Normalize(it.Def, win.Value(it.Def)) == "true");
                        else PaintSegments(g, it, SettingSchema.Normalize(it.Def, win.Value(it.Def)));
                        break;
                    case "dropdown": PaintDrop(g, it); break;
                    case "color": PaintColor(g, it); break;
                    case "num":
                    {
                        bool isAuto = NumAuto(it);
                        if (it.Def.Auto) PaintSegments(g, it, isAuto ? "auto" : "custom");
                        PaintNum(g, it, !isAuto);
                        break;
                    }
                    case "key":
                    {
                        RcPart k = Find(it, PKey);
                        bool cap = win.captureCanvas == this && win.captureDef == it.Def;
                        PaintButton(g, k, cap ? "Press a key..." : KeyText(win.Value(it.Def)), Ui.UiFont(FBody), CBtn, cap ? CGold : CBorder, CText);
                        break;
                    }
                }
            }

            void PaintReset(Graphics g, RcPart p)
            {
                if (p == null) return;
                bool hot = Hot(p);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (hot)
                    using (GraphicsPath path = RoundedRect(new Rectangle(p.Rect.X, p.Rect.Y, p.Rect.Width - 1, p.Rect.Height - 1), RMd))
                    using (SolidBrush f = new SolidBrush(CBtnHover))
                        g.FillPath(f, path);
                int s = Px(16);
                DrawGlyph(g, "reset", new RectangleF(p.Rect.X + (p.Rect.Width - s) / 2f, p.Rect.Y + (p.Rect.Height - s) / 2f, s, s), hot ? CText : CSub);
            }

            static Bitmap switchOn;
            static int switchOnArgb;

            void PaintSwitch(Graphics g, RcItem it, bool on)
            {
                RcPart p = Find(it, PSwitch);
                if (p == null) return;
                bool hot = Hot(p);
                Image img = BsImageAt(ModPaths.Root(), on ? "toggle/on.png" : "toggle/off.png");
                if (img == null) return;
                if (on)
                {
                    if (switchOn == null || switchOnArgb != CPill.ToArgb())
                    {
                        Bitmap bmp = new Bitmap(img);
                        BitmapData bd = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                        try
                        {
                            int[] px = new int[bd.Width * bd.Height];
                            Marshal.Copy(bd.Scan0, px, 0, px.Length);
                            int[] v = new int[px.Length];
                            double sum = 0;
                            int n = 0;
                            for (int i = 0; i < px.Length; i++)
                            {
                                Color c = Color.FromArgb(px[i]);
                                float hue = c.GetHue();
                                if (c.A == 0 || c.GetSaturation() < 0.3f || hue < 160f || hue > 220f) continue;
                                v[i] = Math.Max(1, (int)Math.Max(c.R, Math.Max(c.G, c.B)));
                                sum += v[i];
                                n++;
                            }
                            double avg = n > 0 ? sum / n : 1;
                            for (int i = 0; i < px.Length; i++)
                            {
                                if (v[i] == 0) continue;
                                double f = v[i] / avg;
                                px[i] = Color.FromArgb((px[i] >> 24) & 0xFF, Math.Min(255, (int)Math.Round(CPill.R * f)), Math.Min(255, (int)Math.Round(CPill.G * f)), Math.Min(255, (int)Math.Round(CPill.B * f))).ToArgb();
                            }
                            Marshal.Copy(px, 0, bd.Scan0, px.Length);
                        }
                        finally { bmp.UnlockBits(bd); }
                        Dictionary<long, Bitmap> gone;
                        if (switchOn != null && fitCache.TryGetValue(switchOn, out gone)) { foreach (Bitmap gb in gone.Values) gb.Dispose(); fitCache.Remove(switchOn); }
                        if (switchOn != null) switchOn.Dispose();
                        switchOn = bmp;
                        switchOnArgb = CPill.ToArgb();
                    }
                    img = switchOn;
                }
                int w = Math.Min(p.Rect.Width, p.Rect.Height * 2), h = w / 2;
                Rectangle r = new Rectangle(p.Rect.X + (p.Rect.Width - w) / 2, p.Rect.Y + (p.Rect.Height - h) / 2, w, h);
                if (!hot) { DrawFit(g, img, r, null); return; }
                float s = 1.2f;
                ColorMatrix cm = new ColorMatrix(new float[][] {
                    new float[] { s, 0, 0, 0, 0 },
                    new float[] { 0, s, 0, 0, 0 },
                    new float[] { 0, 0, s, 0, 0 },
                    new float[] { 0, 0, 0, 1, 0 },
                    new float[] { 0, 0, 0, 0, 1 } });
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetColorMatrix(cm);
                    DrawFit(g, img, r, ia);
                }
            }

            void PaintSegments(Graphics g, RcItem it, string cur)
            {
                Rectangle u = Rectangle.Empty;
                foreach (RcPart p in it.Parts) if (p.Kind == PSeg) u = u.IsEmpty ? p.Rect : Rectangle.Union(u, p.Rect);
                if (u.IsEmpty) return;
                u.Inflate(SegPad, SegPad);
                u.Width -= 1; u.Height -= 1;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath path = RoundedRect(u, RMd))
                {
                    using (SolidBrush f = new SolidBrush(CBg)) g.FillPath(f, path);
                    using (Pen p = new Pen(CBorder)) g.DrawPath(p, path);
                }
                foreach (RcPart p in it.Parts)
                {
                    if (p.Kind != PSeg) continue;
                    bool on = p.Value == cur, hot = Hot(p);
                    Rectangle rc = new Rectangle(p.Rect.X, p.Rect.Y, p.Rect.Width - 1, p.Rect.Height - 1);
                    Color tc;
                    if (on)
                    {
                        Color pill = hot ? Mix(CPill, Color.White, 0.12) : CPill;
                        using (GraphicsPath path = RoundedRect(rc, RSm))
                        using (SolidBrush f = new SolidBrush(pill))
                            g.FillPath(f, path);
                        tc = OnAccentText(pill);
                    }
                    else
                    {
                        if (hot)
                            using (GraphicsPath path = RoundedRect(rc, RSm))
                            using (SolidBrush f = new SolidBrush(CBtnHover))
                                g.FillPath(f, path);
                        tc = hot ? CText : Mix(CSub, CText, 0.55);
                    }
                    TextRenderer.DrawText(g, p.Text, Ui.UiFont(FBody, on ? FontStyle.Bold : FontStyle.Regular), p.Rect, tc,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | OneLine);
                }
            }

            void PaintDrop(Graphics g, RcItem it)
            {
                RcPart p = Find(it, PDrop);
                SettingDef d = it.Def;
                bool open = dropItem == it && win.openDrop != null;
                bool hot = Hot(p) || open;
                string cur = SettingSchema.Normalize(d, win.Value(d));
                int idx = Array.IndexOf(d.Values, cur);
                string text = idx >= 0 ? d.Labels[idx] : cur;
                Rectangle r = p.Rect;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath path = RoundedRect(new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), RMd))
                using (SolidBrush f = new SolidBrush(hot ? CBtnHover : CBtn))
                using (Pen pen = new Pen(open ? CGold : CBorder))
                {
                    g.FillPath(f, path);
                    g.DrawPath(pen, path);
                }
                TextRenderer.DrawText(g, text, Ui.UiFont(FBody), new Rectangle(r.X + Px(12), r.Y, r.Width - Px(32), r.Height), CText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | OneLine | TextFormatFlags.EndEllipsis);
                int cx = r.Right - Px(16), cy = r.Y + r.Height / 2;
                DrawGlyph(g, "chevron-down", new RectangleF(cx - Px(8), cy - Px(8), Px(16), Px(16)), hot ? CText : CSub);
            }

            void PaintColor(Graphics g, RcItem it)
            {
                Color cur = CurColor(it);
                RcPart sw = Find(it, PSwatch);
                bool hot = Hot(sw);
                RectangleF rc = new RectangleF(sw.Rect.X + PxF(1f), sw.Rect.Y + PxF(1f), sw.Rect.Width - PxF(2.5f), sw.Rect.Height - PxF(2.5f));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath path = RoundedRectF(rc, RMd))
                {
                    using (SolidBrush b = new SolidBrush(cur)) g.FillPath(b, path);
                    using (Pen p = new Pen(hot ? Mix(CBorder, CText, 0.5) : CBorder, hot ? PxF(1.5f) : 1f)) g.DrawPath(p, path);
                }
                RcPart hx = Find(it, PHex);
                bool editing = editItem == it && editHex;
                Rectangle r = hx.Rect;
                using (GraphicsPath path = RoundedRect(new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), RSm))
                {
                    using (SolidBrush f = new SolidBrush(Hot(hx) && !editing ? CBtnHover : CBtn)) g.FillPath(f, path);
                    using (Pen p = new Pen(Hot(hx) ? Mix(CBorder, CText, 0.18) : CBorder)) g.DrawPath(p, path);
                }
                if (editing) return;
                TextRenderer.DrawText(g, Hex(cur), Ui.UiFont("Consolas", FBody, FontStyle.Regular), new Rectangle(r.X + Px(4), r.Y, r.Width - Px(8), r.Height), CText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | OneLine);
            }

            void PaintNum(Graphics g, RcItem it, bool enabled)
            {
                bool editing = editItem == it && !editHex;
                RcPart box = Find(it, PNumText);
                Rectangle r = box.Rect;
                using (GraphicsPath path = RoundedRect(new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), RSm))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (SolidBrush f = new SolidBrush(enabled && Hot(box) && !editing ? CBtnHover : CBtn)) g.FillPath(f, path);
                    using (Region keep = g.Clip)
                    {
                        g.SetClip(path, CombineMode.Intersect);
                        foreach (RcPart p in it.Parts)
                        {
                            if (p.Kind != PUp && p.Kind != PDown) continue;
                            bool lit = enabled && Hot(p);
                            g.SmoothingMode = SmoothingMode.None;
                            using (SolidBrush f = new SolidBrush(lit ? CBtnHover : CBtn)) g.FillRectangle(f, p.Rect);
                            float cx = p.Rect.X + p.Rect.Width / 2f, cy = p.Rect.Y + p.Rect.Height / 2f + (p.Kind == PUp ? 0.5f : -0.5f);
                            float s = PxF(12f);
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            DrawGlyph(g, p.Kind == PUp ? "chevron-up" : "chevron-down", new RectangleF(cx - s / 2f, cy - s / 2f, s, s), !enabled ? ArrowOff : lit ? CText : CSub);
                        }
                        g.Clip = keep;
                    }
                    using (Pen p = new Pen(CBorder))
                    {
                        g.DrawPath(p, path);
                        g.SmoothingMode = SmoothingMode.None;
                        g.DrawLine(p, r.Right - ArrowW - 2, r.Y + 1, r.Right - ArrowW - 2, r.Bottom - 2);
                    }
                }
                if (editing) return;
                TextRenderer.DrawText(g, NumText(it), Ui.UiFont(FBody), new Rectangle(r.X + Px(8), r.Y, r.Width - ArrowW - Px(16), r.Height),
                    enabled ? CText : NumDim, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | OneLine);
            }

            bool HitAt(Point pt, out RcItem hitItem, out RcPart hitPart)
            {
                hitItem = null;
                hitPart = null;
                foreach (RcItem it in items)
                {
                    if (!it.Bounds.Contains(pt)) continue;
                    for (int k = it.Parts.Count - 1; k >= 0; k--)
                    {
                        RcPart p = it.Parts[k];
                        if (!p.Rect.Contains(pt)) continue;
                        if ((p.Kind == PNumText || p.Kind == PUp || p.Kind == PDown) && it.Def.Auto && NumAuto(it)) continue;
                        if (p.Kind == PReset && AtDefault(it)) continue;
                        hitItem = it;
                        hitPart = p;
                        return true;
                    }
                    return false;
                }
                return false;
            }

            void InvalidatePart(RcPart p)
            {
                if (p == null) return;
                Rectangle r = p.Rect;
                r.Inflate(Px(6), Px(6));
                Invalidate(r);
            }

            void SetHot(RcItem it, RcPart p)
            {
                if (p != null && p.Kind == PPreview && !win.PreviewOn(p.Value)) p = null;
                if (p == hotPart) return;
                if (repeatItem != null && p != downPart) StopRepeat();
                InvalidatePart(hotPart);
                hotPart = p;
                InvalidatePart(hotPart);
                Cursor = p != null && p.Kind != PBadge && p.Kind != PDesc ? Cursors.Hand : Cursors.Default;
                tip = p != null ? p.Tip : null;
                win.HideChipTip();
                if (tip != null) win.ShowChipTipSoon(this, p.Rect, tip, false);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                RcItem it;
                RcPart p;
                HitAt(e.Location, out it, out p);
                SetHot(it, p);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                SetHot(null, null);
                StopRepeat();
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left) return;
                RcItem it;
                RcPart p;
                HitAt(e.Location, out it, out p);
                if (editItem != null) CloseEdit(true);
                SetHot(it, p);
                downItem = it;
                downPart = p;
                skipDrop = p != null && p.Kind == PDrop && win.openDrop != null && dropItem == it ? it : null;
                if (p == null) return;
                InvalidatePart(p);
                if (p.Kind == PUp) StartRepeat(it, 1);
                else if (p.Kind == PDown) StartRepeat(it, -1);
                else if (p.Kind == PNumText) OpenEdit(it, false);
                else if (p.Kind == PHex) OpenEdit(it, true);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (e.Button != MouseButtons.Left) return;
                StopRepeat();
                RcItem it = downItem;
                RcPart p = downPart;
                downItem = null;
                downPart = null;
                InvalidatePart(p);
                if (p == null) return;
                RcItem hi;
                RcPart hp;
                HitAt(e.Location, out hi, out hp);
                SetHot(hi, hp);
                if (hp != p) return;
                Activate(it, p);
            }

            void Activate(RcItem it, RcPart p)
            {
                SettingDef d = it.Def;
                switch (p.Kind)
                {
                    case PTab:
                    {
                        string key = p.Value;
                        if (win.section != key) win.BeginInvoke((MethodInvoker)delegate { win.ShowSection(key); });
                        break;
                    }
                    case PPreview:
                        if (win.onPreview != null && win.PreviewOn(p.Value)) win.onPreview(p.Value);
                        break;
                    case PSeg:
                        if (d.Kind == "choice")
                        {
                            if (SettingSchema.Normalize(d, win.Value(d)) != p.Value) win.Change(d, p.Value);
                        }
                        else
                        {
                            bool isAuto = NumAuto(it);
                            if (p.Value == "auto" && !isAuto) win.Change(d, "auto");
                            else if (p.Value == "custom" && isAuto)
                            {
                                double live = App.LiveBarH > 0 ? App.AutoNum(d.Key, App.LiveBarH) / App.LiveK : App.AutoNum(d.Key, App.BaseBarH);
                                it.Num = (decimal)Math.Round(Math.Max(d.Min, Math.Min(d.Max, live)), d.Decimals);
                                win.Change(d, SettingSchema.FormatNum(it.Num, d.Decimals));
                            }
                        }
                        Invalidate(it.Bounds);
                        break;
                    case PDrop:
                        if (skipDrop == it) { skipDrop = null; break; }
                        OpenDrop(it);
                        break;
                    case PSwatch:
                        PickColor(it);
                        break;
                    case PKey:
                        win.StartCanvasCapture(this, d);
                        break;
                    case PButton:
                        if (it.Click != null) it.Click();
                        break;
                    case PSwitch:
                        win.Change(d, SettingSchema.Normalize(d, win.Value(d)) == "true" ? "false" : "true");
                        Invalidate(it.Bounds);
                        break;
                    case PReset:
                    {
                        string def = win.DefaultOf(d);
                        win.Change(d, def);
                        bool isAuto;
                        it.Num = ParseNum(d, def, out isAuto);
                        Invalidate(it.Bounds);
                        SetHot(null, null);
                        break;
                    }
                }
            }

            void OpenDrop(RcItem it)
            {
                SettingDef d = it.Def;
                string cur = SettingSchema.Normalize(d, win.Value(d));
                List<BsItem> list = new List<BsItem>();
                for (int i = 0; i < d.Values.Length; i++) list.Add(new BsItem(d.Values[i], d.Labels[i]));
                if (anchor == null)
                {
                    anchor = new Control();
                    anchor.BackColor = CRow;
                    anchor.Size = new Size(1, 1);
                    anchor.TabStop = false;
                    Controls.Add(anchor);
                }
                dropItem = it;
                PlaceFloaters();
                win.OpenListDrop(anchor, list, cur, 0, delegate(string picked)
                {
                    if (IsDisposed) return;
                    win.Change(d, picked);
                    Invalidate(it.Bounds);
                });
                ToolStripDropDown dd = win.openDrop;
                if (dd != null) dd.Closed += delegate { if (!IsDisposed) Invalidate(it.Bounds); };
                Invalidate(it.Bounds);
            }

            void PickColor(RcItem it)
            {
                using (ColorDialog dlg = new ColorDialog())
                {
                    dlg.FullOpen = true;
                    dlg.AnyColor = true;
                    dlg.Color = CurColor(it);
                    DialogResult picked;
                    win.dialogOpen++;
                    try { picked = dlg.ShowDialog(win); }
                    finally { win.dialogOpen--; }
                    if (picked != DialogResult.OK || IsDisposed) return;
                    win.Change(it.Def, Hex(Color.FromArgb(255, dlg.Color)));
                    Invalidate(it.Bounds);
                }
            }

            void StartRepeat(RcItem it, int dir)
            {
                repeatItem = it;
                repeatDir = dir;
                Step(it, dir);
                repeat.Interval = 400;
                repeat.Start();
            }

            void StopRepeat()
            {
                repeat.Stop();
                repeatItem = null;
            }

            void Step(RcItem it, int dir)
            {
                if (it == null || (it.Def.Auto && NumAuto(it))) return;
                SetNum(it, it.Num + dir * (decimal)it.Def.Step);
            }

            void SetNum(RcItem it, decimal v)
            {
                SettingDef d = it.Def;
                v = Math.Round(Math.Max((decimal)d.Min, Math.Min((decimal)d.Max, v)), d.Decimals);
                if (v != it.Num)
                {
                    it.Num = v;
                    bool isAuto = false;
                    if (d.Auto) ParseNum(d, win.Value(d), out isAuto);
                    if (!isAuto) win.Change(d, SettingSchema.FormatNum(v, d.Decimals));
                    Invalidate(it.Bounds);
                }
                if (edit != null && editItem == it && !editHex) edit.Text = NumText(it);
            }

            void OpenEdit(RcItem it, bool hex)
            {
                if (edit == null)
                {
                    edit = new TextBox();
                    edit.Visible = false;
                    edit.ForeColor = CText;
                    edit.BackColor = CBtn;
                    edit.KeyDown += EditKeyDown;
                    edit.Leave += delegate { CloseEdit(true); };
                    edit.MouseWheel += delegate(object o, MouseEventArgs e)
                    {
                        if (editItem != null && !editHex) Step(editItem, e.Delta > 0 ? 1 : -1);
                        HandledMouseEventArgs he = e as HandledMouseEventArgs;
                        if (he != null) he.Handled = true;
                    };
                    Controls.Add(edit);
                }
                editItem = it;
                editHex = hex;
                if (hex)
                {
                    edit.BorderStyle = BorderStyle.None;
                    edit.Font = Ui.UiFont("Consolas", FBody, FontStyle.Regular);
                    edit.TextAlign = HorizontalAlignment.Left;
                    edit.Text = Hex(CurColor(it));
                }
                else
                {
                    edit.BorderStyle = BorderStyle.None;
                    edit.Font = Ui.UiFont(FBody);
                    edit.TextAlign = HorizontalAlignment.Right;
                    edit.Text = NumText(it);
                }
                PlaceEdit();
                edit.Visible = true;
                edit.Focus();
                edit.SelectAll();
                Invalidate(it.Bounds);
            }

            void PlaceEdit()
            {
                if (editHex)
                {
                    Rectangle hr = Find(editItem, PHex).Rect;
                    int hh = edit.PreferredHeight;
                    edit.SetBounds(hr.X + Px(4), hr.Y + Math.Max(0, (hr.Height - hh) / 2), hr.Width - Px(8), hh);
                    return;
                }
                Rectangle r = Find(editItem, PNumText).Rect;
                int h = edit.PreferredHeight;
                edit.SetBounds(r.X + Px(8), r.Y + Math.Max(0, (r.Height - h) / 2), r.Width - ArrowW - Px(16), h);
            }

            public void CommitEdit()
            {
                CloseEdit(true);
            }

            void CloseEdit(bool commit)
            {
                if (editItem == null) return;
                RcItem it = editItem;
                bool hex = editHex;
                string text = edit.Text;
                editItem = null;
                if (edit.Focused) { try { win.ActiveControl = null; } catch { } }
                edit.Visible = false;
                if (commit)
                {
                    if (hex) CommitHex(it, text);
                    else CommitNum(it, text);
                }
                Invalidate(it.Bounds);
            }

            void CommitNum(RcItem it, string text)
            {
                decimal v;
                string t = (text ?? "").Trim().Replace(',', '.');
                if (decimal.TryParse(t, NumberStyles.Float, Inv, out v)) SetNum(it, v);
                else if (edit != null && editItem == it) edit.Text = NumText(it);
            }

            void CommitHex(RcItem it, string text)
            {
                Color? c = App.ParseColor(text);
                if (c.HasValue) win.Change(it.Def, Hex(c.Value));
                if (edit != null && editItem == it) edit.Text = Hex(CurColor(it));
                Invalidate(it.Bounds);
            }

            void EditKeyDown(object o, KeyEventArgs e)
            {
                RcItem it = editItem;
                if (it == null) return;
                if (e.KeyCode == Keys.Escape) { CloseEdit(false); e.SuppressKeyPress = true; e.Handled = true; return; }
                if (editHex)
                {
                    if (e.KeyCode == Keys.Enter) { CommitHex(it, edit.Text); edit.SelectAll(); e.SuppressKeyPress = true; }
                    return;
                }
                if (e.KeyCode == Keys.Up) { Step(it, 1); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Down) { Step(it, -1); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Enter) { CommitNum(it, edit.Text); edit.SelectAll(); e.SuppressKeyPress = true; }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    repeat.Dispose();
                    if (win.captureCanvas == this)
                    {
                        win.captureCanvas = null;
                        win.captureDef = null;
                    }
                }
                base.Dispose(disposing);
            }
        }
    }
}
