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
    class App
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static int I(double v)
        {
            if (double.IsNaN(v)) return 0;
            if (v >= int.MaxValue) return int.MaxValue;
            if (v <= int.MinValue) return int.MinValue;
            return (int)Math.Round(v, MidpointRounding.ToEven);
        }

        static PointF P(double x, double y) { return new PointF((float)x, (float)y); }

        readonly Options opt;
        readonly string root;
        readonly string file, settingsFile, logFile;

        int logCount;
        readonly HashSet<string> logSeen = new HashSet<string>();
        int logOn = -1;
        readonly List<string> logHeld = new List<string>();

        readonly IniDoc settings;
        string settingsStamp;
        Regex[] gameRegex = new Regex[0];
        static readonly Regex[] ExcludeRegex = new Regex[] { Wild("*Forever*"), Wild("*Launcher*"), Wild("*Setup*"), Wild("*Updater*"), Wild("DauntlessCompanion*") };

        int gap;
        int barH, labelH, capH = 3, nameDrop, nameY, padTop, padBot;
        bool sgOn = true, divOn = true;
        bool barsOn = true, settingsPreviewOn = true;
        Color divColor = Color.FromArgb(255, 6, 8, 12);
        double divThick = 1;
        int sgH = 5, barW = 600, totalW = 600, totalH, blockH;
        bool partBarsOn, partFlashOn = true, partNumsOn, partPctOn = true, partGridOn = true, partShortOn;
        DateTime pmPartBreakAt = DateTime.MinValue;
        int partRowsNow, partH = 10, partGap = 2, partColGap = 6, cfgPartH = -1;
        Font fontPart;
        float fontPartSize;
        readonly Dictionary<string, DateTime> partBrokeAt = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> partSeenWhole = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly SolidBrush partBrokenBrush = new SolidBrush(Color.FromArgb(210, 72, 74, 78));
        readonly SolidBrush partFlashBrush = new SolidBrush(Color.FromArgb(245, 255, 255, 255));
        const double PartFlashSec = 0.9;
        SolidBrush armourBrush, armourEdgeBrush;
        Pen armourEdgePen;
        int cfgBarH;
        public const int BaseBarH = 34;
        public static int LiveBarH;
        public static double LiveK = 1.0;
        const double BaseName = 15, BaseNum = 12.5;
        double curName, curNum, slant;
        double offX, offY, mulW = 1.0, mulH = 1.0, hudK = 1.0;
        int lastBaseW = 900, sizeTicks, moveTicks;
        int scrW = 1920, scrH = 1080;
        bool posDirty;
        int padX = 3, vgap = 6, hgap;
        bool sideBySide, rowMode;
        bool trailOn = true;
        SolidBrush trailBrush;
        double trailMin = 7.5;
        SolidBrush nameBrush = new SolidBrush(Color.White);
        SolidBrush numBrush = new SolidBrush(Color.White);
        bool showNums = true, showPct = true;
        bool deathOn = true;
        double deathSec = 0.7;
        bool quarterOn;
        int glowSize = -1;
        double glowStrength = 0.9;
        bool glowAnimOn = true, glowAnimOut = true;
        double glowAnimSec = 0.6;
        string glowStyle = "line";
        bool pmOn, pmRage, pmAether, pmDead;
        double[] pmHp = new double[] { 1.0, 1.0, 1.0, 1.0 };
        DateTime pmDeadAt;
        DateTime pmReviveAt = DateTime.MaxValue;
        KeySpec pmKey;
        double lingerSec = 1.5;
        int maxBars = 2;
        readonly Dictionary<string, GlowState> glowStarts = new Dictionary<string, GlowState>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> glowUsed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool endWasDown;
        bool rageOn = true, aetherOn = true;
        Color rageColor = Color.FromArgb(255, 220, 0, 0);
        Color aetherColor = Color.FromArgb(255, 3, 187, 218);
        int stackMode = 2;
        bool stackUp;
        string lastIds = "";
        bool lastFocused, wasStale;
        int winX, winY;
        List<Bar> bars = new List<Bar>();
        readonly BehemothNames behemothNames;
        State lastState;
        string lastStateText;
        string badStateText;
        int badHostVer;
        int lastHostVer = -1;
        PipeFeed pipe;
        IBarSource source;
        Control pipeSink;
        int pipeQueued;
        string lastSig = "";
        bool gameFocused, keysActive;
        string lastForeground = "";
        int ticks;
        bool sawGame;
        int missing;
        readonly TweakPaks tweakPaks;
        Process gameProc;
        int fgPid;
        IntPtr fgHwnd = IntPtr.Zero, gameHwnd = IntPtr.Zero;
        DateTime gameScanAt = DateTime.MinValue;
        uint namePid;
        string namePidName;

        SettingsWindow settingsWin;
        KeySpec settingsKey;
        bool gameWasFront, overlayBehind, refocusSettings;

        bool SetBehind(bool behind)
        {
            bool restored = !behind && overlayBehind;
            try
            {
                const uint F = 0x0001 | 0x0002 | 0x0010;
                foreach (Form f in new Form[] { form, pinForm })
                {
                    if (f == null || f.IsDisposed || !f.IsHandleCreated) continue;
                    if (behind)
                    {
                        if (gameHwnd == IntPtr.Zero || !Native.IsWindow(gameHwnd)) continue;
                        if (!overlayBehind) Native.SetWindowPos(f.Handle, new IntPtr(-2), 0, 0, 0, 0, F);
                        IntPtr prev = Native.GetWindow(gameHwnd, 3);
                        IntPtr below = Native.GetWindow(f.Handle, 2);
                        Form other = f == form ? pinForm : form;
                        bool placed = below == gameHwnd || (other != null && !other.IsDisposed && other.IsHandleCreated && below == other.Handle);
                        if (!placed && prev != f.Handle) Native.SetWindowPos(f.Handle, prev, 0, 0, 0, 0, F);
                    }
                    else if (overlayBehind) Native.SetWindowPos(f.Handle, new IntPtr(-1), 0, 0, 0, 0, F);
                }
                overlayBehind = behind;
            }
            catch { }
            return restored;
        }
        KeySpec mvUp, mvDown, mvLeft, mvRight, mvReset, szUp, szDown, szLeft, szRight, szReset;
        bool settingsKeyWas;
        KeySpec clearKey;
        bool clearKeyWas;
        string clearFile;
        int myPid;

        readonly SolidBrush trackBrush = new SolidBrush(Color.FromArgb(150, 10, 12, 16));
        Color fillTop = Color.FromArgb(240, 196, 40, 36);
        Color fillBottom = Color.FromArgb(240, 128, 18, 18);
        bool condensed;
        readonly SolidBrush shieldBrush = new SolidBrush(Color.FromArgb(75, 70, 170, 255));
        readonly SolidBrush shieldEdgeBrush = new SolidBrush(Color.FromArgb(235, 140, 205, 255));
        readonly Pen framePen = new Pen(Color.FromArgb(170, 230, 230, 230), 1f);
        readonly Pen tickPen = new Pen(Color.FromArgb(75, 255, 255, 255), 1f);
        readonly Pen capPen = new Pen(Color.FromArgb(200, 235, 235, 235), 2.5f);
        readonly Pen shieldEdgePen = new Pen(Color.FromArgb(235, 140, 205, 255), 2f);
        readonly SolidBrush outlineBrush = new SolidBrush(Color.FromArgb(190, 0, 0, 0));
        readonly Pen sgEdgePen = new Pen(Color.FromArgb(130, 14, 18, 24), 1f);
        readonly SolidBrush sgTrackBrush = new SolidBrush(Color.FromArgb(170, 6, 14, 18));
        Color sgTop = Color.FromArgb(255, 66, 239, 245);
        Color sgBottom = Color.FromArgb(255, 66, 239, 245);
        Font fontName, fontNums;
        readonly StringFormat centerFmt, nameFmt;

        readonly Dictionary<string, TrailState> trails = new Dictionary<string, TrailState>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> trailUsed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, int> frameTrailSeen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, int> frameGlowSeen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        const double TrailSec = 0.5;
        bool trailAnimating;
        bool[] lastAnim = new bool[0];
        List<Bar> lastAnimBars;
        int lastCanvasW = -1, lastCanvasH = -1, lastWinX, lastWinY;
        int animFps = 60;
        readonly List<Ghost> ghosts = new List<Ghost>();
        List<Bar> prevSrc = new List<Bar>();
        List<Bar> prevShown = new List<Bar>();
        readonly Dictionary<string, CachedImage> textCache = new Dictionary<string, CachedImage>();
        readonly Dictionary<string, CachedImage> glowCache = new Dictionary<string, CachedImage>();

        OverlayForm form;
        OverlayForm pinForm;
        Bitmap pinBmp;
        string pinStamp, pinPos = "left";
        bool pinDirty;
        int pinX = int.MinValue, pinY = int.MinValue;
        ApplicationContext ctx;
        NotifyIcon tray;
        ToolStripItem itemUnpin;
        TrayRenderer trayRenderer;
        Timer timer, keyTimer;
        Font menuFont, menuBold;
        FrameClock clock;

        public App(Options o)
        {
            opt = o;
            root = ModPaths.Root();
            string dir = ModPaths.Data();
            try { Directory.CreateDirectory(dir); } catch { }
            UiState.FilePath = Path.Combine(dir, "ui-state.json");
            file = Path.Combine(dir, "healthbar.json");
            clearFile = Path.Combine(dir, "healthbar-clear.txt");
            behemothNames = new BehemothNames(Path.Combine(dir, "behemoth-info.txt"));
            settingsFile = Path.Combine(dir, "settings.ini");
            settings = new IniDoc(settingsFile);
            logFile = Path.Combine(dir, "healthbar-overlay.log");
            HuntStats.CleanLeftovers(ModPaths.Data());
            tweakPaks = new TweakPaks(Log, LogOnce, LogError);

            SetGameProcs(o.GameProcess);
            barH = BaseBarH;
            cfgBarH = BaseBarH;
            labelH = I(Math.Round(BaseName * 2.33));
            curName = BaseName;
            curNum = BaseNum;
            totalH = labelH + BaseBarH + capH;
            blockH = totalH;

            fontName = HudFont((float)(BaseName * 96.0 / 72.0));
            fontNums = HudFont((float)(BaseNum * 96.0 / 72.0));

            centerFmt = new StringFormat();
            centerFmt.Alignment = StringAlignment.Center;
            centerFmt.LineAlignment = StringAlignment.Center;
            centerFmt.FormatFlags = StringFormatFlags.NoWrap;

            nameFmt = new StringFormat();
            nameFmt.Alignment = StringAlignment.Center;
            nameFmt.LineAlignment = StringAlignment.Far;
            nameFmt.Trimming = StringTrimming.EllipsisCharacter;
            nameFmt.FormatFlags = StringFormatFlags.NoWrap;
        }

        void Log(string m)
        {
            try
            {
                if (logCount >= 300) return;
                string line = DateTime.Now.ToString("HH:mm:ss", Inv) + "  " + m + "\r\n";
                if (logOn < 0) { logHeld.Add(line); return; }
                if (logOn == 0) return;
                logCount++;
                File.AppendAllText(logFile, line);
            }
            catch { }
        }

        void SetLogging(bool on)
        {
            int want = on ? 1 : 0;
            if (logOn == want) return;
            bool first = logOn < 0;
            logOn = want;
            try
            {
                if (on)
                {
                    if (first)
                    {
                        File.WriteAllText(logFile, "");
                        foreach (string line in logHeld) { logCount++; File.AppendAllText(logFile, line); }
                    }
                    else Log("Logging is on (set in settings.ini)");
                }
                else if (first && File.Exists(logFile))
                {
                    try { File.Delete(logFile); } catch { }
                }
            }
            catch { }
            logHeld.Clear();
        }

        void LogOnce(string key, string m)
        {
            if (logSeen.Add(key)) Log(m);
        }

        void LogError(string where, Exception e)
        {
            string at = "";
            if (e.StackTrace != null)
            {
                string[] lines = e.StackTrace.Split('\n');
                if (lines.Length > 0) at = " (" + lines[0].Trim() + ")";
            }
            LogOnce(where + ":" + e.Message, "Something went wrong in " + where + ": " + e.Message + at);
        }

        static Regex Wild(string pattern)
        {
            return new Regex("^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        void SetGameProcs(string[] list)
        {
            gameRegex = new Regex[list.Length];
            for (int i = 0; i < list.Length; i++) gameRegex[i] = Wild(list[i]);
        }

        bool IsGameName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            foreach (Regex x in ExcludeRegex) if (x.IsMatch(name)) return false;
            foreach (Regex p in gameRegex) if (p.IsMatch(name)) return true;
            return false;
        }

        string ForegroundProcessName()
        {
            try
            {
                IntPtr h = Native.GetForegroundWindow();
                fgHwnd = h;
                if (h == IntPtr.Zero) return "";
                uint pid;
                Native.GetWindowThreadProcessId(h, out pid);
                if (pid == 0) return "";
                fgPid = (int)pid;
                if (pid == namePid && namePidName != null && (ticks % 25) != 0) return namePidName;
                using (Process p = Process.GetProcessById((int)pid)) { namePidName = p.ProcessName; }
                namePid = pid;
                return namePidName;
            }
            catch
            {
                namePidName = null;
                return "";
            }
        }

        IntPtr GameWindow()
        {
            if (gameHwnd != IntPtr.Zero && Native.IsWindow(gameHwnd)) return gameHwnd;
            gameHwnd = IntPtr.Zero;
            DateTime now = DateTime.UtcNow;
            if ((now - gameScanAt).TotalSeconds < 2) return IntPtr.Zero;
            gameScanAt = now;
            foreach (Process pr in Process.GetProcesses())
            {
                try
                {
                    if (gameHwnd == IntPtr.Zero && IsGameName(pr.ProcessName) && pr.MainWindowHandle != IntPtr.Zero) gameHwnd = pr.MainWindowHandle;
                }
                catch { }
                pr.Dispose();
            }
            return gameHwnd;
        }

        int GlowSize(double h)
        {
            if (glowSize > 0) return glowSize;
            return I(AutoNum("glow_size", h));
        }

        public static double AutoNum(string key, double h)
        {
            if (key == "part_bar_height") return Math.Max(8, Math.Round(h * 0.42));
            if (key == "glow_size") return Math.Max(5, Math.Round(h * 0.25));
            if (key == "gap") return Math.Max(4, Math.Round(h * 0.2));
            return Math.Max(2, Math.Round(h * 0.06));
        }

        string hudFamily;
        FontStyle hudStyle;

        Font HudFont(float px)
        {
            if (hudFamily == null)
            {
                hudFamily = "Segoe UI";
                hudStyle = FontStyle.Bold;
                string[] fams = new string[] { "Bahnschrift SemiBold", "Bahnschrift" };
                FontStyle[] styles = new FontStyle[] { FontStyle.Regular, FontStyle.Bold };
                for (int i = 0; i < fams.Length; i++)
                {
                    try
                    {
                        using (Font f = new Font(fams[i], 12f, styles[i], GraphicsUnit.Pixel))
                        {
                            if (!string.Equals(f.Name, fams[i], StringComparison.OrdinalIgnoreCase)) continue;
                            hudFamily = fams[i];
                            hudStyle = styles[i];
                            break;
                        }
                    }
                    catch { }
                }
                Log("bar font: " + hudFamily + (hudStyle == FontStyle.Bold ? " Bold" : ""));
            }
            return new Font(hudFamily, px, hudStyle, GraphicsUnit.Pixel);
        }

        int hudBoldOk;

        Font HudBoldFont(float px)
        {
            Font f = HudFont(px);
            if (f.Bold || hudBoldOk < 0) return f;
            try
            {
                Font b = new Font("Bahnschrift", px, FontStyle.Bold, GraphicsUnit.Pixel);
                if (string.Equals(b.Name, "Bahnschrift", StringComparison.OrdinalIgnoreCase))
                {
                    hudBoldOk = 1;
                    f.Dispose();
                    return b;
                }
                b.Dispose();
            }
            catch { }
            hudBoldOk = -1;
            return f;
        }

        readonly Dictionary<string, float> centerNudge = new Dictionary<string, float>();

        float CenterNudge(Font font)
        {
            if (font.Name.StartsWith("Segoe", StringComparison.OrdinalIgnoreCase)) return 0f;
            string k = font.Name + "|" + font.Size.ToString(Inv) + "|" + font.Style;
            float n;
            if (centerNudge.TryGetValue(k, out n)) return n;
            n = 0f;
            try
            {
                using (GraphicsPath gp = new GraphicsPath())
                {
                    gp.AddString("0123456789", font.FontFamily, (int)font.Style, font.Size, PointF.Empty, StringFormat.GenericDefault);
                    RectangleF b = gp.GetBounds();
                    float line = font.Size * font.FontFamily.GetLineSpacing(font.Style) / font.FontFamily.GetEmHeight(font.Style);
                    if (b.Height > 0) n = line / 2f - (b.Top + b.Bottom) / 2f;
                    n = Math.Max(-font.Size * 0.3f, Math.Min(font.Size * 0.3f, n));
                }
            }
            catch { n = 0f; }
            if (centerNudge.Count > 200) centerNudge.Clear();
            centerNudge[k] = n;
            return n;
        }

        void UpdateFonts()
        {
            double en = Math.Max(6.0 * hudK, Math.Min(60.0 * hudK, Math.Round(BaseName * mulH * hudK * 2) / 2));
            double eu = Math.Max(6.0 * hudK, Math.Min(60.0 * hudK, Math.Round(BaseNum * mulH * hudK * 2) / 2));
            if (en != curName)
            {
                Font old = fontName;
                fontName = HudFont((float)(en * 96.0 / 72.0));
                old.Dispose();
                curName = en;
            }
            if (eu != curNum)
            {
                Font old = fontNums;
                fontNums = HudFont((float)(eu * 96.0 / 72.0));
                old.Dispose();
                curNum = eu;
            }
            labelH = I(Math.Round(curName * 2.33));
        }

        Rectangle GameRect()
        {
            Rectangle screen = Screen.PrimaryScreen.Bounds;
            IntPtr gw = GameWindow();
            if (gw != IntPtr.Zero)
            {
                Native.RECT r;
                Native.POINT o = new Native.POINT();
                if (Native.GetClientRect(gw, out r) && Native.ClientToScreen(gw, ref o) && r.Right > 200 && r.Bottom > 200)
                    screen = new Rectangle(o.X, o.Y, r.Right, r.Bottom);
            }
            return screen;
        }

        static double HudScale(Rectangle screen)
        {
            return Math.Max(0.75, Math.Min(2.5, screen.Height / 1080.0));
        }

        void PinTick()
        {
            Rectangle screen = GameRect();
            double scale = HudScale(screen);
            if (pinStamp == null || (ticks % 5) == 0)
            {
                string path = SettingsWindow.SavedPathIn(root);
                string clearText = clearKey != null ? clearKey.Text : "F4";
                int pinOpacity = I(Num("pinned_build_opacity"));
                string stamp = (File.Exists(path) ? File.GetLastWriteTimeUtc(path).Ticks.ToString(CultureInfo.InvariantCulture) : "none") + "|" + scale.ToString("0.00", CultureInfo.InvariantCulture) + "|" + clearText + "|" + pinOpacity.ToString(CultureInfo.InvariantCulture);
                if (stamp != pinStamp)
                {
                    if (pinBmp != null) { pinBmp.Dispose(); pinBmp = null; }
                    pinDirty = true;
                    pinBmp = SettingsWindow.RenderPinnedBuild(root, scale, clearText, pinOpacity);
                    pinStamp = stamp;
                }
            }
            if (pinBmp == null || !gameFocused)
            {
                if (pinForm.Visible) pinForm.Hide();
                pinX = int.MinValue;
                return;
            }
            int m = I(24 * scale), w = pinBmp.Width, h = pinBmp.Height;
            int x = pinPos.EndsWith("right") ? screen.Right - w - m : screen.Left + m;
            int y = pinPos.StartsWith("top") ? screen.Top + I(90 * scale) : pinPos.StartsWith("bottom") ? screen.Bottom - h - I(140 * scale) : screen.Top + (screen.Height - h) / 2;
            if (pinDirty || x != pinX || y != pinY)
            {
                if (pinDirty)
                {
                    Bitmap c = pinForm.Canvas(pinBmp.Width, pinBmp.Height);
                    using (Graphics g = Graphics.FromImage(c))
                    {
                        g.CompositingMode = CompositingMode.SourceCopy;
                        g.DrawImage(pinBmp, new Rectangle(0, 0, pinBmp.Width, pinBmp.Height));
                    }
                    pinDirty = false;
                }
                pinForm.Present(x, y);
                pinX = x;
                pinY = y;
            }
            if (!pinForm.Visible) pinForm.Show();
        }

        class TrayRenderer : ToolStripRenderer
        {
            public readonly Color Bg = SettingsWindow.CBg;
            readonly Color edge = SettingsWindow.CBorder;
            readonly Color text = SettingsWindow.CText;
            readonly Color sub = SettingsWindow.CSub;
            public Color Accent;
            readonly float k = Dpi.SystemDpi / 96f;

            public int P(int v) { return (int)Math.Round(v * k); }

            public int ItemW(ToolStripItem it)
            {
                return P(12) + P(20) + P(12) + TextRenderer.MeasureText(it.Text, it.Font).Width + P(16);
            }

            public static GraphicsPath Round(Rectangle r, int rad)
            {
                GraphicsPath p = new GraphicsPath();
                int d = rad * 2;
                p.AddArc(r.X, r.Y, d, d, 180, 90);
                p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                p.CloseFigure();
                return p;
            }

            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                using (SolidBrush b = new SolidBrush(Bg)) e.Graphics.FillRectangle(b, e.AffectedBounds);
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath path = Round(new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1), P(8)))
                using (Pen p = new Pen(edge))
                    e.Graphics.DrawPath(p, path);
            }

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                if (!e.Item.Selected || !e.Item.Enabled) return;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath path = Round(new Rectangle(P(4), 1, e.Item.Width - P(8), e.Item.Height - 2), P(4)))
                using (SolidBrush b = new SolidBrush(SettingsWindow.CBtnHover))
                    e.Graphics.FillPath(b, path);
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                ToolStripItem it = e.Item;
                Graphics g = e.Graphics;
                int h = it.Height, s = P(20), tx = P(12) + s + P(12);
                string glyph = it.Tag as string;
                if (!string.IsNullOrEmpty(glyph)) SettingsWindow.DrawGlyph(g, glyph, new RectangleF(P(12), (h - s) / 2f, s, s), it.Enabled ? Accent : sub);
                TextRenderer.DrawText(g, it.Text, it.Font, new Rectangle(tx, 0, Math.Max(1, it.Width - P(12) - tx), h), it.Enabled ? text : sub,
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }

            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                int y = e.Item.Height / 2;
                using (Pen p = new Pen(edge)) e.Graphics.DrawLine(p, P(12), y, e.Item.Width - P(12), y);
            }
        }

        void RestartOverlay()
        {
            string ps1 = Path.Combine(root, "healthbar-overlay.ps1");
            if (!File.Exists(ps1)) { Log("Couldn't restart: healthbar-overlay.ps1 isn't in the mod folder"); return; }
            try
            {
                StringBuilder a = new StringBuilder("-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File " + QuoteArg(ps1));
                string[] cmd = Environment.GetCommandLineArgs();
                for (int i = 1; i < cmd.Length; i++) a.Append(' ').Append(QuoteArg(cmd[i]));
                ProcessStartInfo psi = new ProcessStartInfo("powershell.exe", a.ToString());
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WorkingDirectory = root;
                if (settingsWin != null && !settingsWin.IsDisposed)
                {
                    try { settingsWin.FlushPending(); } catch (Exception fe) { LogError("saving before restart", fe); }
                }
                using (Process p = Process.Start(psi)) { }
                if (tray != null) tray.Visible = false;
                Log("Restart: running healthbar-overlay.ps1 to rebuild and relaunch");
            }
            catch (Exception e) { LogError("restart", e); }
        }

        static string QuoteArg(string s)
        {
            if (s != "" && s.IndexOfAny(new char[] { ' ', '\t', '"' }) < 0) return s;
            return "\"" + Regex.Replace(Regex.Replace(s, "(\\\\*)\"", "$1$1\\\""), "(\\\\+)$", "$1$1") + "\"";
        }

        void UnpinBuild()
        {
            if (settingsWin != null && !settingsWin.IsDisposed) settingsWin.UnpinAll();
            else SettingsWindow.UnpinInFile(root);
            if (pinBmp != null) { pinBmp.Dispose(); pinBmp = null; }
            if (pinForm != null && pinForm.Visible) pinForm.Hide();
            pinX = int.MinValue;
            pinStamp = null;
            Log("Pinned build cleared");
        }

        static int Count(Dictionary<string, int> d, string k) { int c; d.TryGetValue(k, out c); return c; }

        static readonly Regex HexColor = new Regex("^#?([0-9a-fA-F]{6})$");
        static readonly Regex RgbColor = new Regex("^(\\d{1,3})\\s*,\\s*(\\d{1,3})\\s*,\\s*(\\d{1,3})$");

        Rectangle winBounds = Rectangle.Empty;
        int winRefWorkAreaH, winRefDpi;

        State ReadState()
        {
            string text;
            HostParts host;
            int hostVer;
            if (!source.Snapshot(out text, out host, out hostVer)) return null;
            try
            {
                if (string.IsNullOrWhiteSpace(text)) return lastState;
                if (lastState != null && text == lastStateText && hostVer == lastHostVer) return lastState;
                if (text == badStateText && hostVer == badHostVer) return lastState;
                badStateText = text;
                badHostVer = hostVer;
                Dictionary<string, object> j = Json.Parse(text) as Dictionary<string, object>;
                if (j == null || !j.ContainsKey("bars")) return lastState;
                State st = new State();
                st.Time = (long)Math.Round(Json.Num(j, "time"));
                List<object> list = j["bars"] as List<object>;
                if (list != null)
                {
                    foreach (object o in list)
                    {
                        Dictionary<string, object> d = o as Dictionary<string, object>;
                        if (d == null) continue;
                        Bar b = new Bar();
                        b.Id = Json.Text(d, "id");
                        b.Name = Json.Text(d, "name");
                        b.Hp = Json.Num(d, "hp");
                        b.Max = Json.Num(d, "max");
                        b.Shield = Json.Num(d, "shield");
                        b.ShieldMax = Json.Num(d, "shieldMax");
                        b.SgFill = Json.Num(d, "sgFill");
                        b.SgMax = Json.Num(d, "sgMax");
                        b.Rage = I(Json.Num(d, "rage"));
                        b.Aether = I(Json.Num(d, "aether"));
                        b.HasFrom = d.ContainsKey("from");
                        b.From = Json.Num(d, "from");
                        b.HasEng = d.ContainsKey("eng");
                        b.Eng = I(Json.Num(d, "eng"));
                        object po;
                        List<object> pl = d.TryGetValue("parts", out po) ? po as List<object> : null;
                        if (pl != null)
                        {
                            foreach (object pp in pl)
                            {
                                Dictionary<string, object> pd = pp as Dictionary<string, object>;
                                if (pd == null) continue;
                                PartInfo pi = new PartInfo();
                                pi.Name = Json.Text(pd, "n");
                                pi.HasHp = pd.ContainsKey("hp") && pd.ContainsKey("max");
                                pi.Hp = Json.Num(pd, "hp");
                                pi.Max = Json.Num(pd, "max");
                                pi.Broken = Json.Num(pd, "broken") > 0;
                                pi.Leg = Json.Num(pd, "leg") > 0;
                                if (host != null && (!pi.HasHp || Json.Num(pd, "est") > 0)) host.Fill(b.Id, b.Max, pi);
                                b.Parts.Add(pi);
                            }
                            b.Parts = MergeArmour(b.Parts);
                        }
                        st.Bars.Add(b);
                    }
                }
                lastState = st;
                lastStateText = text;
                lastHostVer = hostVer;
                badStateText = null;
                return st;
            }
            catch { return lastState; }
        }

        List<Bar> PreviewBars()
        {
            string[] pNames = new string[] { "Skarn", "Boreus", "Thrax", "Malkarion" };
            string[] pIds = new string[] { "sq_rock_normal", "host_normal", "randall_normal", "thunderbird_normal" };
            double[] hpOf = new double[] { 123456789, 98765432, 87654321, 76543210 };
            double[] sgOf = new double[] { 0.6, 0.2, 0.4, 0.8 };
            double[] shOf = new double[] { 0, 45, 0, 0 };
            List<Bar> list = new List<Bar>();
            for (int pi = 0; pi < maxBars; pi++)
            {
                Bar bar = new Bar();
                bar.Id = "__preview_" + pIds[pi];
                bar.Name = pNames[pi];
                bar.Hp = Math.Round(hpOf[pi] * pmHp[pi]);
                bar.Max = 123456789;
                bar.Shield = shOf[pi];
                bar.ShieldMax = 100;
                bar.SgFill = sgOf[pi];
                bar.SgMax = 100;
                bar.Rage = pmRage ? 1 : 0;
                bar.Aether = pmAether ? 1 : 0;
                AddPreviewParts(bar, pi);
                if (pmDead)
                {
                    if ((DateTime.UtcNow - pmDeadAt).TotalSeconds >= lingerSec) continue;
                    bar.Hp = 0;
                    bar.SgFill = 0;
                }
                list.Add(bar);
            }
            return list;
        }

        void AddPreviewParts(Bar bar, int pi)
        {
            string[] names = new string[] { "Head", "Tail", "FrontLeft", "FrontRight", "BackLeft", "BackRight" };
            double[][] frOf = new double[][]
            {
                new double[] { 1.0, 0.35, 0.8, 0.6, 0.0, 1.0 },
                new double[] { 0.7, 1.0, 0.45, 0.9, 0.0, 0.6 },
                new double[] { 0.9, 0.55, 1.0, 0.75, 0.0, 0.4 },
                new double[] { 0.5, 0.8, 0.65, 1.0, 0.0, 0.85 }
            };
            double[] arOf = new double[] { 0.8, 0.3, 0.5, 0.62, 0, 0 };
            double[] fr = frOf[pi];
            double since = (DateTime.UtcNow - pmPartBreakAt).TotalSeconds;
            fr[4] = (since >= 0 && since < 2.5) ? 0.0 : 0.25;
            for (int k = 0; k < names.Length; k++)
            {
                PartInfo p = new PartInfo();
                p.Name = names[k];
                p.HasHp = true;
                p.Max = 10000;
                p.Hp = 10000 * fr[k];
                p.Broken = fr[k] <= 0;
                p.Leg = names[k].StartsWith("Front", StringComparison.Ordinal) || names[k].StartsWith("Back", StringComparison.Ordinal);
                if (pi == 0 && arOf[k] > 0)
                {
                    p.HasArmour = true;
                    p.ArmourHasHp = true;
                    p.ArmourMax = 5000;
                    p.ArmourHp = 5000 * arOf[k];
                }
                bar.Parts.Add(p);
            }
        }

        int PartRows(List<Bar> list)
        {
            if (!partBarsOn || list == null) return 0;
            int r = 0;
            foreach (Bar b in list) r = Math.Max(r, Math.Min(2, b.Parts.Count));
            return r;
        }

        string Sig(List<Bar> list)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < list.Count; i++)
            {
                Bar b = list[i];
                if (i > 0) sb.Append(';');
                sb.Append(b.Id).Append(':').Append(b.Name).Append(':').Append(b.Hp.ToString("R", Inv)).Append(':').Append(b.Max.ToString("R", Inv))
                  .Append(':').Append(b.Shield.ToString("R", Inv)).Append(':').Append(b.ShieldMax.ToString("R", Inv))
                  .Append(':').Append(b.SgFill.ToString("R", Inv)).Append(':').Append(b.SgMax.ToString("R", Inv))
                  .Append(':').Append(b.Dying ? 1 : 0).Append(':').Append(b.Rage).Append(':').Append(b.Aether);
                if (partBarsOn)
                    foreach (PartInfo pi in b.Parts)
                    {
                        sb.Append(':').Append(pi.Name).Append('=').Append(pi.Hp.ToString("R", Inv)).Append(pi.Broken ? 'b' : 'w');
                        if (pi.HasArmour) sb.Append('a').Append(pi.ArmourHp.ToString("R", Inv)).Append(pi.ArmourBroken ? 'b' : 'w');
                    }
            }
            sb.Append('|').Append(partBarsOn).Append('|').Append(partFlashOn).Append('|').Append(partRowsNow)
              .Append('|').Append(partNumsOn).Append('|').Append(partPctOn).Append('|').Append(partGridOn).Append('|').Append(partShortOn);
            sb.Append('|').Append(barW).Append('|').Append(barH).Append('|').Append(labelH).Append('|').Append(curName.ToString(Inv))
              .Append('|').Append(curNum.ToString(Inv)).Append('|').Append(sgOn).Append('|').Append(winX).Append(',').Append(winY)
              .Append('|').Append(stackUp).Append('|').Append(quarterOn).Append('|').Append(glowSize).Append('|').Append(glowStrength.ToString(Inv))
              .Append('|').Append(glowStyle).Append('|').Append(rageColor.ToArgb()).Append('|').Append(aetherColor.ToArgb());
            return sb.ToString();
        }

        void RedrawNow()
        {
            try
            {
                if (!gameFocused) return;
                List<Bar> list;
                if (form.Visible && bars.Count > 0 && !bars[0].Id.StartsWith("__preview", StringComparison.Ordinal)) list = bars;
                else if (pmOn || SettingsPreview()) list = PreviewBars();
                else return;
                bars = list;
                partRowsNow = PartRows(list);
                UpdateLayout(list.Count);
                if (!form.Visible) form.Show();
                RenderBars();
                lastSig = Sig(list);
            }
            catch (Exception e) { LogError("redraw", e); }
        }

        void OnPipeData()
        {
            if (System.Threading.Interlocked.Exchange(ref pipeQueued, 1) == 1) return;
            try { pipeSink.BeginInvoke(new MethodInvoker(PipeTick)); }
            catch { System.Threading.Interlocked.Exchange(ref pipeQueued, 0); }
        }

        void PipeTick()
        {
            System.Threading.Interlocked.Exchange(ref pipeQueued, 0);
            try { BarsTick(); } catch (Exception e) { LogError("pipe update", e); }
        }

        void MainTick()
        {
            Diag.Drain(Log);
            if (pipe != null) pipe.Drain(Log);
            ticks++;
            if (pmDead && DateTime.UtcNow >= pmReviveAt)
            {
                pmDead = false;
                pmHp = new double[] { 1.0, 1.0, 1.0, 1.0 };
                pmReviveAt = DateTime.MaxValue;
                lastSig = "";
            }
            if ((ticks % 10) == 1) { if (behemothNames.Refresh()) lastSig = ""; LoadSettings(); }
            if ((ticks % 10) == 3) tweakPaks.RetryPending();

            if (opt.QuitWhenGameCloses && (ticks % 10) == 5)
            {
                if (gameProc != null)
                {
                    bool gone;
                    try { gone = gameProc.HasExited; }
                    catch
                    {
                        gone = true;
                        try { using (Process chk = Process.GetProcessById(gameProc.Id)) gone = chk.Id <= 0; } catch { }
                    }
                    if (gone) missing++; else missing = 0;
                    if (missing >= 3) { Log("Game closed. Shutting down overlay"); ctx.ExitThread(); return; }
                }
                else
                {
                    bool running = false;
                    List<string> found = new List<string>();
                    foreach (Process pr in Process.GetProcesses())
                    {
                        try { if (IsGameName(pr.ProcessName) && pr.MainWindowHandle != IntPtr.Zero) { running = true; found.Add(pr.ProcessName); } } catch { }
                        pr.Dispose();
                    }
                    if (running)
                    {
                        sawGame = true;
                        missing = 0;
                        LogOnce("matched", "Treating these as the game: " + string.Join(", ", found.ToArray()));
                    }
                    else missing++;
                    if (sawGame && missing >= 5) { Log("Couldn't find game; overlay closing."); ctx.ExitThread(); return; }
                }
            }

            string fg = ForegroundProcessName();
            lastForeground = fg;
            bool focused = IsGameName(fg);
            keysActive = focused || SettingsInFront();
            if (focused) gameHwnd = fgHwnd;
            if (focused && !gameWasFront && SettingsShown() && !settingsWin.ClickedAway) refocusSettings = true;
            if (!focused || !SettingsShown()) refocusSettings = false;
            gameWasFront = focused;
            bool restored = SetBehind(!focused && SettingsShown() && fgHwnd != IntPtr.Zero);
            if (!focused && SettingsShown() && (SettingsInFront() || GameWindow() != IntPtr.Zero)) focused = true;
            else if (fgHwnd == IntPtr.Zero && gameFocused) focused = true;
            gameFocused = focused;
            if (refocusSettings && !Native.Down(0x12) && !Native.Down(0x01) && !Native.Down(0x02))
            {
                refocusSettings = false;
                settingsWin.BringUp();
            }
            if (restored) RedrawNow();

            BarsTick();
        }

        void BarsTick()
        {
            List<Bar> list = new List<Bar>();
            State st = ReadState();
            bool stale = false;
            if (barsOn && st != null && st.Bars.Count > 0)
            {
                long age = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - st.Time;
                if (age <= opt.StaleSeconds) list = new List<Bar>(st.Bars); else stale = true;
            }

            List<string> idList = new List<string>();
            foreach (Bar b in list) idList.Add(b.Id);
            string ids = string.Join(", ", idList.ToArray());
            if (ids != lastIds)
            {
                Log(ids != "" ? "bars from the mod: " + ids : "bars from the mod: none");
                lastIds = ids;
            }
            if (list.Count > 0 && gameFocused != lastFocused)
            {
                if (gameFocused) Log("Game is back in front, showing overlay again");
                else Log("Game isn't in front (" + lastForeground + " is), hiding the overlay");
            }
            lastFocused = gameFocused;
            if (stale != wasStale)
            {
                string src = pipe != null ? "Pipe bar data" : "healthbar.json";
                if (stale) Log(src + " hasn't changed in " + opt.StaleSeconds + " s, hiding the bars");
                else Log(src + " updated again, redrawing bars");
                wasStale = stale;
            }

            if (gameProc == null && fgPid > 0 && fgPid != myPid && IsGameName(lastForeground))
            {
                try
                {
                    gameProc = Process.GetProcessById(fgPid);
                    missing = 0;
                    Log("Game found: " + gameProc.ProcessName + " (id " + fgPid + ")");
                }
                catch { }
            }

            if (list.Count == 0 && (pmOn || SettingsPreview())) list = PreviewBars();

            list = UpdateGhosts(list, gameFocused);

            if (list.Count > 0 && gameFocused)
            {
                LogOnce("firstbars", "Showing the first bars (" + list.Count + "), game in front: " + gameFocused);
                partRowsNow = PartRows(list);
                UpdateLayout(list.Count);
                string sig = Sig(list);
                if (!form.Visible)
                {
                    form.Show();
                    lastSig = "";
                }
                if (sig != lastSig)
                {
                    bars = list;
                    RenderBars();
                    lastSig = sig;
                }
            }
            else if (form.Visible)
            {
                form.Hide();
                lastSig = "";
            }
        }

        void TrailTick()
        {
            if (trailAnimating && form.Visible && gameFocused && bars.Count > 0)
            {
                RenderBars(true);
                return;
            }
            trailAnimating = false;
            clock.Running = false;
        }

        public void Run()
        {
            form = new OverlayForm();
            form.FormBorderStyle = FormBorderStyle.None;
            form.ShowInTaskbar = false;
            form.StartPosition = FormStartPosition.Manual;
            form.Size = new Size(10, 10);
            pinForm = new OverlayForm();
            pinForm.FormBorderStyle = FormBorderStyle.None;
            pinForm.ShowInTaskbar = false;
            pinForm.StartPosition = FormStartPosition.Manual;
            pinForm.Size = new Size(10, 10);

            ctx = new ApplicationContext();
            tray = new NotifyIcon();
            AppIcon.Load(root);
            tray.Icon = AppIcon.Small;
            tray.Text = "Dauntless Companion";
            using (Process self = Process.GetCurrentProcess()) myPid = self.Id;
            ContextMenuStrip menu = new ContextMenuStrip();
            trayRenderer = new TrayRenderer();
            menu.Renderer = trayRenderer;
            menu.ShowImageMargin = false;
            menu.ShowCheckMargin = false;
            menu.BackColor = trayRenderer.Bg;
            menuFont = Ui.UiFont(SettingsWindow.FBody);
            menuBold = Ui.UiFont(SettingsWindow.FBody, FontStyle.Bold);
            menu.Font = menuFont;
            menu.Padding = new Padding(0, trayRenderer.P(4), 0, trayRenderer.P(4));
            ToolStripItem itemSettings = menu.Items.Add("Open Settings");
            itemSettings.Font = menuBold;
            itemSettings.Tag = "gear";
            itemSettings.Click += delegate { OpenSettings(); };
            ToolStripItem itemStats = menu.Items.Add("Hunt Stats");
            itemStats.Tag = "chart";
            itemStats.Click += delegate { OpenSettings(SettingsWindow.StatsPage); };
            ToolStripItem itemBuild = menu.Items.Add("Build Search");
            itemBuild.Tag = "search";
            itemBuild.Click += delegate { OpenSettings(SettingsWindow.BuildPage); };
            itemUnpin = menu.Items.Add("Unpin Build");
            itemUnpin.Tag = "pin";
            menu.Items.Add(new ToolStripSeparator());
            ToolStripItem itemFolder = menu.Items.Add("Open Mod Folder");
            itemFolder.Tag = "folder-open";
            itemFolder.Click += delegate
            {
                try { Process.Start(root); } catch (Exception e) { LogError("opening the mod folder", e); }
            };
            ToolStripItem itemRestart = menu.Items.Add("Restart");
            itemRestart.Tag = "reset";
            ToolStripItem itemExit = menu.Items.Add("Exit");
            itemExit.Tag = "x";
            itemUnpin.Click += delegate { UnpinBuild(); };
            itemRestart.Click += delegate { RestartOverlay(); };
            itemExit.Click += delegate
            {
                List<string> stays = tweakPaks.PendingLabels();
                if (stays.Count == 0 || tray == null) { ctx.ExitThread(); return; }
                tray.ShowBalloonTip(5000, "Dauntless Companion", string.Join(", ", stays.ToArray()) + " is still in use by the game, so it stays on for your next game too. Close the game before exiting to avoid this.", ToolTipIcon.Info);
                Log("Exit with " + string.Join(", ", stays.ToArray()) + " still waiting to be removed");
                Timer quit = new Timer();
                quit.Interval = 5000;
                quit.Tick += delegate { quit.Stop(); quit.Dispose(); ctx.ExitThread(); };
                quit.Start();
            };
            menu.Opening += delegate
            {
                trayRenderer.Accent = ColorSetting("theme_color");
                itemUnpin.Enabled = pinBmp != null;
                int w = 0;
                foreach (ToolStripItem it in menu.Items) if (!(it is ToolStripSeparator)) w = Math.Max(w, trayRenderer.ItemW(it));
                foreach (ToolStripItem it in menu.Items)
                {
                    if (it is ToolStripSeparator) continue;
                    it.AutoSize = false;
                    it.Size = new Size(w, trayRenderer.P(36));
                }
                menu.MinimumSize = new Size(w + menu.Padding.Horizontal + trayRenderer.P(8), 0);
            };
            menu.Opened += delegate
            {
                foreach (ToolStripItem it in menu.Items) if (!(it is ToolStripSeparator)) it.Width = menu.Width - 2 * it.Bounds.X;
                Region old = menu.Region;
                using (GraphicsPath path = TrayRenderer.Round(new Rectangle(0, 0, menu.Width, menu.Height), trayRenderer.P(8)))
                    menu.Region = new Region(path);
                if (old != null) old.Dispose();
            };
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { OpenSettings(); };
            tray.Visible = true;

            timer = new Timer();
            timer.Interval = 200;
            timer.Tick += delegate
            {
                try { MainTick(); } catch (Exception e) { LogError("main timer", e); }
                try { PinTick(); } catch (Exception e) { LogError("pinned build", e); }
            };

            clock = new FrameClock(form, delegate { try { TrailTick(); } catch (Exception e) { LogError("animation", e); } });

            keyTimer = new Timer();
            keyTimer.Interval = 40;
            keyTimer.Tick += delegate { try { KeyTick(); } catch (Exception e) { LogError("key timer", e); } };

            LoadPosition();
            if (behemothNames.Refresh()) lastSig = "";
            LoadSettings();
            try
            {
                foreach (string m in SettingSchema.Drift(settingsFile))
                    File.AppendAllText(logFile, DateTime.Now.ToString("HH:mm:ss", Inv) + "  Settings check: " + m + "\r\n");
            }
            catch (Exception e) { LogError("settings check", e); }
            if (Choice("data_transport") != "file")
            {
                pipeSink = new Control();
                if (pipeSink.Handle == IntPtr.Zero) Log("Pipe updates couldn't get a window handle");
                pipe = new PipeFeed(OnPipeData);
                pipe.Start();
            }
            source = pipe != null ? (IBarSource)pipe : new FileFeed(file, Path.Combine(Path.GetDirectoryName(file), "parts.txt"));
            Log("Overlay started: " + Application.ExecutablePath + " (.NET " + Environment.Version + "), watching " + (pipe != null ? "\\\\.\\pipe\\" + PipeFeed.Name : file));
            Log("DPI: " + Dpi.Mode + ", system " + Dpi.SystemDpi + " DPI, UI thread " + Dpi.ThreadAwareness());
            Log("Launch options: QuitWhenGameCloses=" + opt.QuitWhenGameCloses);
            timer.Start();
            keyTimer.Start();
            clock.Start();
            Log("Animations are using the " + (clock.HighResolutionTimer ? "high-resolution timer" : "standard timer"));
            try
            {
                Application.Run(ctx);
            }
            finally
            {
                if (pipe != null) pipe.Stop();
                timer.Stop();
                keyTimer.Stop();
                clock.Stop();
                ContextMenuStrip trayMenu = tray.ContextMenuStrip;
                tray.Visible = false;
                tray.Dispose();
                if (trayMenu != null) trayMenu.Dispose();
                timer.Dispose();
                keyTimer.Dispose();
                if (gameProc != null) gameProc.Dispose();
                if (settingsWin != null && !settingsWin.IsDisposed)
                {
                    try { settingsWin.FlushPending(); } catch (Exception e) { LogError("saving on exit", e); }
                    settingsWin.Dispose();
                }
                FinishTweakPaks();
                form.Dispose();
                pinForm.Dispose();
                if (pinBmp != null) pinBmp.Dispose();
            }
        }

        void UpdateLayout(int n)
        {
            Rectangle screen = GameRect();
            if (HudScale(screen) != hudK) { ApplySettings(); lastSig = ""; }
            IntPtr gw = gameHwnd;
            int baseW = I(672 * hudK);
            lastBaseW = baseW;
            if (n < 1) n = 1;
            int w = Math.Max(200, Math.Min(I(baseW * mulW), I(screen.Width * 0.92)));
            barW = w;
            barH = I(Math.Max(12 * hudK, Math.Min(150 * hudK, Math.Round(cfgBarH * mulH))));
            LiveBarH = barH;
            LiveK = hudK;
            UpdateFonts();
            sgH = I(Math.Max(3, Math.Round(barH * 0.15)));
            partH = cfgPartH > 0 ? cfgPartH : I(AutoNum("part_bar_height", barH));
            partGap = I(Math.Max(1, Math.Round(barH * 0.08)));
            partColGap = I(Math.Max(4, Math.Round(barH * 0.25)));
            int extra = (sgOn ? sgH : 0) + partRowsNow * (partH + partGap);
            blockH = labelH + barH + extra + capH + 1;
            double sl = Math.Min(slant * barH, w / 3.0);
            padX = I(Math.Max(3, Math.Ceiling(sl * (extra + capH) / barH) + 2));
            if (rageOn || aetherOn) padX = I(Math.Max(padX, Math.Ceiling(sl * (extra + capH) / barH) + GlowSize(barH) + 2));
            vgap = Math.Max(-labelH, I(AutoNum("gap", barH)) + gap);
            int th = I(Math.Ceiling(fontName.GetHeight()));
            int free = Math.Max(0, labelH - 4 - th);
            nameY = Math.Max(Math.Min(0, -free - vgap + 1), Math.Min(nameDrop, blockH + vgap + 2));
            padTop = Math.Max(0, -nameY - free);
            padBot = Math.Max(0, labelH - 4 + nameY - blockH);
            rowMode = sideBySide && n > 1;
            if (rowMode)
            {
                int hg = Math.Max(0, I(Math.Max(16, Math.Round(barH * 0.8))) + gap);
                int room = I(screen.Width * 0.98) - 2 * padX - (n - 1) * hg;
                if (n * w > room) { w = I(Math.Max(150, Math.Floor((double)room / n))); barW = w; }
                hgap = hg;
                totalW = n * w + (n - 1) * hg + 2 * padX;
                totalH = blockH + padTop + padBot;
            }
            else
            {
                hgap = 0;
                totalW = w + 2 * padX;
                totalH = n * blockH + (n - 1) * vgap + padTop + padBot;
            }
            scrW = Math.Max(1, screen.Width);
            scrH = Math.Max(1, screen.Height);
            int baseX = screen.X + I((screen.Width - totalW) / 2.0);
            int baseY = screen.Y + I(screen.Height * 0.15);
            int x = baseX + I(offX * scrW);
            x = Math.Max(screen.X, Math.Min(x, screen.X + screen.Width - totalW));
            if (pmOn) offX = (double)(x - baseX) / scrW;
            int py = baseY + I(offY * scrH);
            py = Math.Max(screen.Y, Math.Min(py, screen.Y + screen.Height - blockH));
            if (pmOn) offY = (double)(py - baseY) / scrH;
            bool up = (stackMode == 2) ? ((py + blockH / 2.0) > (screen.Y + screen.Height / 2.0)) : (stackMode == 1);
            stackUp = up && !rowMode;
            int y = py - padTop;
            if (stackUp) y -= totalH - blockH - padTop - padBot;
            y = Math.Max(screen.Y, Math.Min(y, screen.Y + screen.Height - totalH));
            winX = x;
            winY = y;
            if (logSeen.Add("area:" + screen.X + "," + screen.Y + "," + screen.Width + "," + screen.Height))
                Log("Laid out the bars: game area at " + screen.X + "," + screen.Y + " size " + screen.Width + "x" + screen.Height +
                " (game window found: " + (gw != IntPtr.Zero) + "); bar " + w + "x" + barH + ", window at " + x + "," + y);
            if (form.IsHandleCreated)
            {
                string dpiNote = "bars window " + Dpi.Describe(form.Handle) + ", pinned build window " + (pinForm.IsHandleCreated ? Dpi.Describe(pinForm.Handle) : "not created yet");
                if (logSeen.Add("dpi:" + dpiNote)) Log("DPI: " + dpiNote);
            }
        }

        double Trail(string key, double frac, double startFrac, int eng)
        {
            DateTime now = DateTime.UtcNow;
            TrailState st;
            trails.TryGetValue(key, out st);
            if (st == null || (eng > 0 && st.Eng != eng))
            {
                st = new TrailState();
                st.From = frac; st.To = frac; st.Start = now; st.Eng = eng;
                if (startFrac > frac + 0.0005 && (startFrac - frac) * 100 >= trailMin)
                {
                    st.From = Math.Min(1.0, startFrac);
                    trailAnimating = true;
                }
                trails[key] = st;
                return Math.Max(st.From, frac);
            }
            double p = (now - st.Start).TotalSeconds / TrailSec;
            double pos = st.To;
            if (p < 1) { double pp = Math.Max(0.0, p); pos = st.From + (st.To - st.From) * (1 - (1 - pp) * (1 - pp)); }
            if (frac < st.To - 0.0005)
            {
                if ((st.To - frac) * 100 >= trailMin) { st.From = Math.Max(pos, frac); st.To = frac; st.Start = now; pos = st.From; }
                else if (p < 1 && st.From > st.To + 0.0005) st.To = frac;
                else { st.From = frac; st.To = frac; pos = frac; }
            }
            else if (frac > st.To + 0.0005)
            {
                st.From = frac; st.To = frac; st.Start = now; pos = frac;
            }
            if (pos > frac + 0.0005) trailAnimating = true;
            return Math.Max(pos, frac);
        }

        static Dictionary<string, int> CountIds(List<Bar> list)
        {
            Dictionary<string, int> d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (Bar b in list) { int c; d.TryGetValue(b.Id, out c); d[b.Id] = c + 1; }
            return d;
        }

        List<Bar> UpdateGhosts(List<Bar> src, bool active)
        {
            DateTime now = DateTime.UtcNow;
            src = new List<Bar>(src);
            if (!active || !deathOn)
            {
                ghosts.Clear();
            }
            else
            {
                Dictionary<string, int> oldCount = CountIds(prevSrc);
                Dictionary<string, int> newCount = CountIds(src);
                bool anyPreview = false;
                foreach (Bar b in src) if (b.Id.StartsWith("__preview", StringComparison.Ordinal)) anyPreview = true;
                if (anyPreview)
                {
                    for (int i = ghosts.Count - 1; i >= 0; i--)
                        if (ghosts[i].Bar.Id.StartsWith("__preview", StringComparison.Ordinal)) ghosts.RemoveAt(i);
                }
                foreach (string k in new List<string>(oldCount.Keys))
                {
                    int lost = oldCount[k] - Count(newCount, k);
                    if (lost <= 0) continue;
                    foreach (Bar b in prevSrc)
                    {
                        if (lost <= 0) break;
                        bool dies = b.Hp <= 0 && b.Max > 0;
                        if (string.Equals(b.Id, k, StringComparison.OrdinalIgnoreCase) && dies)
                        {
                            int slot = 0;
                            for (int j = 0; j < prevShown.Count; j++)
                                if (object.ReferenceEquals(prevShown[j], b)) { slot = j; break; }
                            Bar copy = b.Copy();
                            copy.Dying = true;
                            copy.DyingAt = now;
                            Ghost g = new Ghost(); g.Bar = copy; g.Slot = slot;
                            ghosts.Add(g);
                            lost--;
                        }
                    }
                }
            }
            for (int i = ghosts.Count - 1; i >= 0; i--)
                if ((now - ghosts[i].Bar.DyingAt).TotalSeconds >= deathSec) ghosts.RemoveAt(i);
            prevSrc = src;
            List<Bar> list = new List<Bar>(src);
            List<Ghost> sorted = new List<Ghost>(ghosts);
            for (int i = 1; i < sorted.Count; i++)
            {
                Ghost cur = sorted[i];
                int j = i - 1;
                while (j >= 0 && sorted[j].Slot > cur.Slot) { sorted[j + 1] = sorted[j]; j--; }
                sorted[j + 1] = cur;
            }
            foreach (Ghost gh in sorted)
            {
                int at = Math.Max(0, Math.Min(gh.Slot, list.Count));
                list.Insert(at, gh.Bar);
            }
            if (ghosts.Count > 0) trailAnimating = true;
            prevShown = list;
            return new List<Bar>(list);
        }

        double GlowEdge(string key, double target, bool isRage, DateTime now, bool instant)
        {
            double offPos = isRage ? 0.0 : 1.0;
            DateTime past = now.AddDays(-1);
            GlowState st;
            if (!glowStarts.TryGetValue(key, out st))
            {
                st = new GlowState(); st.From = offPos; st.To = offPos; st.T = past;
                glowStarts[key] = st;
            }
            double T = Math.Max(0.05, glowAnimSec);
            double p = Math.Min(1.0, Math.Max(0.0, (now - st.T).TotalSeconds / T));
            double cur = st.From + (st.To - st.From) * (1 - Math.Pow(1 - p, 3));
            if (instant)
            {
                st.From = target; st.To = target; st.T = past; cur = target;
            }
            else if (Math.Abs(target - st.To) > 0.000001)
            {
                bool grow = isRage ? (target > cur) : (target < cur);
                bool anim = grow ? glowAnimOn : glowAnimOut;
                if (anim) { st.From = cur; st.To = target; st.T = now; }
                else { st.From = target; st.To = target; st.T = past; cur = target; }
            }
            bool moving = ((now - st.T).TotalSeconds < T) && (Math.Abs(st.To - st.From) > 0.000001);
            if (moving) trailAnimating = true;
            if (!moving && Math.Abs(cur - offPos) < 0.000001) glowStarts.Remove(key);
            else glowUsed.Add(key);
            return cur;
        }

        static double Ux(double u, double x, double w, double s, double far, double xL, double mid, double xR)
        {
            if (u <= 0) return x - 3 * far - s;
            if (u >= 1) return x + w + 3 * far;
            if (u <= 0.5) return xL + (mid - xL) * (u / 0.5);
            return mid + (xR - mid) * ((u - 0.5) / 0.5);
        }

        GraphicsPath SweepBand(float x, float y, float w, float h, float s, float gh, int gsz, double u0, double u1)
        {
            double far = 4 * gsz + s;
            double yb = y + h + gh;
            double xL = x - far - s, mid = x + w / 2.0 - s / 2.0, xR = x + w + far;
            double b0 = Ux(u0, x, w, s, far, xL, mid, xR), b1 = Ux(u1, x, w, s, far, xL, mid, xR);
            double yt = y - far, ybb = yb + far;
            double k1 = (y + h - yt) * s / h, k2 = (ybb - y - h) * s / h;
            GraphicsPath band = new GraphicsPath();
            band.AddPolygon(new PointF[] { P(b0 + k1, yt), P(b1 + k1, yt), P(b1 - k2, ybb), P(b0 - k2, ybb) });
            return band;
        }

        void DrawStateGlow(Graphics g, float x, float y, float w, float h, float s, float gh, Color color, double u0, double u1)
        {
            if (u1 - u0 <= 0.001) return;
            int gsz = GlowSize(h);
            double gs = s * gh / h;
            double yb = y + h + gh;
            double far = 4 * gsz + s;
            using (GraphicsPath edge = new GraphicsPath())
            using (GraphicsPath bar = new GraphicsPath())
            using (GraphicsPath band = SweepBand(x, y, w, h, s, gh, gsz, u0, u1))
            using (Region region = new Region(new RectangleF((float)(x - far), (float)(y - far), (float)(w + 2 * far), (float)(yb - y + far))))
            {
                edge.AddLines(new PointF[] { P(x - gs, yb), P(x + s, y), P(x + w, y), P(x + w - s - gs, yb) });
                bar.AddPolygon(new PointF[] { P(x + s, y), P(x + w, y), P(x + w - s - gs, yb), P(x - gs, yb) });
                region.Exclude(bar);
                region.Intersect(band);
                Region oldClip = g.Clip;
                g.Clip = region;
                double per = 1 - Math.Pow(Math.Max(0.0, 1 - glowStrength), 1.0 / gsz);
                int a = Math.Min(255, I(Math.Max(1, Math.Round(255 * per * color.A / 255.0))));
                double fadeTop = y - far;
                RectangleF fadeRect = new RectangleF((float)(x - far - s), (float)fadeTop, (float)(w + 2 * far + 2 * s), (float)(yb - fadeTop + 1));
                LinearGradientBrush fade = new LinearGradientBrush(fadeRect, Color.FromArgb(a, color.R, color.G, color.B),
                    Color.FromArgb(0, color.R, color.G, color.B), LinearGradientMode.Vertical);
                Blend blend = new Blend(3);
                blend.Factors = new float[] { 0f, 0f, 1f };
                blend.Positions = new float[] { 0f, (float)Math.Min(0.99, Math.Max(0.01, (y - fadeTop) / (yb - fadeTop + 1))), 1f };
                fade.Blend = blend;
                try
                {
                    if (glowStyle == "line")
                    {
                        double lt = Math.Max(2.0, Math.Round(h * 0.09));
                        double ly = y - 2 - lt / 2;
                        double off = s * (2 + lt / 2) / h;
                        double lx0 = x + s + off, lx1 = x + w + off;
                        for (int k = 3; k >= 1; k--)
                        {
                            int ha = Math.Max(0, Math.Min(255, I(40 * glowStrength * color.A / 255.0)));
                            using (Pen halo = new Pen(Color.FromArgb(ha, color.R, color.G, color.B), (float)(lt + 3 * k)))
                            {
                                halo.StartCap = LineCap.Round;
                                halo.EndCap = LineCap.Round;
                                g.DrawLine(halo, (float)lx0, (float)ly, (float)lx1, (float)ly);
                            }
                        }
                        using (Pen pen = new Pen(color, (float)lt)) g.DrawLine(pen, (float)lx0, (float)ly, (float)lx1, (float)ly);
                    }
                    else
                    {
                        for (int k = gsz; k >= 1; k--)
                        {
                            using (Pen pen = new Pen(fade, (float)(2 * k)))
                            {
                                pen.LineJoin = LineJoin.Round;
                                g.DrawPath(pen, edge);
                            }
                        }
                    }
                }
                finally
                {
                    g.Clip = oldClip;
                    oldClip.Dispose();
                    fade.Dispose();
                }
            }
        }

        static void DrawPiece(Graphics g, Bitmap bmp, int dx, int dy, int sx, int sy, int sw, int sh, ImageAttributes ia)
        {
            if (sw <= 0 || sh <= 0) return;
            Rectangle dest = new Rectangle(dx + sx, dy + sy, sw, sh);
            if (ia != null) g.DrawImage(bmp, dest, sx, sy, sw, sh, GraphicsUnit.Pixel, ia);
            else g.DrawImage(bmp, dest, sx, sy, sw, sh, GraphicsUnit.Pixel);
        }

        void DrawGlowCached(string slot, Graphics g, float x, float y, float w, float h, float s, float gh, Color color, double u0, double u1)
        {
            if (u1 - u0 <= 0.001) return;
            int gsz = GlowSize(h);
            double lt = Math.Max(2.0, Math.Round(h * 0.09));
            int m = I(Math.Ceiling(Math.Max((double)gsz, lt + 9))) + 4;
            double gs = s * gh / h;
            int ix = I(Math.Floor(x - s - m)) - 2;
            int iy = I(Math.Floor(y - m)) - 2;
            float lx = x - ix, ly = y - iy;
            int bw = I(Math.Ceiling(lx + w + m)) + 4;
            int bh = I(Math.Ceiling(ly + h + gh)) + 4;
            string key = string.Format(Inv, "{0:0.00},{1:0.00},{2:0.00},{3:0.00},{4:0.00},{5:0.00}|{6}|{7}|{8}|{9}",
                lx, ly, w, h, s, gh, color.ToArgb(), gsz, glowStrength, glowStyle);
            CachedImage c;
            glowCache.TryGetValue(slot, out c);
            if (c == null || c.Key != key)
            {
                if (c != null) c.Bmp.Dispose();
                Bitmap gb = new Bitmap(bw, bh, PixelFormat.Format32bppPArgb);
                using (Graphics gg = Graphics.FromImage(gb))
                {
                    gg.Clear(Color.Transparent);
                    gg.SmoothingMode = SmoothingMode.AntiAlias;
                    DrawStateGlow(gg, lx, ly, w, h, s, gh, color, 0.0, 1.0);
                }
                c = new CachedImage();
                c.Key = key; c.Bmp = gb;
                c.TopH = I(Math.Ceiling(ly)) + 2;
                c.LeftW = Math.Min(bw, I(Math.Ceiling(lx + s)) + 3);
                c.RightX = Math.Max(0, I(Math.Floor(lx + w - s - gs)) - 3);
                glowCache[slot] = c;
            }
            Region oldClip = null;
            GraphicsPath band = null;
            if (!(u0 <= 0 && u1 >= 1))
            {
                band = SweepBand(x, y, w, h, s, gh, gsz, u0, u1);
                oldClip = g.Clip;
                g.SetClip(band, CombineMode.Intersect);
            }
            try
            {
                Bitmap bmp = c.Bmp;
                int restH = bmp.Height - c.TopH;
                DrawPiece(g, bmp, ix, iy, 0, 0, bmp.Width, c.TopH, null);
                DrawPiece(g, bmp, ix, iy, 0, c.TopH, c.LeftW, restH, null);
                DrawPiece(g, bmp, ix, iy, c.RightX, c.TopH, bmp.Width - c.RightX, restH, null);
            }
            finally
            {
                if (oldClip != null) { g.Clip = oldClip; oldClip.Dispose(); }
                if (band != null) band.Dispose();
            }
        }

        static double Cut(double v, double unit)
        {
            return Math.Truncate(v / unit * 10.0 + (v < 0 ? -1e-9 : 1e-9)) / 10.0;
        }

        string HealthText(double v)
        {
            CultureInfo c = CultureInfo.CurrentCulture;
            if (!condensed) return v.ToString("N0", c);
            double a = Math.Abs(v);
            if (a >= 1e9) return Cut(v, 1e9).ToString("0.#", c) + "B";
            if (a >= 1e6) return Cut(v, 1e6).ToString("0.#", c) + "M";
            if (a >= 10000) return Cut(v, 1e3).ToString("0.#", c) + "K";
            return v.ToString("N0", c);
        }

        void DrawOutlined(Graphics g, string text, Font font, float x, float y, float w, float h, StringFormat fmt, Brush brush)
        {
            int[,] d = new int[,] { { -1, 0 }, { 1, 0 }, { 0, -1 }, { 0, 1 }, { 1, 1 } };
            for (int i = 0; i < 5; i++)
                g.DrawString(text, font, outlineBrush, new RectangleF(x + d[i, 0], y + d[i, 1], w, h), fmt);
            g.DrawString(text, font, brush, new RectangleF(x, y, w, h), fmt);
        }

        void DrawTextCached(string slot, Graphics g, string text, Font font, float x, float y, float w, float h, StringFormat fmt, SolidBrush brush, double alpha)
        {
            int ix = I(Math.Floor(x)) - 2, iy = I(Math.Floor(y)) - 2;
            float fx = x - ix, fy = y - iy;
            int bw = I(Math.Ceiling(w)) + 6, bh = I(Math.Ceiling(h)) + 6;
            string key = text + "|" + font.Name + "|" + font.Size.ToString(Inv) + "|" + font.Style + "|" + fmt.Alignment + fmt.LineAlignment +
                "|" + brush.Color.ToArgb() + "|" + outlineBrush.Color.ToArgb() + "|" + string.Format(Inv, "{0:0.00},{1:0.00},{2},{3}", fx, fy, w, h);
            CachedImage c;
            textCache.TryGetValue(slot, out c);
            if (c == null || c.Key != key)
            {
                if (c != null) c.Bmp.Dispose();
                Bitmap tb = new Bitmap(bw, bh, PixelFormat.Format32bppPArgb);
                int cx = 0, cw = bw;
                using (Graphics tg = Graphics.FromImage(tb))
                {
                    tg.Clear(Color.Transparent);
                    tg.SmoothingMode = SmoothingMode.AntiAlias;
                    tg.TextRenderingHint = TextRenderingHint.AntiAlias;
                    float ny = fmt.LineAlignment == StringAlignment.Center ? CenterNudge(font) : 0f;
                    DrawOutlined(tg, text, font, fx, fy + ny, w, h, fmt, brush);
                    if (fmt.Alignment == StringAlignment.Center)
                    {
                        float tw = tg.MeasureString(text, font, new SizeF(w, h), fmt).Width;
                        cx = Math.Max(0, I(Math.Floor(fx + w / 2 - tw / 2)) - 4);
                        cw = Math.Min(bw - cx, I(Math.Ceiling(tw)) + 8);
                    }
                }
                c = new CachedImage();
                c.Key = key; c.Bmp = tb; c.Cx = cx; c.Cw = cw;
                textCache[slot] = c;
            }
            if (alpha >= 0.999)
            {
                DrawPiece(g, c.Bmp, ix, iy, c.Cx, 0, c.Cw, c.Bmp.Height, null);
            }
            else
            {
                ColorMatrix cm = new ColorMatrix();
                cm.Matrix33 = (float)Math.Max(0.0, alpha);
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetColorMatrix(cm);
                    DrawPiece(g, c.Bmp, ix, iy, c.Cx, 0, c.Cw, c.Bmp.Height, ia);
                }
            }
        }

        bool DrawParts(Graphics g, Bar b, double x, double y, double s, int h, double iw, int bi, double fade)
        {
            bool anim = false;
            DateTime now = DateTime.UtcNow;
            double ph = partH, ps = s * ph / h;
            int rows = Math.Min(2, b.Parts.Count);
            if (rows < 1) return false;
            int cols = (b.Parts.Count + rows - 1) / rows;
            if ((iw - (cols - 1) * partColGap) / cols < 4) return false;
            float fs = (float)Math.Max(7.0, Math.Round(ph * 0.68));
            if (fontPart == null || fontPartSize != fs)
            {
                if (fontPart != null) fontPart.Dispose();
                fontPart = HudBoldFont(fs);
                fontPartSize = fs;
            }
            if (partBrokeAt.Count > 500) { partBrokeAt.Clear(); partSeenWhole.Clear(); }
            int n = b.Parts.Count;
            int[] rowOf = new int[n];
            double[] offOf = new double[n], wOf = new double[n];
            if (!(partGridOn && rows == 2 && GridLayout(b.Parts, iw, rowOf, offOf, wOf)))
            {
                for (int k = 0; k < n; k++)
                {
                    int r = k / cols, c = k % cols;
                    int inRow = r == 0 ? cols : n - cols;
                    double w = (iw - (inRow - 1) * partColGap) / inRow;
                    rowOf[k] = r; offOf[k] = c * (w + partColGap); wOf[k] = w;
                }
            }
            for (int k = 0; k < n; k++)
            {
                PartInfo p = b.Parts[k];
                double cw = wOf[k];
                double cy = y + h + partGap + rowOf[k] * (ph + partGap);
                double cx = x + s - s * (cy - y) / h + offOf[k];
                PointF[] cell = new PointF[] { P(cx, cy), P(cx + cw, cy), P(cx + cw - ps, cy + ph), P(cx - ps, cy + ph) };
                string key = (b.Eng > 0 ? "e" + b.Eng.ToString(Inv) : b.Id + "#" + bi.ToString(Inv)) + "|" + p.Name;
                double flash = b.Dying || ArmourBase(p.Name) != null ? -1 : FlashTime(key, p.Broken, now);
                bool armourUp = p.HasArmour && !p.Broken && !p.ArmourBroken;
                double frac = 1.0;
                if (p.HasHp && p.Max > 0) frac = Math.Max(0.0, Math.Min(1.0, p.Hp / p.Max));
                g.FillPolygon(trackBrush, cell);
                if (flash >= 0)
                {
                    anim = true;
                    g.FillPolygon(((int)(flash / 0.15)) % 2 == 0 ? partFlashBrush : partBrokenBrush, cell);
                }
                else if (p.Broken) g.FillPolygon(partBrokenBrush, cell);
                else
                {
                    double fw = cw * frac;
                    if (fw > 0.5)
                    {
                        RectangleF rf = new RectangleF((float)(cx - ps - 1), (float)(cy - 1), (float)(fw + ps + 2), (float)(ph + 2));
                        using (LinearGradientBrush grad = new LinearGradientBrush(rf, fillTop, fillBottom, LinearGradientMode.Vertical))
                            g.FillPolygon(grad, new PointF[] { P(cx, cy), P(cx + fw, cy), P(cx + fw - ps, cy + ph), P(cx - ps, cy + ph) });
                    }
                }
                if (armourUp && armourBrush != null)
                {
                    double af = 1.0;
                    if (p.ArmourHasHp && p.ArmourMax > 0) af = Math.Max(0.0, Math.Min(1.0, p.ArmourHp / p.ArmourMax));
                    double aw = cw * af;
                    if (aw > 0.5)
                    {
                        g.FillPolygon(armourBrush, new PointF[] { P(cx, cy), P(cx + aw, cy), P(cx + aw - ps, cy + ph), P(cx - ps, cy + ph) });
                        g.FillRectangle(armourEdgeBrush, (float)cx, (float)cy, (float)aw, 2f);
                        g.FillRectangle(armourEdgeBrush, (float)(cx - ps), (float)(cy + ph - 2), (float)aw, 2f);
                        g.DrawLine(armourEdgePen, (float)(cx + aw), (float)cy, (float)(cx + aw - ps), (float)(cy + ph));
                    }
                }
                g.DrawPolygon(framePen, cell);
                if (fade <= 0.02) continue;
                string value = "";
                if (armourUp)
                {
                    if (p.ArmourHasHp && p.ArmourMax > 0) value += PartValueText(p.ArmourHp, p.ArmourMax);
                }
                else if (p.HasHp && !p.Broken) value += PartValueText(p.Hp, p.Max);
                string over = behemothNames.Part(b.Id, p.Name);
                if (over == null && (b.Id ?? "").StartsWith("__preview_", StringComparison.Ordinal)) over = behemothNames.Part(b.Id.Substring(10), p.Name);
                string baseName = PartDisplayName(over ?? SpacedName(p.Name));
                string label = baseName.ToUpperInvariant() + value;
                if (over == null && p.Leg && baseName.IndexOf("leg", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    string withLeg = (baseName + " Leg").ToUpperInvariant() + value;
                    if (g.MeasureString(withLeg, fontPart).Width <= cw + ps - 4) label = withLeg;
                }
                DrawTextCached("part#" + bi + "#" + k, g, label, fontPart, (float)(cx - ps), (float)cy, (float)(cw + ps), (float)ph,
                    centerFmt, numBrush, (p.Broken && flash < 0 ? 0.55 : 1.0) * fade);
            }
            return anim;
        }

        double FlashTime(string key, bool broken, DateTime now)
        {
            if (!broken)
            {
                partSeenWhole.Add(key);
                partBrokeAt.Remove(key);
                return -1;
            }
            DateTime at;
            if (!partBrokeAt.TryGetValue(key, out at))
            {
                at = partSeenWhole.Contains(key) ? now : DateTime.MinValue;
                partBrokeAt[key] = at;
            }
            if (at == DateTime.MinValue || !partFlashOn) return -1;
            double t = (now - at).TotalSeconds;
            if (t >= PartFlashSec) return -1;
            return t;
        }

        string PartValueText(double hp, double max)
        {
            double f = max > 0 ? Math.Max(0.0, Math.Min(1.0, hp / max)) : 1.0;
            if (partNumsOn && partPctOn) return "  " + HealthText(Math.Max(0, hp)) + " / " + HealthText(max) + "  (" + f.ToString("P0", CultureInfo.CurrentCulture) + ")";
            if (partNumsOn) return "  " + HealthText(Math.Max(0, hp)) + " / " + HealthText(max);
            if (partPctOn) return "  " + f.ToString("P0", CultureInfo.CurrentCulture);
            return "";
        }

        string PartDisplayName(string sp)
        {
            sp = sp ?? "";
            if (!partShortOn) return sp;
            string[] words = sp.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            StringBuilder sb = new StringBuilder();
            bool lastShort = false;
            foreach (string w in words)
            {
                string lw = w.ToLowerInvariant();
                string sh = lw == "front" ? "F" : lw == "back" ? "B" : lw == "rear" ? "R" : lw == "left" ? "L" : lw == "right" ? "R" : null;
                if (sh != null)
                {
                    if (sb.Length > 0 && !lastShort) sb.Append(' ');
                    sb.Append(sh);
                    lastShort = true;
                }
                else
                {
                    if (sb.Length > 0) sb.Append(' ');
                    sb.Append(w);
                    lastShort = false;
                }
            }
            return sb.ToString();
        }

        static string ArmourBase(string n)
        {
            if (string.IsNullOrEmpty(n)) return null;
            foreach (string suf in new string[] { "Armour", "Armor" })
                if (n.Length > suf.Length && n.EndsWith(suf, StringComparison.OrdinalIgnoreCase))
                    return n.Substring(0, n.Length - suf.Length).TrimEnd('_', ' ');
            return null;
        }

        List<PartInfo> MergeArmour(List<PartInfo> parts)
        {
            Dictionary<string, PartInfo> byName = new Dictionary<string, PartInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (PartInfo p in parts) if (!byName.ContainsKey(p.Name)) byName[p.Name] = p;
            List<PartInfo> outList = new List<PartInfo>();
            foreach (PartInfo p in parts)
            {
                string bn = ArmourBase(p.Name);
                PartInfo host;
                if (bn != null && bn.Length > 0 && byName.TryGetValue(bn, out host) && host != p)
                {
                    host.HasArmour = true;
                    host.ArmourHasHp = p.HasHp;
                    host.ArmourHp = p.Hp;
                    host.ArmourMax = p.Max;
                    host.ArmourBroken = p.Broken;
                    continue;
                }
                if (bn != null) continue;
                outList.Add(p);
            }
            return outList;
        }

        bool GridLayout(List<PartInfo> parts, double iw, int[] rowOf, double[] offOf, double[] wOf)
        {
            int n = parts.Count;
            int[] colOf = new int[n];
            int[] subOf = new int[n];
            int[,] cnt = new int[2, 3];
            bool mushrooms = false;
            foreach (PartInfo pp in parts) if ((pp.Name ?? "").StartsWith("Mushroom", StringComparison.OrdinalIgnoreCase)) mushrooms = true;
            bool sides = false;
            List<int> loose = new List<int>();
            for (int k = 0; k < n; k++)
            {
                string nm = (parts[k].Name ?? "").ToLowerInvariant();
                int c = nm.Contains("left") ? 0 : nm.Contains("right") ? 2 : 1;
                subOf[k] = c;
                if (nm.StartsWith("head") && c != 1) c = 1;
                if (c != 1) sides = true;
                int r = -1;
                if (nm.Contains("back") || nm.Contains("rear") || nm.Contains("hind") || nm.Contains("tail") || nm.Contains("aetherplasm")) r = 1;
                else if (nm.Contains("front") || nm.Contains("head")) r = 0;
                Match corner = Regex.Match(parts[k].Name ?? "", "(?<![A-Z])([FB])([LR])(?=[A-Z]|$)");
                if (corner.Success)
                {
                    c = corner.Groups[2].Value == "L" ? 0 : 2;
                    r = corner.Groups[1].Value == "F" ? 0 : 1;
                    if (c != 1) sides = true;
                }
                if (mushrooms)
                {
                    if (nm.StartsWith("mushroom")) { r = 0; c = 1; }
                    else if (nm.StartsWith("front")) r = 1;
                }
                colOf[k] = c;
                rowOf[k] = r;
                if (c != 1) subOf[k] = (nm.EndsWith("vent") ? 1 : 0) == (c == 0 ? 1 : 0) ? 2 : 0;
                if (r < 0) loose.Add(k); else cnt[r, c]++;
            }
            if (!sides) return false;
            foreach (int k in loose)
            {
                int c = colOf[k];
                int r = cnt[1, c] < cnt[0, c] ? 1 : 0;
                rowOf[k] = r;
                cnt[r, c]++;
            }
            if (cnt[0, 0] + cnt[0, 1] + cnt[0, 2] == 0 || cnt[1, 0] + cnt[1, 1] + cnt[1, 2] == 0) return false;
            double[,] grpW = new double[2, 3];
            double[,] colX = new double[2, 3];
            for (int r = 0; r < 2; r++)
            {
                int side = Math.Max(cnt[r, 0], cnt[r, 2]);
                int[] slots = new int[] { cnt[r, 0] > 0 ? side : 0, cnt[r, 1], cnt[r, 2] > 0 ? side : 0 };
                int total = slots[0] + slots[1] + slots[2];
                double unit = (iw - (total - 1) * partColGap) / total;
                double xx = 0;
                for (int c = 0; c < 3; c++)
                {
                    if (slots[c] == 0) continue;
                    grpW[r, c] = slots[c] * unit + (slots[c] - 1) * partColGap;
                    colX[r, c] = xx;
                    xx += grpW[r, c] + partColGap;
                }
            }
            int[,] seen = new int[2, 3];
            for (int pass = 0; pass < 3; pass++)
            for (int k = 0; k < n; k++)
            {
                if (subOf[k] != pass) continue;
                int r = rowOf[k], c = colOf[k], m = cnt[r, c];
                double w = (grpW[r, c] - (m - 1) * partColGap) / m;
                if (w < 4) return false;
                offOf[k] = colX[r, c] + seen[r, c] * (w + partColGap);
                wOf[k] = w;
                seen[r, c]++;
            }
            return true;
        }

        static string SpacedName(string n)
        {
            if (string.IsNullOrEmpty(n)) return n;
            StringBuilder sb = new StringBuilder(n.Length + 4);
            for (int i = 0; i < n.Length; i++)
            {
                char ch = n[i];
                if (i > 0 && char.IsUpper(ch) && n[i - 1] != ' ' && (!char.IsUpper(n[i - 1]) || (i + 1 < n.Length && char.IsLower(n[i + 1])))) sb.Append(' ');
                sb.Append(ch);
            }
            return sb.ToString();
        }

        static PointF[] Slanted(double x, double y, double s, double len, double h)
        {
            return new PointF[] { P(x + s, y), P(x + s + len, y), P(x + len, y + h), P(x, y + h) };
        }

        void RenderBars() { RenderBars(false); }

        void RenderBars(bool partial)
        {
            RenderCore(partial);
            if (clock != null) clock.Running = trailAnimating;
        }

        void RenderCore(bool partial)
        {
            trailAnimating = false;
            Dictionary<string, int> trailSeen = frameTrailSeen;
            Dictionary<string, int> glowSeen = frameGlowSeen;
            trailSeen.Clear();
            glowSeen.Clear();
            glowUsed.Clear();
            trailUsed.Clear();
            DateTime gNow = DateTime.UtcNow;
            List<Bar> list = bars;
            int n = list.Count;
            int w = barW, h = barH, lh = labelH, cap = capH;
            double[] bx = new double[n], by = new double[n];
            Rectangle[] boxes = new Rectangle[n];
            int pv = ((rageOn || aetherOn) ? GlowSize(h) : 0) + 3;
            for (int i = 0; i < n; i++)
            {
                if (rowMode) { bx[i] = padX + i * (w + hgap); by[i] = padTop; }
                else { bx[i] = padX; int slot = stackUp ? n - 1 - i : i; by[i] = padTop + slot * (blockH + vgap); }
                boxes[i] = Rectangle.FromLTRB(I(Math.Floor(bx[i] - padX)) - 1, I(Math.Floor(by[i] + Math.Min(0, nameY))) - pv,
                    I(Math.Ceiling(bx[i] + w + padX)) + 1, I(Math.Ceiling(by[i] + Math.Max(blockH, labelH - 4 + nameY))) + pv);
            }
            bool part = partial && object.ReferenceEquals(list, lastAnimBars) && lastAnim.Length == n &&
                totalW == lastCanvasW && totalH == lastCanvasH && winX == lastWinX && winY == lastWinY;
            Rectangle dirty = Rectangle.Empty;
            if (part)
            {
                for (int i = 0; i < n; i++)
                    if (lastAnim[i]) dirty = dirty.IsEmpty ? boxes[i] : Rectangle.Union(dirty, boxes[i]);
                dirty.Intersect(new Rectangle(0, 0, Math.Max(1, totalW), Math.Max(1, totalH)));
                if (dirty.Width <= 0 || dirty.Height <= 0) part = false;
            }
            bool[] anim = new bool[n];
            bool anyAnim = false;
            Bitmap bmp = form.Canvas(totalW, totalH);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                if (part)
                {
                    g.SetClip(dirty);
                    g.CompositingMode = CompositingMode.SourceCopy;
                    using (SolidBrush clr = new SolidBrush(Color.Transparent)) g.FillRectangle(clr, dirty);
                    g.CompositingMode = CompositingMode.SourceOver;
                }
                else g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                for (int i = 0; i < n; i++)
                {
                    if (i > 0) { anim[i - 1] = trailAnimating; anyAnim |= trailAnimating; }
                    trailAnimating = false;
                    Bar b = list[i];
                    double x0 = bx[i], top0 = by[i];
                    if (part && !boxes[i].IntersectsWith(dirty))
                    {
                        if (!b.Dying)
                        {
                            int c0; glowSeen.TryGetValue(b.Id, out c0); glowSeen[b.Id] = c0 + 1;
                            if (trailOn && trailBrush != null) { int c1; trailSeen.TryGetValue(b.Id, out c1); trailSeen[b.Id] = c1 + 1; }
                        }
                        continue;
                    }
                    double x = x0, bw = w, fade = 1.0;
                    if (b.Dying)
                    {
                        double dp = (DateTime.UtcNow - b.DyingAt).TotalSeconds / Math.Max(0.05, deathSec);
                        if (dp >= 1) continue;
                        trailAnimating = true;
                        dp = Math.Max(0.0, dp);
                        double ease = dp * dp * (3 - 2 * dp);
                        bw = w * (1 - ease);
                        x = x0 + (w - bw) / 2;
                        fade = Math.Max(0.0, 1 - dp / 0.6);
                        if (bw < 1) continue;
                    }
                    double y = top0 + lh;
                    double max = b.Max;
                    double hp = Math.Max(0.0, b.Hp);
                    double frac = 0.0;
                    if (max > 0) frac = Math.Min(1.0, hp / max);

                    double s = Math.Min(slant * h, bw / 3.0);
                    double iw = bw - s;
                    PointF[] outline = Slanted(x, y, s, bw - s, h);
                    bool rgOn = rageOn && b.Rage == 1 && hp > 0;
                    bool aeOn = aetherOn && b.Aether == 1 && hp > 0;
                    double gh0 = capH;
                    if (sgOn && b.SgMax > 0) gh0 += sgH;
                    int pRows = partBarsOn ? Math.Min(2, b.Parts.Count) : 0;
                    double pTot = pRows * (partH + partGap);
                    gh0 += pTot;

                    string gk = b.Id;
                    int go;
                    glowSeen.TryGetValue(gk, out go);
                    glowSeen[gk] = go + 1;
                    gk = (b.HasEng && b.Eng > 0) ? "e" + b.Eng.ToString(Inv) : gk + "#" + go;
                    double tR = 0.0; if (rgOn) { tR = 1.0; if (aeOn) tR = 0.5; }
                    double tA = 1.0; if (aeOn) { tA = 0.0; if (rgOn) tA = 0.5; }
                    double fr = GlowEdge(gk + "|rage", tR, true, gNow, hp <= 0);
                    double fa = GlowEdge(gk + "|aether", tA, false, gNow, hp <= 0);
                    DrawGlowCached("rage#" + i, g, (float)x, (float)y, (float)bw, h, (float)s, (float)gh0, rageColor, 0.0, Math.Min(fr, fa));
                    DrawGlowCached("aether#" + i, g, (float)x, (float)y, (float)bw, h, (float)s, (float)gh0, aetherColor, fa, 1.0);

                    using (GraphicsPath path = new GraphicsPath())
                    {
                        path.AddPolygon(outline);
                        g.SetClip(path, CombineMode.Intersect);
                        g.FillPolygon(trackBrush, outline);
                        double fw = iw * frac;
                        if (trailOn && trailBrush != null)
                        {
                            string idk = b.Id;
                            int occ;
                            trailSeen.TryGetValue(idk, out occ);
                            trailSeen[idk] = occ + 1;
                            double sf = 0.0;
                            if (b.HasFrom && max > 0) sf = b.From / max;
                            int eng = b.HasEng ? b.Eng : 0;
                            string tkey = eng > 0 ? "e" + eng.ToString(Inv) : idk + "#" + occ;
                            trailUsed.Add(tkey);
                            double tw = iw * Trail(tkey, frac, sf, eng);
                            if (tw > fw + 0.5) g.FillPolygon(trailBrush, Slanted(x, y, s, tw, h));
                        }
                        if (fw > 0.5)
                        {
                            RectangleF rectF = new RectangleF((float)x, (float)y, (float)(fw + s + 1), h);
                            using (LinearGradientBrush grad = new LinearGradientBrush(rectF, fillTop, fillBottom, LinearGradientMode.Vertical))
                                g.FillPolygon(grad, Slanted(x, y, s, fw, h));
                        }
                        if (quarterOn)
                        {
                            foreach (double t in new double[] { 0.25, 0.5, 0.75 })
                                g.DrawLine(tickPen, (float)(x + s + iw * t), (float)(y + 1), (float)(x + iw * t), (float)(y + h - 1));
                        }
                        double sh = b.Shield, shMax = b.ShieldMax;
                        if (sh > 0 && shMax > 0)
                        {
                            double sw = iw * Math.Min(1.0, sh / shMax);
                            if (sw > 1)
                            {
                                g.FillPolygon(shieldBrush, Slanted(x, y, s, sw, h));
                                g.FillRectangle(shieldEdgeBrush, (float)(x + s), (float)y, (float)sw, 2f);
                                g.FillRectangle(shieldEdgeBrush, (float)x, (float)(y + h - 2), (float)sw, 2f);
                                g.DrawLine(shieldEdgePen, (float)(x + s + sw), (float)y, (float)(x + sw), (float)(y + h));
                            }
                        }
                        if (part) g.SetClip(dirty); else g.ResetClip();
                    }

                    if (pRows > 0 && DrawParts(g, b, x, y, s, h, iw, i, fade)) trailAnimating = true;

                    double sgMax = b.SgMax;
                    bool hasSg = sgOn && sgMax > 0;
                    double gh = 0;
                    if (hasSg)
                    {
                        double sgFrac = Math.Max(0.0, Math.Min(1.0, b.SgFill));
                        double gy = y + h + pTot;
                        double sx = x - s * pTot / h;
                        gh = sgH;
                        double gs = s * gh / h;
                        g.FillPolygon(sgTrackBrush, new PointF[] { P(sx, gy), P(sx + iw, gy), P(sx + iw - gs, gy + gh), P(sx - gs, gy + gh) });
                        double gfw = iw * sgFrac;
                        if (gfw > 0.5)
                        {
                            RectangleF gRect = new RectangleF((float)(sx - gs - 1), (float)(gy - 1), (float)(gfw + gs + 2), (float)(gh + 2));
                            using (LinearGradientBrush gGrad = new LinearGradientBrush(gRect, sgTop, sgBottom, LinearGradientMode.Vertical))
                                g.FillPolygon(gGrad, new PointF[] { P(sx, gy), P(sx + gfw, gy), P(sx + gfw - gs, gy + gh), P(sx - gs, gy + gh) });
                        }
                        g.DrawLine(sgEdgePen, (float)(sx - gs), (float)(gy + gh), (float)(sx + iw - gs), (float)(gy + gh));
                    }

                    g.DrawPolygon(framePen, outline);
                    if (hasSg && divOn)
                    {
                        float dw = (float)AutoNum("divider_thickness", h);
                        if (divThick > 0) dw = (float)divThick;
                        double dsx = x - s * pTot / h;
                        using (Pen divPen = new Pen(divColor, dw))
                            g.DrawLine(divPen, (float)dsx, (float)(y + h + pTot), (float)(dsx + iw), (float)(y + h + pTot));
                    }
                    double dxe = s * cap / h;
                    double dxb = s * (gh + pTot + cap) / h;
                    g.DrawLine(capPen, (float)(x + s + dxe), (float)(y - cap), (float)(x - dxb), (float)(y + h + pTot + gh + cap));
                    g.DrawLine(capPen, (float)(x + bw + dxe), (float)(y - cap), (float)(x + bw - s - dxb), (float)(y + h + pTot + gh + cap));

                    string id = b.Id.ToLowerInvariant();
                    string name = b.Name;
                    string mapped = behemothNames.Name(id);
                    if (!string.IsNullOrEmpty(mapped)) name = mapped;
                    string nums;
                    if (showNums && showPct) nums = HealthText(hp) + " / " + HealthText(max) + string.Format(CultureInfo.CurrentCulture, "  ({0:P0})", frac);
                    else if (showNums) nums = HealthText(hp) + " / " + HealthText(max);
                    else if (showPct) nums = string.Format(CultureInfo.CurrentCulture, "{0:P0}", frac);
                    else nums = "";

                    if (fade > 0.02)
                    {
                        double nx = x0, nw = w;
                        if (nameFmt.Alignment != StringAlignment.Center)
                        {
                            double topSlant = Math.Min(slant * h, w / 3.0);
                            nx = x0 + topSlant + 2;
                            nw = w - topSlant - 4;
                        }
                        DrawTextCached("name#" + i, g, name.ToUpperInvariant(), fontName, (float)nx, (float)(top0 + nameY), (float)nw, lh - 4, nameFmt, nameBrush, fade);
                        if (nums != "") DrawTextCached("nums#" + i, g, nums, fontNums, (float)x0, (float)y, w, h, centerFmt, numBrush, fade);
                    }
                }
                if (n > 0) { anim[n - 1] = trailAnimating; anyAnim |= trailAnimating; }
                trailAnimating = anyAnim;
                if (!part)
                {
                    foreach (string k in new List<string>(glowStarts.Keys))
                        if (!glowUsed.Contains(k)) glowStarts.Remove(k);
                    foreach (string k in new List<string>(trails.Keys))
                        if (!trailUsed.Contains(k)) trails.Remove(k);
                }
            }
            lastAnim = anim; lastAnimBars = list;
            lastCanvasW = totalW; lastCanvasH = totalH; lastWinX = winX; lastWinY = winY;
            if (!(part && form.Present(winX, winY, dirty))) form.Present(winX, winY);
        }

        string Setting(string key, string def)
        {
            return settings.Get(key) ?? def;
        }

        string Setting(string key)
        {
            return settings.Get(key) ?? SettingSchema.Find(key).Def;
        }

        double Num(string key)
        {
            SettingDef d = SettingSchema.Find(key);
            string s = Setting(key).Trim();
            if (d.Auto && string.Equals(s, "auto", StringComparison.OrdinalIgnoreCase)) return -1;
            double v;
            if (double.TryParse(s, NumberStyles.Float, Inv, out v) && !double.IsNaN(v)) return Math.Max(d.Min, Math.Min(d.Max, v));
            LogOnce("badnum:" + key + "=" + s, "settings.ini: \"" + key + " = " + s + "\" isn't a number, using " + d.Def);
            return d.Def == "auto" ? -1 : double.Parse(d.Def, Inv);
        }

        bool OnOff(string key)
        {
            string s = Setting(key).Trim().ToLowerInvariant();
            if (s == "on" || s == "true" || s == "yes" || s == "1") return true;
            if (s == "off" || s == "false" || s == "no" || s == "0") return false;
            string def = SettingSchema.Find(key).Def;
            LogOnce("badbool:" + key + "=" + s, "settings.ini: \"" + key + " = " + s + "\" should be true or false, using " + def);
            return def == "true";
        }

        string Choice(string key)
        {
            SettingDef d = SettingSchema.Find(key);
            string raw = Setting(key).Trim().ToLowerInvariant();
            string v = SettingSchema.Normalize(d, raw);
            if (d.Key == "stack_upward" ? v == "auto" && raw != "auto" : v != raw)
                LogOnce("badchoice:" + key + "=" + raw, "settings.ini: \"" + key + " = " + raw + "\" should be " + string.Join(", ", d.Values) + ", using " + d.Def);
            return v;
        }

        internal static Color? ParseColor(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            string t = s.Trim();
            Match m = HexColor.Match(t);
            if (m.Success)
            {
                string h = m.Groups[1].Value;
                return Color.FromArgb(255, Convert.ToInt32(h.Substring(0, 2), 16), Convert.ToInt32(h.Substring(2, 2), 16), Convert.ToInt32(h.Substring(4, 2), 16));
            }
            m = RgbColor.Match(t);
            if (m.Success)
            {
                int r = int.Parse(m.Groups[1].Value, Inv), g = int.Parse(m.Groups[2].Value, Inv), b = int.Parse(m.Groups[3].Value, Inv);
                if (r <= 255 && g <= 255 && b <= 255) return Color.FromArgb(255, r, g, b);
            }
            return null;
        }

        Color ColorSetting(string key)
        {
            string text = Setting(key);
            Color? c = ParseColor(text);
            if (c.HasValue) return c.Value;
            string def = SettingSchema.Find(key).Def;
            LogOnce("badcolor:" + key + text, "settings.ini: \"" + key + " = " + text + "\" isn't a color (use #rrggbb or r, g, b), using " + def);
            return ParseColor(def).Value;
        }

        void LoadSettings()
        {
            try
            {
                string stamp = "missing";
                if (File.Exists(settingsFile)) stamp = settingsFile + "|" + File.GetLastWriteTimeUtc(settingsFile).Ticks;
                if (settingsStamp == stamp) return;
                if (stamp == "missing") LogOnce("nosettings", "Could not find settings.ini, using defaults");
                settings.Load();
                settingsStamp = stamp;
                ApplySettings();
                lastSig = "";
            }
            catch (Exception e) { LogOnce("settingsRead:" + e.Message, "Something went wrong reading settings.ini: " + e.Message); }
        }

        void ApplySettings()
        {
            hudK = HudScale(GameRect());
            try
            {
                SetLogging(OnOff("overlay_log"));
                cfgBarH = I(BaseBarH * hudK);
                capH = Math.Max(3, I(3 * hudK));
                framePen.Width = (float)hudK;
                tickPen.Width = (float)hudK;
                capPen.Width = (float)(2.5 * hudK);
                shieldEdgePen.Width = (float)(2 * hudK);
                sgEdgePen.Width = (float)hudK;
                barH = I(Math.Max(12 * hudK, Math.Min(150 * hudK, Math.Round(cfgBarH * mulH))));
                gap = I(Num("gap") * hudK);
                slant = Num("slant");
                nameDrop = -I(Num("name_offset") * hudK);
                sgOn = OnOff("stagger_bar");
                partBarsOn = OnOff("part_bars");
                partFlashOn = OnOff("part_flash");
                partNumsOn = OnOff("part_numbers");
                partPctOn = OnOff("part_percent");
                partShortOn = OnOff("part_short_names");
                partGridOn = Choice("part_layout") != "even";
                cfgPartH = I(Num("part_bar_height"));
                if (cfgPartH > 0) cfgPartH = I(cfgPartH * hudK);
                barsOn = OnOff("health_bars");
                settingsPreviewOn = OnOff("settings_preview");
                showNums = OnOff("health_numbers");
                showPct = OnOff("health_percent");

                Color hc = ColorSetting("health_color");
                fillTop = Color.FromArgb(240, hc.R, hc.G, hc.B);
                if (hc.R == 196 && hc.G == 40 && hc.B == 36) fillBottom = Color.FromArgb(240, 128, 18, 18);
                else fillBottom = Color.FromArgb(240, I(hc.R * 0.62), I(hc.G * 0.62), I(hc.B * 0.62));

                condensed = Choice("number_format") == "condensed";

                string na = Choice("name_align");
                if (na == "left") nameFmt.Alignment = StringAlignment.Near;
                else if (na == "right") nameFmt.Alignment = StringAlignment.Far;
                else nameFmt.Alignment = StringAlignment.Center;
                sideBySide = OnOff("side_by_side");
                string su = Choice("stack_upward");
                stackMode = su == "true" ? 1 : su == "false" ? 0 : 2;

                SettingsWindow.ApplyTheme(Setting("theme_color"));
                trailOn = OnOff("damage_trail");
                trailMin = Num("damage_trail_min");
                Color tc = ColorSetting("damage_trail_color");
                SolidBrush oldTb = trailBrush;
                trailBrush = new SolidBrush(tc);
                if (oldTb != null) oldTb.Dispose();

                deathOn = OnOff("death_shrink");
                deathSec = Num("death_shrink_seconds");

                SolidBrush oldName = nameBrush, oldNum = numBrush;
                nameBrush = new SolidBrush(ColorSetting("name_color"));
                numBrush = new SolidBrush(ColorSetting("number_color"));
                if (oldName != null) oldName.Dispose();
                if (oldNum != null) oldNum.Dispose();

                Color ac = ColorSetting("part_armour_color");
                Color acLight = Color.FromArgb(ac.R + (255 - ac.R) * 45 / 100, ac.G + (255 - ac.G) * 45 / 100, ac.B + (255 - ac.B) * 45 / 100);
                SolidBrush oldAb = armourBrush, oldAe = armourEdgeBrush;
                Pen oldAp = armourEdgePen;
                armourBrush = new SolidBrush(Color.FromArgb(75, ac.R, ac.G, ac.B));
                armourEdgeBrush = new SolidBrush(Color.FromArgb(235, acLight.R, acLight.G, acLight.B));
                armourEdgePen = new Pen(Color.FromArgb(235, acLight.R, acLight.G, acLight.B), (float)(2 * hudK));
                if (oldAb != null) oldAb.Dispose();
                if (oldAe != null) oldAe.Dispose();
                if (oldAp != null) oldAp.Dispose();

                Color sc = ColorSetting("stagger_color");
                sgTop = sc;
                sgBottom = sc;

                quarterOn = OnOff("quarter_marks");
                rageOn = OnOff("enrage_glow");
                glowSize = I(Num("glow_size"));
                if (glowSize > 0) glowSize = I(glowSize * hudK);
                glowStrength = Num("glow_strength");
                glowAnimOn = OnOff("glow_animation");
                glowAnimSec = Num("glow_animation_seconds");
                glowAnimOut = OnOff("glow_animation_out");
                glowStyle = Choice("glow_style");
                lingerSec = Num("dead_bar_seconds");
                maxBars = int.Parse(Choice("max_bars"), Inv);
                aetherOn = OnOff("aether_glow");
                rageColor = ColorSetting("enrage_glow_color");
                aetherColor = ColorSetting("aether_glow_color");
                divOn = OnOff("divider");
                divColor = ColorSetting("divider_color");
                divThick = Num("divider_thickness");
                if (divThick > 0) divThick *= hudK;

                animFps = Choice("animation_fps") == "30" ? 30 : 60;
                if (clock != null) clock.Fps = animFps;

                string gp = Setting("game_process", "");
                if (gp.Trim() != "")
                {
                    List<string> procs = new List<string>();
                    foreach (string p in gp.Split(',')) if (p.Trim() != "") procs.Add(p.Trim());
                    SetGameProcs(procs.ToArray());
                }
                else SetGameProcs(opt.GameProcess);

                pmKey = KeySetting("preview_mode_key");
                settingsKey = KeySetting("settings_key");
                clearKey = KeySetting("clear_key");
                mvUp = KeySetting("move_up_key");
                mvDown = KeySetting("move_down_key");
                mvLeft = KeySetting("move_left_key");
                mvRight = KeySetting("move_right_key");
                mvReset = KeySetting("reset_position_key");
                szUp = KeySetting("taller_key");
                szDown = KeySetting("shorter_key");
                szLeft = KeySetting("narrower_key");
                szRight = KeySetting("wider_key");
                szReset = KeySetting("reset_size_key");
                pinPos = Choice("pinned_build_position");

                UpdateFonts();
                tweakPaks.Apply(OnOff);
                Log("Settings loaded: scale " + hudK.ToString("0.00", Inv) + ", height " + barH +
                    ", fonts " + curName.ToString(Inv) + "/" + curNum.ToString(Inv) + ", stagger " + sgOn + " " +
                    string.Format("#{0:x2}{1:x2}{2:x2}", sgTop.R, sgTop.G, sgTop.B) + ", animation " + animFps + " fps");
            }
            catch (Exception e) { LogError("settings", e); }
        }

        void FinishTweakPaks()
        {
            Func<string, bool> want = OnOff;
            try { if (File.Exists(settingsFile)) settings.Load(); }
            catch (Exception e) { LogError("settings", e); want = null; }
            bool gameUp = false;
            try { gameUp = gameProc != null && !gameProc.HasExited; } catch { }
            tweakPaks.Finish(want, gameUp);
        }

        void LoadPosition()
        {
            try
            {
                Dictionary<string, object> j = UiState.Read();
                if (!j.ContainsKey("offX")) return;
                offX = Math.Max(-1.0, Math.Min(1.0, Json.Num(j, "offX")));
                offY = Math.Max(-1.0, Math.Min(1.0, Json.Num(j, "offY")));
                double mw = Json.Num(j, "mulW"), mh = Json.Num(j, "mulH");
                if (mw != 0) mulW = Math.Max(0.3, Math.Min(3.0, mw));
                if (mh != 0) mulH = Math.Max(0.3, Math.Min(4.0, mh));
                int ww = (int)Json.Num(j, "winW"), wh = (int)Json.Num(j, "winH");
                if (ww > 0 && wh > 0) winBounds = new Rectangle((int)Json.Num(j, "winX"), (int)Json.Num(j, "winY"), ww, wh);
                winRefWorkAreaH = (int)Json.Num(j, "winRefWorkAreaH");
                winRefDpi = (int)Json.Num(j, "winRefDpi");
            }
            catch (Exception fail) { Diag.Fail("reading the bar position from ui-state.json", fail); }
        }

        void SavePosition()
        {
            try
            {
                double ox = Math.Round(offX, 5), oy = Math.Round(offY, 5), mw = Math.Round(mulW, 4), mh = Math.Round(mulH, 4);
                Rectangle wb = winBounds;
                int refH = winRefWorkAreaH, refDpi = winRefDpi;
                UiState.Update(delegate(Dictionary<string, object> j)
                {
                    j["offX"] = ox;
                    j["offY"] = oy;
                    j["mulW"] = mw;
                    j["mulH"] = mh;
                    bool hasWin = wb.Width > 0 && wb.Height > 0;
                    if (hasWin)
                    {
                        j["winX"] = (double)wb.X;
                        j["winY"] = (double)wb.Y;
                        j["winW"] = (double)wb.Width;
                        j["winH"] = (double)wb.Height;
                    }
                    else
                    {
                        j.Remove("winX");
                        j.Remove("winY");
                        j.Remove("winW");
                        j.Remove("winH");
                    }
                    if (hasWin && refH > 0) j["winRefWorkAreaH"] = (double)refH;
                    else j.Remove("winRefWorkAreaH");
                    if (hasWin && refDpi > 0) j["winRefDpi"] = (double)refDpi;
                    else j.Remove("winRefDpi");
                });
            }
            catch (Exception fail) { Diag.Fail("saving the bar position to ui-state.json", fail); }
        }

        internal static KeySpec ParseKey(string text)
        {
            int vk = 0;
            KeySpec k = new KeySpec();
            try
            {
                string keyName = null;
                foreach (string part in text.Split('+'))
                {
                    switch (part.Trim().ToLowerInvariant())
                    {
                        case "ctrl": k.Mods.Add(0x11); break;
                        case "alt": k.Mods.Add(0x12); break;
                        case "shift": k.Mods.Add(0x10); break;
                        default: keyName = part.Trim(); break;
                    }
                }
                if (keyName != null && Regex.IsMatch(keyName, "^[0-9]$")) keyName = "D" + keyName;
                if (!string.IsNullOrEmpty(keyName) && !Regex.IsMatch(keyName, "^[0-9]+$"))
                    vk = (int)(Keys)Enum.Parse(typeof(Keys), keyName, true);
            }
            catch { vk = 0; }
            if (vk <= 0 || vk > 254) return null;
            k.Vk = vk;
            k.Text = text;
            return k;
        }

        KeySpec KeySetting(string name)
        {
            string def = SettingSchema.Find(name).Def;
            string t = Setting(name).Trim();
            KeySpec k = ParseKey(t);
            if (k == null)
            {
                LogOnce("badkey:" + name + t, "settings.ini: \"" + name + " = " + t + "\" isn't a key, using " + def);
                k = ParseKey(def);
            }
            return k;
        }

        static bool KeyDown(KeySpec k)
        {
            if (k == null) return false;
            if (!Native.Down(k.Vk)) return false;
            bool plain = k.Mods.Count == 0;
            foreach (int m in new int[] { 0x11, 0x12, 0x10 })
            {
                if (plain && m == 0x10) continue;
                if (k.Mods.Contains(m) != Native.Down(m)) return false;
            }
            return true;
        }

        bool SettingsShown()
        {
            return settingsWin != null && !settingsWin.IsDisposed && settingsWin.Visible;
        }

        bool SettingsPreview()
        {
            return settingsPreviewOn && SettingsInFront() && settingsWin.OnBarPage;
        }

        bool SettingsInFront()
        {
            return SettingsShown() && fgPid == myPid;
        }

        void SettingsBoundsChanged(Rectangle r)
        {
            winBounds = r;
            winRefWorkAreaH = Screen.FromRectangle(r).WorkingArea.Height;
            winRefDpi = settingsWin != null && !settingsWin.IsDisposed && settingsWin.IsHandleCreated ? Dpi.DpiOf(settingsWin.Handle) : Ui.MonitorDpi;
            SavePosition();
        }

        void OpenSettings(string page = null)
        {
            try
            {
                if (pmOn) { pmOn = false; Log("move mode off"); }
                if (!SettingsShown())
                {
                    pmRage = false; pmAether = false; pmDead = false; pmHp = new double[] { 1.0, 1.0, 1.0, 1.0 };
                    pmReviveAt = DateTime.MaxValue;
                }
                Rectangle previewArea = Rectangle.Empty;
                if (winBounds.Width <= 0 && !SettingsShown() && !form.Visible && settingsPreviewOn)
                {
                    partRowsNow = PartRows(PreviewBars());
                    UpdateLayout(2);
                    previewArea = new Rectangle(winX, winY, totalW, totalH);
                }
                if (settingsWin == null || settingsWin.IsDisposed)
                {
                    Rectangle tgt = winBounds.Width > 0 ? winBounds : !previewArea.IsEmpty ? previewArea : new Rectangle(Control.MousePosition, new Size(1, 1));
                    Ui.Init(Dpi.DpiAt(tgt), Screen.FromRectangle(tgt).WorkingArea.Height);
                    settingsWin = new SettingsWindow(settingsFile, new Action(ReloadSettingsNow), new Action(ResetPosition), new Action<string>(PreviewFromSettings));
                    settingsWin.Log = Log;
                    settingsWin.BarPosition = BarPositionNow;
                    settingsWin.ApplyBarPosition = ApplyBarPosition;
                    settingsWin.ApplySavedBounds(winBounds, winRefWorkAreaH, winRefDpi);
                    settingsWin.BoundsChanged = SettingsBoundsChanged;
                    settingsWin.DpiRebuild = RebuildSettingsForDpi;
                }
                if (Dpi.PerMonitor && settingsWin.StartPosition == FormStartPosition.Manual)
                {
                    int at = Dpi.DpiAt(settingsWin.Bounds);
                    if (at != settingsWin.BuiltDpi) RebuildSettings(at);
                }
                settingsWin.BringUp();
                if (page != null) settingsWin.ShowPage(page);
                Log("Opened the settings window at " + Dpi.DpiOf(settingsWin.Handle) + " DPI (built for " + settingsWin.BuiltDpi + ", scale " + Ui.K.ToString("0.00", Inv) + ")");
            }
            catch (Exception e) { LogError("settings window", e); }
        }

        void RebuildSettingsForDpi()
        {
            if (settingsWin == null || settingsWin.IsDisposed) return;
            RebuildSettings(Dpi.DpiOf(settingsWin.Handle));
        }

        void RebuildSettings(int dpi)
        {
            SettingsWindow old = settingsWin;
            if (old == null || old.IsDisposed) return;
            try
            {
                int was = old.BuiltDpi;
                bool shown = old.Visible;
                bool maxed = old.WindowState == FormWindowState.Maximized;
                Rectangle b = old.WindowState == FormWindowState.Normal ? old.Bounds : old.RestoreBounds;
                double oldK = Ui.K, sw = old.SuggestW, sh = old.SuggestH;
                SettingsWindow.ViewState view = old.CaptureView();
                old.BoundsChanged = null;
                old.DpiRebuild = null;
                settingsWin = null;
                old.Dispose();
                int waH = Screen.FromRectangle(b).WorkingArea.Height;
                Ui.Init(dpi, waH);
                SettingsWindow w = new SettingsWindow(settingsFile, new Action(ReloadSettingsNow), new Action(ResetPosition), new Action<string>(PreviewFromSettings));
                w.Log = Log;
                w.BarPosition = BarPositionNow;
                w.ApplyBarPosition = ApplyBarPosition;
                w.PlaceAt(b);
                if (!maxed && sw > 0 && sh > 0 && oldK > 0)
                {
                    double f = Ui.K / oldK;
                    Size sz = new Size(I(b.Width / sw * f), I(b.Height / sh * f));
                    w.ApplySavedBounds(new Rectangle(b.Location, sz), waH, dpi);
                }
                w.RestoreView(view);
                w.BoundsChanged = SettingsBoundsChanged;
                w.DpiRebuild = RebuildSettingsForDpi;
                settingsWin = w;
                if (maxed) w.WindowState = FormWindowState.Maximized;
                if (shown) w.BringUp();
                Log("Rebuilt the settings window for " + dpi + " DPI (was " + was + "), scale " + Ui.K.ToString("0.00", Inv) + ", size " + b.Width + "x" + b.Height + " to " + w.Width + "x" + w.Height);
                if (shown) SettingsBoundsChanged(maxed ? b : w.Bounds);
            }
            catch (Exception e) { LogError("rebuilding the settings window", e); }
        }

        void PreviewAction(string what)
        {
            switch (what)
            {
                case "rage": pmRage = !pmRage; break;
                case "aether": pmAether = !pmAether; break;
                case "partbreak": pmPartBreakAt = DateTime.UtcNow; break;
                case "hit":
                    if (pmDead) { pmDead = false; pmHp = new double[] { 1.0, 1.0, 1.0, 1.0 }; pmReviveAt = DateTime.MaxValue; }
                    for (int ti = 0; ti < pmHp.Length; ti++)
                    {
                        if (pmHp[ti] < 0.25) pmHp[ti] = 1.0;
                        else pmHp[ti] = Math.Max(0.05, pmHp[ti] - 0.15);
                    }
                    break;
                case "death":
                    if (pmDead) { pmDead = false; pmHp = new double[] { 1.0, 1.0, 1.0, 1.0 }; pmReviveAt = DateTime.MaxValue; }
                    else
                    {
                        pmDead = true;
                        pmDeadAt = DateTime.UtcNow;
                        pmReviveAt = pmDeadAt.AddSeconds(lingerSec + deathSec + 0.8);
                    }
                    break;
            }
        }

        void PreviewFromSettings(string what)
        {
            try
            {
                PreviewAction(what);
                lastSig = "";
                RedrawNow();
            }
            catch (Exception e) { LogError("settings preview", e); }
        }

        void ReloadSettingsNow()
        {
            settingsStamp = null;
            LoadSettings();
            lastSig = "";
            RedrawNow();
        }

        void ResetPosition()
        {
            offX = 0.0; offY = 0.0; mulW = 1.0; mulH = 1.0;
            posDirty = false;
            SavePosition();
            ReloadSettingsNow();
            Log("Bar position and size were reset from the settings window");
        }

        double[] BarPositionNow()
        {
            return new double[] { offX, offY, mulW, mulH };
        }

        void ApplyBarPosition(double[] p)
        {
            if (p == null || p.Length != 4) return;
            offX = Math.Max(-1.0, Math.Min(1.0, p[0]));
            offY = Math.Max(-1.0, Math.Min(1.0, p[1]));
            mulW = Math.Max(0.3, Math.Min(3.0, p[2]));
            mulH = Math.Max(0.3, Math.Min(4.0, p[3]));
            posDirty = false;
            SavePosition();
            ReloadSettingsNow();
        }

        void HideSettings()
        {
            settingsWin.Hide();
            IntPtr gw = GameWindow();
            if (gw != IntPtr.Zero) Native.SetForegroundWindow(gw);
        }

        void KeyTick()
        {
            if (settingsWin != null && !settingsWin.IsDisposed && settingsWin.Capturing) return;

            bool sDown = gameFocused && keysActive && KeyDown(settingsKey);
            if (sDown && !settingsKeyWas)
            {
                if (SettingsInFront()) HideSettings();
                else OpenSettings();
            }
            settingsKeyWas = sDown;

            bool cDown = gameFocused && keysActive && KeyDown(clearKey);
            if (cDown && !clearKeyWas)
            {
                try { File.WriteAllText(clearFile, "clear"); Log("Clear key pressed"); }
                catch (Exception e) { LogError("clear key", e); }
                if (pinBmp != null) UnpinBuild();
            }
            clearKeyWas = cDown;

            int dx = 0, dy = 0, dw = 0, dh = 0;
            bool changed = false;
            if (gameFocused && keysActive && pmOn)
            {
                if (KeyDown(szLeft)) dw -= 1;
                if (KeyDown(szRight)) dw += 1;
                if (KeyDown(szDown)) dh -= 1;
                if (KeyDown(szUp)) dh += 1;
                if (KeyDown(szReset)) { mulW = 1.0; mulH = 1.0; posDirty = true; changed = true; }
            }
            if (dw != 0 || dh != 0)
            {
                sizeTicks++;
                changed = true;
                double stepH = 0.5 + Math.Min(2.5, sizeTicks / 25.0);
                double stepW = 2 + Math.Min(8, I(sizeTicks / 10.0));
                mulH += dh * stepH / Math.Max(1, cfgBarH);
                mulW += dw * stepW / Math.Max(100, lastBaseW);
                mulH = Math.Max(12.0 * hudK / Math.Max(1, cfgBarH), Math.Min(150.0 * hudK / Math.Max(1, cfgBarH), mulH));
                mulW = Math.Max(0.3, Math.Min(3.0, mulW));
                posDirty = true;
            }
            else sizeTicks = 0;
            if (gameFocused && keysActive && pmOn)
            {
                if (KeyDown(mvLeft)) dx -= 1;
                if (KeyDown(mvRight)) dx += 1;
                if (KeyDown(mvUp)) dy -= 1;
                if (KeyDown(mvDown)) dy += 1;
                if (KeyDown(mvReset)) { offX = 0.0; offY = 0.0; posDirty = true; changed = true; }
            }
            if (dx != 0 || dy != 0)
            {
                moveTicks++;
                changed = true;
                int step = 3 + Math.Min(12, I(moveTicks / 8.0));
                offX += dx * step / (double)scrW;
                offY += dy * step / (double)scrH;
                posDirty = true;
            }
            else
            {
                moveTicks = 0;
                if (posDirty && dw == 0 && dh == 0) { SavePosition(); posDirty = false; }
            }

            bool endDown = gameFocused && keysActive && KeyDown(pmKey);
            if (endDown && !endWasDown)
            {
                pmOn = !pmOn;
                if (pmOn && SettingsShown()) HideSettings();
                pmRage = false; pmAether = false; pmHp = new double[] { 1.0, 1.0, 1.0, 1.0 }; pmDead = false;
                Log(pmOn ? "move mode on" : "move mode off");
                changed = true;
            }
            endWasDown = endDown;

            if (changed) RedrawNow();
        }
    }
}
