using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace DauntlessCompanion
{
    class TweakPaks
    {
        class TweakPak
        {
            public string Key, Pak, Label;
            public bool Want, Pending;
            public string Checked;
            public TweakPak(string key, string pak, string label) { Key = key; Pak = pak; Label = label; }
        }

        readonly TweakPak[] paks = new TweakPak[]
        {
            new TweakPak("axe_determination", "zzz_DeterminedSpawn_P.pak", "Determined Spawn"),
            new TweakPak("more_behemoths", "zzzzzzzzzzzzzzzzz_MoreBehemoths_P.pak", "More Behemoths"),
            new TweakPak("intro_skip", "zzzzzzzzzzzzzzzzz_IntroSkip_P.pak", "Cutscene Skip"),
            new TweakPak("instant_grip", "zzz_InstantGrip_P.pak", "Instant Grip"),
            new TweakPak("menu_skip", "zzzzzzzzzzzzzzzzz_MenuSkip_P.pak", "Menu Skip"),
            new TweakPak("bounty_reroll", "zzz_BountyReroll_P.pak", "Bounty Reroll")
        };

        readonly Action<string> Log;
        readonly Action<string, string> LogOnce;
        readonly Action<string, Exception> LogError;

        public TweakPaks(Action<string> log, Action<string, string> logOnce, Action<string, Exception> logError)
        {
            Log = log;
            LogOnce = logOnce;
            LogError = logError;
        }

        public void Apply(Func<string, bool> want)
        {
            foreach (TweakPak t in paks) { t.Want = want(t.Key); Sync(t); }
        }

        public void RetryPending()
        {
            foreach (TweakPak t in paks) if (t.Pending) Sync(t);
        }

        public List<string> PendingLabels()
        {
            List<string> stays = new List<string>();
            foreach (TweakPak t in paks) if (t.Pending) stays.Add(t.Label);
            return stays;
        }

        public void Finish(Func<string, bool> want, bool gameUp)
        {
            if (want != null)
            {
                try { foreach (TweakPak t in paks) t.Want = want(t.Key); }
                catch (Exception e) { LogError("settings", e); }
            }
            foreach (TweakPak t in paks) if (t.Want) Sync(t);
            for (int i = 0; i < 10; i++)
            {
                bool left = false;
                foreach (TweakPak t in paks) if (!t.Want && !Remove(t)) left = true;
                if (!left) return;
                if (gameUp) break;
                Thread.Sleep(500);
            }
            foreach (TweakPak t in paks) if (!t.Want && t.Pending) Log(t.Label + ": couldn't remove .pak: still in use");
        }

        static string Target(TweakPak t)
        {
            string dir = Path.GetFullPath(Path.Combine(ModPaths.Root(), @"..\..\..\..\..\Content\Paks"));
            return Directory.Exists(dir) ? Path.Combine(dir, t.Pak) : null;
        }

        static bool SameFile(string a, string b)
        {
            if (!File.Exists(b)) return false;
            byte[] x = File.ReadAllBytes(a), y = File.ReadAllBytes(b);
            if (x.Length != y.Length) return false;
            for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return false;
            return true;
        }

        bool Remove(TweakPak t)
        {
            string dst = Target(t);
            if (dst == null || !File.Exists(dst)) { t.Pending = false; return true; }
            try { File.Delete(dst); }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            t.Pending = false;
            Log(t.Label + ": pak removed, restart game to apply");
            return true;
        }

        void Sync(TweakPak t)
        {
            try
            {
                string dst = Target(t);
                if (dst == null)
                {
                    if (t.Want) LogOnce("nopaks_" + t.Key, t.Label + ": game Paks folder not found, pak not installed");
                    return;
                }
                if (!t.Want)
                {
                    if (Remove(t)) return;
                    if (!t.Pending) Log(t.Label + ": pak in use; will remove once the game closes");
                    t.Pending = true;
                    return;
                }
                t.Pending = false;
                string src = Path.Combine(Path.Combine(ModPaths.Root(), "paks"), t.Pak);
                if (!File.Exists(src)) { LogOnce("nosrc_" + t.Key, t.Label + ": paks\\" + t.Pak + " is missing from the mod folder"); return; }
                FileInfo si = new FileInfo(src), di = new FileInfo(dst);
                string sig = di.Exists ? si.Length + "|" + si.LastWriteTimeUtc.Ticks + "|" + di.Length + "|" + di.LastWriteTimeUtc.Ticks : null;
                if (sig != null && sig == t.Checked) return;
                if (SameFile(src, dst)) { t.Checked = sig; return; }
                t.Checked = null;
                string tmp = dst + ".tmp";
                File.Copy(src, tmp, true);
                try
                {
                    if (File.Exists(dst)) File.Delete(dst);
                    File.Move(tmp, dst);
                }
                finally
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                }
                Log(t.Label + ": pak installed, restart game to apply");
            }
            catch (Exception e) { LogError(t.Label + " pak", e); }
        }
    }
}
