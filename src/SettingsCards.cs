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
        class FbItem
        {
            public int Kind, Group, Level, Hint;
            public string Key, Title, Text, Aff = "", Tip;
            public Image Pic, Elem;
            public Image[] TipImages;
            public bool Empty, First, Blocked, CellTip, Foldable;
            public float Pt;
            public Action<Control> Open;
            public Action<string> Clear;
            public Action Click;
            public Control Anchor;
            public Rectangle Bounds, TextRect;
        }

        class FindCanvas : Control
        {
            public const int KHead = 1, KSlot = 2, KPicked = 3, KColHead = 4, KChip = 5, KBtn = 6;
            const TextFormatFlags OneLine = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            const TextFormatFlags Wrap = TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak;

            readonly SettingsWindow win;
            readonly List<FbItem> items = new List<FbItem>();
            FbItem hot, down;
            int lastW = -1;
            public Action<FbItem, MouseButtons> ChipClick;
            public Func<string, bool> IsFolded;
            public Action<string> ToggleFold;

            public FindCanvas(SettingsWindow win)
            {
                this.win = win;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                SetStyle(ControlStyles.Selectable, false);
                BackColor = CBg;
                Margin = Padding.Empty;
            }

            FbItem Add(int kind, string text)
            {
                FbItem it = new FbItem();
                it.Kind = kind;
                it.Text = text;
                items.Add(it);
                return it;
            }

            public void AddHeading(string text, float pt, bool first, bool foldable = false)
            {
                FbItem it = Add(KHead, text.ToUpperInvariant());
                it.Key = text;
                it.Pt = pt;
                it.First = first;
                it.Foldable = foldable;
            }

            bool Folded(FbItem head)
            {
                return head != null && head.Foldable && IsFolded != null && IsFolded(head.Key);
            }

            static string FoldArrow(bool folded) { return folded ? "\u25B8" : "\u25BE"; }

            public FbItem AddSlot(string title, string caption, Image pic, bool empty)
            {
                FbItem it = Add(KSlot, caption);
                it.Title = title;
                it.Pic = pic;
                it.Empty = empty;
                Control a = new Control();
                a.TabStop = false;
                a.Region = new Region(Rectangle.Empty);
                Controls.Add(a);
                it.Anchor = a;
                return it;
            }

            public void AddPicked(string btnText, string btnTip, Action btnClick, bool enabled)
            {
                Add(KPicked, "");
                FbItem b = Add(KBtn, btnText);
                b.Tip = btnTip;
                b.Click = btnClick;
                b.Blocked = !enabled;
            }

            public void SetBtnEnabled(bool enabled)
            {
                foreach (FbItem it in items)
                    if (it.Kind == KBtn && it.Blocked == enabled)
                    {
                        it.Blocked = !enabled;
                        Invalidate(it.Bounds);
                        if (it == hot) Cursor = Clickable(it) ? Cursors.Hand : Cursors.Default;
                    }
            }

            public void SetPicked(string text)
            {
                foreach (FbItem it in items)
                    if (it.Kind == KPicked)
                    {
                        if (it.Text == text) return;
                        it.Text = text;
                    }
                if (lastW > 0) LayoutAt(lastW);
            }

            public void AddColHead(string type, Image icon, int group)
            {
                FbItem it = Add(KColHead, type);
                it.Pic = icon;
                it.Group = group;
            }

            public FbItem AddChip(string perk, int group)
            {
                FbItem it = Add(KChip, perk);
                it.Key = perk;
                it.Group = group;
                return it;
            }

            static Size MeasureWrap(string text, Font f, int w) { return TextRenderer.MeasureText(text, f, new Size(Math.Max(1, w), int.MaxValue), Wrap); }

            public void LayoutAt(int w)
            {
                w = Math.Max(Px(300), w);
                lastW = w;
                int y = 0, i = 0;
                bool skip = false;
                while (i < items.Count)
                {
                    FbItem it = items[i];
                    if (it.Kind == KSlot && skip)
                    {
                        it.Bounds = Rectangle.Empty;
                        if (it.Anchor != null) it.Anchor.Bounds = Rectangle.Empty;
                        i++;
                        continue;
                    }
                    if (it.Kind == KHead)
                    {
                        if (!it.First) y += Px(16);
                        Font hf = Ui.UiFont(it.Pt, FontStyle.Bold);
                        Size hs = TextRenderer.MeasureText(it.Text, hf, new Size(int.MaxValue, int.MaxValue), OneLine);
                        int h = hs.Height;
                        skip = Folded(it);
                        int hw = w - Px(2);
                        if (it.Foldable) hw = Math.Min(hw, hs.Width + Px(4) + TextRenderer.MeasureText(FoldArrow(skip), hf, new Size(int.MaxValue, int.MaxValue), OneLine).Width);
                        it.Bounds = new Rectangle(0, y, w, h);
                        it.TextRect = new Rectangle(Px(2), y - Px(2), hw, h);
                        y += h + Px(8);
                        i++;
                        continue;
                    }
                    if (it.Kind == KSlot)
                    {
                        int gap = Px(8);
                        int count = 0;
                        for (int k = i; k < items.Count && items[k].Kind == KSlot; k++) count++;
                        int cols = Math.Max(1, Math.Min(count, (w + gap) / (Px(150) + gap)));
                        int side = Math.Max(Px(110), (w - (cols - 1) * gap) / cols);
                        int slotH = Math.Min(side, Math.Max(Px(124), Math.Min(Px(164), side * 3 / 4)));
                        int col = 0;
                        for (; i < items.Count && items[i].Kind == KSlot; i++)
                        {
                            if (col == cols) { col = 0; y += slotH + gap; }
                            FbItem t = items[i];
                            t.Bounds = new Rectangle(col * (side + gap), y, side, slotH);
                            if (t.Anchor != null) t.Anchor.Bounds = t.Bounds;
                            col++;
                        }
                        y += slotH + gap;
                        continue;
                    }
                    if (it.Kind == KPicked)
                    {
                        FbItem btn = i + 1 < items.Count && items[i + 1].Kind == KBtn ? items[i + 1] : null;
                        int bw = 0, bh = 0;
                        if (btn != null)
                        {
                            bw = TextRenderer.MeasureText(btn.Text, Ui.UiFont(FBody), new Size(int.MaxValue, int.MaxValue), OneLine).Width + Px(28);
                            bh = Px(32);
                            btn.Bounds = new Rectangle(0, y, bw, bh);
                        }
                        int tx = bw > 0 ? bw + Px(12) : 0;
                        int tw = Math.Max(Px(100), w - Px(150) - tx);
                        Size s = MeasureWrap(it.Text, Ui.UiFont(FBody), tw);
                        it.Bounds = new Rectangle(tx, y + Math.Max(0, (bh - s.Height) / 2), tw, s.Height);
                        y += Math.Max(bh, s.Height) + Px(8);
                        i += btn != null ? 2 : 1;
                        continue;
                    }
                    if (it.Kind == KColHead || it.Kind == KChip)
                    {
                        int colGap = Px(8);
                        int colW = Math.Max(Px(40), (w - 4 * colGap) / 5);
                        Dictionary<int, int> colY = new Dictionary<int, int>();
                        int bottom = y;
                        for (; i < items.Count && (items[i].Kind == KColHead || items[i].Kind == KChip); i++)
                        {
                            FbItem t = items[i];
                            int cy;
                            if (!colY.TryGetValue(t.Group, out cy)) cy = y;
                            int x = t.Group * (colW + colGap);
                            int ih = t.Kind == KColHead ? Px(46) : Px(40);
                            t.Bounds = new Rectangle(x, cy, colW, ih);
                            cy += ih + Px(8);
                            colY[t.Group] = cy;
                            bottom = Math.Max(bottom, cy);
                        }
                        y = bottom + Px(8);
                        continue;
                    }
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
                foreach (FbItem it in items)
                {
                    if (!it.Bounds.IntersectsWith(clip)) continue;
                    switch (it.Kind)
                    {
                        case KPicked:
                            TextRenderer.DrawText(g, it.Text, Ui.UiFont(FBody), it.Bounds, CSub, Wrap);
                            break;
                        case KHead:
                            {
                                Font hf = Ui.UiFont(it.Pt, FontStyle.Bold);
                                Color hc = it.Foldable && it == hot ? Mix(CGold, Color.White, 0.3) : CGold;
                                TextRenderer.DrawText(g, it.Text, hf, it.TextRect.Location, hc, OneLine);
                                if (it.Foldable)
                                {
                                    int aw = TextRenderer.MeasureText(g, it.Text, hf, new Size(int.MaxValue, int.MaxValue), OneLine).Width;
                                    TextRenderer.DrawText(g, FoldArrow(Folded(it)), hf, new Point(it.TextRect.X + aw + Px(4), it.TextRect.Y), hc, OneLine);
                                }
                            }
                            break;
                        case KSlot: PaintSlot(g, it); break;
                        case KColHead: PaintColHead(g, it); break;
                        case KChip: PaintChip(g, it); break;
                        case KBtn: PaintBtn(g, it); break;
                    }
                }
            }

            void PaintSlot(Graphics g, FbItem it)
            {
                Rectangle r = it.Bounds;
                bool isHot = it == hot;
                SmoothingMode sm = g.SmoothingMode;
                InterpolationMode im = g.InterpolationMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                using (GraphicsPath path = RoundedRect(new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), RLg))
                using (SolidBrush b = new SolidBrush(isHot ? CBtnHover : CRow))
                using (Pen p = new Pen(CBorder))
                {
                    g.FillPath(b, path);
                    g.DrawPath(p, path);
                }
                TextRenderer.DrawText(g, it.Title.ToUpperInvariant(), Ui.UiFont(FTag, FontStyle.Bold), new Rectangle(r.X + Px(8), r.Y + Px(8), r.Width - Px(16), Px(20)), CSub,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                int top = Px(32), capH = Px(38);
                Color capC = it.Empty ? CSub : AffinityColor(it.Aff ?? "");
                TextFormatFlags capFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
                if (it.Pic != null)
                {
                    int ps = Math.Max(Px(32), Math.Min(Px(110), Math.Min(r.Width - Px(32), r.Height - top - capH - Px(12))));
                    int px = r.X + (r.Width - ps) / 2, py = r.Y + top + (r.Height - top - capH - Px(8) - ps) / 2;
                    DrawFit(g, it.Pic, new Rectangle(px, py, ps, ps), null);
                    DrawFit(g, it.Elem, new Rectangle(r.Right - Px(30), r.Y + top, Px(20), Px(20)), null);
                    TextRenderer.DrawText(g, it.Text, Ui.UiFont(FSmall, it.Empty ? FontStyle.Regular : FontStyle.Bold),
                        new Rectangle(r.X + Px(8), r.Bottom - capH - Px(8), r.Width - Px(16), capH), capC, capFlags);
                }
                else
                {
                    TextRenderer.DrawText(g, it.Text, Ui.UiFont(it.Empty ? FBody : FTitle, it.Empty ? FontStyle.Regular : FontStyle.Bold),
                        new Rectangle(r.X + Px(8), r.Y + top, r.Width - Px(16), r.Height - top - Px(16)), capC, capFlags);
                }
                int cx = r.Right - Px(16), cy = r.Bottom - Px(14);
                DrawGlyph(g, "chevron-down", new RectangleF(cx - Px(8), cy - Px(8), Px(16), Px(16)), isHot ? CText : CSub);
                g.SmoothingMode = sm;
                g.InterpolationMode = im;
            }

            void PaintBtn(Graphics g, FbItem it)
            {
                Rectangle r = it.Bounds;
                bool isHot = it == hot && !it.Blocked;
                bool pressed = isHot && it == down && (Control.MouseButtons & MouseButtons.Left) != 0;
                Color fill = it.Blocked ? CPanel : isHot ? CBtnHover : CBtn;
                Color edge = CBorder;
                if (pressed) fill = Mix(fill, Color.White, 0.12);
                SmoothingMode sm = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath path = RoundedRect(new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), RMd))
                using (SolidBrush b = new SolidBrush(fill))
                using (Pen p = new Pen(edge))
                {
                    g.FillPath(b, path);
                    g.DrawPath(p, path);
                }
                g.SmoothingMode = sm;
                TextRenderer.DrawText(g, it.Text, Ui.UiFont(FBody), r, it.Blocked ? CBlockedText : CText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | OneLine);
            }

            void PaintColHead(Graphics g, FbItem it)
            {
                Rectangle r = it.Bounds;
                if (it.Pic != null)
                {
                    int s = Px(40);
                    DrawFit(g, it.Pic, new Rectangle(r.X + (r.Width - s) / 2, r.Y + (r.Height - s) / 2, s, s), null);
                }
                else TextRenderer.DrawText(g, it.Text, Ui.UiFont(FBody, FontStyle.Bold), r, CText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | OneLine);
            }

            void PaintChip(Graphics g, FbItem it)
            {
                Rectangle r = it.Bounds;
                bool on = it.Level > 0, blocked = it.Blocked;
                Color fill = on ? (it == hot ? Mix(CGoldBg, Color.White, 0.06) : CGoldBg) : blocked ? CPanel : it == hot ? CBtnHover : CBtn;
                Color edge = blocked ? CPanel : on ? CGold : CBorder;
                SmoothingMode sm = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath path = RoundedRect(new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), RSm))
                using (SolidBrush b = new SolidBrush(fill))
                using (Pen p = new Pen(edge))
                {
                    g.FillPath(b, path);
                    g.DrawPath(p, path);
                }
                g.SmoothingMode = sm;
                int badgeW = Px(28);
                Color tc = on ? CText : blocked ? CBlockedText : CText;
                TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
                Font bold = Ui.UiFont(FBody, FontStyle.Bold);
                int tw = Math.Max(Px(20), r.Width - Px(8) - badgeW - Px(4));
                Size need = TextRenderer.MeasureText(g, it.Text, bold, new Size(tw, 0), flags);
                int th = Math.Min(need.Height, r.Height - Px(4));
                TextRenderer.DrawText(g, it.Text, bold, new Rectangle(r.X + Px(8), r.Y + (r.Height - th) / 2, tw, th), tc, flags);
                Rectangle badge = new Rectangle(r.Right - badgeW - Px(8), r.Y, badgeW, r.Height);
                TextFormatFlags bflags = TextFormatFlags.Right | TextFormatFlags.VerticalCenter | OneLine;
                if (on) TextRenderer.DrawText(g, "+" + (it.Level * 3), bold, badge, CText, bflags);
                else if (!blocked && it.Hint > 0) TextRenderer.DrawText(g, "+" + (it.Hint * 3), Ui.UiFont(FBody), badge, CText, bflags);
            }

            FbItem HitAt(Point pt)
            {
                foreach (FbItem it in items)
                {
                    if (it.Kind == KHead && it.Foldable && it.TextRect.Contains(pt)) return it;
                    if ((it.Kind == KSlot || it.Kind == KChip || it.Kind == KColHead || it.Kind == KBtn) && it.Bounds.Contains(pt)) return it;
                }
                return null;
            }

            static bool Clickable(FbItem it)
            {
                return it != null && (it.Kind == KSlot || (it.Kind == KBtn && !it.Blocked) || (it.Kind == KHead && it.Foldable) || (it.Kind == KChip && !it.Blocked));
            }

            void SetHot(FbItem it)
            {
                if (it == hot) return;
                if (hot != null && hot.Kind != KColHead) Invalidate(hot.Bounds);
                hot = it;
                if (hot != null && hot.Kind != KColHead) Invalidate(hot.Bounds);
                Cursor = Clickable(it) ? Cursors.Hand : Cursors.Default;
                win.HideChipTip();
                if (it == null || it.Tip == null) return;
                if (it.TipImages != null) win.ShowChipTipSoon(this, it.Bounds, it.Tip, it.TipImages);
                else win.ShowChipTipSoon(this, it.Bounds, it.Tip, it.CellTip);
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
                FbItem it = HitAt(e.Location);
                SetHot(it);
                down = it != null && (it.Kind == KSlot || it.Kind == KChip || (it.Kind == KBtn && !it.Blocked) || (it.Kind == KHead && it.Foldable)) ? it : null;
                if (down != null && down.Kind == KBtn) Invalidate(down.Bounds);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                FbItem d = down;
                down = null;
                if (d != null && d.Kind == KBtn) Invalidate(d.Bounds);
                if (d == null || HitAt(e.Location) != d) return;
                if (d.Kind == KBtn)
                {
                    if (e.Button != MouseButtons.Left || d.Click == null || d.Blocked) return;
                    win.HideChipTip();
                    Action click = d.Click;
                    win.BeginInvoke((MethodInvoker)delegate { click(); });
                    return;
                }
                if (d.Kind == KHead)
                {
                    if (e.Button != MouseButtons.Left) return;
                    win.HideChipTip();
                    if (ToggleFold != null) ToggleFold(d.Key);
                    else if (lastW > 0) LayoutAt(lastW);
                    return;
                }
                if (d.Kind == KChip)
                {
                    if (ChipClick != null) ChipClick(d, e.Button);
                    return;
                }
                if (e.Button == MouseButtons.Left && d.Open != null)
                {
                    win.HideChipTip();
                    d.Open(d.Anchor);
                }
                else if (e.Button == MouseButtons.Right && d.Clear != null)
                {
                    win.HideChipTip();
                    Action<string> clear = d.Clear;
                    win.BeginInvoke((MethodInvoker)delegate { clear(""); });
                }
            }
        }

        static readonly Dictionary<Image, Dictionary<long, Bitmap>> fitCache = new Dictionary<Image, Dictionary<long, Bitmap>>();
        static int fitMiss;
        static long fitMissTicks;

        static void DrawFit(Graphics g, Image img, Rectangle r, ImageAttributes ia)
        {
            if (img == null || r.Width <= 0 || r.Height <= 0) return;
            Dictionary<long, Bitmap> sizes;
            if (!fitCache.TryGetValue(img, out sizes)) { sizes = new Dictionary<long, Bitmap>(); fitCache[img] = sizes; }
            long key = ((long)r.Width << 32) | (uint)r.Height;
            Bitmap bmp;
            if (!sizes.TryGetValue(key, out bmp))
            {
                long t0 = Stopwatch.GetTimestamp();
                fitMiss++;
                if (sizes.Count >= 6) { foreach (Bitmap old in sizes.Values) old.Dispose(); sizes.Clear(); }
                bmp = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppPArgb);
                using (Graphics bg = Graphics.FromImage(bmp))
                {
                    bg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    bg.DrawImage(img, new Rectangle(0, 0, r.Width, r.Height));
                }
                sizes[key] = bmp;
                fitMissTicks += Stopwatch.GetTimestamp() - t0;
            }
            InterpolationMode im = g.InterpolationMode;
            PixelOffsetMode pm = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            if (ia == null) g.DrawImage(bmp, r);
            else g.DrawImage(bmp, r, 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, ia);
            g.InterpolationMode = im;
            g.PixelOffsetMode = pm;
        }

        class BuildTile
        {
            public Image Pic, ElemA, ElemB;
            public string Affinity = "";
            public bool ArmourElems, NoCells, Small;
            public int Own;
            public string Tip;
            public string Title = "", PerkText = "", Badge = "";
            public readonly List<TileCell> Cells = new List<TileCell>();
            public Func<string, Image> Icon;
            public Action<Control> Open;
            public Action<string> Clear;
            public Control Anchor;
            public Rectangle Bounds;
            public bool Hot;

            static readonly Color CMissing = CDanger;

            static void DrawIcon(Graphics g, Image img, Rectangle r, float alpha)
            {
                if (img == null) return;
                if (alpha >= 0.99f) { DrawFit(g, img, r, null); return; }
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ColorMatrix cm = new ColorMatrix();
                    cm.Matrix33 = alpha;
                    ia.SetColorMatrix(cm);
                    DrawFit(g, img, r, ia);
                }
            }

            public void Paint(Graphics g)
            {
                Rectangle r = Bounds;
                int ox = r.X, oy = r.Y, W = r.Width, H = r.Height;
                using (GraphicsPath path = RoundedRect(new Rectangle(ox, oy, W - 1, H - 1), RMd))
                using (SolidBrush b = new SolidBrush(Hot ? CBtnHover : CBtn))
                using (Pen p = new Pen(CBorder))
                {
                    g.FillPath(b, path);
                    g.DrawPath(p, path);
                }

                Font font = Ui.UiFont(FSmall);
                int cellCol = NoCells ? 0 : Px(92);
                int cx = ox + W - cellCol;
                if (!NoCells) using (Pen sep = new Pen(CBorder)) g.DrawLine(sep, cx, oy + Px(8), cx, oy + H - Px(8));
                int n = Math.Max(1, Cells.Count);
                int slotH = (H - Px(8)) / n;
                for (int i = 0; i < Cells.Count; i++)
                {
                    TileCell c = Cells[i];
                    bool filled = c.Perk != "";
                    int d = Px(28);
                    int top = oy + Px(4) + i * slotH + (slotH - d - Px(16)) / 2;
                    Rectangle circle = new Rectangle(cx + (cellCol - d) / 2, top, d, d);
                    Image icon = Icon == null ? null : Icon(filled ? c.Perk : c.SlotType);
                    DrawIcon(g, icon, circle, filled ? 1f : 0.35f);
                    string label = filled ? "+3 " + c.Perk : "Empty";
                    TextRenderer.DrawText(g, label, font, new Rectangle(cx + Px(2), circle.Bottom, cellCol - Px(4), Px(16)), filled ? CText : CSub,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }

                int pic = Math.Min(Small ? Px(40) : Px(64), H - (Small ? Px(16) : Px(24)));
                pic = Math.Min(pic, Math.Max(Px(40), (W - cellCol) / 3));
                DrawFit(g, Pic, new Rectangle(ox + Px(12), oy + (H - pic) / 2, pic, pic), null);
                if (Own < 0) DrawGlyph(g, "alert-circle", new RectangleF(ox + PxF(4f), oy + PxF(4f), PxF(20f), PxF(20f)), CMissing);

                int tx = ox + Px(12) + pic + Px(12), tw = Math.Max(Px(30), cx - tx - Px(8));
                int y = oy + (Small ? Px(8) : Px(12));
                if (Small && Badge != "")
                {
                    TextRenderer.DrawText(g, Badge.ToUpperInvariant(), font, new Rectangle(tx, y, tw, Px(16)), CSub,
                        TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                    y += Px(16);
                }
                Font bold = Ui.UiFont(FBody, FontStyle.Bold);
                TextFormatFlags wrap = TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
                Size ts = TextRenderer.MeasureText(g, Title, bold, new Size(tw, 0), wrap);
                int th = Math.Min(ts.Height, Small ? oy + H - y - Px(4) : Px(38));
                TextRenderer.DrawText(g, Title, bold, new Rectangle(tx, y, tw, th), AffinityColor(Affinity), wrap);
                y += th + Px(4);
                int ex = tx;
                TextFormatFlags one = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
                if (ArmourElems)
                {
                    if (ElemA != null)
                    {
                        DrawGlyph(g, "plus", new RectangleF(ex, y + Px(1), Px(16), Px(16)), CText);
                        DrawFit(g, ElemA, new Rectangle(ex + Px(16), y + Px(1), Px(16), Px(16)), null);
                        ex += Px(40);
                    }
                    if (ElemB != null)
                    {
                        DrawGlyph(g, "minus", new RectangleF(ex, y + Px(1), Px(16), Px(16)), CText);
                        DrawFit(g, ElemB, new Rectangle(ex + Px(16), y + Px(1), Px(16), Px(16)), null);
                        ex += Px(40);
                    }
                }
                else if (ElemA != null)
                {
                    DrawFit(g, ElemA, new Rectangle(ex, y + Px(1), Px(16), Px(16)), null);
                    ex += Px(24);
                }
                if (ex > tx) y += Px(18) + Px(4);
                if (PerkText != "")
                {
                    TextRenderer.DrawText(g, PerkText, font, new Rectangle(tx, y, tw, Px(18)), CText, one | TextFormatFlags.EndEllipsis);
                    y += Px(18) + Px(4);
                }
            }
        }

        class CardBtn
        {
            public int Kind;
            public bool On, ExpandedOnly;
            public string Tip;
            public Rectangle Bounds;
            public Action Click;
            public Control Anchor;
        }

        class CardPerk
        {
            public string Perk = "", Tip;
            public int Value, Over;
            public Image Icon;
            public Rectangle Bounds;
        }

        class CardCanvas : Control
        {
            public const int BChev = 0, BPin = 1, BCopy = 2, BShare = 3, BStar = 4;
            const TextFormatFlags OneLine = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            static readonly object TitleHit = new object(), RingHit = new object(), ThumbHit = new object(), TypeHit = new object();

            readonly SettingsWindow win;
            public string Title = "", Info = "", Preview = "", RingTip, PinKey, PinName, TypeTip;
            public Image TypeIcon;
            public bool Collapsed;
            public int RingHave, RingAll;
            public CardBtn Chev;
            public readonly List<CardBtn> RightBtns = new List<CardBtn>();
            public readonly List<BuildTile> Grid = new List<BuildTile>();
            public readonly List<BuildTile> Extras = new List<BuildTile>();
            public readonly List<CardPerk> Perks = new List<CardPerk>();
            public TextBox Rename, Notes;
            public Action Toggle;

            Rectangle ringRect, typeRect, titleRect, infoRect, renameRect, notesHeadRect, notesRect, perkCol, perkArea;
            bool shownCollapsed;
            int perkScroll, perkContentH, perkPitch, perkIcon, fitW = -1, fitPitch, lastW = -1, dragY = -1, dragScroll;
            float perkPt = FSmall;
            object hot, down;
            string tip;

            public CardCanvas(SettingsWindow win)
            {
                this.win = win;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                SetStyle(ControlStyles.Selectable | ControlStyles.StandardDoubleClick, false);
                BackColor = CRow;
                Tag = "buildcard";
                Margin = new Padding(0, 0, 0, Px(12));
            }

            public Control NewAnchor()
            {
                Control a = new Control();
                a.TabStop = false;
                a.Visible = false;
                a.Region = new Region(Rectangle.Empty);
                Controls.Add(a);
                return a;
            }

            public CardBtn AddButton(int kind, bool expandedOnly)
            {
                CardBtn b = new CardBtn();
                b.Kind = kind;
                b.ExpandedOnly = expandedOnly;
                if (kind == BChev) Chev = b;
                else RightBtns.Add(b);
                return b;
            }

            public void SetPin(bool on)
            {
                foreach (CardBtn b in RightBtns)
                    if (b.Kind == BPin)
                    {
                        b.On = on;
                        b.Tip = on ? "Unpin" : "Pin";
                        if (!b.Bounds.IsEmpty) Invalidate(b.Bounds);
                    }
                UpdateTip();
            }

            public void Changed(CardBtn b)
            {
                if (!b.Bounds.IsEmpty) Invalidate(b.Bounds);
                UpdateTip();
            }

            public void UpdateTip()
            {
                string t = TipOf(hot);
                if (t == tip) return;
                tip = t;
                win.HideChipTip();
                if (t != null) win.ShowChipTipSoon(this, TipRect(hot), t, false);
            }

            Rectangle TipRect(object it)
            {
                CardBtn b = it as CardBtn;
                if (b != null) return b.Bounds;
                if (it == RingHit) return ringRect;
                if (it == TypeHit) return typeRect;
                return Rectangle.Empty;
            }

            string TipOf(object it)
            {
                CardBtn b = it as CardBtn;
                if (b != null) return b.Tip;
                if (it == RingHit) return RingTip;
                if (it == TypeHit) return TypeTip;
                return null;
            }

            public void Relayout()
            {
                if (lastW > 0) LayoutAt(lastW);
                UpdateTip();
            }

            public void LayoutAt(int w)
            {
                lastW = w;
                int h = Arrange(w, Collapsed, true);
                Size want = new Size(w, h);
                if (Size != want) Size = want;
                Invalidate();
            }

            static string PerkLabel(CardPerk cp)
            {
                return cp.Perk + (cp.Over > 0 ? " (+" + cp.Over + " over)" : "");
            }

            int PerkMax()
            {
                return Math.Max(0, perkContentH - perkArea.Height);
            }

            int Arrange(int w, bool collapsed, bool apply)
            {
                shownCollapsed = collapsed;
                int padX = Px(16), padY = Px(16), headH = Px(30);
                int inner = w - padX * 2;
                int x0 = padX, y0 = padY;
                int right = x0 + inner;
                foreach (CardBtn b in RightBtns)
                {
                    if (collapsed && b.ExpandedOnly) b.Bounds = Rectangle.Empty;
                    else
                    {
                        b.Bounds = new Rectangle(right - Px(28), y0 + (headH - Px(28)) / 2, Px(28), Px(28));
                        right = b.Bounds.X - Px(8);
                    }
                    if (apply && b.Anchor != null) b.Anchor.Bounds = b.Bounds.IsEmpty ? new Rectangle(0, 0, 1, 1) : b.Bounds;
                }
                if (Notes != null && apply) Notes.Visible = !collapsed;
                int x = x0;
                if (Chev != null)
                {
                    Chev.Bounds = new Rectangle(x0, y0 + (headH - Px(28)) / 2, Px(22), Px(28));
                    x = Chev.Bounds.Right + Px(4);
                }
                if (RingAll > 0)
                {
                    ringRect = new Rectangle(x, y0 + (headH - Px(28)) / 2, Px(28), Px(28));
                    x = ringRect.Right + Px(8);
                }
                else ringRect = Rectangle.Empty;
                if (collapsed && TypeIcon != null)
                {
                    typeRect = new Rectangle(x, y0 + (headH - Px(28)) / 2, Px(28), Px(28));
                    x = typeRect.Right + Px(8);
                }
                else typeRect = Rectangle.Empty;
                renameRect = Rectangle.Empty;
                if (Rename != null)
                {
                    if (apply) Rename.Visible = !collapsed;
                    if (!collapsed)
                    {
                        int th = Rename.PreferredHeight;
                        int rw = Math.Min(Px(220), Math.Max(Px(80), right - x - Px(48))), rh = th + Px(8);
                        renameRect = new Rectangle(right - rw, y0 + (headH - rh) / 2, rw, rh);
                        if (apply) Rename.Bounds = new Rectangle(renameRect.X + Px(4), renameRect.Y + Px(4), rw - Px(8), th);
                        right = renameRect.X - Px(8);
                    }
                }
                Size ts = TextRenderer.MeasureText(Title, Ui.UiFont(FTitle, FontStyle.Bold), new Size(int.MaxValue, int.MaxValue), OneLine);
                titleRect = new Rectangle(x, y0 + (headH - ts.Height) / 2, Math.Min(ts.Width, Math.Max(Px(40), right - x)), ts.Height);
                int after = titleRect.Right + Px(12);
                infoRect = new Rectangle(after, y0 + (headH - Px(18)) / 2, Math.Max(Px(20), right - after), Px(18));
                int y = y0 + headH;
                if (collapsed)
                {
                    foreach (BuildTile t in Grid) if (apply && t.Anchor != null) t.Anchor.Bounds = new Rectangle(0, 0, 1, 1);
                    foreach (BuildTile t in Extras) if (apply && t.Anchor != null) t.Anchor.Bounds = new Rectangle(0, 0, 1, 1);
                    return y + padY;
                }
                y += Px(8);
                if (Notes != null)
                {
                    Size nh = TextRenderer.MeasureText("NOTES", Ui.UiFont(FTag, FontStyle.Bold), new Size(int.MaxValue, int.MaxValue), OneLine);
                    notesHeadRect = new Rectangle(x0, y, nh.Width, nh.Height);
                    y += nh.Height + Px(4);
                    notesRect = new Rectangle(x0, y, inner, Px(56));
                    if (apply) Notes.Bounds = new Rectangle(notesRect.X + Px(4), notesRect.Y + Px(4), notesRect.Width - Px(8), notesRect.Height - Px(8));
                    y += Px(56) + Px(12);
                }
                int gap = Px(12), tileGap = Px(8), tileH = Px(112);
                int lineW = PerkLineW();
                int perkW = lineW + Px(20);
                bool stacked = inner - perkW - gap < Px(270) * 2 + tileGap;
                int gridW = stacked ? inner : inner - perkW - gap;
                int gridH = tileH * 3 + tileGap * 2;
                int tileW = (gridW - tileGap) / 2;
                for (int ti = 0; ti < Grid.Count; ti++)
                {
                    BuildTile t = Grid[ti];
                    t.Bounds = new Rectangle(x0 + (ti % 2) * (tileW + tileGap), y + (ti / 2) * (tileH + tileGap), tileW, tileH);
                    if (apply && t.Anchor != null) t.Anchor.Bounds = t.Bounds;
                }
                if (!stacked)
                {
                    perkCol = new Rectangle(x0 + gridW + gap, y, inner - gridW - gap, gridH);
                    perkArea = new Rectangle(perkCol.X + 1, perkCol.Y + Px(30), perkCol.Width - Px(2), perkCol.Height - Px(38));
                    perkPitch = Math.Max(Px(28), Math.Min(Px(40), (perkArea.Height - Px(4)) / Math.Max(1, Perks.Count)));
                    perkContentH = Px(4) + Perks.Count * perkPitch;
                    int avail = perkArea.Width - (perkContentH > perkArea.Height ? Px(10) : 0);
                    int rowW = Math.Max(Px(40), Math.Min(lineW, avail));
                    int left = Math.Max(0, (avail - rowW) / 2);
                    int top = Math.Max(0, (perkArea.Height - perkContentH) / 2);
                    int rowH = perkPitch - Px(2);
                    perkIcon = rowH - Px(8);
                    if (fitW != rowW - perkIcon || fitPitch != perkPitch)
                    {
                        fitW = rowW - perkIcon;
                        fitPitch = perkPitch;
                        perkPt = FSmall;
                        foreach (float pt in new float[] { FTitle, FBody })
                        {
                            if (perkPitch < Px(pt == FTitle ? 36 : 32)) continue;
                            Font f = Ui.UiFont(pt);
                            bool fits = true;
                            foreach (CardPerk cp in Perks)
                                if (TextRenderer.MeasureText(PerkLabel(cp), f, new Size(int.MaxValue, int.MaxValue), OneLine).Width > fitW - Px(36)) { fits = false; break; }
                            if (fits) { perkPt = pt; break; }
                        }
                    }
                    for (int i = 0; i < Perks.Count; i++) Perks[i].Bounds = new Rectangle(perkArea.X + left, perkArea.Y + top + i * perkPitch, rowW, rowH);
                }
                y += gridH;
                if (Extras.Count > 0)
                {
                    y += tileGap;
                    int n = Extras.Count;
                    int ew = (inner - tileGap * (n - 1)) / n;
                    for (int ti = 0; ti < n; ti++)
                    {
                        BuildTile t = Extras[ti];
                        t.Bounds = new Rectangle(x0 + ti * (ew + tileGap), y, ew, Px(64));
                        if (apply && t.Anchor != null) t.Anchor.Bounds = t.Bounds;
                    }
                    y += Px(64);
                }
                if (stacked)
                {
                    y += tileGap;
                    int colW = Math.Min(lineW, inner - Px(16));
                    int cols = Math.Max(1, Math.Min(Math.Max(1, Perks.Count), (inner - Px(8)) / (colW + Px(8))));
                    int rows = Math.Max(1, (Perks.Count + cols - 1) / cols);
                    perkPitch = Px(28);
                    perkIcon = Px(18);
                    perkPt = FSmall;
                    fitW = -1;
                    perkContentH = Px(4) + rows * perkPitch;
                    perkCol = new Rectangle(x0, y, inner, Px(30) + perkContentH + Px(8));
                    perkArea = new Rectangle(perkCol.X + 1, perkCol.Y + Px(30), perkCol.Width - Px(2), perkContentH);
                    int left = Math.Max(0, (perkArea.Width - (cols * colW + (cols - 1) * Px(8))) / 2);
                    for (int i = 0; i < Perks.Count; i++)
                        Perks[i].Bounds = new Rectangle(perkArea.X + left + (i / rows) * (colW + Px(8)), perkArea.Y + (i % rows) * perkPitch, colW, perkPitch - Px(2));
                    y += perkCol.Height;
                }
                perkScroll = Math.Max(0, Math.Min(PerkMax(), perkScroll));
                return y + padY;
            }

            public Bitmap Snapshot()
            {
                int w = Width;
                int h = Arrange(w, false, false);
                Bitmap bmp = new Bitmap(w, h);
                try
                {
                    using (Graphics g = Graphics.FromImage(bmp)) Render(g, w, h, true, new Rectangle(0, 0, w, h));
                }
                finally
                {
                    Arrange(w, Collapsed, false);
                }
                return bmp;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Rectangle vis = win.ShownPart(this, e.ClipRectangle);
                if (vis.Width <= 0 || vis.Height <= 0) return;
                long t0 = Stopwatch.GetTimestamp();
                e.Graphics.SetClip(vis);
                Render(e.Graphics, Width, Height, false, vis);
                win.PerfPaint(Stopwatch.GetTimestamp() - t0);
            }

            void Render(Graphics g, int w, int h, bool shot, Rectangle vis)
            {
                g.Clear(Parent != null ? Parent.BackColor : CBg);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                using (GraphicsPath path = RoundedRect(new Rectangle(0, 0, w - 1, h - 1), RLg))
                {
                    using (SolidBrush f = new SolidBrush(CRow)) g.FillPath(f, path);
                    using (Pen p = new Pen(CBorder)) g.DrawPath(p, path);
                }
                if (Chev != null) DrawBtn(g, Chev, !shownCollapsed);
                foreach (CardBtn b in RightBtns) if (!b.Bounds.IsEmpty) DrawBtn(g, b, b.On);
                if (!ringRect.IsEmpty) DrawRing(g);
                if (shownCollapsed && !typeRect.IsEmpty && TypeIcon != null) DrawTypeIcon(g);
                if (hot == TitleHit)
                    using (GraphicsPath titlePath = RoundedRect(TitleHotRect(), RSm))
                    using (SolidBrush titleFill = new SolidBrush(CBtnHover)) g.FillPath(titleFill, titlePath);
                TextRenderer.DrawText(g, Title, Ui.UiFont(FTitle, FontStyle.Bold), titleRect, CText, OneLine | TextFormatFlags.EndEllipsis);
                if (shownCollapsed)
                    TextRenderer.DrawText(g, Preview, Ui.UiFont(FBody, FontStyle.Italic), infoRect, CSub, OneLine | TextFormatFlags.EndEllipsis);
                else
                    TextRenderer.DrawText(g, Info, Ui.UiFont(FBody), infoRect, CSub, OneLine | TextFormatFlags.EndEllipsis);
                if (Rename != null && !renameRect.IsEmpty) DrawBox(g, renameRect, shot ? Rename.Text : null, Rename.Font, false);
                if (shownCollapsed) return;
                if (Notes != null)
                {
                    TextRenderer.DrawText(g, "NOTES", Ui.UiFont(FTag, FontStyle.Bold), notesHeadRect.Location, CGold, OneLine);
                    DrawBox(g, notesRect, shot ? Notes.Text : null, Notes.Font, true);
                }
                foreach (BuildTile t in Grid) if (t.Bounds.IntersectsWith(vis)) t.Paint(g);
                if (perkCol.IntersectsWith(vis)) DrawPerks(g);
                foreach (BuildTile t in Extras) if (t.Bounds.IntersectsWith(vis)) t.Paint(g);
            }

            void DrawBox(Graphics g, Rectangle r, string text, Font f, bool wrap)
            {
                using (SolidBrush b = new SolidBrush(CBtn)) g.FillRectangle(b, r);
                using (Pen p = new Pen(CBorder)) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
                if (text == null) return;
                Rectangle tr = new Rectangle(r.X + Px(4), r.Y + Px(4), r.Width - Px(8), r.Height - Px(8));
                TextRenderer.DrawText(g, text, f, tr, CText,
                    TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | (wrap ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter));
            }

            void DrawPerks(Graphics g)
            {
                using (GraphicsPath path = RoundedRect(new Rectangle(perkCol.X, perkCol.Y, perkCol.Width - 1, perkCol.Height - 1), RMd))
                using (SolidBrush b = new SolidBrush(CBtn))
                using (Pen p = new Pen(CBorder))
                {
                    g.FillPath(b, path);
                    g.DrawPath(p, path);
                }
                Font head = Ui.UiFont(FTag, FontStyle.Bold);
                Size hs = TextRenderer.MeasureText("PERKS", head, new Size(int.MaxValue, int.MaxValue), OneLine);
                TextRenderer.DrawText(g, "PERKS", head, new Point(perkCol.X + (perkCol.Width - hs.Width) / 2, perkCol.Y + Px(8)), CGold, OneLine);
                if (Perks.Count == 0)
                {
                    Font sf = Ui.UiFont(FSmall);
                    Size ns = TextRenderer.MeasureText("No perks", sf, new Size(int.MaxValue, int.MaxValue), OneLine);
                    TextRenderer.DrawText(g, "No perks", sf, new Point(perkArea.X + (perkArea.Width - ns.Width) / 2, perkArea.Y), CSub, OneLine);
                    return;
                }
                Region old = g.Clip;
                g.SetClip(perkArea, CombineMode.Intersect);
                TextFormatFlags one = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping;
                Font f = Ui.UiFont(perkPt), bold = Ui.UiFont(perkPt, FontStyle.Bold);
                foreach (CardPerk cp in Perks)
                {
                    Rectangle r = cp.Bounds;
                    r.Y -= perkScroll;
                    if (r.Bottom < perkArea.Top || r.Top > perkArea.Bottom) continue;
                    DrawFit(g, cp.Icon, new Rectangle(r.X + Px(2), r.Y + (r.Height - perkIcon) / 2, perkIcon, perkIcon), null);
                    int vx = r.X + perkIcon + Px(8);
                    TextRenderer.DrawText(g, "+" + cp.Value, bold, new Rectangle(vx, r.Y, Px(28), r.Height), CText, one);
                    TextRenderer.DrawText(g, PerkLabel(cp), f, new Rectangle(vx + Px(28), r.Y, Math.Max(Px(10), r.Right - vx - Px(30)), r.Height), CText, one | TextFormatFlags.EndEllipsis);
                }
                g.Clip = old;
                old.Dispose();
                int max = PerkMax();
                if (max <= 0) return;
                Rectangle thumb = ThumbRect();
                using (GraphicsPath tp = RoundedRect(thumb, RSm))
                using (SolidBrush tb = new SolidBrush(hot == ThumbHit || dragY >= 0 ? CSub : CBorder))
                    g.FillPath(tb, tp);
            }

            Rectangle ThumbRect()
            {
                int max = PerkMax();
                int th = Math.Max(Px(24), perkArea.Height * perkArea.Height / Math.Max(1, perkContentH));
                int ty = perkArea.Y + (max <= 0 ? 0 : (perkArea.Height - th) * perkScroll / max);
                return new Rectangle(perkArea.Right - Px(8), ty, Px(6), th);
            }

            void DrawTypeIcon(Graphics g)
            {
                float s = Math.Min((float)typeRect.Width / TypeIcon.Width, (float)typeRect.Height / TypeIcon.Height);
                float iw = TypeIcon.Width * s, ih = TypeIcon.Height * s;
                DrawFit(g, TypeIcon, Rectangle.Round(new RectangleF(typeRect.X + (typeRect.Width - iw) / 2f, typeRect.Y + (typeRect.Height - ih) / 2f, iw, ih)), null);
            }

            void DrawRing(Graphics g)
            {
                Rectangle r = new Rectangle(ringRect.X + Px(2), ringRect.Y + Px(2), ringRect.Width - Px(5), ringRect.Height - Px(5));
                float frac = RingAll <= 0 ? 0f : (float)RingHave / RingAll;
                Color c = frac >= 0.999f ? CGold : CPill;
                using (Pen track = new Pen(CBorder, PxF(3f))) g.DrawEllipse(track, r);
                if (frac > 0f) using (Pen arc = new Pen(c, PxF(3f))) { arc.StartCap = LineCap.Round; arc.EndCap = LineCap.Round; g.DrawArc(arc, r, -90f, 360f * frac); }
                int pct = RingAll <= 0 ? 0 : (int)Math.Floor(100.0 * RingHave / RingAll);
                TextRenderer.DrawText(g, pct.ToString(CultureInfo.InvariantCulture), Ui.UiFont(FTag, FontStyle.Bold), ringRect, CText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }

            void DrawBtn(Graphics g, CardBtn btn, bool on)
            {
                bool isHot = hot == btn;
                string kind = btn.Kind == BStar ? (on ? "star-filled" : "star") : btn.Kind == BPin ? (on ? "pin-filled" : "pin")
                    : btn.Kind == BShare ? "share" : btn.Kind == BCopy ? "copy" : on ? "chevron-down" : "chevron-right";
                Color c = on && btn.Kind == BStar ? CRestart : on && btn.Kind == BPin ? CGold : CSub;
                if (isHot) c = c == CSub ? CText : Mix(c, Color.White, 0.3);
                float s = PxF(21.33f);
                DrawGlyph(g, kind, new RectangleF(btn.Bounds.X + (btn.Bounds.Width - s) / 2f, btn.Bounds.Y + (btn.Bounds.Height - s) / 2f, s, s), c);
            }

            Rectangle PerkRect(CardPerk cp)
            {
                Rectangle r = cp.Bounds;
                r.Y -= perkScroll;
                return Rectangle.Intersect(r, perkArea);
            }

            object HitAt(Point pt)
            {
                if (Chev != null && Chev.Bounds.Contains(pt)) return Chev;
                foreach (CardBtn b in RightBtns) if (!b.Bounds.IsEmpty && b.Bounds.Contains(pt)) return b;
                if (Toggle != null && titleRect.Contains(pt)) return TitleHit;
                if (!ringRect.IsEmpty && ringRect.Contains(pt)) return RingHit;
                if (shownCollapsed && !typeRect.IsEmpty && typeRect.Contains(pt)) return TypeHit;
                if (shownCollapsed) return null;
                foreach (BuildTile t in Grid) if (t.Bounds.Contains(pt)) return t;
                foreach (BuildTile t in Extras) if (t.Bounds.Contains(pt)) return t;
                if (perkArea.Contains(pt))
                {
                    if (PerkMax() > 0 && pt.X >= perkArea.Right - Px(10)) return ThumbHit;
                    foreach (CardPerk cp in Perks) if (PerkRect(cp).Contains(pt)) return cp;
                }
                return null;
            }

            Rectangle RectOf(object it)
            {
                CardBtn b = it as CardBtn;
                if (b != null) return b.Bounds;
                if (it == ThumbHit) return new Rectangle(perkArea.Right - Px(10), perkArea.Y, Px(10), perkArea.Height);
                if (it == TitleHit) return TitleHotRect();
                BuildTile t = it as BuildTile;
                if (t != null && t.Open != null) return t.Bounds;
                return Rectangle.Empty;
            }

            Rectangle TitleHotRect()
            {
                Rectangle r = titleRect;
                r.Inflate(Px(4), 0);
                return r;
            }

            void SetHot(object it)
            {
                if (it == hot) return;
                Rectangle oldR = RectOf(hot), newR = RectOf(it);
                BuildTile oldT = hot as BuildTile;
                if (oldT != null) oldT.Hot = false;
                hot = it;
                if (!oldR.IsEmpty) Invalidate(oldR);
                if (!newR.IsEmpty) Invalidate(newR);
                BuildTile bt = it as BuildTile;
                if (bt != null) bt.Hot = bt.Open != null;
                bool hand = it is CardBtn || it == TitleHit || (bt != null && bt.Open != null);
                Cursor = hand ? Cursors.Hand : Cursors.Default;
                tip = TipOf(it);
                win.HideChipTip();
                if (tip != null) win.ShowChipTipSoon(this, TipRect(it), tip, false);
                if (bt != null && !string.IsNullOrEmpty(bt.Tip)) win.ShowChipTipSoon(this, bt.Bounds, bt.Tip, false);
                CardPerk cp = it as CardPerk;
                if (cp != null && cp.Tip != null) win.ShowChipTipSoon(this, PerkRect(cp), cp.Tip, true);
            }

            void SetScroll(int v)
            {
                v = Math.Max(0, Math.Min(PerkMax(), v));
                if (v == perkScroll) return;
                perkScroll = v;
                Invalidate(perkArea);
                SetHot(null);
                SetHot(HitAt(PointToClient(Control.MousePosition)));
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (dragY >= 0)
                {
                    Rectangle thumb = ThumbRect();
                    int track = perkArea.Height - thumb.Height;
                    if (track > 0) SetScroll(dragScroll + (e.Y - dragY) * PerkMax() / track);
                    return;
                }
                SetHot(HitAt(e.Location));
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                if (dragY < 0) SetHot(null);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                object it = HitAt(e.Location);
                SetHot(it);
                if (it == ThumbHit && e.Button == MouseButtons.Left)
                {
                    Rectangle thumb = ThumbRect();
                    if (!thumb.Contains(e.Location))
                    {
                        SetScroll(perkScroll + (e.Y < thumb.Y ? -perkArea.Height : perkArea.Height));
                        down = null;
                        return;
                    }
                    dragY = e.Y;
                    dragScroll = perkScroll;
                    Capture = true;
                    Invalidate(RectOf(ThumbHit));
                    down = null;
                    return;
                }
                down = it is CardBtn || it == TitleHit || it is BuildTile ? it : null;
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (dragY >= 0)
                {
                    dragY = -1;
                    Capture = false;
                    Invalidate(RectOf(ThumbHit));
                    SetHot(null);
                    SetHot(HitAt(e.Location));
                    return;
                }
                object d = down;
                down = null;
                if (d == null || HitAt(e.Location) != d) return;
                BuildTile t = d as BuildTile;
                if (t != null && e.Button == MouseButtons.Right && t.Clear != null)
                {
                    win.HideChipTip();
                    Action<string> clear = t.Clear;
                    win.BeginInvoke((MethodInvoker)delegate { clear(""); });
                    return;
                }
                if (e.Button != MouseButtons.Left) return;
                CardBtn b = d as CardBtn;
                if (b != null)
                {
                    if (b.Click != null) b.Click();
                    return;
                }
                if (d == TitleHit)
                {
                    if (Toggle != null) Toggle();
                    return;
                }
                if (t != null && t.Open != null)
                {
                    win.HideChipTip();
                    t.Open(t.Anchor);
                }
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                if (!shownCollapsed && PerkMax() > 0 && perkArea.Contains(e.Location))
                {
                    SetScroll(perkScroll - e.Delta * Px(28) * 3 / 120);
                    HandledMouseEventArgs h = e as HandledMouseEventArgs;
                    if (h != null) h.Handled = true;
                    return;
                }
                base.OnMouseWheel(e);
            }
        }
    }
}
