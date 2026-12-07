using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace DauntlessCompanion
{
    partial class SettingsWindow : Form
    {
        const int ProfileSlots = 5;
        static readonly string[] ProfileSections = new string[] { "Health Bar", "Stagger Bar", "Part Health Bars", "Enrage & Aethercharge", "Animations", "Layout" };

        public Func<double[]> BarPosition;
        public Action<double[]> ApplyBarPosition;
        Button profBtn, profUpdate;
        Panel profRename;
        Dictionary<string, object> profAll;
        int profActive;

        void MakeProfileButtons()
        {
            try
            {
                Dictionary<string, object> j = UiState.Read();
                object v;
                profAll = j.TryGetValue("barProfiles", out v) ? v as Dictionary<string, object> : null;
                profActive = (int)Json.Num(j, "barProfile");
            }
            catch (Exception fail) { Diag.Fail("reading bar profiles from ui-state.json", fail); }
            if (profAll == null) profAll = new Dictionary<string, object>();
            if (ProfileAt(profActive) == null) profActive = 0;
            profBtn = MakeButton("No Profile", 0);
            StyleButton(profBtn, "chevron-down", false);
            profBtn.Visible = false;
            profBtn.MouseUp += delegate(object o, MouseEventArgs e)
            {
                if (!profBtn.ClientRectangle.Contains(e.Location) || DropJustClosed(profBtn)) return;
                if (e.Button == MouseButtons.Left) OpenProfileMenu();
                else if (e.Button == MouseButtons.Right) OpenProfileActions();
            };
            profUpdate =MakeButton("Save Config", 0);
            profUpdate.Visible = false;
            profUpdate.Enabled = false;
            profUpdate.Click += delegate
            {
                if (profActive == 0) return;
                if (SaveProfile(profActive, ProfileName(profActive))) SetStatus("Saved " + ProfileName(profActive), false, false, true);
            };
            SetTip(profUpdate, "Saves your current bars into this profile");
            Activated += delegate { UpdateProfileFooter(); };
        }

        static string SlotKey(int n) { return n.ToString(CultureInfo.InvariantCulture); }

        Dictionary<string, object> ProfileAt(int n)
        {
            object v;
            if (n < 1 || n > ProfileSlots || profAll == null || !profAll.TryGetValue(SlotKey(n), out v)) return null;
            Dictionary<string, object> p = v as Dictionary<string, object>;
            return p != null && p.TryGetValue("values", out v) && v is Dictionary<string, object> ? p : null;
        }

        string ProfileName(int n)
        {
            string name = Json.Text(ProfileAt(n), "name").Trim();
            return name == "" ? "Profile " + n : name;
        }

        static double[] ProfilePos(Dictionary<string, object> p)
        {
            object v;
            List<object> l = p != null && p.TryGetValue("pos", out v) ? v as List<object> : null;
            if (l == null || l.Count != 4) return null;
            double[] r = new double[4];
            for (int i = 0; i < 4; i++)
            {
                if (!(l[i] is double)) return null;
                r[i] = (double)l[i];
            }
            return r;
        }

        bool ProfileDiffers(int n)
        {
            Dictionary<string, object> p = ProfileAt(n);
            if (p == null) return false;
            Dictionary<string, object> vals = (Dictionary<string, object>)p["values"];
            foreach (SettingDef d in defs)
            {
                if (Array.IndexOf(ProfileSections, d.Section) < 0) continue;
                object s;
                if (!vals.TryGetValue(d.Key, out s)) continue;
                if (!string.Equals(SettingSchema.Normalize(d, s as string), SettingSchema.Normalize(d, Value(d)), StringComparison.OrdinalIgnoreCase)) return true;
            }
            double[] was = ProfilePos(p), now = BarPosition != null ? BarPosition() : null;
            if (was != null && now != null && now.Length == 4)
                for (int i = 0; i < 4; i++) if (Math.Abs(was[i] - now[i]) > 0.0001) return true;
            return false;
        }

        void UpdateProfileFooter()
        {
            if (profBtn == null) return;
            bool changed = profActive > 0 && ProfileDiffers(profActive);
            string text = profActive == 0 ? "No Profile" : ProfileName(profActive);
            SetTip(profBtn, profActive == 0 ? "" : "Right-click to rename or clear");
            if (profUpdate.Enabled == changed && profBtn.Text == text) return;
            profUpdate.Enabled = changed;
            StyleButton(profUpdate, changed ? "refresh-dot" : null, false);
            profBtn.Text = text;
            if (layoutFooter != null) layoutFooter();
        }

        bool WriteProfiles()
        {
            try
            {
                Dictionary<string, object> all = profAll;
                int active = profActive;
                UiState.Update(delegate(Dictionary<string, object> j)
                {
                    j["barProfiles"] = all;
                    if (active > 0) j["barProfile"] = (double)active;
                    else j.Remove("barProfile");
                });
                return true;
            }
            catch (Exception fail)
            {
                Diag.Fail("saving bar profiles to ui-state.json", fail);
                SetStatus("Could not save the profile: " + fail.Message, false);
                return false;
            }
        }

        bool SaveProfile(int n, string name)
        {
            if (rowCanvas != null && !rowCanvas.IsDisposed) rowCanvas.CommitEdit();
            Dictionary<string, object> vals = new Dictionary<string, object>();
            foreach (SettingDef d in defs) if (Array.IndexOf(ProfileSections, d.Section) >= 0) vals[d.Key] = Value(d);
            Dictionary<string, object> p = new Dictionary<string, object>();
            p["name"] = name;
            p["values"] = vals;
            double[] pos = BarPosition != null ? BarPosition() : null;
            if (pos != null && pos.Length == 4) p["pos"] = new List<object> { pos[0], pos[1], pos[2], pos[3] };
            profAll[SlotKey(n)] = p;
            profActive = n;
            bool ok = WriteProfiles();
            UpdateProfileFooter();
            return ok;
        }

        void ApplyProfile(int n)
        {
            Dictionary<string, object> p = ProfileAt(n);
            if (p == null)
            {
                if (SaveProfile(n, "Profile " + n)) SetStatus("Saved your current bars as " + ProfileName(n), false, false, true);
                return;
            }
            if (rowCanvas != null && !rowCanvas.IsDisposed) rowCanvas.CommitEdit();
            Dictionary<string, object> vals = (Dictionary<string, object>)p["values"];
            foreach (SettingDef d in defs)
            {
                object s;
                if (Array.IndexOf(ProfileSections, d.Section) >= 0 && vals.TryGetValue(d.Key, out s) && s is string) Change(d, (string)s);
            }
            SaveNow();
            double[] pos = ProfilePos(p);
            if (pos != null && ApplyBarPosition != null) ApplyBarPosition(pos);
            profActive = n;
            bool ok = WriteProfiles();
            ShowSection(section);
            UpdateProfileFooter();
            if (ok) SetStatus("Loaded " + ProfileName(n), false, false, true);
        }

        ContextMenuStrip ProfileMenu()
        {
            HideChipTip();
            ContextMenuStrip m = new ContextMenuStrip();
            m.Renderer = new DarkMenuRenderer();
            m.ShowImageMargin = false;
            m.BackColor = CPanel;
            m.Font = Ui.UiFont(FBody);
            m.Closed += delegate
            {
                if (profBtn.RectangleToScreen(profBtn.ClientRectangle).Contains(Control.MousePosition))
                {
                    lastDropAnchor = profBtn;
                    lastDropClosed = Environment.TickCount;
                }
                if (openDrop == m) openDrop = null;
                BeginInvoke((MethodInvoker)delegate { m.Dispose(); });
            };
            return m;
        }

        void ShowProfileMenu(ContextMenuStrip m)
        {
            foreach (ToolStripItem it in m.Items) it.Padding = new Padding(Px(4), Px(4), Px(4), Px(4));
            openDrop = m;
            m.Show(profBtn, new Point(0, -m.PreferredSize.Height));
            RoundPopup(m);
        }

        void OpenProfileMenu()
        {
            ContextMenuStrip m = ProfileMenu();
            for (int i = 1; i <= ProfileSlots; i++)
            {
                int n = i;
                bool filled = ProfileAt(n) != null;
                ToolStripItem it = m.Items.Add(filled ? ProfileName(n) : "Profile " + n + " (Empty)");
                it.ForeColor = n == profActive ? CGold : filled ? CText : CSub;
                it.Click += delegate { BeginInvoke((MethodInvoker)delegate { ApplyProfile(n); }); };
            }
            ShowProfileMenu(m);
        }

        void OpenProfileActions()
        {
            if (profActive == 0) return;
            int n = profActive;
            ContextMenuStrip m = ProfileMenu();
            ToolStripItem rename = m.Items.Add("Rename");
            ToolStripItem clear = m.Items.Add("Clear");
            rename.ForeColor = CText;
            clear.ForeColor = CText;
            rename.Click += delegate { BeginInvoke((MethodInvoker)delegate { StartProfileRename(n); }); };
            clear.Click += delegate { BeginInvoke((MethodInvoker)delegate { ClearProfile(n); }); };
            ShowProfileMenu(m);
        }

        void ClearProfile(int n)
        {
            string name = ProfileName(n);
            DialogResult r = Ask("Clear " + name + "?\n\nYour current bar settings are kept.", "Clear Profile", MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (r != DialogResult.Yes) return;
            profAll.Remove(SlotKey(n));
            if (profActive == n) profActive = 0;
            bool ok = WriteProfiles();
            UpdateProfileFooter();
            if (ok) SetStatus("Cleared " + name, false, false, true);
        }

        void StartProfileRename(int n)
        {
            if (profRename != null || ProfileAt(n) == null) return;
            Panel host = new Panel();
            host.BackColor = CBtn;
            host.Bounds = new Rectangle(profBtn.Left, profBtn.Top, Math.Max(profBtn.Width, Px(200)), profBtn.Height);
            host.Paint += delegate(object o, PaintEventArgs e)
            {
                using (Pen pen = new Pen(CBorder)) e.Graphics.DrawRectangle(pen, 0, 0, host.Width - 1, host.Height - 1);
            };
            TextBox box = new TextBox();
            box.BorderStyle = BorderStyle.None;
            box.BackColor = CBtn;
            box.ForeColor = CText;
            box.Font = Ui.UiFont(FBody);
            box.MaxLength = 24;
            box.Text = ProfileName(n);
            box.Width = host.Width - Px(16);
            box.Location = new Point(Px(8), (host.Height - box.Height) / 2);
            host.Controls.Add(box);
            bool done = false;
            Action<bool> finish = delegate(bool keep)
            {
                if (done) return;
                done = true;
                string name = box.Text.Replace("\r", " ").Replace("\n", " ").Trim();
                Dictionary<string, object> p = ProfileAt(n);
                if (keep && name != "" && p != null && name != ProfileName(n))
                {
                    p["name"] = name;
                    WriteProfiles();
                }
                profRename = null;
                UpdateProfileFooter();
                if (layoutFooter != null) layoutFooter();
                BeginInvoke((MethodInvoker)delegate { host.Dispose(); });
            };
            box.KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { finish(true); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Escape) { finish(false); e.SuppressKeyPress = true; }
            };
            box.Leave += delegate { finish(true); };
            profRename = host;
            profBtn.Parent.Controls.Add(host);
            host.BringToFront();
            if (layoutFooter != null) layoutFooter();
            box.Focus();
            box.SelectAll();
        }
    }
}
