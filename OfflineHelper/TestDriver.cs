using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace EEHOffline
{
    // In-process scenario runner for automated QA (restoration/tools/scenario.py).
    //
    // INERT unless <game>/eeh_test/scenario.txt exists. The harness writes that file, runs the
    // game, and deletes it again afterwards (also on crash recovery), so normal play never runs this.
    //
    // Scenario = one command per line, '#' comments. Every step logs "[EEHTest] step N ..." to
    // output_log so the harness can attribute exceptions to steps, and appends a JSON line to
    // eeh_test/results.jsonl. The driver never asserts; it executes and records state. Python
    // evaluates the expectations. It drives the game through the same entry points a player's
    // click reaches (SceneLoader, LevelFlag, UI button handlers), so the patches on those paths run.
    //
    //   wait <seconds>                 wait_scene <scene> <timeoutSeconds>
    //   load <scene>                   SceneLoader.LoadScene(scene)
    //   map_start <scene>              on MapScene: the LevelFlag for <scene> -> ContinueLoadScene
    //   map_next                       on MapScene: the flag of the first unfinished mission
    //                                  (levelNumber = FinishedLevel + 1); its scene becomes @mission
    //   wait_scene @mission <timeout>  wait for the scene the last map_start/map_next opened
    //   buy auto|<itemId>              Inventory.BuyItem on the current hero's inventory, the same
    //                                  call the merchant's Buy button makes. auto = cheapest
    //                                  affordable gold-only weapon/armor/ring
    //   victory                        BaseGameManager.ShowVictory() (combat itself is NOT exercised)
    //   invoke <Type> <Method>         call a no-arg method on the first live object of Type (or static)
    //   state <label>                  snapshot scene / funds / progress / heroes / inventory
    //   screenshot <name>              Application.CaptureScreenshot
    //   quit                           graceful Application.Quit (runs OnApplicationQuit/pause persistence)
    //
    // Phase 5 probes and test commands (TestDriver.Probes.cs; each records its result as the
    // step's state under the label = the command name, so the harness reads S["<command>"]):
    //   probe_party_exp <n>            FinishLevelHelper.GetPartyExp(n)
    //   probe_exp <heroLevel>          GetExp + GetFullExp(replay, no scroll, not solo) on a synthetic
    //                                  mob dict above the hero's level; getExp, fullExp, ratio
    //   probe_available <Type>..       EnumExtensions.IsAvailable(HeroType) per type name
    //   probe_double_click             Hero/DoubleClickRecognission: Reset, RegisterClick twice, Reset
    //   probe_filters                  the Flags filters and helper switch decisions, called directly
    //   probe_carousel                 live ChooseHeroMenu / SelectHeroSection objects (expect none)
    //   jit_selftest                   invokes the patched private AccountState.AddExp itself
    //   jit_prepare <Type> <Method>    RuntimeHelpers.PrepareMethod on a method (or an iterator's
    //                                  MoveNext); weak evidence, see TestDriver.Probes.cs
    //   grant_exp <Type> <n>           set_Exp(+n) on that hero, then the mission-finish persist helpers
    //   earn_premium <Type>            SaveManager.EarnPremiumHero, the earn route's own function
    //   change_leader <Type>           SaveManager.ChangeLeaderToProfileHero (reloads the scene)
    // The snapshot (`state`) also carries "flags" (Flags.Describe()), "earned" and "hero_notice".
    //
    // Hooked from LocalServer.Install(), i.e. once CustomNetwork initializes: first-launch paths
    // before that point (intro/tutorial) cannot be driven yet.
    public partial class TestDriver : MonoBehaviour
    {
        private static bool _started;
        private string _dir;
        private string[] _lines;

        public static string TestDir()
        {
            return Path.Combine(Directory.GetParent(Application.dataPath).FullName, "eeh_test");
        }

        public static void EnsureIfRequested()
        {
            if (_started) return;
            try
            {
                string dir = TestDir();
                string scenario = Path.Combine(dir, "scenario.txt");
                if (!File.Exists(scenario)) return;
                _started = true;
                var go = new GameObject("EEHTestDriver");
                DontDestroyOnLoad(go);
                var d = go.AddComponent<TestDriver>();
                d._dir = dir;
                d._lines = File.ReadAllLines(scenario);
                Debug.Log("[EEHTest] driver started: " + d._lines.Length + " lines");
            }
            catch (Exception ex) { Debug.Log("[EEHTest] start error: " + ex); }
        }

        private IEnumerator Start()
        {
            int n = 0;
            foreach (string raw in _lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                n++;
                string[] a = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                Debug.Log("[EEHTest] step " + n + " begin: " + line);
                float t0 = Time.realtimeSinceStartup;
                var rec = new StepRecord { n = n, cmd = line };
                IEnumerator body = null;
                try { body = Run(a, rec); }
                catch (Exception ex) { rec.Fail(ex.ToString()); }
                while (body != null)
                {
                    bool more;
                    try { more = body.MoveNext(); }
                    catch (Exception ex) { rec.Fail(ex.ToString()); break; }
                    if (!more) break;
                    yield return body.Current;
                }
                rec.seconds = Time.realtimeSinceStartup - t0;
                Debug.Log("[EEHTest] step " + n + " end ok=" + rec.ok + " " + rec.detail);
                Append("results.jsonl", rec.ToJson());
                if (a[0] == "quit") yield break;
            }
            Finish();
        }

        private IEnumerator Run(string[] a, StepRecord rec)
        {
            switch (a[0])
            {
                case "wait":
                    yield return new WaitForSeconds(float.Parse(a[1]));
                    break;

                case "wait_scene":
                {
                    float limit = a.Length > 2 ? float.Parse(a[2]) : 60f;
                    float t = Time.realtimeSinceStartup;
                    if (a[1] == "@mission")
                    {
                        if (_mission == null) { rec.Fail("@mission: no map_start/map_next ran before"); yield break; }
                        a[1] = _mission;
                    }
                    while (!(Application.loadedLevelName == a[1] && !SceneLoading()))
                    {
                        if (Time.realtimeSinceStartup - t > limit)
                        {
                            rec.Fail("timeout; current scene " + Application.loadedLevelName);
                            yield break;
                        }
                        yield return new WaitForSeconds(0.25f);
                    }
                    yield return new WaitForSeconds(1f);   // let Start()/Init of the scene run
                    rec.detail = "scene " + a[1];
                    break;
                }

                case "load":
                    Reflect.Method(Reflect.FindType("SceneLoader"), "LoadScene", 2)
                           .Invoke(null, new object[] { a[1], true });
                    rec.detail = "SceneLoader.LoadScene(" + a[1] + ")";
                    break;

                case "map_start":
                case "map_next":
                {
                    Type flagT = Reflect.FindType("LevelFlag");
                    int next = a[0] == "map_next" ? FinishedLevel() + 1 : -1;
                    UnityEngine.Object found = null;
                    foreach (var o in UnityEngine.Object.FindObjectsOfType(flagT))
                    {
                        bool match = next < 0
                            ? (string)Reflect.Field(flagT, "sceneName").GetValue(o) == a[1]
                            : MissionNumber(flagT, o) == next;
                        if (match) { found = o; break; }
                    }
                    string want = next < 0 ? a[1] : "levelNumber " + next;
                    if (found == null) { rec.Fail("no LevelFlag for " + want + " on " + Application.loadedLevelName); break; }
                    _mission = (string)Reflect.Field(flagT, "sceneName").GetValue(found);
                    object flagType = Reflect.Field(flagT, "flagType").GetValue(found);
                    rec.detail = _mission + " (" + want + ") flagType=" + flagType;
                    if (flagType.ToString() == "Lock") { rec.Fail("mission locked: " + rec.detail); break; }
                    Reflect.Method(flagT, "ContinueLoadScene", 0).Invoke(found, null);
                    break;
                }

                case "buy":
                {
                    object item = a[1] == "auto" ? CheapestGear() : GameTypes.GetBaseItem(int.Parse(a[1]));
                    if (item == null) { rec.Fail("no item to buy for '" + a[1] + "'"); break; }
                    object price = GameTypes.BaseItemBuyPrice(item);
                    rec.detail = "item " + GameTypes.BaseItemId16(item) + " price " + GameTypes.FundsGold(price) + "g/"
                               + GameTypes.FundsCrystal(price) + "c/" + GameTypes.FundsTeeth(price) + "t";
                    object inv = GameTypes.HeroInventory(GameTypes.CurrentHero);
                    // null BuyDelegate: Inventory.CallBuyCallback null-checks it (no shop UI is open)
                    Reflect.Method(GameTypes.InventoryT, "BuyItem", 2).Invoke(inv, new object[] { item, null });
                    break;
                }

                case "victory":
                {
                    var gm = UnityEngine.Object.FindObjectOfType(Reflect.FindType("BaseGameManager"));
                    if (gm == null) { rec.Fail("no BaseGameManager in " + Application.loadedLevelName); break; }
                    Reflect.Method(gm.GetType(), "ShowVictory", 0).Invoke(gm, null);
                    rec.detail = gm.GetType().Name + ".ShowVictory()";
                    break;
                }

                case "invoke":
                {
                    Type t = Reflect.FindType(a[1]);
                    if (t == null) { rec.Fail("type not found " + a[1]); break; }
                    var m = Reflect.Method(t, a[2], 0);
                    if (m == null) { rec.Fail("method not found " + a[1] + "." + a[2]); break; }
                    object target = null;
                    if (!m.IsStatic)
                    {
                        target = UnityEngine.Object.FindObjectOfType(t);
                        if (target == null) { rec.Fail("no live " + a[1]); break; }
                    }
                    m.Invoke(target, null);
                    rec.detail = a[1] + "." + a[2] + "()";
                    break;
                }

                case "state":
                    rec.label = a.Length > 1 ? a[1] : "state";
                    rec.state = Snapshot();
                    break;

                case "screenshot":
                    Application.CaptureScreenshot(Path.Combine(_dir, a[1] + ".png"));
                    yield return new WaitForEndOfFrame();
                    break;

                case "quit":
                    Finish();
                    Application.Quit();
                    break;

                default:
                    if (!RunProbe(a, rec)) rec.Fail("unknown command " + a[0]);
                    break;
            }
        }

        private string _mission;   // scene opened by the last map_start / map_next

        // AccountState.UserInfo.FinishedLevel is an anti-cheat ObscuredShort: ToString() decrypts.
        private static int FinishedLevel()
        {
            object ui = GameTypes.GetUserInfo();
            return int.Parse(Reflect.Prop(ui.GetType(), "FinishedLevel").GetValue(ui, null).ToString());
        }

        private static int MissionNumber(Type flagT, object flag)
        {
            object details = Reflect.Field(flagT, "missionDetails").GetValue(flag);
            return details == null ? -1 : Convert.ToInt32(Reflect.Field(details.GetType(), "levelNumber").GetValue(details));
        }

        // Cheapest active weapon/armor/ring priced in gold only that the player can afford: a
        // plain single-item purchase (no chest roll, no potion counter), so the bought item shows
        // up as exactly one new inventory entry.
        private static object CheapestGear()
        {
            int have = GameTypes.FundsGold(GameTypes.GetFunds(GameTypes.GetUserInfo()));
            object best = null;
            int bestGold = int.MaxValue;
            foreach (object it in (IList)Reflect.Field(GameTypes.InvDatabaseT, "items").GetValue(GameTypes.InvDbInstance))
            {
                string slot = Reflect.Field(GameTypes.InvBaseItemT, "slot").GetValue(it).ToString();
                if (slot != "Weapon" && slot != "Armor" && slot != "Ring") continue;
                if ((bool)Reflect.Field(GameTypes.InvBaseItemT, "inactive").GetValue(it)) continue;
                object price = GameTypes.BaseItemBuyPrice(it);
                int g = GameTypes.FundsGold(price);
                if (g <= 0 || g > have || GameTypes.FundsCrystal(price) != 0 || GameTypes.FundsTeeth(price) != 0) continue;
                if (g < bestGold) { best = it; bestGold = g; }
            }
            return best;
        }

        private static string SortedIds(IEnumerable items)
        {
            var ids = new List<int>();
            foreach (object it in items) ids.Add(GameTypes.ItemBaseId(it));
            ids.Sort();
            var parts = new List<string>();
            foreach (int id in ids) parts.Add(id.ToString());
            return "[" + string.Join(",", parts.ToArray()) + "]";
        }

        private static bool SceneLoading()
        {
            var p = Reflect.Prop(Reflect.FindType("SceneLoader"), "IsSceneLoading");
            return p != null && (bool)p.GetValue(null, null);
        }

        // Plain JSON object with the values the harness asserts on. Every read is guarded: a
        // missing field shows up as an "error:..." string instead of aborting the snapshot.
        private static string Snapshot()
        {
            var sb = new StringBuilder("{");
            Add(sb, "scene", Q(Application.loadedLevelName));
            object ui = Try(() => GameTypes.GetUserInfo());
            object funds = ui == null ? null : Try(() => GameTypes.GetFunds(ui));
            Add(sb, "gold", funds == null ? "null" : Try(() => GameTypes.FundsGold(funds).ToString()));
            Add(sb, "crystal", funds == null ? "null" : Try(() => GameTypes.FundsCrystal(funds).ToString()));
            Add(sb, "teeth", funds == null ? "null" : Try(() => GameTypes.FundsTeeth(funds).ToString()));
            // FinishedLevel is an anti-cheat ObscuredShort: its ToString() yields the decrypted number.
            Add(sb, "finished_level", ui == null ? "null" : Try(() => int.Parse(Reflect.Prop(ui.GetType(), "FinishedLevel").GetValue(ui, null).ToString()).ToString()));
            Add(sb, "common_items", Try(() => GameTypes.CommonItems().Count.ToString()));
            Add(sb, "common_ids", Try(() => SortedIds(GameTypes.CommonItems())));
            var heroes = new StringBuilder("[");
            var dict = (IDictionary)Try<object>(() => GameTypes.HeroesDict());
            if (dict != null)
            {
                bool first = true;
                foreach (DictionaryEntry e in dict)
                {
                    object h = e.Value;
                    if (!first) heroes.Append(",");
                    first = false;
                    int items = 0;
                    Try(() => { foreach (var _ in GameTypes.InventoryItems(GameTypes.HeroInventory(h))) items++; return ""; });
                    string equipped = Try(() => SortedIds((IEnumerable)Reflect.Prop(GameTypes.InventoryT, "Equiped").GetValue(GameTypes.HeroInventory(h), null)));
                    heroes.Append("{\"id\":" + Try(() => GameTypes.HeroId(h).ToString()) +
                                  ",\"type\":" + Q(Try(() => GameTypes.HeroTypeOf(h).ToString())) +
                                  ",\"exp\":" + Try(() => GameTypes.HeroExp(h).ToString()) +
                                  ",\"level\":" + Try(() => Reflect.Prop(h.GetType(), "Level").GetValue(h, null).ToString()) +
                                  ",\"items\":" + items +
                                  ",\"equipped_ids\":" + (IsJson(equipped) ? equipped : Q(equipped)) + "}");
                }
            }
            heroes.Append("]");
            Add(sb, "heroes", heroes.ToString());
            // Phase 5: the runtime switches this process loaded, the premium types recorded as
            // earned, and the last "New character unlocked" notice shown (or null).
            Add(sb, "flags", Try(() => Flags.Describe()));
            Add(sb, "earned", Try(() => EarnedTypes()));
            Add(sb, "hero_notice", SaveManager.LastHeroNotice == null ? "null" : Q(SaveManager.LastHeroNotice));
            sb.Length--;   // trailing comma
            return sb.Append("}").ToString();
        }

        private static void Add(StringBuilder sb, string k, string jsonValue)
        {
            sb.Append(Q(k)).Append(":").Append(IsJson(jsonValue) ? jsonValue : Q(jsonValue)).Append(",");
        }

        private static bool IsJson(string v)
        {
            if (v == null) return false;
            if (v == "null" || v.StartsWith("{") || v.StartsWith("[") || v.StartsWith("\"")) return true;
            double d;
            return double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d);
        }

        private static string Try(Func<string> f)
        {
            try { return f(); } catch (Exception ex) { return "error:" + ex.GetType().Name; }
        }

        private static T Try<T>(Func<T> f) where T : class
        {
            try { return f(); } catch { return null; }
        }

        // JSON string literal (JsonText.Quote, the helper's one JSON string writer).
        public static string Q(string s)
        {
            return JsonText.Quote(s);
        }

        private void Append(string file, string line)
        {
            try { File.AppendAllText(Path.Combine(_dir, file), line + "\n"); }
            catch (Exception ex) { Debug.Log("[EEHTest] write error: " + ex.Message); }
        }

        private bool _finished;
        private void Finish()
        {
            if (_finished) return;
            _finished = true;
            Append("done.json", "{\"done\":true,\"scene\":" + Q(Application.loadedLevelName) + "}");
            Debug.Log("[EEHTest] scenario finished");
        }

        private class StepRecord
        {
            public int n;
            public string cmd;
            public bool ok = true;
            public string detail = "";
            public string label;
            public string state;
            public float seconds;

            public void Fail(string why) { ok = false; detail = why; }

            public string ToJson()
            {
                var sb = new StringBuilder("{");
                sb.Append("\"n\":").Append(n).Append(",\"cmd\":").Append(Q(cmd))
                  .Append(",\"ok\":").Append(ok ? "true" : "false")
                  .Append(",\"detail\":").Append(Q(detail))
                  .Append(",\"seconds\":").Append(seconds.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
                if (label != null) sb.Append(",\"label\":").Append(Q(label));
                if (state != null) sb.Append(",\"state\":").Append(state);
                return sb.Append("}").ToString();
            }
        }
    }
}
