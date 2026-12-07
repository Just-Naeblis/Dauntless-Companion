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
    class IniDoc
    {
        static readonly Regex KeyLine = new Regex("^(\\s*)([A-Za-z0-9_]+)(\\s*=\\s*)(.*)$");
        static readonly Regex InlineComment = new Regex(";|#(\\s|$)");

        public readonly string Path;
        List<string> lines = new List<string>();
        Dictionary<string, int> index;
        string nl = "\r\n";
        bool endsWithNewLine = true;

        public IniDoc(string path) { Path = path; }

        public bool Loaded { get; private set; }

        public void Load()
        {
            List<string> fresh = new List<string>();
            string newNl = "\r\n";
            bool endsNl = true;
            if (File.Exists(Path))
            {
                string text = File.ReadAllText(Path);
                newNl = text.Contains("\r\n") ? "\r\n" : "\n";
                endsNl = text.EndsWith("\n");
                string[] parts = text.Replace("\r\n", "\n").Split('\n');
                int n = parts.Length;
                if (endsNl && n > 0) n--;
                for (int i = 0; i < n; i++) fresh.Add(parts[i]);
            }
            lines = fresh;
            index = null;
            nl = newNl;
            endsWithNewLine = endsNl;
            Loaded = true;
        }

        int FindSection(string section)
        {
            for (int j = 0; j < lines.Count; j++)
            {
                string t = lines[j].Trim();
                if (t.StartsWith("[" + section + "]", StringComparison.OrdinalIgnoreCase)) return j;
            }
            return -1;
        }

        public void Save()
        {
            string text = string.Join(nl, lines.ToArray());
            if (endsWithNewLine) text += nl;
            SafeFile.Write(Path, text);
        }

        static bool IsCommentOrSection(string line)
        {
            string t = line.TrimStart();
            return t == "" || t.StartsWith(";") || t.StartsWith("#") || t.StartsWith("[");
        }

        int Find(string key)
        {
            if (index == null)
            {
                Dictionary<string, int> fresh = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < lines.Count; i++)
                {
                    if (IsCommentOrSection(lines[i])) continue;
                    Match m = KeyLine.Match(lines[i]);
                    if (m.Success) fresh[m.Groups[2].Value] = i;
                }
                index = fresh;
            }
            int at;
            return index.TryGetValue(key, out at) ? at : -1;
        }

        public string Get(string key)
        {
            int i = Find(key);
            if (i < 0) return null;
            string value = KeyLine.Match(lines[i]).Groups[4].Value;
            Match c = InlineComment.Match(value);
            if (c.Success) value = value.Substring(0, c.Index);
            value = value.Trim();
            return value == "" ? null : value;
        }

        public void Set(string key, string section, string value)
        {
            int i = Find(key);
            if (i >= 0)
            {
                Match m = KeyLine.Match(lines[i]);
                string head = m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value;
                string rest = m.Groups[4].Value;
                Match c = InlineComment.Match(rest);
                string line = head + value;
                if (c.Success)
                {
                    int col = head.Length + c.Index;
                    line += new string(' ', Math.Max(1, col - line.Length)) + rest.Substring(c.Index);
                }
                lines[i] = line;
                return;
            }

            string newLine = key + " = " + value;
            index = null;
            int sec = FindSection(section);
            if (sec < 0)
            {
                if (lines.Count > 0 && lines[lines.Count - 1].Trim() != "") lines.Add("");
                lines.Add("[" + section + "]");
                lines.Add(newLine);
                return;
            }
            int last = sec;
            for (int j = sec + 1; j < lines.Count; j++)
            {
                if (lines[j].TrimStart().StartsWith("[")) break;
                if (lines[j].Trim() != "") last = j;
            }
            lines.Insert(last + 1, newLine);
        }
    }

    class SettingDef
    {
        public string Key, Section, Group, Label, Desc, Kind, Def, Page, Tags;
        public bool Restart, Auto, Hidden;
        public double Min, Max, Step;
        public int Decimals;
        public string[] Values, Labels;

        public SettingDef(string section, string group, string key, string kind, string def, string label, string desc)
        {
            Section = section; Page = section; Group = group; Key = key; Kind = kind; Def = def; Label = label; Desc = desc;
        }
        public SettingDef OnPage(string page, string group) { Page = page; Group = group; return this; }
        public SettingDef Tagged(string tags) { Tags = tags; return this; }
        public SettingDef Range(double min, double max, double step, int decimals) { Min = min; Max = max; Step = step; Decimals = decimals; return this; }
        public SettingDef Choices(string[] values, string[] labels) { Values = values; Labels = labels; return this; }
        public SettingDef WithAuto() { Auto = true; return this; }
        public SettingDef NeedsRestart() { Restart = true; return this; }
        public SettingDef Hide() { Hidden = true; return this; }
    }

    static class SettingSchema
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        internal static readonly string[] OnOff = new string[] { "true", "false" };
        internal static readonly string[] OnOffLabels = new string[] { "On", "Off" };
        static readonly string[] ThemePresetValues = { "custom", "torgadoro", "malkarion", "urska", "thrax", "agarus", "chronovore" };
        static readonly string[] ThemePresetLabels = { "Custom", "Torgadoro", "Malkarion", "Urska", "Thrax", "Agarus", "Chronovore" };
        static readonly string[] ThemeIconValues = { "torgadoro", "malkarion", "urska", "thrax", "agarus", "chronovore" };
        static readonly string[] ThemeIconLabels = { "Torgadoro", "Malkarion", "Urska", "Thrax", "Agarus", "Chronovore" };
        static Dictionary<string, SettingDef> byKey;

        internal static SettingDef Find(string key)
        {
            if (byKey == null)
            {
                Dictionary<string, SettingDef> m = new Dictionary<string, SettingDef>();
                foreach (SettingDef d in Defs()) m[d.Key] = d;
                byKey = m;
            }
            return byKey[key];
        }

        internal static List<SettingDef> Defs()
        {
            List<SettingDef> d = new List<SettingDef>();
            string s = "Health Bar";
            string g = "Format";
            d.Add(new SettingDef(s, g, "max_bars", "choice", "2", "Max Health Bars", "")
                .Choices(new string[] { "1", "2", "3", "4" }, new string[] { "1", "2", "3", "4" }));
            d.Add(new SettingDef(s, g, "health_numbers", "choice", "true", "Health Numbers", "").Choices(OnOff, OnOffLabels));
            d.Add(new SettingDef(s, g, "health_percent", "choice", "true", "Health Percent", "").Choices(OnOff, OnOffLabels));
            d.Add(new SettingDef(s, g, "number_format", "choice", "full", "Number Format", "Full: 109,232. Condensed: 109.2K. Under 10,000 always shows in full.")
                .Choices(new string[] { "full", "condensed" }, new string[] { "Full", "Condensed" }));
            d.Add(new SettingDef(s, g, "name_align", "choice", "center", "Name Placement", "")
                .Choices(new string[] { "left", "center", "right" }, new string[] { "Left", "Center", "Right" }));
            d.Add(new SettingDef(s, g, "name_offset", "num", "0", "Name Offset", "").Range(-150, 20, 1, 0));
            d.Add(new SettingDef(s, g, "quarter_marks", "choice", "true", "Quarter Marks", "").Choices(OnOff, OnOffLabels));
            g = "Colors";
            d.Add(new SettingDef(s, g, "health_color", "color", "#c42824", "Health Color", ""));
            d.Add(new SettingDef(s, g, "name_color", "color", "#ffffff", "Name Color", ""));
            d.Add(new SettingDef(s, g, "number_color", "color", "#ffffff", "Number Color", ""));
            g = "Despawn";
            d.Add(new SettingDef(s, g, "idle_bar_seconds", "num", "30", "Idle Bar Despawn", "Seconds an undamaged bar stays up.").Range(3, 3600, 1, 0));
            d.Add(new SettingDef(s, g, "dead_bar_seconds", "num", "1.5", "Dead Bar Despawn", "Seconds a bar stays after a kill.").Range(0, 60, 0.5, 1));

            s = "Stagger Bar"; g = null;
            d.Add(new SettingDef(s, g, "stagger_bar", "choice", "true", "Stagger Bar", "").Choices(OnOff, OnOffLabels));
            d.Add(new SettingDef(s, g, "stagger_color", "color", "#42eff5", "Stagger Color", ""));
            d.Add(new SettingDef(s, g, "divider", "choice", "true", "Divider", "Line between health and stagger.").Choices(OnOff, OnOffLabels));
            d.Add(new SettingDef(s, g, "divider_color", "color", "#06080c", "Divider Color", ""));
            d.Add(new SettingDef(s, g, "divider_thickness", "num", "1", "Divider Thickness", "").Range(1, 10, 1, 0).WithAuto());

            s = "Part Health Bars"; g = "Part Bars";
            d.Add(new SettingDef(s, g, "part_bars", "choice", "false", "Part Health Bars", "A bar per breakable part. Turns grey when broken. Live drain only appears for host.").Choices(OnOff, OnOffLabels));
            d.Add(new SettingDef(s, g, "part_layout", "choice", "position", "Part Bar Layout", "By Position: front on top, back below, sides at the ends.")
                .Choices(new string[] { "position", "even" }, new string[] { "By Position", "Even Split" }));
            d.Add(new SettingDef(s, g, "part_bar_height", "num", "auto", "Part Bar Height", "").Range(4, 40, 1, 0).WithAuto());
            d.Add(new SettingDef(s, g, "hide_additional_parts", "choice", "true", "Hide Minor Parts", "Hides quills, horns, antlers, tailgems, vents and vines.").Choices(OnOff, OnOffLabels));
            g = "Text";
            d.Add(new SettingDef(s, g, "part_numbers", "choice", "false", "Health Numbers", "").Choices(OnOff, OnOffLabels));
            d.Add(new SettingDef(s, g, "part_percent", "choice", "true", "Health Percent", "").Choices(OnOff, OnOffLabels));
            d.Add(new SettingDef(s, g, "part_short_names", "choice", "false", "Short Part Names", "Rear Right becomes RR.").Choices(OnOff, OnOffLabels));
            g = "Effects";
            d.Add(new SettingDef(s, g, "part_armour_color", "color", "#46aaff", "Skarn Armor Color", ""));
            d.Add(new SettingDef(s, g, "part_flash", "choice", "true", "Break Flash", "").Choices(OnOff, OnOffLabels));

            s = "Enrage & Aethercharge";
            g = "Enrage Indicator";
            d.Add(new SettingDef(s, g, "enrage_glow", "choice", "true", "Show", "").Choices(OnOff, OnOffLabels));
            d.Add(new SettingDef(s, g, "enrage_glow_color", "color", "#dc0000", "Color", ""));
            g = "Aethercharge Indicator";
            d.Add(new SettingDef(s, g, "aether_glow", "choice", "true", "Show", "").Choices(OnOff, OnOffLabels));
            d.Add(new SettingDef(s, g, "aether_glow_color", "color", "#03bbda", "Color", ""));
            g = "Look";
            d.Add(new SettingDef(s, g, "glow_style", "choice", "line", "Style", "")
                .Choices(new string[] { "line", "glow" }, new string[] { "Line", "Glow" }));
            d.Add(new SettingDef(s, g, "glow_size", "num", "auto", "Glow Size", "").Range(2, 40, 1, 0).WithAuto());
            d.Add(new SettingDef(s, g, "glow_strength", "num", "0.9", "Glow Strength", "").Range(0.1, 1, 0.05, 2));

            s = "Animations";
            g = "Frame Rate";
            d.Add(new SettingDef(s, g, "animation_fps", "choice", "60", "Animation Frame Rate", "60 uses more CPU.")
                .Choices(new string[] { "30", "60" }, new string[] { "30 fps", "60 fps" }));
            g = "Damage Trail";
            d.Add(new SettingDef(s, g, "damage_trail", "choice", "true", "Damage Trail", "Shows health lost to big hits.").Choices(OnOff, OnOffLabels));
            d.Add(new SettingDef(s, g, "damage_trail_color", "color", "#f5c76b", "Trail Color", ""));
            d.Add(new SettingDef(s, g, "damage_trail_min", "num", "7.5", "Big Hit Size", "% of max health one hit needs.").Range(7.5, 100, 0.5, 1));
            g = "Death";
            d.Add(new SettingDef(s, g, "death_shrink", "choice", "true", "Death Animation", "").Choices(OnOff, OnOffLabels));
            d.Add(new SettingDef(s, g, "death_shrink_seconds", "num", "0.7", "Animation Length", "").Range(0.1, 2, 0.1, 1));
            g = "Indicator Animation";
            d.Add(new SettingDef(s, g, "glow_animation", "choice", "true", "Sweep In", "").Choices(OnOff, OnOffLabels));
            d.Add(new SettingDef(s, g, "glow_animation_out", "choice", "true", "Sweep Out", "").Choices(OnOff, OnOffLabels));
            d.Add(new SettingDef(s, g, "glow_animation_seconds", "num", "0.6", "Sweep Length", "").Range(0.1, 3, 0.1, 1));

            s = "Layout"; g = null;
            d.Add(new SettingDef(s, g, "stack_upward", "choice", "auto", "Stack Direction", "Auto picks by screen position.")
                .Choices(new string[] { "auto", "false", "true" }, new string[] { "Auto", "Below", "Above" }));
            d.Add(new SettingDef(s, g, "side_by_side", "choice", "false", "Stack Horizontally", "").Choices(OnOff, OnOffLabels));
            d.Add(new SettingDef(s, g, "gap", "num", "0", "Gap", "").Range(-150, 200, 1, 0));
            d.Add(new SettingDef(s, g, "slant", "num", "0.45", "Slant", "Bar end angle. 0 is square.").Range(0, 1, 0.05, 2));

            s = SettingsWindow.BarSettings; g = null;
            d.Add(new SettingDef(s, g, "health_bars", "choice", "true", "Health Bars", "").Choices(OnOff, OnOffLabels));
            d.Add(new SettingDef(s, g, "settings_preview", "choice", "true", "Health Bar Previews", "Test bars on Health Bars pages.").Choices(OnOff, OnOffLabels));

            s = SettingsWindow.KeySettings; g = "Overlay";
            d.Add(new SettingDef(s, g, "settings_key", "key", "F1", "Open Settings", ""));
            d.Add(new SettingDef(s, g, "clear_key", "key", "F4", "Clear Bars", "Clears bars and the pinned build."));
            g = "Move Bars";
            d.Add(new SettingDef(s, g, "preview_mode_key", "key", "F2", "Move Mode", "Test bars you can move and resize."));
            d.Add(new SettingDef(s, g, "move_up_key", "key", "Ctrl+Alt+Up", "Move Up", ""));
            d.Add(new SettingDef(s, g, "move_down_key", "key", "Ctrl+Alt+Down", "Move Down", ""));
            d.Add(new SettingDef(s, g, "move_left_key", "key", "Ctrl+Alt+Left", "Move Left", ""));
            d.Add(new SettingDef(s, g, "move_right_key", "key", "Ctrl+Alt+Right", "Move Right", ""));
            d.Add(new SettingDef(s, g, "reset_position_key", "key", "Ctrl+Alt+Home", "Reset Position", ""));
            g = "Resize Bars";
            d.Add(new SettingDef(s, g, "taller_key", "key", "Ctrl+Shift+Up", "Taller", ""));
            d.Add(new SettingDef(s, g, "shorter_key", "key", "Ctrl+Shift+Down", "Shorter", ""));
            d.Add(new SettingDef(s, g, "wider_key", "key", "Ctrl+Shift+Right", "Wider", ""));
            d.Add(new SettingDef(s, g, "narrower_key", "key", "Ctrl+Shift+Left", "Narrower", ""));
            d.Add(new SettingDef(s, g, "reset_size_key", "key", "Ctrl+Shift+Home", "Reset Size", ""));

            s = SettingsWindow.OverlaySettings; g = "Window";
            d.Add(new SettingDef(s, g, "auto_start_overlay", "choice", "true", "Start with Game", "").Choices(OnOff, OnOffLabels).NeedsRestart());
            d.Add(new SettingDef(s, g, "close_on_click_outside", "choice", "true", "Close on Outside Click", "").Choices(OnOff, OnOffLabels));
            g = "Bar Data";
            d.Add(new SettingDef(s, g, "data_transport", "choice", "pipe", "Transport", "File: writes a small file 4 times a second. Windows caches it in memory, so SSD wear is negligible. Pipe: skips the file, reads Pipe Update Rate times a second. Use File if the game freezes.")
                .Choices(new string[] { "pipe", "file" }, new string[] { "Pipe", "File" }).NeedsRestart());
            d.Add(new SettingDef(s, g, "update_rate", "num", "30", "Pipe Update Rate", "How many times a second the health bars update. 30 is plenty; 60 is the max if you want them smoother. Pipe only.").Range(4, 60, 1, 0));
            g = "Theme";
            d.Add(new SettingDef(s, g, "overlay_theme", "dropdown", "torgadoro", "Theme", "")
                .Choices(ThemePresetValues, ThemePresetLabels));
            d.Add(new SettingDef(s, g, "theme_color", "color", "#fd7a44", "Primary Color", "Headings, labels and highlights."));
            d.Add(new SettingDef(s, g, "pill_color", "color", "#6c1025", "Secondary Color", "Switches and selected options."));
            d.Add(new SettingDef(s, g, "theme_icon", "choice", "torgadoro", "Window Icon", "Keeps this icon when the theme is Custom.")
                .Choices(ThemeIconValues, ThemeIconLabels).Hide());
            g = "Troubleshooting";
            d.Add(new SettingDef(s, g, "overlay_log", "choice", "false", "Overlay Log", "Writes healthbar-overlay.log. For bug reports.").Choices(OnOff, OnOffLabels));

            s = "Hunt Stats Settings"; g = null;
            d.Add(new SettingDef(s, g, "hunt_stats", "choice", "true", "Hunt Stats", "Lifetime stats per weapon. Host only.").Choices(OnOff, OnOffLabels).NeedsRestart());

            s = "Build Search Settings"; g = null;
            d.Add(new SettingDef(s, g, "build_count", "num", "5", "Builds Shown", "").Range(1, 25, 1, 0));
            d.Add(new SettingDef(s, g, "owned_only", "choice", "false", "Owned Gear Only", "Includes cells.").Choices(OnOff, OnOffLabels));
            d.Add(new SettingDef(s, g, "cell_ranks", "choice", "3_6", "Perk Ranks Shown", "")
                .Choices(new string[] { "3_6", "all" }, new string[] { "+3 and +6", "+1 to +6" }));
            d.Add(new SettingDef(s, g, "pinned_build_position", "choice", "left", "Pinned Build Position", "")
                .Choices(new string[] { "top_left", "top_right", "left", "right", "bottom_left", "bottom_right" }, new string[] { "Top Left", "Top Right", "Left", "Right", "Bottom Left", "Bottom Right" }));
            d.Add(new SettingDef(s, g, "pinned_build_opacity", "num", "96", "Pinned Build Opacity", "").Range(0, 100, 1, 0));

            s = "Tweaks"; g = "Host";
            d.Add(new SettingDef(s, g, "axe_determination", "choice", "false", "Determined Spawn", "Your first weapon hit instantly maxes your Axe's Determination. Applies to all Axe users in your hunt.").Choices(OnOff, OnOffLabels).NeedsRestart().Tagged("PH"));
            d.Add(new SettingDef(s, g, "more_behemoths", "choice", "false", "More Behemoths", "Hunting grounds can have up to 6 behemoths at once instead of 3. Each encounter has a 15% chance to spawn 2 behemoths, and a pair has another 15% chance to become 3.").Choices(OnOff, OnOffLabels).NeedsRestart().Tagged("PH"));
            d.Add(new SettingDef(s, g, "instant_grip", "choice", "false", "Instant Grip", "Applies the Repeater's Captain's Grip buff to you immediately instead of throwing it down to be picked up.").Choices(OnOff, OnOffLabels).NeedsRestart().Tagged("PH"));
            g = "Host & Client";
            d.Add(new SettingDef(s, g, "bounty_reroll", "choice", "false", "Bounty Reroll", "Adds a Reroll button to the bounty draft screen.").Choices(OnOff, OnOffLabels).NeedsRestart().Tagged("PL"));
            g = "Client";
            d.Add(new SettingDef(s, g, "intro_skip", "choice", "false", "Cutscene Skip", "Skips the island fly-by and the airship drop-off at the start of Hunts, Escalations and The Gauntlet.").Choices(OnOff, OnOffLabels).NeedsRestart().Tagged("P"));
            d.Add(new SettingDef(s, g, "menu_skip", "choice", "false", "Menu Skip", "Skips the PLAY screen when the game starts and loads you straight into Ramsgate.").Choices(OnOff, OnOffLabels).NeedsRestart().Tagged("P"));
            d.Add(new SettingDef(s, g, "no_vignette", "choice", "false", "No Vignette", "Removes the red edges the screen gets when your health is low.").Choices(OnOff, OnOffLabels).NeedsRestart().Tagged("L"));
            d.Add(new SettingDef(s, g, "no_afk_kick", "choice", "false", "No AFK Kick", "").Choices(OnOff, OnOffLabels).NeedsRestart().Tagged("L"));

            List<SettingDef> layout = new List<SettingDef>();
            foreach (SettingDef x in d)
            {
                if (x.Section == "Stagger Bar") x.OnPage("Health Bar", "Stagger Bar");
                else if (x.Section == "Animations") x.OnPage(SettingsWindow.MotionPage, x.Group);
                else if (x.Section == "Layout") { x.OnPage(SettingsWindow.MotionPage, "Layout"); layout.Add(x); }
            }
            foreach (SettingDef x in layout) d.Remove(x);
            int at = d.FindIndex(delegate(SettingDef x) { return x.Section == "Animations"; });
            d.InsertRange(at < 0 ? d.Count : at, layout);
            SettingDef hb = d.Find(delegate(SettingDef x) { return x.Key == "health_bars"; });
            d.Remove(hb);
            d.Insert(0, hb.OnPage("Health Bar", "Format"));
            return d;
        }

        internal static string Normalize(SettingDef d, string v)
        {
            string t = (v ?? "").Trim().ToLowerInvariant();
            if (d.Values == null)
            {
                decimal n;
                if (d.Kind == "num" && decimal.TryParse(t, NumberStyles.Float, Inv, out n)) return FormatNum(n, d.Decimals);
                return t;
            }
            if (d.Values == OnOff)
            {
                if (t == "on" || t == "true" || t == "yes" || t == "1") return "true";
                if (t == "off" || t == "false" || t == "no" || t == "0") return "false";
                return d.Def;
            }
            if (d.Key == "stack_upward")
            {
                if (t == "on" || t == "true" || t == "yes" || t == "1") return "true";
                if (t == "off" || t == "false" || t == "no" || t == "0") return "false";
                return "auto";
            }
            foreach (string x in d.Values) if (x == t) return x;
            return d.Def;
        }

        internal static string FormatNum(decimal v, int decimals)
        {
            return Math.Round(v, decimals).ToString(decimals > 0 ? "0.##" : "0", Inv);
        }

        internal static string DefaultIniText()
        {
            string lua = File.ReadAllText(Path.Combine(Path.Combine(ModPaths.Root(), "Scripts"), "main.lua"));
            int a = lua.IndexOf("local DEFAULT_SETTINGS = [==[", StringComparison.Ordinal);
            if (a >= 0) a = lua.IndexOf('\n', a);
            int b = a < 0 ? -1 : lua.IndexOf("]==]", a, StringComparison.Ordinal);
            if (b < 0) return null;
            return lua.Substring(a + 1, b - a - 1).Replace("\r\n", "\n").Replace("\n", "\r\n");
        }

        internal static List<string> Drift(string iniPath)
        {
            List<string> r = new List<string>();
            string block;
            try { block = DefaultIniText(); }
            catch (Exception e) { r.Add("skipped, couldn't read main.lua: " + e.Message); return r; }
            if (block == null) { r.Add("skipped, DEFAULT_SETTINGS not found in main.lua"); return r; }
            Dictionary<string, string> luaDef = new Dictionary<string, string>();
            foreach (string line in block.Split('\n'))
            {
                string t = line.Trim();
                int eq = t.IndexOf('=');
                if (eq > 0 && !t.StartsWith("[")) luaDef[t.Substring(0, eq).Trim()] = t.Substring(eq + 1).Trim();
            }
            HashSet<string> seen = new HashSet<string>();
            foreach (SettingDef d in Defs())
            {
                seen.Add(d.Key);
                string v;
                if (!luaDef.TryGetValue(d.Key, out v)) r.Add(d.Key + " is missing from DEFAULT_SETTINGS");
                else if (v != d.Def) r.Add(d.Key + " defaults to " + d.Def + " in the overlay but " + v + " in main.lua");
            }
            foreach (string k in luaDef.Keys) if (!seen.Contains(k)) r.Add(k + " is in DEFAULT_SETTINGS but not in the overlay");
            if (!File.Exists(iniPath)) return r;
            List<string> want = Layout(block), have = Layout(File.ReadAllText(iniPath));
            for (int i = 0; i < Math.Max(want.Count, have.Count); i++)
            {
                string x = i < want.Count ? want[i] : "(end)", y = i < have.Count ? have[i] : "(end)";
                if (x == y) continue;
                r.Add("settings.ini layout differs from DEFAULT_SETTINGS at entry " + (i + 1) + ": " + y + " instead of " + x);
                break;
            }
            return r;
        }

        static List<string> Layout(string text)
        {
            List<string> r = new List<string>();
            foreach (string line in text.Split('\n'))
            {
                string t = line.Trim();
                int eq = t.IndexOf('=');
                if (t == "") continue;
                r.Add(t.StartsWith("[") || eq <= 0 ? t : t.Substring(0, eq).Trim());
            }
            return r;
        }
    }
}
