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
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        internal static readonly Color CBg = Color.FromArgb(10, 11, 16);
        internal static readonly Color CPanel = Color.FromArgb(14, 15, 22);
        static readonly Color CRow = Color.FromArgb(18, 20, 28);
        internal static readonly Color CBorder = Color.FromArgb(32, 35, 48);
        internal static readonly Color CText = Color.FromArgb(234, 236, 244);
        internal static readonly Color CSub = Color.FromArgb(138, 144, 164);
        static readonly Color DefGold = Color.FromArgb(253, 122, 68);
        static readonly Color DefGoldBg = Color.FromArgb(54, 31, 25);
        static readonly Color CRestart = Color.FromArgb(222, 170, 64);
        static readonly Color CRestartBg = Color.FromArgb(44, 37, 22);
        static readonly Color CDanger = Color.FromArgb(244, 120, 142);
        static readonly Color CDangerBg = Color.FromArgb(54, 16, 28);
        static readonly Color CDangerHover = Color.FromArgb(74, 22, 36);
        static readonly Color CDangerEdge = Color.FromArgb(126, 34, 54);
        static readonly Color CBlockedText = Mix(CBorder, CSub, 0.3);
        static Color CGold = DefGold;
        static Color CGoldBg = DefGoldBg;
        static readonly Color CBtn = Color.FromArgb(19, 21, 30);
        internal static readonly Color CBtnHover = Color.FromArgb(29, 32, 44);
        static readonly Color DefPill = Color.FromArgb(108, 16, 37);
        static Color CPill = DefPill;

        Color shownGold = DefGold;

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hWnd, uint flags);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, IntPtr processId);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hWnd, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hWnd, int index, int value);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hWnd, string appName, string idList);
        [DllImport("user32.dll")] static extern IntPtr WindowFromDC(IntPtr hdc);
        [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool redraw);
        [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int w, int h);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", EntryPoint = "SetClassLongPtrW")] static extern IntPtr SetClassLongPtr64(IntPtr hWnd, int index, IntPtr value);
        [DllImport("user32.dll", EntryPoint = "SetClassLongW")] static extern int SetClassLong32(IntPtr hWnd, int index, int value);
        [DllImport("gdi32.dll")] static extern IntPtr CreateSolidBrush(int color);
        [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr hWnd, IntPtr rect, IntPtr rgn, uint flags);

        public Action<string> Log;
        string lastZLog = "";

        static int Px(int v) { return Ui.Px(v); }
        static float PxF(float v) { return Ui.PxF(v); }

        static int RSm { get { return Px(4); } }
        static int RMd { get { return Px(8); } }
        static int RLg { get { return Px(12); } }
        internal const float FTag = 8f, FSmall = 9f, FBody = 10f, FTitle = 11.5f, FStat = 18f, FHead = 10f;

        static bool IsTopMost(IntPtr h)
        {
            return h != IntPtr.Zero && (GetWindowLong(h, -20) & 0x8) != 0;
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            CancelCapture();
            if (!mouseWasDown) CheckClickOutside();
            try
            {
                IntPtr me = Handle;
                const uint Flags = 0x0001 | 0x0002 | 0x0010;
                bool wasTop = IsTopMost(me);
                if (wasTop) SetWindowPos(me, new IntPtr(-2), 0, 0, 0, 0, Flags);
                IntPtr fg = GetForegroundWindow();
                uint pid = 0;
                if (fg != IntPtr.Zero) GetWindowThreadProcessId(fg, out pid);
                bool fgTop = IsTopMost(fg);
                if (ownPid == 0) using (Process self = Process.GetCurrentProcess()) ownPid = self.Id;
                if (fg != IntPtr.Zero && fg != me && pid != (uint)ownPid && !fgTop)
                    SetWindowPos(me, fg, 0, 0, 0, 0, Flags);
                string z = "settings window went to the back: it was always on top " + wasTop + ", the window now in front is always on top " + fgTop;
                if (z != lastZLog && Log != null) { lastZLog = z; Log(z); }
            }
            catch { }
        }

        static int ownPid;
        Timer clickTimer;
        bool mouseWasDown;
        public bool ClickedAway;

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            ClickedAway = false;
        }

        void CheckClickOutside()
        {
            bool down = (Native.GetAsyncKeyState(0x01) & 0x8000) != 0 || (Native.GetAsyncKeyState(0x02) & 0x8000) != 0;
            bool pressed = down && !mouseWasDown;
            mouseWasDown = down;
            if (pressed && Visible && !Bounds.Contains(Control.MousePosition)) ClickedAway = true;
            if (!pressed || !Visible || dialogOpen > 0 || Capturing || !KeyOn("close_on_click_outside")) return;
            if (openDrop != null && !openDrop.IsDisposed && openDrop.Visible && openDrop.Bounds.Contains(Control.MousePosition)) return;
            if (!Bounds.Contains(Control.MousePosition)) Hide();
        }

        int dialogOpen;

        DialogResult Ask(string text, string caption, MessageBoxIcon icon, MessageBoxDefaultButton def)
        {
            dialogOpen++;
            try { return MessageBox.Show(this, text, caption, MessageBoxButtons.YesNo, icon, def); }
            finally { dialogOpen--; }
        }

        readonly IniDoc ini;
        readonly Action onSaved, onResetPosition;
        readonly Action<string> onPreview;
        readonly List<SettingDef> defs = SettingSchema.Defs();
        readonly Dictionary<string, Button> navButtons = new Dictionary<string, Button>();
        readonly Dictionary<string, Label> navGroupLabels = new Dictionary<string, Label>();
        readonly Dictionary<string, List<Control>> navGroupItems = new Dictionary<string, List<Control>>();
        readonly HashSet<string> collapsedNav = new HashSet<string>();
        readonly HashSet<string> collapsedFind = new HashSet<string>();
        string[][] navGroups;
        readonly Panel content;
        readonly FlowLayoutPanel list;
        readonly StatusLabel status;
        readonly Timer saveTimer;
        readonly Dictionary<string, KeyValuePair<SettingDef, string>> unsaved = new Dictionary<string, KeyValuePair<SettingDef, string>>();
        readonly Dictionary<Control, string> ctlTips = new Dictionary<Control, string>();
        readonly HashSet<string> restartPending = new HashSet<string>();
        readonly Dictionary<string, string> restartOrig = new Dictionary<string, string>();
        string section = "Health Bar";

        internal const string MotionPage = "Layout & Motion";
        const string TweaksPage = "Tweaks";
        static readonly string[] BarPages = new string[] { "Health Bar", "Part Health Bars", "Enrage & Aethercharge", MotionPage };
        public bool OnBarPage { get { return Array.IndexOf(BarPages, section) >= 0; } }

        const string SettingsPage = "Settings";
        internal const string BarSettings = "Health Bar Settings";
        internal const string OverlaySettings = "Overlay Settings";
        internal const string KeySettings = "Keybinds";
        static readonly string[] SettingsTabs = new string[] { BuildSettings, OverlaySettings, KeySettings };
        static readonly string[] SettingsTabNames = new string[] { "Build Search", "Overlay", "Keybinds" };
        static bool IsSettingsTab(string sec) { return Array.IndexOf(SettingsTabs, sec) >= 0; }
        static string NavOf(string sec) { return IsSettingsTab(sec) ? SettingsPage : sec; }
        DateTime fileStamp;

        internal const string StatsPage = "Hunt Stats";
        bool bsResume;
        Button statsReset, statsToggle, statsHelp, tweaksHelp, prevToggle, tabReset, bsClearAll, bsRefresh, bsImport, bsEquipped, bsHelp, savedImport, savedEquipped, savedHelp;
        Action layoutFooter;
        string statsTab = "All";
        Timer statsTimer;
        readonly HuntStats stats = new HuntStats(ModPaths.Data());
        readonly BehemothNames behemothNames = new BehemothNames(Path.Combine(ModPaths.Data(), "behemoth-info.txt"));
        bool dirty, loading;
        RowCanvas captureCanvas;
        SettingDef captureDef;
        RowCanvas rowCanvas;
        StatsCanvas statsCanvas;
        FindCanvas findCanvas;

        public bool Capturing { get { return captureDef != null; } }

        public SettingsWindow(string settingsFile, Action saved, Action resetPosition, Action<string> preview)
        {
            ini = new IniDoc(settingsFile);
            try { ini.Load(); } catch (Exception fail) { Diag.Fail("reading settings.ini", fail); }
            ApplyTheme(ini.Get("theme_color"));
            ApplyAccents(ini.Get("pill_color"));
            shownGold = CGold;
            onSaved = saved;
            onResetPosition = resetPosition;
            onPreview = preview;

            Text = "Dauntless Companion" + VersionSuffix();
            ApplyThemeIcon();
            BackColor = CBg;
            ForeColor = CText;
            Font = Ui.UiFont(FBody);
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = true;
            DoubleBuffered = true;
            FitToScreen();

            Panel leftCol = new Panel();
            leftCol.Dock = DockStyle.Left;
            leftCol.Width = NavW + Px(32);
            leftCol.BackColor = CBg;
            Panel navLine = new Panel();
            navLine.Dock = DockStyle.Right;
            navLine.Width = 1;
            navLine.BackColor = CBorder;

            Panel footer = new Panel();
            footerBar = footer;
            footer.Dock = DockStyle.Bottom;
            footer.Height = Px(48);
            footer.BackColor = CBg;
            Panel footLine = new Panel();
            footLine.Dock = DockStyle.Top;
            footLine.Height = 1;
            footLine.BackColor = CBorder;
            footer.Controls.Add(footLine);
            Panel leftFoot = new Panel();
            leftFoot.Dock = DockStyle.Bottom;
            leftFoot.Height = Px(48);
            leftFoot.BackColor = CBg;
            Panel leftFootEdge = new Panel();
            leftFootEdge.Dock = DockStyle.Right;
            leftFootEdge.Width = 1;
            leftFootEdge.BackColor = CBorder;
            leftFoot.Controls.Add(leftFootEdge);
            Panel leftFootLine = new Panel();
            leftFootLine.Dock = DockStyle.Top;
            leftFootLine.Height = 1;
            leftFootLine.BackColor = CBorder;
            leftFoot.Controls.Add(leftFootLine);
            Button settingsBtn = MakeButton("", Px(32));
            settingsBtn.Click += delegate { ShowSection(SettingsPage); };
            StyleButton(settingsBtn, "gear", false);
            SetTip(settingsBtn, "Settings");
            leftFoot.Controls.Add(settingsBtn);
            Button readme = MakeButton("", Px(32));
            readme.Click += delegate { OpenReadme(); };
            StyleButton(readme, "book", false);
            SetTip(readme, "README");
            leftFoot.Controls.Add(readme);
            Button githubBtn = MakeButton("", Px(32));
            githubBtn.Click += delegate { OpenGitHub(); };
            StyleButton(githubBtn, "github", false);
            SetTip(githubBtn, "GitHub");
            leftFoot.Controls.Add(githubBtn);
            Action layoutLeftFoot = delegate
            {
                int pad = Px(8), gapB = Px(8), icon = Px(32), top = Px(8);
                int w = Math.Max(icon, (leftFoot.ClientSize.Width - 1 - 2 * pad - 2 * gapB) / 3);
                settingsBtn.Bounds = new Rectangle(pad, top, w, icon);
                githubBtn.Bounds = new Rectangle(settingsBtn.Right + gapB, top, w, icon);
                readme.Bounds = new Rectangle(githubBtn.Right + gapB, top, w, icon);
            };
            leftFoot.Resize += delegate { layoutLeftFoot(); };
            statsReset = MakeButton("Reset Stats", 0);
            StyleButton(statsReset, "reset", true);
            statsReset.Visible = false;
            statsReset.Click += delegate { ResetStats(); };
            statsToggle = MakeButton("Enabled", 0);
            StyleButton(statsToggle, "check", false);
            statsToggle.Visible = false;
            statsToggle.Click += delegate { FlipSetting("hunt_stats", "true", "false"); };
            SetTip(statsToggle, "Pauses tracking, keeps saved stats");
            statsHelp = MakeButton("", 0);
            StyleButton(statsHelp, "help-circle", false);
            statsHelp.Visible = false;
            statsHelp.MouseEnter += delegate { ShowChipTipSoon(statsHelp, "Hunt Stats only track hunts you host, since the hunt server only runs on the host's PC."); };
            statsHelp.MouseLeave += delegate { HideChipTip(); };
            tweaksHelp = MakeButton("", 0);
            StyleButton(tweaksHelp, "help-circle", false);
            tweaksHelp.Visible = false;
            tweaksHelp.MouseEnter += delegate { ShowChipTipSoon(tweaksHelp, "Tweaks are meant for solo play.\n\nHost tweaks only work when the host has them,\nand affect everyone in the hunt.\n\nClient tweaks work in any hunt,\neven when you are not hosting.\n\nBounty Reroll needs the host and you to have it.\nOtherwise rerolling uses bounty tokens\nwithout giving new options."); };
            tweaksHelp.MouseLeave += delegate { HideChipTip(); };
            prevToggle = MakeButton("Previews On", 0);
            StyleButton(prevToggle, "check", false);
            prevToggle.Visible = false;
            prevToggle.Click += delegate { FlipSetting("settings_preview", "true", "false"); };
            SetTip(prevToggle, "Test bars on Health Bars pages");
            MakeProfileButtons();
            tabReset = MakeButton("Reset Tab", 0);
            StyleButton(tabReset, "reset", true);
            tabReset.Visible = false;
            tabReset.Click += delegate { ResetPage(section); };
            bsClearAll = MakeButton("Clear All", 0);
            StyleButton(bsClearAll, "reset", false);
            bsClearAll.Visible = false;
            bsClearAll.Click += delegate { ClearBuildSearch(); SetStatus("Build Search cleared", false, false, true); };
            bsRefresh = MakeButton("Refresh", 0);
            StyleButton(bsRefresh, "sync", false);
            bsRefresh.Visible = false;
            bsRefresh.Click += delegate { BsOwned.Refresh(true); RefreshSection(); SetStatus("Inventory refreshed", false, false, true); };
            SetTip(bsRefresh, "Re-reads your save");
            bsImport = MakeButton("Import", 0);
            StyleButton(bsImport, "import", false);
            bsImport.Visible = false;
            bsImport.Click += delegate { ImportToFind(); };
            SetTip(bsImport, "Loads a copied build link");
            bsEquipped = MakeButton("Equipped", 0);
            StyleButton(bsEquipped, "check", false);
            bsEquipped.Visible = false;
            bsEquipped.Click += delegate { LoadEquipped(); };
            SetTip(bsEquipped, "Loads your equipped build");
            bsHelp = MakeButton("", 0);
            StyleButton(bsHelp, "help-circle", false);
            bsHelp.Visible = false;
            bsHelp.MouseEnter += delegate { ShowChipTipSoon(bsHelp, "Click a slot to pick gear.\nRight-click a slot to clear it.\n\nClick a perk to raise or lower it.\nRight-click a perk to remove it.\n\nAssumes gear is power surged and all cells are +3.\n\n\u0001= Not owned\n\nShare codes work with the Dauntless Forever\nlauncher, so builds copy between the two."); };
            bsHelp.MouseLeave += delegate { HideChipTip(); };
            savedImport = MakeButton("Import Build", 0);
            StyleButton(savedImport, "import", false);
            savedImport.Visible = false;
            savedImport.Click += delegate { ImportBuild(); };
            SetTip(savedImport, "Saves a copied build link");
            savedEquipped = MakeButton("Equipped", 0);
            StyleButton(savedEquipped, "check", false);
            savedEquipped.Visible = false;
            savedEquipped.Click += delegate { SaveEquipped(); };
            SetTip(savedEquipped, "Saves your equipped build");
            savedHelp = MakeButton("", 0);
            StyleButton(savedHelp, "help-circle", false);
            savedHelp.Visible = false;
            savedHelp.MouseEnter += delegate { ShowChipTipSoon(savedHelp, "Share codes work with the Dauntless Forever\nlauncher, so builds copy between the two."); };
            savedHelp.MouseLeave += delegate { HideChipTip(); };
            status = new StatusLabel();
            status.UseMnemonic = false;
            status.Font = Ui.UiFont(FSmall);
            status.ForeColor = CSub;
            status.BackColor = Color.Transparent;
            status.AutoSize = false;
            status.TextAlign = ContentAlignment.MiddleRight;
            status.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            footer.Controls.Add(statsToggle);
            footer.Controls.Add(statsHelp);
            footer.Controls.Add(tweaksHelp);
            footer.Controls.Add(statsReset);
            footer.Controls.Add(prevToggle);
            footer.Controls.Add(profBtn);
            footer.Controls.Add(profUpdate);
            footer.Controls.Add(tabReset);
            footer.Controls.Add(bsClearAll);
            footer.Controls.Add(bsRefresh);
            footer.Controls.Add(bsImport);
            footer.Controls.Add(bsEquipped);
            footer.Controls.Add(bsHelp);
            footer.Controls.Add(savedImport);
            footer.Controls.Add(savedEquipped);
            footer.Controls.Add(savedHelp);
            footer.Controls.Add(status);
            Button[] footOrder = new Button[] { prevToggle, profBtn, profUpdate, statsToggle, statsHelp, tweaksHelp, bsClearAll, bsRefresh, bsImport, bsEquipped, bsHelp, savedImport, savedEquipped, savedHelp, tabReset, statsReset };
            layoutFooter = delegate
            {
                int pad = Px(8), gapB = Px(8), top = Px(8);
                int x = pad, right = footer.ClientSize.Width - pad;
                bool anyDanger = false;
                foreach (Button fb in footOrder)
                {
                    if (!fb.Visible) continue;
                    FitButton(fb);
                    if (fb == profBtn && fb.Width > Px(200)) fb.Width = Px(200);
                    if (btnDanger.Contains(fb)) continue;
                    fb.Location = new Point(x, top);
                    x = (fb == profBtn && profRename != null ? Math.Max(fb.Right, profRename.Right) : fb.Right) + gapB;
                }
                for (int k = footOrder.Length - 1; k >= 0; k--)
                {
                    Button fb = footOrder[k];
                    if (!fb.Visible || !btnDanger.Contains(fb)) continue;
                    fb.Location = new Point(right - fb.Width, top);
                    right = fb.Left - gapB;
                    anyDanger = true;
                }
                if (anyDanger) right -= Px(8);
                status.Location = new Point(x, top);
                status.Size = new Size(Math.Max(Px(10), right - x), Px(32));
            };
            footer.Resize += delegate { layoutFooter(); };

            FlowLayoutPanel nav = new FlowLayoutPanel();
            nav.Dock = DockStyle.Fill;
            nav.BackColor = CBg;
            nav.FlowDirection = FlowDirection.TopDown;
            nav.WrapContents = false;
            nav.AutoScroll = true;
            nav.Padding = new Padding(Px(16));
            navGroups = new string[][]
            {
                new string[] { "Health Bars", "Health Bar", "Part Health Bars", "Enrage & Aethercharge", MotionPage },
                new string[] { "Build Search", BuildPage, SavedPage },
                new string[] { "Hunt Stats", StatsPage },
                new string[] { "Tweaks", TweaksPage }
            };
            for (int gi = 0; gi < navGroups.Length; gi++)
            {
                string gname = navGroups[gi][0];
                if (navGroups[gi].Length == 2)
                {
                    AddNavLink(nav, gname, navGroups[gi][1], gi > 0);
                    continue;
                }
                AddNavGroupLabel(nav, gname, gi > 0);
                for (int k = 1; k < navGroups[gi].Length; k++)
                {
                    string sec = navGroups[gi][k];
                    Button b = MakeButton(NavLabel(sec), NavW);
                    b.TextAlign = ContentAlignment.MiddleLeft;
                    b.Font = Ui.UiFont(FBody);
                    b.Padding = new Padding(Px(8), 0, 0, 0);
                    b.Margin = new Padding(0, 0, 0, Px(4));
                    b.Height = Px(36);
                    b.FlatAppearance.BorderSize = 0;
                    b.FlatAppearance.MouseOverBackColor = CBg;
                    b.FlatAppearance.MouseDownBackColor = CBg;
                    b.BackColor = CBg;
                    b.Click += delegate { ShowSection(sec); };
                    StyleNavButton(b, sec);
                    navButtons[sec] = b;
                    navGroupItems[gname].Add(b);
                    nav.Controls.Add(b);
                }
            }
            Panel navEnd = new Panel();
            navEnd.Size = new Size(1, Px(8));
            navEnd.Margin = new Padding(0);
            navEnd.BackColor = CBg;
            nav.Controls.Add(navEnd);
            nav.ClientSizeChanged += delegate
            {
                int w = Math.Max(Px(60), nav.ClientSize.Width - nav.Padding.Horizontal);
                foreach (Control c in nav.Controls) if (c != navEnd && c.Width != w) c.Width = w;
            };
            nav.HandleCreated += delegate { try { SetWindowTheme(nav.Handle, "DarkMode_Explorer", null); } catch { } };
            LoadNavState();
            LoadFindFolds();
            ApplyNav();

            content = new NoJumpPanel();
            content.Dock = DockStyle.Fill;
            content.AutoScroll = true;
            content.BackColor = CBg;
            content.Padding = new Padding(Px(24));
            list = new FlowLayoutPanel();
            list.FlowDirection = FlowDirection.TopDown;
            list.WrapContents = false;
            list.AutoSize = true;
            list.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            list.Location = new Point(content.Padding.Left, content.Padding.Top);
            list.BackColor = CBg;
            content.Controls.Add(list);
            SizeList();
            content.SizeChanged += delegate { if (!sizing) SizeList(); };
            list.SizeChanged += delegate { if (!sizing && list.Width != lastListW) LayoutRows(); };
            content.HandleCreated += delegate { try { SetWindowTheme(content.Handle, "DarkMode_Explorer", null); } catch { } };

            leftCol.Controls.Add(nav);
            leftCol.Controls.Add(navLine);
            leftCol.Controls.Add(leftFoot);
            Controls.Add(content);
            Controls.Add(footer);
            Controls.Add(leftCol);
            BufferControl(content);
            BufferControl(list);
            BufferControl(footer);
            BufferControl(leftCol);
            BufferControl(nav);
            Action fitLeftCol = delegate
            {
                int lw = Math.Max(Px(226),Math.Min(NavW + Px(32), (int)(ClientSize.Width * 0.26)));
                if (leftCol.Width != lw) leftCol.Width = lw;
            };
            Resize += delegate { fitLeftCol(); };
            fitLeftCol();

            saveTimer = new Timer();
            saveTimer.Interval = 350;
            saveTimer.Tick += delegate { saveTimer.Stop(); SaveNow(); };

            FormClosing += delegate(object o, FormClosingEventArgs e)
            {
                if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            };
            VisibleChanged += delegate { if (!Visible) { CancelCapture(); FlushPending(); if (bsShownGen != bsResultGen || bsRoomGen != bsGen) { bsResume = bsResults != null && !bsResults.IsDisposed; bsGen++; } } else if (section == StatsPage) RefreshStats(false); };
            Activated += delegate { ReloadIfChangedOutside(); ReloadSavedIfChanged(); if (section == StatsPage) RefreshStats(false); };
            ResizeEnd += delegate { if (BoundsChanged != null && WindowState == FormWindowState.Normal) BoundsChanged(Bounds); };

            statsTimer = new Timer();
            statsTimer.Interval = 2000;
            statsTimer.Tick += delegate { if (section == StatsPage) RefreshStats(false); };

            clickTimer = new Timer();
            clickTimer.Interval = 50;
            clickTimer.Tick += delegate { CheckClickOutside(); };
            VisibleChanged += delegate
            {
                if (Visible) return;
                if (openDrop != null && !openDrop.IsDisposed) openDrop.Close();
                HideChipTip();
            };

            VisibleChanged += delegate
            {
                if (Visible) mouseWasDown = true;
                if (Visible)
                {
                    if (layoutFooter != null) layoutFooter();
                    string open = OpenSection(section);
                    if (open != section) ShowSection(open);
                    if (bsResume)
                    {
                        bsResume = false;
                        if (bsResults != null && !bsResults.IsDisposed) RefreshBuilds(false);
                    }
                }
                statsTimer.Enabled = Visible;
                clickTimer.Enabled = Visible;
            };

            LoadFile();
            UpdateStatsNav();
            section = OpenSection(section);
            ShowSection(section);
            NavButtonFilter navFilter = new NavButtonFilter(this);
            Application.AddMessageFilter(navFilter);
            Disposed += delegate
            {
                Application.RemoveMessageFilter(navFilter);
                saveTimer.Dispose();
                statsTimer.Dispose();
                clickTimer.Dispose();
                if (statusTimer != null) statusTimer.Dispose();
                if (savedSaveTimer != null) savedSaveTimer.Dispose();
                if (chipTipTimer != null) chipTipTimer.Dispose();
                if (chipTip != null) chipTip.Dispose();
            };
        }

        void AddNavGroupLabel(FlowLayoutPanel nav, string gname, bool gapAbove)
        {
            Label groupLabel = MakeLabel(gname.ToUpperInvariant(), FHead, FontStyle.Bold, CText);
            groupLabel.AutoSize = false;
            groupLabel.Size = new Size(NavW, Px(32));
            groupLabel.Padding = new Padding(Px(8), 0, 0, 0);
            groupLabel.Margin = new Padding(0, gapAbove ? Px(16) : 0, 0, Px(4));
            groupLabel.TextAlign = ContentAlignment.MiddleLeft;
            groupLabel.Cursor = Cursors.Hand;
            groupLabel.Click += delegate { ToggleNavGroup(gname); };
            groupLabel.MouseEnter += delegate { groupLabel.Invalidate(); };
            groupLabel.MouseLeave += delegate { groupLabel.Invalidate(); };
            groupLabel.Paint += delegate(object o, PaintEventArgs e) { PaintNavGroup(groupLabel, gname, e.Graphics); };
            navGroupLabels[gname] = groupLabel;
            navGroupItems[gname] = new List<Control>();
            nav.Controls.Add(groupLabel);
        }

        void AddNavLink(FlowLayoutPanel nav, string gname, string sec, bool gapAbove)
        {
            Button b = MakeButton(gname.ToUpperInvariant(), NavW);
            btnSkip.Add(b);
            b.Font = Ui.UiFont(FHead, FontStyle.Bold);
            b.Height = Px(36);
            b.Margin = new Padding(0, gapAbove ? Px(16) : 0, 0, Px(4));
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = CBg;
            b.FlatAppearance.MouseDownBackColor = CBg;
            b.BackColor = CBg;
            b.MouseEnter += delegate { b.Invalidate(); };
            b.MouseLeave += delegate { b.Invalidate(); };
            b.Click += delegate { ShowSection(sec); };
            b.Paint += delegate(object o, PaintEventArgs e) { PaintNavLink(b, gname, sec, e.Graphics); };
            navButtons[sec] = b;
            nav.Controls.Add(b);
        }

        void PaintNavLink(Button b, string gname, string sec, Graphics g)
        {
            g.Clear(b.Parent != null ? b.Parent.BackColor : CBg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool on = sec == NavOf(section);
            bool hot = IsHot(b);
            if (on || hot)
                using (GraphicsPath path = RoundedRect(new Rectangle(0, 0, b.Width - 1, b.Height - 1), RMd))
                {
                    using (SolidBrush f = new SolidBrush(on ? (hot ? Mix(CGoldBg, Color.White, 0.06) : CGoldBg) : CBtnHover)) g.FillPath(f, path);
                    if (on) using (Pen p = new Pen(CGold)) g.DrawPath(p, path);
                }
            Color fc = CText;
            int gs = Px(18), x = Px(8);
            string glyph = NavGroupGlyph(gname);
            if (glyph != null) DrawGlyph(g, glyph, new RectangleF(x, (b.Height - gs) / 2f, gs, gs), fc);
            x += gs + Px(8);
            string tag = NavTag(sec), cnt = null;
            if (tag == null && sec == TweaksPage)
            {
                int n = TweaksOnCount();
                if (n > 0) cnt = n + " ON";
            }
            int bw = TagWidth(tag ?? cnt);
            TextFormatFlags tf = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            string txt = gname.ToUpperInvariant();
            int full = TextRenderer.MeasureText(g, txt, b.Font, new Size(int.MaxValue, b.Height), tf).Width;
            if (bw > 0 && full > b.Width - x - Px(16) - bw) { tag = null; cnt = null; bw = 0; }
            int room = Math.Max(1, b.Width - x - Px(8) - (bw > 0 ? bw + Px(8) : 0));
            int tw = Math.Min(room, full);
            TextRenderer.DrawText(g, txt, b.Font, new Rectangle(x, 0, room, b.Height), fc, tf);
            x += tw + Px(8);
            if (tag != null) DrawTag(g, tag, x, b.Height / 2, CHost, CHostBg);
            else if (cnt != null) DrawTag(g, cnt, x, b.Height / 2, CTweakOn, CTweakOnBg);
        }

        int TweaksOnCount()
        {
            int n = 0;
            foreach (SettingDef d in defs) if (d.Section == "Tweaks" && KeyOn(d.Key)) n++;
            return n;
        }

        void InvalidateNav()
        {
            foreach (Button b in navButtons.Values) b.Invalidate();
        }

        static readonly Color CTweakOn = Color.FromArgb(92, 200, 110);
        static readonly Color CTweakOnBg = Color.FromArgb(18, 42, 26);
        static readonly Color CHost = Color.FromArgb(6, 188, 226);
        static readonly Color CHostBg = Color.FromArgb(12, 36, 44);
        static readonly Color CPak = Color.FromArgb(170, 120, 255);
        static readonly Color CPakBg = Color.FromArgb(34, 24, 52);
        static readonly Color CLua = Color.FromArgb(66, 245, 132);
        static readonly Color CLuaBg = Color.FromArgb(14, 46, 26);

        static int TagH { get { return Px(18); } }

        static string TagText(char c)
        {
            return c == 'H' ? "HOST ONLY" : c == 'P' ? "PAK" : c == 'L' ? "LUA" : "RESTART";
        }

        static string TagTip(char c)
        {
            if (c == 'H') return "Only works when you host";
            if (c == 'P') return "Installed as a Pak mod";
            if (c == 'L') return "Done by the mod's script";
            return "Takes effect the next time you start the game";
        }

        static void TagColors(char c, out Color fg, out Color bg)
        {
            fg = c == 'H' ? CHost : c == 'P' ? CPak : c == 'L' ? CLua : CRestart;
            bg = c == 'H' ? CHostBg : c == 'P' ? CPakBg : c == 'L' ? CLuaBg : CRestartBg;
        }

        static int TagWidth(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            return TextRenderer.MeasureText(text, Ui.UiFont(FTag, FontStyle.Bold), new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width + Px(12);
        }

        static void DrawTag(Graphics g, string text, int x, int midY, Color fg, Color bg)
        {
            if (string.IsNullOrEmpty(text)) return;
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(x, midY - TagH / 2, TagWidth(text), TagH);
            using (GraphicsPath path = RoundedRect(new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), RSm))
            {
                using (SolidBrush f = new SolidBrush(bg)) g.FillPath(f, path);
                using (Pen p = new Pen(fg)) g.DrawPath(p, path);
            }
            TextRenderer.DrawText(g, text, Ui.UiFont(FTag, FontStyle.Bold), r, fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            g.SmoothingMode = old;
        }

        static int MiniBadgesWidth(string badges)
        {
            if (string.IsNullOrEmpty(badges)) return 0;
            int w = (badges.Length - 1) * Px(4);
            foreach (char c in badges) w += TagWidth(TagText(c));
            return w;
        }

        static void DrawMiniBadges(Graphics g, string badges, int x, int midY)
        {
            if (string.IsNullOrEmpty(badges)) return;
            foreach (char c in badges)
            {
                Color fg, bg;
                TagColors(c, out fg, out bg);
                string t = TagText(c);
                DrawTag(g, t, x, midY, fg, bg);
                x += TagWidth(t) + Px(4);
            }
        }

        void LoadNavState()
        {
            try
            {
                object v;
                List<object> groups;
                if (!UiState.Read().TryGetValue("collapsedNav", out v) || (groups = v as List<object>) == null) return;
                foreach (object g in groups)
                {
                    string t = ((g as string) ?? "").Trim();
                    if (navGroupLabels.ContainsKey(t)) collapsedNav.Add(t);
                }
            }
            catch (Exception fail) { Diag.Fail("reading the folded settings groups from ui-state.json", fail); }
        }

        void LoadFindFolds()
        {
            try
            {
                object v;
                List<object> heads;
                if (!UiState.Read().TryGetValue("collapsedFind", out v) || (heads = v as List<object>) == null) return;
                foreach (object h in heads)
                {
                    string t = ((h as string) ?? "").Trim();
                    if (t != "") collapsedFind.Add(t);
                }
            }
            catch (Exception fail) { Diag.Fail("reading the folded Find Builds sections from ui-state.json", fail); }
        }

        void ToggleFindFold(string head)
        {
            if (!collapsedFind.Remove(head)) collapsedFind.Add(head);
            try
            {
                List<object> heads = new List<object>();
                foreach (string h in collapsedFind) heads.Add(h);
                UiState.Update(delegate(Dictionary<string, object> j) { j["collapsedFind"] = heads; });
            }
            catch (Exception fail) { Diag.Fail("saving the folded Find Builds sections to ui-state.json", fail); }
        }

        void SaveNavState()
        {
            try
            {
                List<object> groups = new List<object>();
                foreach (string g in collapsedNav) groups.Add(g);
                UiState.Update(delegate(Dictionary<string, object> j) { j["collapsedNav"] = groups; });
            }
            catch (Exception fail) { Diag.Fail("saving the folded settings groups to ui-state.json", fail); }
        }

        void ApplyNav()
        {
            foreach (KeyValuePair<string, Label> kv in navGroupLabels)
            {
                bool c = collapsedNav.Contains(kv.Key);
                kv.Value.Text = "";
                kv.Value.Invalidate();
                foreach (Control b in navGroupItems[kv.Key]) b.Visible = !c;
            }
        }

        static string NavGroupGlyph(string g)
        {
            switch (g)
            {
                case "Health Bars": return "pulse";
                case "Hunt Stats": return "chart";
                case "Build Search": return "search";
                case "Tweaks": return "tool";
            }
            return null;
        }

        void PaintNavGroup(Label l, string gname, Graphics g)
        {
            g.Clear(l.Parent != null ? l.Parent.BackColor : CBg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (IsHot(l))
                using (GraphicsPath path = RoundedRect(new Rectangle(0, 0, l.Width - 1, l.Height - 1), RMd))
                using (SolidBrush f = new SolidBrush(CBtnHover)) g.FillPath(f, path);
            Color fc = CText;
            int gs = Px(18);
            int x = Px(8);
            string glyph = NavGroupGlyph(gname);
            if (glyph != null) DrawGlyph(g, glyph, new RectangleF(x, (l.Height - gs) / 2f, gs, gs), fc);
            x += gs + Px(8);
            TextFormatFlags tf = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            string txt = gname.ToUpperInvariant();
            int room = Math.Max(1, l.Width - x - Px(24));
            int tw = Math.Min(room, TextRenderer.MeasureText(g, txt, l.Font, new Size(int.MaxValue, l.Height), tf).Width);
            TextRenderer.DrawText(g, txt, l.Font, new Rectangle(x, 0, room, l.Height), fc, tf);
            string arrow = collapsedNav.Contains(gname) ? "\u25B8" : "\u25BE";
            TextRenderer.DrawText(g, arrow, l.Font, new Rectangle(x + tw + Px(4), 0, Px(16), l.Height), fc, tf);
        }

        static string NavTag(string name)
        {
            return name == "Hunt Stats" ? "HOST ONLY" : null;
        }

        void ToggleNavGroup(string g)
        {
            if (!collapsedNav.Remove(g)) collapsedNav.Add(g);
            ApplyNav();
            SaveNavState();
            string next = OpenSection(section);
            if (next != section) ShowSection(next);
        }

        string OpenSection(string cur)
        {
            if (navGroups == null) return cur;
            int start = -1;
            for (int i = 0; i < navGroups.Length && start < 0; i++)
                if (Array.IndexOf(navGroups[i], NavOf(cur), 1) >= 1) start = i;
            if (start < 0 || !collapsedNav.Contains(navGroups[start][0])) return cur;
            for (int k = 1; k < navGroups.Length; k++)
            {
                string[] grp = navGroups[(start + k) % navGroups.Length];
                if (!collapsedNav.Contains(grp[0])) return grp[1];
            }
            return cur;
        }

        public Action<Rectangle> BoundsChanged;

        public void ApplySavedBounds(Rectangle r, int refWorkAreaH, int refDpi)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            int curWorkAreaH = Screen.FromRectangle(r).WorkingArea.Height;
            if (refDpi <= 0) refDpi = Dpi.SystemDpi;
            bool areaMoved = refWorkAreaH > 0 && Math.Abs(curWorkAreaH - refWorkAreaH) > refWorkAreaH * 0.05;
            if (areaMoved || refDpi != Ui.MonitorDpi)
            {
                double s = Ui.K / Ui.KFor(Ui.DpiK(refDpi), refWorkAreaH > 0 ? refWorkAreaH : curWorkAreaH);
                r = new Rectangle(r.X, r.Y, (int)Math.Round(r.Width * s), (int)Math.Round(r.Height * s));
            }
            bool onScreen = false;
            foreach (Screen sc in Screen.AllScreens)
            {
                Rectangle both = Rectangle.Intersect(sc.WorkingArea, r);
                if (both.Width >= Px(200) && both.Height >= Px(100)) onScreen = true;
            }
            if (!onScreen) return;
            StartPosition = FormStartPosition.Manual;
            Rectangle wa = Screen.FromRectangle(r).WorkingArea;
            int edge = (int)Math.Round(8 * Ui.MonitorDpi / 96.0);
            int w = Math.Min(wa.Width + 2 * edge, Math.Max(MinimumSize.Width, r.Width));
            int h = Math.Min(wa.Height + edge, Math.Max(MinimumSize.Height, r.Height));
            int x = Math.Max(wa.Left - edge, Math.Min(r.X, wa.Right - w + edge)), y = Math.Max(wa.Top, Math.Min(r.Y, wa.Bottom - h + edge));
            PlaceAt(new Rectangle(x, y, w, h));
        }

        public int BuiltDpi = Ui.MonitorDpi;
        public Action DpiRebuild;
        public double SuggestW = 1.0, SuggestH = 1.0;
        bool placing, dpiPending;

        public void PlaceAt(Rectangle r)
        {
            StartPosition = FormStartPosition.Manual;
            placing = true;
            try { Bounds = r; }
            finally { placing = false; }
        }

        void OnDpiMessage(ref Message m)
        {
            int dpi = (int)((long)m.WParam & 0xFFFF);
            if (!placing && m.LParam != IntPtr.Zero)
            {
                Native.RECT r = (Native.RECT)Marshal.PtrToStructure(m.LParam, typeof(Native.RECT));
                if (WindowState == FormWindowState.Normal && Width > 0 && Height > 0)
                {
                    SuggestW *= (r.Right - r.Left) / (double)Width;
                    SuggestH *= (r.Bottom - r.Top) / (double)Height;
                }
                SetWindowPos(Handle, IntPtr.Zero, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, 0x0004 | 0x0010);
            }
            m.Result = IntPtr.Zero;
            dpiPending = dpi != BuiltDpi;
            if (Log != null) Log("Settings window DPI changed to " + dpi + " (built for " + BuiltDpi + ")" + (placing ? " while placing it" : "") + (dpiPending ? ", rebuilding" : ""));
            if (dpiPending && !sizing) BeginInvoke(new MethodInvoker(RaiseDpiRebuild));
        }

        void RaiseDpiRebuild()
        {
            if (IsDisposed || sizing) return;
            bool dpiOff = dpiPending && Dpi.DpiOf(Handle) != BuiltDpi;
            dpiPending = false;
            if ((dpiOff || ScaleOff()) && DpiRebuild != null) DpiRebuild();
        }

        bool ScaleOff()
        {
            if (WindowState != FormWindowState.Normal) return false;
            double k = Ui.KFor(Ui.DpiK(BuiltDpi), Screen.FromControl(this).WorkingArea.Height);
            return Math.Abs(k - Ui.K) > 0.01;
        }

        public class ViewState
        {
            public string Section, StatsTab, BsType, BsWeapon, BsBond, BsLantern, BsOmnicell;
            public string[] BsParts, BsArmour;
            public Dictionary<string, string[]> BsTypeMemory;
            public Dictionary<string, int> BsReq;
            public List<string> NavBack, NavFwd;
            public HashSet<string> RestartPending;
            public Dictionary<string, string> RestartOrig;
            public bool BsHadResults;
            public int ScrollY;
            public double K;
        }

        public ViewState CaptureView()
        {
            CancelCapture();
            FlushPending();
            ViewState v = new ViewState();
            v.Section = section;
            v.ScrollY = content != null ? -content.AutoScrollPosition.Y : 0;
            v.K = Ui.K;
            v.StatsTab = statsTab;
            v.BsType = bsType;
            v.BsWeapon = bsWeapon;
            v.BsBond = bsBond;
            v.BsLantern = bsLantern;
            v.BsOmnicell = bsOmnicell;
            v.BsParts = (string[])bsParts.Clone();
            v.BsArmour = (string[])bsArmour.Clone();
            v.BsTypeMemory = new Dictionary<string, string[]>(bsTypeMemory);
            v.BsReq = new Dictionary<string, int>(bsReq);
            v.NavBack = new List<string>(navBack);
            v.NavFwd = new List<string>(navFwd);
            v.RestartPending = new HashSet<string>(restartPending);
            v.RestartOrig = new Dictionary<string, string>(restartOrig);
            v.BsHadResults = bsResults != null && !bsResults.IsDisposed;
            return v;
        }

        public void RestoreView(ViewState v)
        {
            statsTab = v.StatsTab;
            bsType = v.BsType;
            bsWeapon = v.BsWeapon;
            bsBond = v.BsBond;
            bsLantern = v.BsLantern;
            bsOmnicell = v.BsOmnicell;
            Array.Copy(v.BsParts, bsParts, bsParts.Length);
            Array.Copy(v.BsArmour, bsArmour, bsArmour.Length);
            bsTypeMemory.Clear();
            foreach (KeyValuePair<string, string[]> kv in v.BsTypeMemory) bsTypeMemory[kv.Key] = kv.Value;
            bsReq.Clear();
            foreach (KeyValuePair<string, int> kv in v.BsReq) bsReq[kv.Key] = kv.Value;
            UpdateAutoPerks();
            navBack.Clear();
            navBack.AddRange(v.NavBack);
            navFwd.Clear();
            navFwd.AddRange(v.NavFwd);
            restartPending.UnionWith(v.RestartPending);
            foreach (KeyValuePair<string, string> kv in v.RestartOrig) restartOrig[kv.Key] = kv.Value;
            bsResume = v.BsHadResults;
            keepScrollY = v.K > 0 ? (int)Math.Round(v.ScrollY * Ui.K / v.K) : v.ScrollY;
            navStepping = true;
            try { ShowSection(v.Section); }
            finally { navStepping = false; }
        }

        void ResetWindowBounds()
        {
            placing = true;
            try
            {
                FitToScreen();
                CenterToScreen();
            }
            finally { placing = false; }
            SizeList();
            LayoutRows();
            content.AutoScrollPosition = new Point(0, -content.AutoScrollPosition.Y);
            content.PerformLayout();
            if (BoundsChanged != null) BoundsChanged(Rectangle.Empty);
            SetStatus("Window position and size reset", false);
        }

        public void BringUp()
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Show();
            IntPtr me = Handle;
            IntPtr fg = GetForegroundWindow();
            if (fg == me) return;
            uint fgThread = fg == IntPtr.Zero ? 0 : GetWindowThreadProcessId(fg, IntPtr.Zero);
            uint myThread = GetCurrentThreadId();
            bool attached = false;
            try
            {
                if (fgThread != 0 && fgThread != myThread) attached = AttachThreadInput(myThread, fgThread, true);
                TopMost = true;
                TopMost = false;
                BringWindowToTop(me);
                SetForegroundWindow(me);
                Activate();
            }
            finally
            {
                if (attached) AttachThreadInput(myThread, fgThread, false);
            }
        }

        Font tipFont { get { return Ui.UiFont(FSmall); } }

        void SetTip(Control c, string text)
        {
            if (!ctlTips.ContainsKey(c))
            {
                c.MouseEnter += delegate
                {
                    string t;
                    if (ctlTips.TryGetValue(c, out t) && !string.IsNullOrEmpty(t)) ShowChipTipSoon(c, t);
                };
                c.MouseLeave += delegate { HideChipTip(); };
                c.MouseDown += delegate { HideChipTip(); };
                c.Disposed += delegate { ctlTips.Remove(c); };
            }
            ctlTips[c] = text;
        }
        void FitToScreen()
        {
            Rectangle wa = Screen.FromPoint(Control.MousePosition).WorkingArea;
            int maxW = (int)(wa.Width * 0.9), maxH = (int)(wa.Height * 0.9);
            MinimumSize = new Size(Math.Min(Px(800), maxW), Math.Min(Px(420), maxH));
            Size = new Size(Math.Min(Px(1156), maxW), Math.Min(Px(877), maxH));
        }

        bool sizing;
        long perfStart, perfLayout, perfLayoutMax, perfPaint, perfPaintMax, perfBuild, perfFirstLayout;
        int perfSteps, perfPaints;
        string perfPage;

        static string Ms(long ticks)
        {
            return (ticks * 1000.0 / Stopwatch.Frequency).ToString("0.0", CultureInfo.InvariantCulture);
        }

        void PerfReset()
        {
            perfStart = Stopwatch.GetTimestamp();
            perfLayout = perfLayoutMax = perfPaint = perfPaintMax = perfBuild = perfFirstLayout = 0;
            perfSteps = perfPaints = 0;
            fitMiss = 0;
            fitMissTicks = 0;
        }

        void PerfPaint(long ticks)
        {
            perfPaints++;
            perfPaint += ticks;
            if (ticks > perfPaintMax) perfPaintMax = ticks;
        }

        string PerfPaints()
        {
            return perfPaints + " card paints " + Ms(perfPaint) + " ms (max " + Ms(perfPaintMax) + "), " + fitMiss + " icon scales " + Ms(fitMissTicks) + " ms";
        }

        void FinishSizing()
        {
            if (!sizing) return;
            sizing = false;
            PerformLayout();
            SizeList();
            if (list.Width != lastListW) LayoutRows();
            Invalidate(true);
            Update();
            if (perfSteps > 0 && Log != null)
                Log("Resize on " + section + ": " + perfSteps + " steps in " + Ms(Stopwatch.GetTimestamp() - perfStart) + " ms, layout " + Ms(perfLayout) + " ms (max " + Ms(perfLayoutMax) + "), " + PerfPaints());
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x02E0) { OnDpiMessage(ref m); return; }
            if (m.Msg == 0x231) { sizing = true; PerfReset(); }
            base.WndProc(ref m);
            if (m.Msg == 0x232)
            {
                FinishSizing();
                if (dpiPending || ScaleOff()) BeginInvoke(new MethodInvoker(RaiseDpiRebuild));
            }
        }

        Rectangle ShownPart(Control c, Rectangle clip)
        {
            if (content != null && content.IsHandleCreated && c.IsHandleCreated && content.Contains(c))
                clip.Intersect(c.RectangleToClient(content.RectangleToScreen(content.ClientRectangle)));
            return clip;
        }

        static void BufferControl(Control c)
        {
            try
            {
                typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(c, true, null);
            }
            catch { }
        }

        static IntPtr darkBrush;

        void SetDarkClassBrush()
        {
            try
            {
                if (darkBrush == IntPtr.Zero) darkBrush = CreateSolidBrush(CBg.R | (CBg.G << 8) | (CBg.B << 16));
                if (IntPtr.Size == 8) SetClassLongPtr64(Handle, -10, darkBrush);
                else SetClassLong32(Handle, -10, darkBrush.ToInt32());
            }
            catch { }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (sizing && IsHandleCreated)
            {
                long t0 = Stopwatch.GetTimestamp();
                SizeList();
                if (list.Width != lastListW) LayoutRows();
                long took = Stopwatch.GetTimestamp() - t0;
                perfSteps++;
                perfLayout += took;
                if (took > perfLayoutMax) perfLayoutMax = took;
                Invalidate(false);
                Update();
                if (rowCanvas != null && !rowCanvas.IsDisposed) rowCanvas.Update();
            }
        }

        void Cloak(bool on)
        {
            if (!IsHandleCreated) return;
            try { int v = on ? 1 : 0; DwmSetWindowAttribute(Handle, 13, ref v, 4); } catch { }
        }

        protected override void SetVisibleCore(bool value)
        {
            if (value && !Visible) Cloak(true);
            base.SetVisibleCore(value);
            if (!value || IsDisposed) return;
            try
            {
                if (content != null && renderHold == 0)
                {
                    LayoutRows();
                    content.PerformLayout();
                }
                Refresh();
            }
            catch (Exception fail) { Diag.Fail("showing the settings window", fail); }
            Cloak(false);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Cloak(true);
            try { int on = 1; if (DwmSetWindowAttribute(Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(Handle, 19, ref on, 4); } catch { }
            try
            {
                int edge = CBorder.R | (CBorder.G << 8) | (CBorder.B << 16);
                DwmSetWindowAttribute(Handle, 34, ref edge, 4);
                int cap = CBg.R | (CBg.G << 8) | (CBg.B << 16);
                DwmSetWindowAttribute(Handle, 35, ref cap, 4);
                int capText = CText.R | (CText.G << 8) | (CText.B << 16);
                DwmSetWindowAttribute(Handle, 36, ref capText, 4);
            }
            catch { }
            SetDarkClassBrush();
        }

        static int NavW { get { return Px(224); } }

        static readonly Dictionary<Button, string> btnGlyph = new Dictionary<Button, string>();
        static readonly HashSet<Button> btnDanger = new HashSet<Button>();
        static readonly HashSet<Button> btnSkip = new HashSet<Button>();

        static int SegPad { get { return Px(4); } }
        static int SegGap { get { return Px(4); } }

        void LoadFile()
        {
            try
            {
                ini.Load();
                fileStamp = File.Exists(ini.Path) ? File.GetLastWriteTimeUtc(ini.Path) : DateTime.MinValue;
            }
            catch (Exception e) { SetStatus("Could not read settings.ini: " + e.Message, false); }
        }

        void ReloadIfChangedOutside()
        {
            try
            {
                if (dirty || Capturing) return;
                DateTime stamp = File.Exists(ini.Path) ? File.GetLastWriteTimeUtc(ini.Path) : DateTime.MinValue;
                if (stamp == fileStamp) return;
                LoadFile();
                ApplyThemeIcon();
                RetintTheme(ini.Get("theme_color"));
                RetintAccents();
                UpdateStatsNav();
                RefreshSection();
                InvalidateNav();
            }
            catch (Exception fail) { Diag.Fail("reloading settings.ini after it changed outside the window", fail); }
        }

        string Value(SettingDef d)
        {
            string v = ini.Get(d.Key);
            return v ?? d.Def;
        }

        void Change(SettingDef d, string value)
        {
            if (loading) return;
            string old = Value(d);
            if (string.Equals(old, value, StringComparison.Ordinal)) return;
            ini.Set(d.Key, d.Section, value);
            unsaved[d.Key] = new KeyValuePair<SettingDef, string>(d, value);
            if (d.Key == "overlay_theme")
            {
                string newTheme = (value ?? "").Trim().ToLowerInvariant(), oldTheme = (old ?? "").Trim().ToLowerInvariant();
                if (ThemePresets.ContainsKey(newTheme)) SetThemeIcon(newTheme);
                else if (ThemePresets.ContainsKey(oldTheme)) SetThemeIcon(oldTheme);
                ApplyThemePreset(value);
                ApplyThemeIcon();
            }
            else if (!applyingPreset && Array.IndexOf(ThemePresetKeys, d.Key) >= 0) SyncOverlayTheme();
            if (d.Key == "theme_color") RetintTheme(value);
            if (d.Key == "pill_color") RetintAccents();
            if (d.Restart)
            {
                string orig;
                if (!restartOrig.TryGetValue(d.Key, out orig)) { orig = old; restartOrig[d.Key] = old; }
                if (string.Equals(SettingSchema.Normalize(d, orig), SettingSchema.Normalize(d, value), StringComparison.OrdinalIgnoreCase)) restartPending.Remove(d.Label);
                else restartPending.Add(d.Label);
            }
            if (d.Key == "health_bars")
            {
                SettingDef pd = FindDef("settings_preview");
                bool barsOn = SettingSchema.Normalize(d, value) == "true";
                if (pd != null)
                {
                    if (!barsOn) previewsBeforeBarsOff = KeyOn("settings_preview");
                    Change(pd, barsOn && previewsBeforeBarsOff ? "true" : "false");
                }
                UpdateFooterToggles();
            }
            if (d.Key == "hunt_stats") UpdateStatsNav();
            if (d.Key == "owned_only") UpdateBuildNav();
            if (d.Section == "Tweaks") InvalidateNav();
            if (d.Kind == "choice" && rowCanvas != null && !rowCanvas.IsDisposed) rowCanvas.Invalidate();
            if (Array.IndexOf(ProfileSections, d.Section) >= 0) UpdateProfileFooter();
            dirty = true;
            saveTimer.Stop();
            saveTimer.Start();
        }

        bool applyingPreset;
        bool previewsBeforeBarsOff = true;

        void FlipSetting(string key, string on, string off)
        {
            SettingDef d = FindDef(key);
            if (d == null) return;
            Change(d, SettingSchema.Normalize(d, Value(d)) == on ? off : on);
            SaveNow();
            UpdateFooterToggles();
        }

        void UpdateFooterToggles()
        {
            if (prevToggle == null) return;
            SetFooterToggle(prevToggle, KeyOn("settings_preview"), "Previews On", "Previews Off");
            SetFooterToggle(statsToggle, KeyOn("hunt_stats"), "Enabled", "Disabled");
            UpdateProfileFooter();
            if (layoutFooter != null) layoutFooter();
        }

        bool KeyOn(string key)
        {
            SettingDef d = FindDef(key);
            return d != null && SettingSchema.Normalize(d, Value(d)) == "true";
        }

        static void SetFooterToggle(Button b, bool on, string onText, string offText)
        {
            string text = on ? onText : offText;
            if (b.Text != text) b.Text = text;
            StyleButton(b, on ? "check" : "x", false);
        }

        SettingDef FindDef(string key)
        {
            foreach (SettingDef x in defs) if (x.Key == key) return x;
            return null;
        }

        void ApplyThemePreset(string preset)
        {
            string[] colors;
            if (!ThemePresets.TryGetValue(preset, out colors)) return;
            applyingPreset = true;
            try
            {
                for (int i = 0; i < ThemePresetKeys.Length; i++)
                {
                    SettingDef cd = FindDef(ThemePresetKeys[i]);
                    if (cd != null) Change(cd, colors[i]);
                }
            }
            finally { applyingPreset = false; }
            BeginInvoke((MethodInvoker)RefreshSection);
        }

        void SetThemeIcon(string preset)
        {
            SettingDef id = FindDef("theme_icon");
            if (id != null) Change(id, preset);
        }

        string SettingText(string key)
        {
            SettingDef d = FindDef(key);
            return (ini.Get(key) ?? (d != null ? d.Def : "")).Trim().ToLowerInvariant();
        }

        void ApplyThemeIcon()
        {
            string t = SettingText("overlay_theme");
            if (!ThemePresets.ContainsKey(t)) t = SettingText("theme_icon");
            if (!ThemePresets.ContainsKey(t)) t = AppIcon.DefaultTheme;
            Icon ic = AppIcon.ForTheme(t);
            if (!object.ReferenceEquals(Icon, ic)) Icon = ic;
        }

        void SyncOverlayTheme()
        {
            SettingDef td = FindDef("overlay_theme");
            if (td == null) return;
            string t = "custom", icon = SettingText("theme_icon");
            string[] colors;
            if (ThemePresets.TryGetValue(icon, out colors))
            {
                t = icon;
                for (int i = 0; i < ThemePresetKeys.Length; i++)
                    if (!string.Equals(SettingText(ThemePresetKeys[i]), colors[i], StringComparison.OrdinalIgnoreCase)) t = "custom";
            }
            if (Value(td) == t) return;
            Change(td, t);
            BeginInvoke((MethodInvoker)RefreshSection);
        }

        string DefaultOf(SettingDef d)
        {
            int i = Array.IndexOf(ThemePresetKeys, d.Key);
            string[] colors;
            if (i >= 0 && (ThemePresets.TryGetValue(SettingText("overlay_theme"), out colors) || ThemePresets.TryGetValue(SettingText("theme_icon"), out colors))) return colors[i];
            return d.Def;
        }

        public void FlushPending()
        {
            if (rowCanvas != null && !rowCanvas.IsDisposed) rowCanvas.CommitEdit();
            saveTimer.Stop();
            SaveNow();
            if (savedSaveTimer != null && savedSaveTimer.Enabled)
            {
                savedSaveTimer.Stop();
                SaveSavedBuilds();
            }
        }

        void SaveNow()
        {
            if (!dirty) return;
            try
            {
                if (!File.Exists(ini.Path)) WriteDefaultIni();
                DateTime onDisk = File.Exists(ini.Path) ? File.GetLastWriteTimeUtc(ini.Path) : DateTime.MinValue;
                if (!ini.Loaded || onDisk != fileStamp)
                {
                    ini.Load();
                    foreach (KeyValuePair<SettingDef, string> u in unsaved.Values) ini.Set(u.Key.Key, u.Key.Section, u.Value);
                }
                ini.Save();
                unsaved.Clear();
                dirty = false;
                fileStamp = File.GetLastWriteTimeUtc(ini.Path);
                if (restartPending.Count > 0)
                {
                    List<string> names = new List<string>(restartPending);
                    SetStatus("Saved. Restart the game for: " + string.Join(", ", names.ToArray()), true, true, true);
                }
                if (onSaved != null) onSaved();
            }
            catch (Exception e)
            {
                SetStatus("Could not save settings.ini: " + e.Message, false);
                if (Log != null) Log("Couldn't save settings.ini: " + e.Message);
            }
        }

        void WriteDefaultIni()
        {
            try
            {
                string text = SettingSchema.DefaultIniText();
                if (text == null) return;
                SafeFile.Write(ini.Path, text);
                if (Log != null) Log("settings.ini was missing, wrote the defaults before saving");
            }
            catch (Exception e) { if (Log != null) Log("Couldn't recreate settings.ini: " + e.Message); }
        }

        void OpenGitHub()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("explorer.exe", "\"https://github.com/Just-Naeblis/Dauntless-Companion\"");
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception e)
            {
                SetStatus("Could not open GitHub page: " + e.Message, false);
                if (Log != null) Log("Couldn't open GitHub page in browser: " + e.Message);
            }
        }

        void OpenReadme()
        {
            string path = System.IO.Path.Combine(ModPaths.Root(), "README.md");
            if (!File.Exists(path)) { SetStatus("README.md isn't in the mod folder", false); return; }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(path);
                psi.UseShellExecute = true;
                Process.Start(psi);
                return;
            }
            catch (Exception e)
            {
                if (Log != null) Log("Couldn't open README.md with default app (" + e.Message + "), trying Notepad instead");
            }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("notepad.exe", "\"" + path + "\"");
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception e)
            {
                SetStatus("Could not open README.md: " + e.Message, false);
                if (Log != null) Log("Couldn't open README.md in Notepad either: " + e.Message);
            }
        }

        Timer statusTimer;

        void SetStatus(string text, bool gold, bool restart = false, bool check = false)
        {
            status.Text = text;
            SetTip(status, text);
            status.Check = check;
            status.ForeColor = restart ? CRestart : gold ? CText : CSub;
            status.Invalidate();
            if (statusTimer == null)
            {
                statusTimer = new Timer();
                statusTimer.Tick += delegate
                {
                    statusTimer.Stop();
                    if (chipTipFor == status) HideChipTip();
                    status.Text = "";
                    SetTip(status, "");
                    status.Check = false;
                    status.Invalidate();
                    UpdateFooter();
                };
            }
            statusTimer.Stop();
            UpdateFooter();
            if (text != "")
            {
                statusTimer.Interval = restart ? 10000 : check ? 4000 : 6000;
                statusTimer.Start();
            }
        }

        class StatusLabel : Label
        {
            public bool Check;
            static readonly Color CheckColor = CTweakOn;

            protected override void OnPaint(PaintEventArgs e)
            {
                TextFormatFlags tf = TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
                bool mark = Check && Text != "";
                int cw = mark ? Ui.Px(20) : 0;
                Rectangle tr = new Rectangle(cw, 0, Math.Max(0, Width - cw), Height);
                TextRenderer.DrawText(e.Graphics, Text, Font, tr, ForeColor, tf);
                if (!mark) return;
                int tw = Math.Min(tr.Width, TextRenderer.MeasureText(e.Graphics, Text, Font, new Size(int.MaxValue, Height), tf).Width);
                float sz = Ui.PxF(16f);
                float x = Width - tw - Ui.PxF(20f), y = (Height - sz) / 2f;
                DrawGlyph(e.Graphics, "check", new RectangleF(x, y, sz, sz), CheckColor);
            }
        }

        void ResetPage(string page)
        {
            string tab = SettingsTabNames[Math.Max(0, Array.IndexOf(SettingsTabs, page))];
            DialogResult r = Ask("Reset " + tab + " to defaults?\n\nOther tabs, bar position and size, Hunt Stats and saved builds are kept.",
                "Reset " + tab + " Settings", MessageBoxIcon.Question, MessageBoxDefaultButton.Button1);
            if (r != DialogResult.Yes) return;
            foreach (SettingDef d in defs) if (d.Section == page) Change(d, d.Def);
            SaveNow();
            UpdateStatsNav();
            ShowSection(section);
        }

        int keepScrollY = -1;
        int renderHold;

        Panel footerBar;
        bool footerOn = true;

        bool FooterHasButtons(string sec)
        {
            return sec == StatsPage || sec == TweaksPage || Array.IndexOf(navGroups[0], sec) > 0 || IsSettingsTab(sec) || sec == BuildPage || sec == SavedPage;
        }

        void ShowFooter(bool on)
        {
            if (footerBar == null || footerOn == on) return;
            footerOn = on;
            footerBar.Visible = on;
            if (on && layoutFooter != null) layoutFooter();
        }

        void UpdateFooter()
        {
            ShowFooter(FooterHasButtons(section) || (status != null && status.Text != ""));
        }

        void HoldRender()
        {
            if (content == null || !content.IsHandleCreated) return;
            if (renderHold++ != 0) return;
            SendMessage(content.Handle, 0x000B, IntPtr.Zero, IntPtr.Zero);
            if (footerBar != null && footerBar.IsHandleCreated) SendMessage(footerBar.Handle, 0x000B, IntPtr.Zero, IntPtr.Zero);
        }

        void ReleaseRender()
        {
            if (renderHold <= 0) return;
            if (--renderHold > 0) return;
            if (content == null || content.IsDisposed || !content.IsHandleCreated) return;
            SendMessage(content.Handle, 0x000B, new IntPtr(1), IntPtr.Zero);
            int exStyle = GetWindowLong(content.Handle, -20);
            SetWindowLong(content.Handle, -20, exStyle | 0x02000000);
            long tPaint = Stopwatch.GetTimestamp();
            RedrawWindow(content.Handle, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0080 | 0x0100 | 0x0400);
            SetWindowLong(content.Handle, -20, exStyle);
            if (perfPage != null && Log != null)
            {
                long now = Stopwatch.GetTimestamp();
                Log("Opened " + perfPage + ": build " + Ms(perfBuild) + " ms, layout " + Ms(perfFirstLayout) + " ms, paint " + Ms(now - tPaint) + " ms, total " + Ms(now - perfStart) + " ms, " + PerfPaints());
            }
            perfPage = null;
            if (footerBar != null && !footerBar.IsDisposed && footerBar.IsHandleCreated)
            {
                SendMessage(footerBar.Handle, 0x000B, new IntPtr(1), IntPtr.Zero);
                RedrawWindow(footerBar.Handle, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0080 | 0x0100 | 0x0400);
            }
        }

        void RefreshSection()
        {
            keepScrollY = content != null ? -content.AutoScrollPosition.Y : -1;
            ShowSection(section);
        }

        static string VersionSuffix()
        {
            try
            {
                string path = Path.Combine(ModPaths.Root(), "README.md");
                if (!File.Exists(path)) return "";
                foreach (string line in File.ReadAllLines(path))
                {
                    string t = line.Trim();
                    if (t.StartsWith("Version ", StringComparison.OrdinalIgnoreCase)) return " v" + t.Substring(8).Trim();
                }
            }
            catch { }
            return "";
        }

        const int NavHistoryMax = 50;
        readonly List<string> navBack = new List<string>();
        readonly List<string> navFwd = new List<string>();
        bool navStepping;

        class NavButtonFilter : IMessageFilter
        {
            readonly SettingsWindow w;
            public NavButtonFilter(SettingsWindow w) { this.w = w; }
            public bool PreFilterMessage(ref Message m)
            {
                if (m.Msg != 0x020B && m.Msg != 0x020C && m.Msg != 0x00AB && m.Msg != 0x00AC) return false;
                if (w.IsDisposed || !w.IsHandleCreated || !w.Visible) return false;
                IntPtr root = GetAncestor(m.HWnd, 2);
                bool mine = root == w.Handle || (w.openDrop != null && !w.openDrop.IsDisposed && w.openDrop.IsHandleCreated && root == w.openDrop.Handle);
                if (!mine) return false;
                if (m.Msg == 0x020C || m.Msg == 0x00AC)
                {
                    int xb = (int)(((long)m.WParam >> 16) & 0xFFFF);
                    if (xb == 1 || xb == 2) w.BeginInvoke((MethodInvoker)delegate { w.NavStep(xb == 1); });
                }
                return true;
            }
        }

        void NavStep(bool back)
        {
            if (IsDisposed) return;
            if (openDrop != null && !openDrop.IsDisposed) openDrop.Close();
            List<string> from = back ? navBack : navFwd;
            List<string> to = back ? navFwd : navBack;
            while (from.Count > 0)
            {
                string s = from[from.Count - 1];
                from.RemoveAt(from.Count - 1);
                string open = OpenSection(s);
                if (open == section) continue;
                to.Add(section);
                if (to.Count > NavHistoryMax) to.RemoveAt(0);
                navStepping = true;
                try { ShowSection(open); }
                finally { navStepping = false; }
                return;
            }
        }

        internal void ShowPage(string name)
        {
            if (section != name) ShowSection(name);
        }

        void ShowSection(string name)
        {
            string target = name == SettingsPage ? SettingsTabs[0] : name;
            if (!navStepping && !string.IsNullOrEmpty(section) && target != section && navButtons.Count > 0)
            {
                navBack.Add(section);
                if (navBack.Count > NavHistoryMax) navBack.RemoveAt(0);
                navFwd.Clear();
            }
            int restoreY = keepScrollY;
            keepScrollY = -1;
            PerfReset();
            perfPage = target == SavedPage || target == BuildPage ? target : null;
            HoldRender();
            bool queued = false;
            try
            {
                queued = ShowSectionCore(name, restoreY);
            }
            finally
            {
                if (!queued) ReleaseRender();
            }
        }

        bool ShowSectionCore(string name, int restoreY)
        {
            CancelCapture();
            HideChipTip();
            if (name == SettingsPage) name = SettingsTabs[0];
            section = name;
            InvalidateNav();
            bool onStatsPage = name == StatsPage;
            bool onStats = onStatsPage && KeyOn("hunt_stats");
            bool onHealth = Array.IndexOf(navGroups[0], name) > 0;
            bool wantFooter = FooterHasButtons(name) || status.Text != "";
            if (wantFooter) ShowFooter(true);
            UpdateFooterToggles();
            if (statsReset.Visible != onStats || statsToggle.Visible != onStatsPage || prevToggle.Visible != onHealth)
            {
                statsToggle.Visible = onStatsPage;
                statsHelp.Visible = onStatsPage;
                statsReset.Visible = onStats;
                prevToggle.Visible = onHealth;
                profBtn.Visible = onHealth;
                profUpdate.Visible = onHealth;
                if (layoutFooter != null) layoutFooter();
            }
            if (tweaksHelp.Visible != (name == TweaksPage))
            {
                tweaksHelp.Visible = name == TweaksPage;
                if (layoutFooter != null) layoutFooter();
            }
            bool onTab = IsSettingsTab(name);
            if (tabReset.Visible != onTab)
            {
                tabReset.Visible = onTab;
                if (layoutFooter != null) layoutFooter();
            }
            bool onBuild = name == BuildPage;
            if (bsClearAll.Visible != onBuild)
            {
                bsClearAll.Visible = onBuild;
                bsRefresh.Visible = onBuild;
                bsImport.Visible = onBuild;
                bsEquipped.Visible = onBuild;
                bsHelp.Visible = onBuild;
                if (layoutFooter != null) layoutFooter();
            }
            bool onSaved = name == SavedPage;
            if (savedImport.Visible != onSaved)
            {
                savedImport.Visible = onSaved;
                savedEquipped.Visible = onSaved;
                savedHelp.Visible = onSaved;
                if (layoutFooter != null) layoutFooter();
            }
            if (!wantFooter) ShowFooter(false);
            if (rowCanvas != null && !rowCanvas.IsDisposed) rowCanvas.CommitEdit();
            bsGen++;
            loading = true;
            long tBuild = Stopwatch.GetTimestamp();
            list.SuspendLayout();
            try
            {
                Control[] old = new Control[list.Controls.Count];
                list.Controls.CopyTo(old, 0);
                list.Controls.Clear();
                foreach (Control c in old) c.Dispose();
                statsCanvas = null;
                bsResults = null;
                findCanvas = null;
                rowCanvas = null;
                if (name == StatsPage) { if (KeyOn("hunt_stats")) AddStatsPage(); else AddStatsIntro(); }
                if (name == BuildPage) AddBuildPage();
                if (name == SavedPage) AddSavedPage();
                if (name != StatsPage && name != BuildPage && name != SavedPage)
                {
                    rowCanvas = BuildRowCanvas(name);
                    list.Controls.Add(rowCanvas);
                }
            }
            finally
            {
                list.ResumeLayout();
                loading = false;
            }
            long tLayout = Stopwatch.GetTimestamp();
            perfBuild = tLayout - tBuild;
            content.AutoScrollPosition = new Point(0, Math.Max(0, restoreY));
            LayoutRows();
            content.PerformLayout();
            perfFirstLayout = Stopwatch.GetTimestamp() - tLayout;
            string shown = name;
            if (IsHandleCreated)
                BeginInvoke((MethodInvoker)delegate
                {
                    try
                    {
                        if (section != shown || IsDisposed) return;
                        LayoutRows();
                        content.PerformLayout();
                        if (restoreY > 0) content.AutoScrollPosition = new Point(0, restoreY);
                    }
                    finally
                    {
                        ReleaseRender();
                    }
                });
            return IsHandleCreated;
        }

        static string[] PreviewButtons(string page, string group)
        {
            if (page == MotionPage && group == "Damage Trail") return new string[] { "Play", "hit" };
            if (page == MotionPage && group == "Death") return new string[] { "Play", "death" };
            if (page == MotionPage && group == "Indicator Animation") return new string[] { "Enrage", "rage", "Aethercharge", "aether" };
            if (page == "Enrage & Aethercharge" && group == "Enrage Indicator") return new string[] { "Preview", "rage" };
            if (page == "Enrage & Aethercharge" && group == "Aethercharge Indicator") return new string[] { "Preview", "aether" };
            if (page == "Part Health Bars" && group == "Effects") return new string[] { "Play", "partbreak" };
            return null;
        }

        bool PreviewOn(string v)
        {
            if (!KeyOn("settings_preview") || !KeyOn("health_bars")) return false;
            if (v == "hit") return KeyOn("damage_trail");
            if (v == "death") return KeyOn("death_shrink");
            if (v == "rage") return KeyOn("enrage_glow");
            if (v == "aether") return KeyOn("aether_glow");
            if (v == "partbreak") return KeyOn("part_bars") && KeyOn("part_flash");
            return true;
        }

        int lastListW = -1;

        void SizeList()
        {
            int w = Math.Max(Px(300), content.Width - content.Padding.Horizontal - Dpi.ScrollBarW(Ui.MonitorDpi));
            list.MinimumSize = new Size(w, 0);
            list.MaximumSize = new Size(w, 0);
        }

        void LayoutRows()
        {
            lastListW = list.Width;
            LayoutRowsAt(Math.Max(Px(300), list.ClientSize.Width));
            list.PerformLayout();
            int needH = list.GetPreferredSize(new Size(list.Width, 0)).Height;
            int bottom = 0;
            foreach (Control c in list.Controls) bottom = Math.Max(bottom, c.Bottom + c.Margin.Bottom);
            needH = Math.Max(needH, bottom);
            if (list.Height < needH) list.Height = needH;
            content.AutoScrollMinSize = new Size(0, needH + content.Padding.Vertical);
        }

        void LayoutRowsAt(int w)
        {
            list.SuspendLayout();
            foreach (Control c in list.Controls)
            {
                RowCanvas rc = c as RowCanvas;
                if (rc != null) { rc.LayoutAt(w); continue; }
                StatsCanvas sc = c as StatsCanvas;
                if (sc != null) { sc.LayoutAt(w); continue; }
                FindCanvas fdc = c as FindCanvas;
                if (fdc != null) { fdc.LayoutAt(w); continue; }
                if ("wrap".Equals(c.Tag)) { c.MaximumSize = new Size(Math.Max(Px(100), w - Px(4) - c.Margin.Left), 0); continue; }
                Panel row = c as Panel;
                if (row == null) continue;
                if ("flow".Equals(row.Tag))
                {
                    row.MinimumSize = new Size(w, 0);
                    row.MaximumSize = new Size(w, 0);
                    foreach (Control fc in row.Controls) if (fc is Label) fc.MaximumSize = new Size(Math.Max(Px(100), w - Px(150)), 0);
                    continue;
                }
                if ("buildresults".Equals(row.Tag))
                {
                    row.SuspendLayout();
                    row.MinimumSize = new Size(w, 0);
                    row.MaximumSize = new Size(w, 0);
                    int cardW = w;
                    foreach (Control card in row.Controls)
                    {
                        if (card is Label) { card.MaximumSize = new Size(Math.Max(Px(100), w - Px(4)), 0); continue; }
                        CardCanvas cc = card as CardCanvas;
                        if (cc != null) { cc.LayoutAt(cardW); continue; }
                        card.MinimumSize = new Size(w, 0);
                        card.MaximumSize = new Size(w, 0);
                    }
                    row.ResumeLayout(false);
                    row.PerformLayout();
                    continue;
                }
            }
            list.ResumeLayout();
        }

        static string Hex(Color c) { return string.Format("#{0:x2}{1:x2}{2:x2}", c.R, c.G, c.B); }

        static readonly Dictionary<string, string[]> ThemePresets = new Dictionary<string, string[]>
        {
            { "torgadoro", new[] { "#fd7a44", "#6c1025" } },
            { "malkarion", new[] { "#468ebe", "#242976" } },
            { "urska", new[] { "#0c4db8", "#15287d" } },
            { "thrax", new[] { "#6b48bd", "#96257c" } },
            { "agarus", new[] { "#008040", "#d6da1f" } },
            { "chronovore", new[] { "#d583a3", "#8c76ab" } },
        };
        static readonly string[] ThemePresetKeys = { "theme_color", "pill_color" };

        static Color StatColor(string key)
        {
            switch (key)
            {
                case "part_damage": return Color.FromArgb(0xFF, 0xDF, 0x66);
                case "stagger_damage": return Color.FromArgb(0x73, 0xA2, 0xFF);
                case "wound_damage": return Color.FromArgb(0xE0, 0x4F, 0x56);
                case "core_damage": return Color.FromArgb(0xD6, 0xD7, 0xD6);
                default: return CText;
            }
        }

        static Color AffinityColor(string e)
        {
            switch (e)
            {
                case "Umbral": return Color.FromArgb(0x75, 0x56, 0xFB);
                case "Terra": return Color.FromArgb(0x66, 0xCC, 0x66);
                case "Blaze": return Color.FromArgb(0xFF, 0x77, 0x45);
                case "Frost": return Color.FromArgb(0x17, 0xA5, 0xF4);
                case "Shock": return Color.FromArgb(0xFF, 0xFF, 0x66);
                case "Radiant": return Color.FromArgb(0xE1, 0x7E, 0x9F);
                default: return CText;
            }
        }

        static Color AccentOr(string hex, Color def)
        {
            Color? p = string.IsNullOrEmpty(hex) ? (Color?)null : App.ParseColor(hex);
            return p.HasValue ? Color.FromArgb(255, p.Value) : def;
        }

        static bool ApplyAccents(string pill)
        {
            Color np = AccentOr(pill, DefPill);
            bool changed = np.ToArgb() != CPill.ToArgb();
            CPill = np;
            return changed;
        }

        void RetintAccents()
        {
            if (!ApplyAccents(ini.Get("pill_color"))) return;
            if (IsHandleCreated) BeginInvoke(new MethodInvoker(delegate { RefreshSection(); Invalidate(true); }));
        }

        static Color Mix(Color a, Color b, double t)
        {
            return Color.FromArgb(255, (int)Math.Round(a.R + (b.R - a.R) * t), (int)Math.Round(a.G + (b.G - a.G) * t), (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        public static bool ApplyTheme(string hex)
        {
            Color? p = string.IsNullOrEmpty(hex) ? (Color?)null : App.ParseColor(hex);
            Color g = p.HasValue ? Color.FromArgb(255, p.Value) : DefGold;
            if (g.ToArgb() == CGold.ToArgb()) return false;
            if (g.ToArgb() == DefGold.ToArgb())
            {
                CGold = DefGold; CGoldBg = DefGoldBg;
            }
            else
            {
                CGold = g;
                CGoldBg = Mix(CBg, g, 0.18);
            }
            return true;
        }

        void RetintTheme(string hex)
        {
            ApplyTheme(hex);
            if (CGold.ToArgb() == shownGold.ToArgb()) return;
            shownGold = CGold;
            if (IsHandleCreated) BeginInvoke(new MethodInvoker(delegate { RefreshSection(); Invalidate(true); }));
        }

        static bool IsHot(Control c)
        {
            return c.Enabled && c.ClientRectangle.Contains(c.PointToClient(Control.MousePosition));
        }

        void StyleNavButton(Button b, string sec)
        {
            btnSkip.Add(b);
            b.MouseEnter += delegate { b.Invalidate(); };
            b.MouseLeave += delegate { b.Invalidate(); };
            b.Paint += delegate(object o, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(b.Parent != null ? b.Parent.BackColor : CBg);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                bool on = sec == NavOf(section);
                bool hot = IsHot(b);
                Rectangle r = new Rectangle(0, 0, b.Width - 1, b.Height - 1);
                if (on || hot)
                {
                    using (GraphicsPath path = RoundedRect(r, RMd))
                    {
                        using (SolidBrush f = new SolidBrush(on ? (hot ? Mix(CGoldBg, Color.White, 0.06) : CGoldBg) : CBtnHover)) g.FillPath(f, path);
                        if (on) using (Pen p = new Pen(CGold)) g.DrawPath(p, path);
                    }
                }
                Color tc = on || hot ? CText : Mix(CSub, CText, 0.55);
                int room = Math.Max(1, b.Width - Px(16) - Px(12));
                TextFormatFlags tf = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
                TextRenderer.DrawText(g, NavLabel(sec), b.Font, new Rectangle(Px(16), 0, room, b.Height), tc, tf);
            };
        }

        static void StyleButton(Button b, string glyph, bool danger)
        {
            bool first = !btnGlyph.ContainsKey(b);
            btnGlyph[b] = glyph ?? "";
            if (danger) btnDanger.Add(b); else btnDanger.Remove(b);
            if (!first) { b.Invalidate(); return; }
            b.Disposed += delegate { btnGlyph.Remove(b); btnDanger.Remove(b); btnSkip.Remove(b); };
            b.MouseEnter += delegate { b.Invalidate(); };
            b.MouseLeave += delegate { b.Invalidate(); };
            b.MouseDown += delegate { b.Invalidate(); };
            b.MouseUp += delegate { b.Invalidate(); };
            b.EnabledChanged += delegate { b.Invalidate(); };
            b.Paint += delegate(object o, PaintEventArgs e)
            {
                if (btnSkip.Contains(b) || b.Image != null) return;
                string gl;
                if (!btnGlyph.TryGetValue(b, out gl)) gl = "";
                bool dg = btnDanger.Contains(b);
                Graphics g = e.Graphics;
                g.Clear(b.Parent != null ? b.Parent.BackColor : CBg);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                bool hot = IsHot(b);
                Color baseFill = b.BackColor;
                Color fill, edge, tc;
                if (dg)
                {
                    fill = hot ? CDangerHover : CDangerBg;
                    edge = CDangerEdge;
                    tc = CDanger;
                }
                else
                {
                    fill = !hot ? baseFill : baseFill.ToArgb() == CBtn.ToArgb() ? CBtnHover : Mix(baseFill, Color.White, 0.08);
                    Color bc = b.FlatAppearance.BorderSize == 0 ? fill : b.FlatAppearance.BorderColor;
                    edge = bc;
                    tc = b.Enabled ? b.ForeColor : CSub;
                }
                if (hot && (Control.MouseButtons & MouseButtons.Left) != 0 && b.Capture)
                {
                    fill = Mix(fill, Color.White, 0.12);
                    if (dg) edge = Mix(edge, Color.White, 0.25);
                }
                using (GraphicsPath path = RoundedRect(new Rectangle(0, 0, b.Width - 1, b.Height - 1), RMd))
                {
                    using (SolidBrush f = new SolidBrush(fill)) g.FillPath(f, path);
                    using (Pen p = new Pen(edge)) g.DrawPath(p, path);
                }
                bool leftAlign = b.TextAlign == ContentAlignment.MiddleLeft || b.TextAlign == ContentAlignment.TopLeft || b.TextAlign == ContentAlignment.BottomLeft;
                int iw = string.IsNullOrEmpty(gl) ? 0 : Px(24);
                if (iw > 0 && string.IsNullOrEmpty(b.Text))
                {
                    DrawGlyph(g, gl, new RectangleF((b.Width - Px(20)) / 2f, (b.Height - Px(20)) / 2f, Px(20), Px(20)), tc);
                    return;
                }
                if (leftAlign)
                {
                    int lx = b.Padding.Left + Px(8);
                    if (iw > 0) DrawGlyph(g, gl, new RectangleF(lx, (b.Height - Px(16)) / 2f, Px(16), Px(16)), tc);
                    TextRenderer.DrawText(g, b.Text, b.Font, new Rectangle(lx + iw, 0, Math.Max(1, b.Width - lx - iw - b.Padding.Right - Px(4)), b.Height), tc,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                    return;
                }
                Size ts = TextRenderer.MeasureText(g, b.Text, b.Font, new Size(Px(1000), b.Height), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                int x = Math.Max(Px(8), (b.Width - (iw + ts.Width)) / 2);
                if (iw > 0) DrawGlyph(g, gl, new RectangleF(x, (b.Height - Px(16)) / 2f, Px(16), Px(16)), tc);
                TextRenderer.DrawText(g, b.Text, b.Font, new Rectangle(x + iw, 0, Math.Max(1, b.Width - x - iw), b.Height), tc,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            };
        }

        internal static void DrawGlyph(Graphics g, string kind, RectangleF box, Color c)
        {
            Image img = BsImageAt(ModPaths.Root(), "ui/" + kind + ".png");
            if (img == null) return;
            ColorMatrix cm = new ColorMatrix(new float[][] {
                new float[] { 0, 0, 0, 0, 0 },
                new float[] { 0, 0, 0, 0, 0 },
                new float[] { 0, 0, 0, 0, 0 },
                new float[] { 0, 0, 0, c.A / 255f, 0 },
                new float[] { c.R / 255f, c.G / 255f, c.B / 255f, 0, 1 } });
            using (ImageAttributes ia = new ImageAttributes())
            {
                ia.SetColorMatrix(cm);
                DrawFit(g, img, Rectangle.Round(box), ia);
            }
        }

        static Color OnAccentText(Color c)
        {
            return c.R * 0.299 + c.G * 0.587 + c.B * 0.114 > 175 ? CPanel : CText;
        }

        static void FitButton(Button b)
        {
            string gl;
            if (!btnGlyph.TryGetValue(b, out gl)) gl = "";
            int iw = string.IsNullOrEmpty(gl) ? 0 : Px(24);
            int w = b.Text == "" ? Px(32) : TextRenderer.MeasureText(b.Text, b.Font, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width + iw + Px(32);
            if (b.Width != w) b.Width = w;
        }

        static GraphicsPath RoundedRect(Rectangle r, int radius)
        {
            return RoundedRectF(new RectangleF(r.X, r.Y, r.Width, r.Height), radius);
        }

        static GraphicsPath RoundedRectF(RectangleF r, float radius)
        {
            float d = radius * 2;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        static Label MakeLabel(string text, float size, FontStyle style, Color color)
        {
            Label l = new Label();
            l.UseMnemonic = false;
            l.Text = text;
            l.AutoSize = true;
            l.Font = Ui.UiFont(size, style);
            l.ForeColor = color;
            l.BackColor = Color.Transparent;
            return l;
        }

        static Button MakeButton(string text, int width)
        {
            Button b = new Button();
            b.UseMnemonic = false;
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = CBorder;
            b.FlatAppearance.MouseOverBackColor = CBtnHover;
            b.BackColor = CBtn;
            b.ForeColor = CText;
            b.Font = Ui.UiFont(FBody);
            b.Size = new Size(width, Px(32));
            b.Cursor = Cursors.Hand;
            b.UseVisualStyleBackColor = false;
            StyleButton(b, null, false);
            return b;
        }

        static string KeyText(string v)
        {
            KeySpec k = App.ParseKey(v ?? "");
            return k == null ? (v ?? "") : v.Trim();
        }

        void CancelCapture()
        {
            if (captureDef == null) return;
            RowCanvas rc = captureCanvas;
            captureCanvas = null;
            captureDef = null;
            if (rc != null && !rc.IsDisposed) rc.Invalidate();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (captureDef == null) return base.ProcessCmdKey(ref msg, keyData);
            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.Escape && (keyData & Keys.Modifiers) == Keys.None) { CancelCapture(); return true; }
            if (key == Keys.ControlKey || key == Keys.ShiftKey || key == Keys.Menu || key == Keys.LWin || key == Keys.RWin ||
                key == Keys.None) return true;
            string name = key.ToString();
            if (key >= Keys.D0 && key <= Keys.D9) name = ((int)(key - Keys.D0)).ToString(Inv);
            string text = "";
            if ((keyData & Keys.Control) != 0) text += "Ctrl+";
            if ((keyData & Keys.Alt) != 0) text += "Alt+";
            if ((keyData & Keys.Shift) != 0) text += "Shift+";
            text += name;
            if (App.ParseKey(text) == null) { SetStatus("That key can't be used", false); return true; }
            SettingDef d = captureDef;
            Change(d, text);
            CancelCapture();
            return true;
        }

        RowCanvas BuildRowCanvas(string name)
        {
            RowCanvas rc = new RowCanvas(this);
            if (IsSettingsTab(name)) rc.AddTabs(name);
            string group = null;
            bool first = true;
            foreach (SettingDef d in defs)
            {
                if (d.Page != name || d.Hidden) continue;
                if (d.Group != null && d.Group != group) rc.AddHeading(name, d.Group, first);
                first = false;
                group = d.Group;
                rc.AddSetting(d, d.Desc);
                if (name == OverlaySettings && d.Key == "close_on_click_outside")
                    rc.AddButtonRow("Window Position",
                        "Centers this window at normal size.", "Reset",
                        delegate { ResetWindowBounds(); });
                if (d.Key == "slant")
                    rc.AddButtonRow("Position and Size",
                        "Move Mode shows test bars. Move and resize keys are on Keybinds.",
                        "Reset",
                        delegate
                        {
                            if (onResetPosition != null) onResetPosition();
                            SetStatus("Position and size reset", false);
                        });
            }
            return rc;
        }

        void StartCanvasCapture(RowCanvas rc, SettingDef d)
        {
            CancelCapture();
            captureCanvas = rc;
            captureDef = d;
            rc.Invalidate();
        }
    }
}
