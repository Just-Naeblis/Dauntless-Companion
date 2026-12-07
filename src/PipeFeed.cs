using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;

namespace DauntlessCompanion
{
    class HostSet
    {
        public double Bmx;
        public readonly Dictionary<string, double[]> Parts = new Dictionary<string, double[]>(StringComparer.Ordinal);
    }

    class HostParts
    {
        public readonly Dictionary<string, List<HostSet>> ById = new Dictionary<string, List<HostSet>>(StringComparer.Ordinal);
        public readonly DateTime At = DateTime.UtcNow;

        public static HostParts Parse(string line)
        {
            HostParts h = new HostParts();
            string[] recs = line.Split('\t');
            for (int i = 1; i < recs.Length; i++)
            {
                string[] f = recs[i].Split('|');
                if (f.Length < 4) continue;
                double hp, mx, bmx;
                if (!Num(f[2], out hp) || !Num(f[3], out mx)) continue;
                if (f.Length < 5 || !Num(f[4], out bmx)) bmx = 0;
                List<HostSet> sets;
                if (!h.ById.TryGetValue(f[0], out sets)) { sets = new List<HostSet>(); h.ById[f[0]] = sets; }
                HostSet s = null;
                foreach (HostSet x in sets) if (x.Bmx == bmx) { s = x; break; }
                if (s == null) { s = new HostSet(); s.Bmx = bmx; sets.Add(s); }
                s.Parts[f[1]] = new double[] { hp, mx };
            }
            return h;
        }

        static bool Num(string t, out double v)
        {
            return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        }

        public bool Fill(string id, double bmx, PartInfo p)
        {
            List<HostSet> sets;
            if (id == null || p == null || p.Name == null || !ById.TryGetValue(id, out sets)) return false;
            HostSet best = null;
            double bestD = 0;
            foreach (HostSet s in sets)
            {
                double d = (bmx > 0 && s.Bmx > 0) ? Math.Abs(s.Bmx - bmx) : 0;
                if (best == null || d < bestD) { best = s; bestD = d; }
            }
            double[] v;
            if (best == null || !best.Parts.TryGetValue(p.Name, out v) || v[1] <= 0) return false;
            p.HasHp = true;
            p.Hp = Math.Max(0, v[0]);
            p.Max = v[1];
            if (v[0] <= 0) p.Broken = true;
            return true;
        }
    }

    interface IBarSource
    {
        bool Snapshot(out string barsText, out HostParts hostParts, out int ver);
    }

    class FileFeed : IBarSource
    {
        readonly string barsPath, partsPath;
        DateTime partsAt;
        HostParts host;
        int ver;
        bool missed;

        public FileFeed(string bars, string parts) { barsPath = bars; partsPath = parts; }

        public bool Snapshot(out string barsText, out HostParts hostParts, out int hostVer)
        {
            DateTime t = File.GetLastWriteTimeUtc(partsPath);
            if (t != partsAt)
            {
                string p = Read(partsPath);
                if (p != null || missed)
                {
                    partsAt = t;
                    ver++;
                    host = p == null ? null : HostParts.Parse(p.TrimEnd());
                }
                missed = p == null && !missed;
            }
            hostParts = host != null && (DateTime.UtcNow - partsAt).TotalSeconds <= 600 ? host : null;
            hostVer = ver;
            barsText = null;
            if (!File.Exists(barsPath)) return false;
            barsText = Read(barsPath);
            return true;
        }

        static string Read(string path)
        {
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (fs.Length > 1048576) return null;
                    using (StreamReader r = new StreamReader(fs)) return r.ReadToEnd();
                }
            }
            catch { return null; }
        }
    }

    class PipeFeed : IBarSource
    {
        public const string Name = "DauntlessCompanion";
        const int MaxClients = 8;
        const int BufferSize = 65536;

        readonly object gate = new object();
        readonly List<string> notes = new List<string>();
        readonly Action changed;
        string bars;
        HostParts host;
        int hostFrom, hostVer, connSeq;
        volatile bool stop;

        public PipeFeed(Action onChange) { changed = onChange; }

        public void Start()
        {
            Thread t = new Thread(Listen);
            t.IsBackground = true;
            t.Name = "pipe listener";
            t.Start();
        }

        public void Stop() { stop = true; }

        public bool Snapshot(out string barsText, out HostParts hostParts, out int ver)
        {
            lock (gate)
            {
                barsText = bars;
                hostParts = host;
                ver = hostVer;
            }
            if (hostParts != null && (DateTime.UtcNow - hostParts.At).TotalSeconds > 600) hostParts = null;
            return barsText != null;
        }

        public void Drain(Action<string> log)
        {
            string[] items;
            lock (gate)
            {
                if (notes.Count == 0) return;
                items = notes.ToArray();
                notes.Clear();
            }
            foreach (string m in items) log(m);
        }

        void Note(string m)
        {
            lock (gate) if (notes.Count < 50) notes.Add(m);
        }

        void Listen()
        {
            int fails = 0;
            while (!stop)
            {
                NamedPipeServerStream s = null;
                try
                {
                    s = new NamedPipeServerStream(Name, PipeDirection.InOut, MaxClients, PipeTransmissionMode.Byte, PipeOptions.None, BufferSize, BufferSize);
                    s.WaitForConnection();
                    fails = 0;
                    int id = Interlocked.Increment(ref connSeq);
                    NamedPipeServerStream c = s;
                    s = null;
                    Note("Pipe connection " + id + " opened");
                    Thread t = new Thread(delegate() { Serve(c, id); });
                    t.IsBackground = true;
                    t.Name = "pipe " + id;
                    t.Start();
                }
                catch (Exception e)
                {
                    if (s != null) { try { s.Dispose(); } catch { } }
                    if (stop) break;
                    fails++;
                    Diag.Fail("opening the pipe", e);
                    Thread.Sleep(Math.Min(5000, 250 * fails));
                }
            }
        }

        void Serve(NamedPipeServerStream s, int id)
        {
            bool gotBars = false, gotHost = false;
            try
            {
                using (StreamReader rd = new StreamReader(s, new UTF8Encoding(false), false, BufferSize))
                {
                    string line;
                    while (!stop && (line = rd.ReadLine()) != null)
                    {
                        if (line.Length == 0) continue;
                        if (line[0] == '{')
                        {
                            lock (gate) bars = line;
                            if (!gotBars) { gotBars = true; Note("Bars are coming in on pipe connection " + id); }
                        }
                        else if (line == "H" || line.StartsWith("H\t", StringComparison.Ordinal))
                        {
                            HostParts h = HostParts.Parse(line);
                            lock (gate) { host = h; hostFrom = id; hostVer++; }
                            if (!gotHost) { gotHost = true; Note("Part health from the hunt you host is coming in on pipe connection " + id); }
                        }
                        else continue;
                        if (changed != null) changed();
                    }
                }
            }
            catch (Exception e) { if (!stop) Diag.Fail("reading the pipe", e); }
            finally
            {
                try { s.Dispose(); } catch { }
                lock (gate) if (hostFrom == id && host != null) { host = null; hostVer++; }
                Note("Pipe connection " + id + " closed");
            }
        }
    }
}
