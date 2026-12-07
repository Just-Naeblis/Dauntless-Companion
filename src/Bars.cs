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
    class Bar
    {
        public string Id = "";
        public string Name = "";
        public double Hp, Max, Shield, ShieldMax, SgFill, SgMax, From;
        public int Rage, Aether, Eng;
        public bool HasFrom, HasEng;
        public bool Dying;
        public DateTime DyingAt;
        public List<PartInfo> Parts = new List<PartInfo>();

        public Bar Copy() { return (Bar)MemberwiseClone(); }
    }

    class PartInfo
    {
        public string Name = "";
        public double Hp, Max;
        public bool HasHp, Broken, Leg;
        public double ArmourHp, ArmourMax;
        public bool HasArmour, ArmourHasHp, ArmourBroken;
    }

    class State
    {
        public long Time;
        public List<Bar> Bars = new List<Bar>();
    }

    class KeySpec
    {
        public int Vk;
        public List<int> Mods = new List<int>();
        public string Text = "";
    }

    class TrailState { public double From, To; public DateTime Start; public int Eng; }

    class GlowState { public double From, To; public DateTime T; }

    class Ghost { public Bar Bar; public int Slot; }

    class CachedImage { public string Key; public Bitmap Bmp; public int Cx, Cw, TopH, LeftW, RightX; }

    class Options
    {
        public int StaleSeconds = 10;
        public string[] GameProcess = new string[] { "Dauntless*", "Archon*" };
        public bool QuitWhenGameCloses;

        public static Options Parse(string[] args)
        {
            Options o = new Options();
            foreach (string arg in args)
            {
                string a = arg.Trim();
                if (a.StartsWith("-") && a.TrimStart('-').ToLowerInvariant() == "quitwhengamecloses") o.QuitWhenGameCloses = true;
            }
            return o;
        }
    }

    static class Json
    {
        const int MaxDepth = 64;

        public static object Parse(string s)
        {
            int i = 0;
            object v = Value(s, ref i, 0);
            Ws(s, ref i);
            if (i != s.Length) throw new FormatException("text after the end");
            return v;
        }

        static void Ws(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

        static void Expect(string s, ref int i, char c)
        {
            Ws(s, ref i);
            if (i >= s.Length || s[i] != c) throw new FormatException("expected " + c);
            i++;
        }

        static bool Word(string s, ref int i, string w)
        {
            if (string.CompareOrdinal(s, i, w, 0, w.Length) != 0) return false;
            i += w.Length;
            return true;
        }

        static object Value(string s, ref int i, int depth)
        {
            if (depth > MaxDepth) throw new FormatException("nested too deep");
            Ws(s, ref i);
            if (i >= s.Length) throw new FormatException("unexpected end");
            char c = s[i];
            if (c == '{')
            {
                i++;
                Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                Ws(s, ref i);
                if (i < s.Length && s[i] == '}') { i++; return d; }
                while (true)
                {
                    Ws(s, ref i);
                    string key = Str(s, ref i);
                    Expect(s, ref i, ':');
                    d[key] = Value(s, ref i, depth + 1);
                    Ws(s, ref i);
                    if (i >= s.Length) throw new FormatException("unexpected end");
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == '}') { i++; return d; }
                    throw new FormatException("expected , or }");
                }
            }
            if (c == '[')
            {
                i++;
                List<object> list = new List<object>();
                Ws(s, ref i);
                if (i < s.Length && s[i] == ']') { i++; return list; }
                while (true)
                {
                    list.Add(Value(s, ref i, depth + 1));
                    Ws(s, ref i);
                    if (i >= s.Length) throw new FormatException("unexpected end");
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == ']') { i++; return list; }
                    throw new FormatException("expected , or ]");
                }
            }
            if (c == '"') return Str(s, ref i);
            if (Word(s, ref i, "true")) return true;
            if (Word(s, ref i, "false")) return false;
            if (Word(s, ref i, "null")) return null;
            int start = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            if (i == start) throw new FormatException("unexpected character " + c);
            return double.Parse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        static string Str(string s, ref int i)
        {
            if (i >= s.Length || s[i] != '"') throw new FormatException("expected a string");
            i++;
            StringBuilder sb = new StringBuilder();
            while (true)
            {
                if (i >= s.Length) throw new FormatException("unfinished string");
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) throw new FormatException("unfinished string");
                char e = s[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        if (i + 4 > s.Length) throw new FormatException("bad \\u escape");
                        sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        i += 4;
                        break;
                    default: sb.Append(e); break;
                }
            }
        }

        public static double Num(Dictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return 0;
            if (v is double) return (double)v;
            if (v is bool) return ((bool)v) ? 1 : 0;
            double r;
            if (double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out r)) return r;
            return 0;
        }

        public static string Text(Dictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return "";
            if (v is double) return ((double)v).ToString(CultureInfo.InvariantCulture);
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }
    }
}
