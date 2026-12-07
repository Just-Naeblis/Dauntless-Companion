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
    static class Dpi
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll", SetLastError = true)] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hWnd);
        [DllImport("user32.dll")] static extern int GetSystemMetricsForDpi(int index, uint dpi);
        [DllImport("user32.dll")] static extern IntPtr GetWindowDpiAwarenessContext(IntPtr hWnd);
        [DllImport("user32.dll")] static extern IntPtr GetThreadDpiAwarenessContext();
        [DllImport("user32.dll")] static extern int GetAwarenessFromDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll")] static extern bool AreDpiAwarenessContextsEqual(IntPtr a, IntPtr b);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, BestFitMapping = false)] static extern IntPtr GetProcAddress(IntPtr mod, string name);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr hdc, int index);
        static readonly IntPtr PerMonitorV2 = new IntPtr(-4);
        public static int SystemDpi = 96;
        public static bool PerMonitor;
        public static string Mode = "DPI unaware";

        public static void Init()
        {
            try
            {
                IntPtr u = GetModuleHandle("user32.dll");
                if (u == IntPtr.Zero || GetProcAddress(u, "SetThreadDpiAwarenessContext") == IntPtr.Zero) return;
                if (GetProcAddress(u, "SetProcessDpiAwarenessContext") != IntPtr.Zero && SetProcessDpiAwarenessContext(PerMonitorV2))
                {
                    PerMonitor = true;
                    Mode = "per-monitor v2";
                }
                else
                {
                    int err = Marshal.GetLastWin32Error();
                    if (!SetProcessDPIAware()) return;
                    Mode = "system DPI aware (per-monitor v2 failed, error " + err + ")";
                }
                int d = 96;
                IntPtr dc = GetDC(IntPtr.Zero);
                try { d = GetDeviceCaps(dc, 88); } finally { ReleaseDC(IntPtr.Zero, dc); }
                SystemDpi = d > 0 ? d : 96;
            }
            catch { }
        }

        public static int DpiOf(IntPtr hWnd)
        {
            if (!PerMonitor || hWnd == IntPtr.Zero) return SystemDpi;
            try { uint d = GetDpiForWindow(hWnd); return d > 0 ? (int)d : SystemDpi; }
            catch { return SystemDpi; }
        }

        public static int ScrollBarW(int dpi)
        {
            int sys = SystemInformation.VerticalScrollBarWidth;
            if (!PerMonitor) return sys;
            try { int v = GetSystemMetricsForDpi(2, (uint)dpi); return v > 0 ? v : sys; }
            catch { return sys; }
        }

        public static int DpiAt(Rectangle r)
        {
            if (!PerMonitor) return SystemDpi;
            NativeWindow probe = new NativeWindow();
            try
            {
                CreateParams cp = new CreateParams();
                cp.Style = unchecked((int)0x80000000);
                cp.ExStyle = 0x80 | 0x08000000;
                cp.X = r.X;
                cp.Y = r.Y;
                cp.Width = Math.Max(1, r.Width);
                cp.Height = Math.Max(1, r.Height);
                probe.CreateHandle(cp);
                return DpiOf(probe.Handle);
            }
            catch { return SystemDpi; }
            finally { if (probe.Handle != IntPtr.Zero) probe.DestroyHandle(); }
        }

        public static string Describe(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return "no window";
            try { return Awareness(GetWindowDpiAwarenessContext(hWnd)) + " at " + GetDpiForWindow(hWnd) + " DPI"; }
            catch { return "unknown"; }
        }

        public static string ThreadAwareness()
        {
            try { return Awareness(GetThreadDpiAwarenessContext()); }
            catch { return "unknown"; }
        }

        static string Awareness(IntPtr c)
        {
            if (c == IntPtr.Zero) return "unknown";
            if (AreDpiAwarenessContextsEqual(c, PerMonitorV2)) return "per-monitor v2";
            int a = GetAwarenessFromDpiAwarenessContext(c);
            return a == 2 ? "per-monitor v1" : a == 1 ? "system aware" : a == 0 ? "unaware" : "unknown";
        }
    }

    static class Ui
    {
        public const int RefWorkAreaH = 1440;
        public const double MinK = 0.85;
        public static double K = 1.0;
        public static double Fit = 1.0;
        public static int MonitorDpi = 96;
        public static int Px(int v) { return (int)Math.Round(v * K); }
        public static float PxF(float v) { return (float)(v * K); }

        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();

        public static Font UiFont(float pt) { return UiFont("Segoe UI", pt, FontStyle.Regular); }
        public static Font UiFont(float pt, FontStyle style) { return UiFont("Segoe UI", pt, style); }

        public static Font UiFont(string family, float pt, FontStyle style)
        {
            double size = Math.Round(pt * Fit * 4) / 4;
            float px = (float)(size * MonitorDpi / 72.0);
            string key = family + "|" + px.ToString("R", CultureInfo.InvariantCulture) + "|" + ((int)style).ToString(CultureInfo.InvariantCulture);
            Font f;
            if (!fonts.TryGetValue(key, out f))
            {
                f = new Font(family, px, style, GraphicsUnit.Pixel);
                fonts[key] = f;
            }
            return f;
        }

        public static double DpiK(int dpi)
        {
            return Math.Max(1.0, Math.Min(4.0, dpi / 96.0));
        }

        public static double KFor(double dpiK, int workAreaH)
        {
            if (workAreaH <= 0) return dpiK;
            return Math.Max(MinK, Math.Min(dpiK, workAreaH / (double)RefWorkAreaH));
        }

        public static void Init(int monitorDpi, int workAreaH)
        {
            MonitorDpi = monitorDpi > 0 ? monitorDpi : 96;
            double mk = DpiK(MonitorDpi);
            K = KFor(mk, workAreaH);
            Fit = K / mk;
        }
    }

    static class Native
    {
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vKey);
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X; public int Y; }
        [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr hWnd, ref POINT p);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);

        public static bool Down(int vk) { return GetAsyncKeyState(vk) < 0; }
    }

    static class ModPaths
    {
        public static string Root()
        {
            string b = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
            if (string.Equals(Path.GetFileName(b), "build", StringComparison.OrdinalIgnoreCase))
            {
                string up = Path.GetDirectoryName(b);
                if (!string.IsNullOrEmpty(up)) return up;
            }
            return b;
        }

        public static string Data() { return Path.Combine(Root(), "data"); }
    }

    static class Diag
    {
        static readonly object gate = new object();
        static readonly List<string> queue = new List<string>();
        static readonly HashSet<string> seen = new HashSet<string>();

        public static void Fail(string where, Exception e)
        {
            string msg = e == null ? "unknown error" : e.Message;
            lock (gate)
            {
                if (seen.Count >= 200 || !seen.Add(where + "|" + msg)) return;
                queue.Add("Something went wrong while " + where + ": " + msg);
            }
        }

        public static void Drain(Action<string> log)
        {
            string[] items;
            lock (gate)
            {
                if (queue.Count == 0) return;
                items = queue.ToArray();
                queue.Clear();
            }
            foreach (string m in items) log(m);
        }
    }

    static class SafeFile
    {
        public static void Write(string path, string text)
        {
            UTF8Encoding enc = new UTF8Encoding(false);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text, enc);
            for (int i = 0; i < 3; i++)
            {
                try
                {
                    if (File.Exists(path)) File.Replace(tmp, path, null, true);
                    else File.Move(tmp, path);
                    return;
                }
                catch (Exception) { System.Threading.Thread.Sleep(20); }
            }
            File.Copy(tmp, path, true);
            File.Delete(tmp);
        }
    }

    static class UiState
    {
        public static string FilePath = Path.Combine(ModPaths.Data(), "ui-state.json");
        static readonly object gate = new object();

        static Dictionary<string, object> Load()
        {
            if (File.Exists(FilePath))
            {
                string text = File.ReadAllText(FilePath);
                try
                {
                    Dictionary<string, object> j = Json.Parse(text) as Dictionary<string, object>;
                    if (j != null) return j;
                }
                catch (Exception) { }
                try { File.Copy(FilePath, FilePath + ".bad", true); } catch (Exception) { }
            }
            return new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        }

        public static Dictionary<string, object> Read()
        {
            lock (gate)
            {
                try { return Load(); }
                catch (Exception fail)
                {
                    Diag.Fail("reading ui-state.json", fail);
                    return new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                }
            }
        }

        public static void Update(Action<Dictionary<string, object>> change)
        {
            lock (gate)
            {
                Dictionary<string, object> j = Load();
                change(j);
                SafeFile.Write(FilePath, Text(j));
            }
        }

        static string Text(Dictionary<string, object> j)
        {
            StringBuilder sb = new StringBuilder();
            Value(sb, j);
            return sb.ToString();
        }

        static void Value(StringBuilder sb, object v)
        {
            if (v == null) { sb.Append("null"); return; }
            if (v is bool) { sb.Append((bool)v ? "true" : "false"); return; }
            if (v is double) { sb.Append(((double)v).ToString("R", CultureInfo.InvariantCulture)); return; }
            if (v is int) { sb.Append(((int)v).ToString(CultureInfo.InvariantCulture)); return; }
            string s = v as string;
            if (s != null) { Quote(sb, s); return; }
            Dictionary<string, object> d = v as Dictionary<string, object>;
            if (d != null)
            {
                sb.Append('{');
                bool first = true;
                foreach (KeyValuePair<string, object> kv in d)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    Quote(sb, kv.Key);
                    sb.Append(':');
                    Value(sb, kv.Value);
                }
                sb.Append('}');
                return;
            }
            System.Collections.IEnumerable list = v as System.Collections.IEnumerable;
            if (list != null)
            {
                sb.Append('[');
                bool first = true;
                foreach (object o in list)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    Value(sb, o);
                }
                sb.Append(']');
                return;
            }
            Quote(sb, v.ToString());
        }

        static void Quote(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                if (c == '"') sb.Append("\\\"");
                else if (c == '\\') sb.Append("\\\\");
                else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else sb.Append(c);
            }
            sb.Append('"');
        }
    }

    static class AppIcon
    {
        public const string DefaultTheme = "torgadoro";
        static Icon full, small;
        static readonly Dictionary<string, Icon> themed = new Dictionary<string, Icon>(StringComparer.OrdinalIgnoreCase);

        static string PathFor(string dir, string name)
        {
            return Path.Combine(dir, "assets", "behemoths", name + ".ico");
        }

        public static void Load(string dir)
        {
            try
            {
                string path = PathFor(dir, DefaultTheme);
                if (!File.Exists(path)) return;
                full = new Icon(path);
                small = new Icon(path, SystemInformation.SmallIconSize);
            }
            catch { full = null; small = null; }
        }

        public static Icon Full { get { return full ?? SystemIcons.Application; } }
        public static Icon Small { get { return small ?? SystemIcons.Application; } }

        public static Icon ForTheme(string theme)
        {
            string name = (theme ?? "").Trim().ToLowerInvariant();
            if (name == "" || name == DefaultTheme || !Regex.IsMatch(name, "^[a-z]+$")) return Full;
            Icon ic;
            if (themed.TryGetValue(name, out ic)) return ic ?? Full;
            try
            {
                string path = PathFor(ModPaths.Root(), name);
                if (File.Exists(path)) ic = new Icon(path);
            }
            catch (Exception fail) { Diag.Fail("loading assets\\behemoths\\" + name + ".ico", fail); ic = null; }
            themed[name] = ic;
            return ic ?? Full;
        }
    }
}
