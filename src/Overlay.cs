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
    class OverlayForm : Form
    {
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct BLENDFUNCTION { public byte BlendOp; public byte BlendFlags; public byte SourceConstantAlpha; public byte AlphaFormat; }
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X; public int Y; }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx; public int cy; }
        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFOHEADER
        {
            public uint biSize; public int biWidth; public int biHeight; public ushort biPlanes; public ushort biBitCount;
            public uint biCompression; public uint biSizeImage; public int biXPelsPerMeter; public int biYPelsPerMeter;
            public uint biClrUsed; public uint biClrImportant;
        }

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        struct ULWINFO
        {
            public int cbSize; public IntPtr hdcDst; public IntPtr pptDst; public IntPtr psize; public IntPtr hdcSrc;
            public IntPtr pptSrc; public int crKey; public IntPtr pblend; public int dwFlags; public IntPtr prcDirty;
        }
        [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindowIndirect(IntPtr hwnd, ref ULWINFO info);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr hObject);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr hObject);
        [DllImport("gdi32.dll")] static extern bool GdiFlush();
        [DllImport("gdi32.dll")]
        static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER pbmi, uint usage, out IntPtr bits, IntPtr hSection, uint offset);

        IntPtr memDc = IntPtr.Zero;
        IntPtr dib = IntPtr.Zero;
        IntPtr oldObj = IntPtr.Zero;
        Bitmap canvas;
        int canvasW, canvasH;

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80000;
                cp.ExStyle |= 0x8;
                cp.ExStyle |= 0x20;
                cp.ExStyle |= 0x80;
                cp.ExStyle |= 0x08000000;
                return cp;
            }
        }

        public Bitmap Canvas(int w, int h)
        {
            w = Math.Max(1, w); h = Math.Max(1, h);
            if (canvas != null && w == canvasW && h == canvasH) return canvas;
            FreeCanvas();
            IntPtr screenDc = GetDC(IntPtr.Zero);
            try
            {
                BITMAPINFOHEADER bi = new BITMAPINFOHEADER();
                bi.biSize = 40; bi.biWidth = w; bi.biHeight = -h; bi.biPlanes = 1; bi.biBitCount = 32; bi.biCompression = 0;
                IntPtr bits;
                dib = CreateDIBSection(screenDc, ref bi, 0, out bits, IntPtr.Zero, 0);
                if (dib == IntPtr.Zero || bits == IntPtr.Zero) throw new InvalidOperationException("CreateDIBSection failed for " + w + "x" + h);
                memDc = CreateCompatibleDC(screenDc);
                if (memDc == IntPtr.Zero) { DeleteObject(dib); dib = IntPtr.Zero; throw new InvalidOperationException("CreateCompatibleDC failed"); }
                oldObj = SelectObject(memDc, dib);
                canvas = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bits);
                canvasW = w; canvasH = h;
            }
            finally { ReleaseDC(IntPtr.Zero, screenDc); }
            return canvas;
        }

        public void Present(int x, int y)
        {
            if (canvas == null) return;
            GdiFlush();
            IntPtr screenDc = GetDC(IntPtr.Zero);
            try
            {
                SIZE size = new SIZE(); size.cx = canvasW; size.cy = canvasH;
                POINT source = new POINT();
                POINT target = new POINT(); target.X = x; target.Y = y;
                BLENDFUNCTION blend = new BLENDFUNCTION();
                blend.BlendOp = 0; blend.BlendFlags = 0; blend.SourceConstantAlpha = 255; blend.AlphaFormat = 1;
                if (!UpdateLayeredWindow(this.Handle, screenDc, ref target, ref size, memDc, ref source, 0, ref blend, 2))
                    Diag.Fail("drawing the bars", new InvalidOperationException("UpdateLayeredWindow failed"));
            }
            finally { ReleaseDC(IntPtr.Zero, screenDc); }
        }

        public bool Present(int x, int y, Rectangle dirty)
        {
            if (canvas == null || dirty.Width <= 0 || dirty.Height <= 0) return false;
            GdiFlush();
            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr mem = Marshal.AllocHGlobal(48);
            try
            {
                POINT target = new POINT(); target.X = x; target.Y = y;
                SIZE size = new SIZE(); size.cx = canvasW; size.cy = canvasH;
                POINT source = new POINT();
                BLENDFUNCTION blend = new BLENDFUNCTION();
                blend.BlendOp = 0; blend.BlendFlags = 0; blend.SourceConstantAlpha = 255; blend.AlphaFormat = 1;
                RECT rc = new RECT(); rc.Left = dirty.Left; rc.Top = dirty.Top; rc.Right = dirty.Right; rc.Bottom = dirty.Bottom;
                IntPtr pDst = mem, pSize = IntPtr.Add(mem, 8), pSrc = IntPtr.Add(mem, 16), pBlend = IntPtr.Add(mem, 24), pRc = IntPtr.Add(mem, 32);
                Marshal.StructureToPtr(target, pDst, false);
                Marshal.StructureToPtr(size, pSize, false);
                Marshal.StructureToPtr(source, pSrc, false);
                Marshal.StructureToPtr(blend, pBlend, false);
                Marshal.StructureToPtr(rc, pRc, false);
                ULWINFO info = new ULWINFO();
                info.cbSize = Marshal.SizeOf(typeof(ULWINFO));
                info.hdcDst = screenDc; info.pptDst = pDst; info.psize = pSize; info.hdcSrc = memDc; info.pptSrc = pSrc;
                info.crKey = 0; info.pblend = pBlend; info.dwFlags = 2; info.prcDirty = pRc;
                return UpdateLayeredWindowIndirect(this.Handle, ref info);
            }
            catch { return false; }
            finally { Marshal.FreeHGlobal(mem); ReleaseDC(IntPtr.Zero, screenDc); }
        }

        void FreeCanvas()
        {
            if (canvas != null) { canvas.Dispose(); canvas = null; }
            if (memDc != IntPtr.Zero)
            {
                if (oldObj != IntPtr.Zero) SelectObject(memDc, oldObj);
                DeleteDC(memDc);
                memDc = IntPtr.Zero; oldObj = IntPtr.Zero;
            }
            if (dib != IntPtr.Zero) { DeleteObject(dib); dib = IntPtr.Zero; }
            canvasW = 0; canvasH = 0;
        }

        protected override void Dispose(bool disposing)
        {
            FreeCanvas();
            base.Dispose(disposing);
        }
    }

    class FrameClock
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr CreateWaitableTimerExW(IntPtr attributes, IntPtr name, uint flags, uint access);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetWaitableTimer(IntPtr timer, ref long dueTime, int period, IntPtr completion, IntPtr arg, bool resume);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle, uint ms);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);

        const uint HighResolution = 0x2;
        const uint TimerAllAccess = 0x1F0003;

        readonly Control owner;
        readonly MethodInvoker frame;
        readonly System.Threading.ManualResetEvent wake = new System.Threading.ManualResetEvent(false);
        System.Threading.Thread thread;
        IntPtr waitTimer = IntPtr.Zero;
        bool highRes;
        volatile bool stop;
        volatile bool running;
        volatile int fps = 30;
        int pending;

        public FrameClock(Control owner, MethodInvoker onFrame)
        {
            this.owner = owner;
            frame = delegate
            {
                try { onFrame(); }
                finally { System.Threading.Interlocked.Exchange(ref pending, 0); }
            };
        }

        public int Fps { get { return fps; } set { fps = Math.Max(10, Math.Min(240, value)); } }
        public bool HighResolutionTimer { get { return highRes; } }

        public bool Running
        {
            get { return running; }
            set { running = value; if (value && !stop) wake.Set(); }
        }

        public void Start()
        {
            waitTimer = CreateWaitableTimerExW(IntPtr.Zero, IntPtr.Zero, HighResolution, TimerAllAccess);
            highRes = waitTimer != IntPtr.Zero;
            if (!highRes) waitTimer = CreateWaitableTimerExW(IntPtr.Zero, IntPtr.Zero, 0, TimerAllAccess);
            thread = new System.Threading.Thread(Loop);
            thread.IsBackground = true;
            thread.Name = "frame clock";
            thread.Start();
        }

        public void Stop()
        {
            stop = true;
            wake.Set();
            bool ended = thread == null || thread.Join(1500);
            if (ended && waitTimer != IntPtr.Zero) { CloseHandle(waitTimer); waitTimer = IntPtr.Zero; }
            if (ended) wake.Close();
        }

        void SleepUntil(long target)
        {
            long now = Stopwatch.GetTimestamp();
            if (target <= now) return;
            if (waitTimer != IntPtr.Zero)
            {
                long due = -(long)((target - now) * 10000000.0 / Stopwatch.Frequency);
                if (due < 0 && SetWaitableTimer(waitTimer, ref due, 0, IntPtr.Zero, IntPtr.Zero, false))
                {
                    WaitForSingleObject(waitTimer, 1000);
                    return;
                }
            }
            System.Threading.Thread.Sleep(Math.Max(1, (int)((target - now) * 1000 / Stopwatch.Frequency)));
        }

        void Loop()
        {
            bool fine = false;
            try
            {
                long next = 0;
                while (!stop)
                {
                    if (!running)
                    {
                        if (fine) { timeEndPeriod(1); fine = false; }
                        wake.Reset();
                        if (!running && !stop) wake.WaitOne();
                        next = 0;
                        continue;
                    }
                    if (!highRes && !fine) { timeBeginPeriod(1); fine = true; }
                    long step = Stopwatch.Frequency / fps;
                    long now = Stopwatch.GetTimestamp();
                    if (next == 0 || next < now - step) next = now;
                    next += step;
                    SleepUntil(next);
                    if (stop || !running) continue;
                    if (System.Threading.Interlocked.CompareExchange(ref pending, 1, 0) == 0)
                    {
                        try { owner.BeginInvoke(frame); }
                        catch { System.Threading.Interlocked.Exchange(ref pending, 0); }
                    }
                }
            }
            catch (Exception fail) { Diag.Fail("running the animation timer", fail); }
            finally { if (fine) timeEndPeriod(1); }
        }
    }
}
