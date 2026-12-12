using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;

namespace EEHOffline
{
    // ===========================================================================
    // Flags: the runtime switches of Phase 5 (BUILD_PROMPT 7.7, ISS-005).
    //
    // Source: <game root>/eeh_flags.json = { "<key>": true|false, ... }, written by the launcher's
    // Play before every launch (and kept afterwards), parsed by the pure FlagsFile reader.
    //
    // RULE: a switch is ON only for an explicit "key": true. An absent file, an absent key, a
    // non-bool value or a malformed/unreadable file all mean OFF = the original game's behaviour.
    // Two deliberate exceptions live in SaveManager, not here (listed in launcher/DECISIONS.md):
    // with "All heroes available" off the premium heroes are earned by clearing campaign areas
    // (the user's decision of 2026-12-07); with the gold and gem exchange off the resource shop
    // shows an alert and buys nothing, because the original body starts a real-money purchase.
    //
    // NEVER THROWS into game code. Several members are called straight from patched IL
    // (AddExp, IsAvailable, RegisterClick, FollowFinger.Update, the raid intros), so:
    //   * there is no static constructor and no static field initialiser (a failing type
    //     initialiser would surface as TypeInitializationException at the IL call site, outside
    //     every try/catch, and poison the type for the whole process); all state is plain lazy
    //     statics;
    //   * every public member catches everything and returns the original value.
    //
    // Loading: once per process, lazily on first use (or eagerly from LocalServer.Install via
    // Preload, which also supplies the game root so a later first call never needs
    // Application.dataPath). No hot reload: a profile change takes effect on the next start.
    //
    // Evidence: exactly one line per process, scanned by the harness (restoration/tools/eeh/logscan.py):
    //   [EEHFlags] source=<path> state=loaded|absent|malformed(<reason>) on=[k,..] off=[k,..] ignored=[k(why),..]
    // on/off list the catalogue keys the file sets true/false (catalogue order); keys the file
    // does not mention are in neither list and keep the original behaviour. ignored lists keys
    // that were not used: "(unknown)" = not in the catalogue, "(not a bool)" = non-bool value.
    // ===========================================================================
    public static class Flags
    {
        // ---- The catalogue: one key per switch. The patcher keeps its own copy of these strings
        //      (patcher/IlPatcher/Program.cs, "Runtime switches") and, given --helper, compares it with
        //      these constants and the order of All() and Gameplay() in the built EEHOffline.dll before it
        //      writes; it also writes the launcher's catalogue Patcher\flags.json from its copy. Change a
        //      key in both places, character for character.
        // Gameplay modifications (Faithful turns these off):
        public const string PartyExpRateKey = "Patch_FinishLevelHelper_GetPartyExp_Rate";            // companions 60% instead of 30%
        public const string UnlockAllHeroesKey = "Patch_HeroType_IsAvailable_UnlockAll";             // Monk/Duelist/Engineer always present
        public const string RepeatExpBonusKey = "Patch_FinishLevelHelper_GetFullExp_RepeatBonus";    // replayed missions x3 exp
        public const string DeadGetExpKey = "Patch_AccountState_AddExp_DeadGetExp";                  // fallen party members still get exp
        public const string AreaClearFlasksKey = "GrantAreaClearPotions";                            // +5/+5 flasks per cleared area (a former hidden core change)
        public const string ResourceSwapKey = "SwapResourcesForPackage";                             // gold<->gem exchange shop (a former hidden core change)
        // Comfort (QoL):
        public const string SkipTutorialKey = "Patch_HomeTeleportArrive_SkipTutorial";               // absent: skip_tutorial.flag decides
        public const string NoLeftRollKey = "Patch_HeroControl_NoLeftRoll";                          // left double-click never rolls
        public const string MapDragSpeedKey = "Patch_FollowFinger_MapDragSpeed";                     // world map drag x8
        public const string RaidIntroHalveKey = "Patch_RaidIntroDelay_Halve";                        // raid intro waits halved

        public const string FileName = "eeh_flags.json";
        public const int MaxFileBytes = 64 * 1024;

        // Every catalogue key, gameplay first then comfort (a fresh array on every call).
        public static string[] All()
        {
            return new[]
            {
                PartyExpRateKey, UnlockAllHeroesKey, RepeatExpBonusKey, DeadGetExpKey, AreaClearFlasksKey, ResourceSwapKey,
                SkipTutorialKey, NoLeftRollKey, MapDragSpeedKey, RaidIntroHalveKey,
            };
        }

        // The six gameplay-modification keys (the ones Faithful sets false).
        public static string[] Gameplay()
        {
            return new[] { PartyExpRateKey, UnlockAllHeroesKey, RepeatExpBonusKey, DeadGetExpKey, AreaClearFlasksKey, ResourceSwapKey };
        }

        public static bool IsKnown(string key)
        {
            switch (key)
            {
                case PartyExpRateKey:
                case UnlockAllHeroesKey:
                case RepeatExpBonusKey:
                case DeadGetExpKey:
                case AreaClearFlasksKey:
                case ResourceSwapKey:
                case SkipTutorialKey:
                case NoLeftRollKey:
                case MapDragSpeedKey:
                case RaidIntroHalveKey:
                    return true;
                default:
                    return false;
            }
        }

        // ---- Lazy state (no initialisers: see the header) ----
        private static object _gate;
        private static volatile bool _loaded;
        private static string _root;
        private static Dictionary<string, bool> _values;
        private static string _describe;
        private static bool _rootMissingLogged;
        private static List<string> _unknownAsked;

        // Called once from LocalServer.Install (CustomNetwork..cctor) with the game root (the parent
        // of epic_Data): records it and loads the file now so the evidence line appears early.
        public static void Preload(string gameRoot)
        {
            try
            {
                if (!string.IsNullOrEmpty(gameRoot)) _root = gameRoot;
                EnsureLoaded();
            }
            catch (Exception ex) { SafeLog("[EEHFlags] preload error: " + ex.GetType().Name + ": " + ex.Message); }
        }

        // True only for an explicit "key": true.
        public static bool On(string key)
        {
            bool? value = Get(key);
            return value.HasValue && value.Value;
        }

        // Tri-state: the file's bool for key, or null when the key (or the whole file) is absent,
        // malformed or not a bool. Used where "absent" has its own fallback (SkipTutorial).
        public static bool? Get(string key)
        {
            try
            {
                NoteIfUnknown(key);
                EnsureLoaded();
                Dictionary<string, bool> values = _loaded ? _values : null;
                bool value;
                if (values != null && key != null && values.TryGetValue(key, out value)) return value;
                return null;
            }
            catch { return null; }
        }

        // ---- Filters called from patched IL (pattern A/B of the plan) ----

        // FinishLevelHelper.GetPartyExp: the original's 0.3 goes in; 0.6 comes out when on.
        public static float PartyExpRate(float original)
        {
            try { return On(PartyExpRateKey) ? 0.6f : original; }
            catch { return original; }
        }

        // AccountState.AddExp, right after HeroData.get_IsDead: on = treat everyone as alive for exp.
        public static bool DeadForExp(bool isDead)
        {
            try { return On(DeadGetExpKey) ? false : isDead; }
            catch { return isDead; }
        }

        // FollowFinger.Update drag delta multiplier: 8 when on, 1 (exact identity) when off.
        public static float MapDragFactor()
        {
            try { return On(MapDragSpeedKey) ? 8f : 1f; }
            catch { return 1f; }
        }

        // The raid intros' WaitForSeconds(5f) sites only: halved when on.
        public static float RaidIntroWait(float original)
        {
            try { return On(RaidIntroHalveKey) ? original * 0.5f : original; }
            catch { return original; }
        }

        // JSON object for the TestDriver snapshot: {"source":..,"state":..,"on":[..],"off":[..],"ignored":[..]}.
        public static string Describe()
        {
            try
            {
                EnsureLoaded();
                string d = _describe;
                return d ?? "{\"source\":null,\"state\":\"not loaded\",\"on\":[],\"off\":[],\"ignored\":[]}";
            }
            catch (Exception ex) { return "{\"state\":" + JsonText.Quote("error " + ex.GetType().Name) + "}"; }
        }

        // ---- Loading ----

        private static object Gate()
        {
            if (_gate == null) Interlocked.CompareExchange(ref _gate, new object(), null);
            return _gate;
        }

        private static void EnsureLoaded()
        {
            if (_loaded) return;
            lock (Gate())
            {
                if (_loaded) return;
                string root = _root ?? GuessRoot();
                if (root == null)
                {
                    // Not cached: a later call (after Preload) still loads the file.
                    if (!_rootMissingLogged) { _rootMissingLogged = true; SafeLog("[EEHFlags] waiting: game root unknown yet, original behaviour until it is"); }
                    return;
                }
                Load(root);
            }
        }

        private static string GuessRoot()
        {
            try { return Directory.GetParent(Application.dataPath).FullName; }
            catch { return null; }
        }

        private static void Load(string root)
        {
            string path = Path.Combine(root, FileName);
            var values = new Dictionary<string, bool>(StringComparer.Ordinal);
            var ignored = new List<string>();
            string state;
            try { state = ReadInto(path, values, ignored); }
            catch (Exception ex)
            {
                values.Clear();
                ignored.Clear();
                state = "malformed(" + ex.GetType().Name + ")";
            }
            _values = values;
            _describe = DescribeJson(path, state, values, ignored);
            _loaded = true;
            SafeLog(EvidenceLine(path, state, values, ignored));
        }

        // Fills values (catalogue keys only) and ignored; returns the state word.
        private static string ReadInto(string path, Dictionary<string, bool> values, List<string> ignored)
        {
            if (!File.Exists(path)) return "absent";
            if (new FileInfo(path).Length > MaxFileBytes) return "malformed(larger than " + MaxFileBytes + " bytes)";
            byte[] bytes = File.ReadAllBytes(path);
            string text;
            try { text = new UTF8Encoding(false, true).GetString(bytes); }
            catch (ArgumentException) { return "malformed(not UTF-8)"; }
            FlagsFile file = FlagsFile.Parse(text);
            if (!file.Ok) return "malformed(" + file.Error + ")";
            foreach (KeyValuePair<string, bool> pair in file.Values)
            {
                if (IsKnown(pair.Key)) values[pair.Key] = pair.Value;
                else ignored.Add(pair.Key + "(unknown)");
            }
            foreach (string key in file.NonBool)
                ignored.Add(key + (IsKnown(key) ? "(not a bool)" : "(unknown, not a bool)"));
            ignored.Sort(StringComparer.Ordinal);
            return "loaded";
        }

        // The catalogue keys the file sets true and false, in catalogue order; keys it does not
        // mention are in neither list.
        private static void SplitOnOff(Dictionary<string, bool> values, List<string> on, List<string> off)
        {
            foreach (string key in All())
            {
                bool value;
                if (!values.TryGetValue(key, out value)) continue;
                (value ? on : off).Add(key);
            }
        }

        private static string EvidenceLine(string path, string state, Dictionary<string, bool> values, List<string> ignored)
        {
            var on = new List<string>();
            var off = new List<string>();
            SplitOnOff(values, on, off);
            var clean = new List<string>();
            foreach (string item in ignored) clean.Add(Clean(item));
            return "[EEHFlags] source=" + path + " state=" + Clean(state)
                 + " on=[" + string.Join(",", on.ToArray()) + "]"
                 + " off=[" + string.Join(",", off.ToArray()) + "]"
                 + " ignored=[" + string.Join(",", clean.ToArray()) + "]";
        }

        private static string DescribeJson(string path, string state, Dictionary<string, bool> values, List<string> ignored)
        {
            var on = new List<string>();
            var off = new List<string>();
            SplitOnOff(values, on, off);
            return "{\"source\":" + JsonText.Quote(path) + ",\"state\":" + JsonText.Quote(state)
                 + ",\"on\":" + QuotedList(on) + ",\"off\":" + QuotedList(off) + ",\"ignored\":" + QuotedList(ignored) + "}";
        }

        private static string QuotedList(List<string> items)
        {
            var quoted = new List<string>();
            foreach (string item in items) quoted.Add(JsonText.Quote(item));
            return "[" + string.Join(",", quoted.ToArray()) + "]";
        }

        // Keys from the file go into a one-line log: no control characters, no list brackets or
        // commas, at most 80 characters.
        private static string Clean(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s)
            {
                if (sb.Length >= 80) { sb.Append("..."); break; }
                sb.Append(c < ' ' || c == '[' || c == ']' || c == ',' ? '?' : c);
            }
            return sb.ToString();
        }

        // A patch or helper asked for a key the catalogue does not have (a typo): log it once.
        private static void NoteIfUnknown(string key)
        {
            if (IsKnown(key)) return;
            lock (Gate())
            {
                if (_unknownAsked == null) _unknownAsked = new List<string>();
                string k = key ?? "(null)";
                if (_unknownAsked.Contains(k)) return;
                _unknownAsked.Add(k);
            }
            SafeLog("[EEHFlags] asked for a key not in the catalogue: " + Clean(key ?? "(null)") + " (treated as off)");
        }

        private static void SafeLog(string line)
        {
            try { Debug.Log(line); } catch { }
        }
    }
}
