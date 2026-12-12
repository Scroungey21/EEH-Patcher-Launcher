using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace EEHOffline
{
    // ===========================================================================
    // Phase 5 probes and test commands of the in-process scenario runner (see TestDriver.cs for
    // the command list). Like every TestDriver step they only execute and record; the harness
    // (restoration/tools/scenario.py) evaluates. Each one records its result as the step's state
    // under the label = the command name, i.e. S["probe_exp"]["ratio"] in a scenario expectation.
    // Inert like the rest of TestDriver: nothing here runs unless <game>/eeh_test/scenario.txt exists.
    // ===========================================================================
    public partial class TestDriver
    {
        private const int BoarMobType = 2;   // MobType.Boar, a Forest mob with stats at every level

        // Runs a Phase 5 command; false when a[0] is not one (the caller reports "unknown command").
        private bool RunProbe(string[] a, StepRecord rec)
        {
            rec.label = a[0];
            switch (a[0])
            {
                case "probe_party_exp": ProbePartyExp(a, rec); return true;
                case "probe_exp": ProbeExp(a, rec); return true;
                case "probe_available": ProbeAvailable(a, rec); return true;
                case "probe_double_click": ProbeDoubleClick(rec); return true;
                case "probe_filters": ProbeFilters(rec); return true;
                case "probe_carousel": ProbeCarousel(rec); return true;
                case "jit_selftest": JitSelftest(rec); return true;
                case "grant_exp": GrantExp(a, rec); return true;
                case "earn_premium": EarnPremium(a, rec); return true;
                case "change_leader": ChangeLeader(a, rec); return true;
                case "jit_prepare": JitPrepare(a, rec); return true;
                default: rec.label = null; return false;
            }
        }

        // probe_party_exp <n>: the party share of a leader gain of n (original 30%, switch on 60%).
        private static void ProbePartyExp(string[] a, StepRecord rec)
        {
            int n = a.Length > 1 ? int.Parse(a[1]) : 1000;
            var m = Reflect.Method(GameTypes.FinishLevelHelperT, "GetPartyExp", typeof(int));
            int party = (int)m.Invoke(null, new object[] { n });
            rec.state = "{\"leaderExp\":" + n + ",\"partyExp\":" + party + "}";
            rec.detail = "GetPartyExp(" + n + ") = " + party;
        }

        // probe_exp <heroLevel>: base exp of 10 Boars two levels above the hero, then the replay
        // total (isFirstTime false, no wisdom scroll, not solo). ratio = fullExp / getExp: 1 with
        // the replay bonus off (original), 3 with it on. getExp 0 fails the step (no 0/0 pass).
        private static void ProbeExp(string[] a, StepRecord rec)
        {
            int heroLevel = a.Length > 1 ? int.Parse(a[1]) : 12;
            int mobLevel = Math.Min(heroLevel + 2, 255);
            Type dictT = typeof(Dictionary<,>).MakeGenericType(GameTypes.MobTypeLevelT, typeof(ushort));
            var mobs = (IDictionary)Activator.CreateInstance(dictT);
            mobs.Add(GameTypes.NewMobTypeLevel((short)((BoarMobType << 8) + mobLevel)), (ushort)10);
            Type helperT = GameTypes.FinishLevelHelperT;
            int getExp = (int)Reflect.Method(helperT, "GetExp", 2).Invoke(null, new object[] { mobs, (byte)heroLevel });
            MethodInfo full = Reflect.Method(helperT, "GetFullExp", 6);
            object progress = Enum.ToObject(full.GetParameters()[3].ParameterType, 0);   // LevelProgressType.Forest1 (unused on a replay)
            int fullExp = (int)full.Invoke(null, new object[] { mobs, (byte)heroLevel, false, progress, false, false });
            string ratio = getExp == 0 ? "null" : ((double)fullExp / getExp).ToString("R", CultureInfo.InvariantCulture);
            rec.state = "{\"heroLevel\":" + heroLevel + ",\"mobLevel\":" + mobLevel + ",\"mobCount\":10,\"getExp\":" + getExp
                      + ",\"fullExp\":" + fullExp + ",\"ratio\":" + ratio + "}";
            rec.detail = "getExp " + getExp + " fullExp " + fullExp + " ratio " + ratio;
            if (getExp == 0) rec.Fail("getExp is 0, ratio undefined (" + rec.detail + ")");
        }

        // probe_available <Type>..: the patched EnumExtensions.IsAvailable per type (default: the
        // three premium types). Original: false for Pandaren/Duelist/Engineer.
        private static void ProbeAvailable(string[] a, StepRecord rec)
        {
            string[] names = a.Length > 1 ? Tail(a) : new[] { "Pandaren", "Duelist", "Engineer" };
            Type heroTypeT = GameTypes.T("HeroType");
            MethodInfo isAvailable = Reflect.Method(GameTypes.T("EnumExtensions"), "IsAvailable", heroTypeT);
            var sb = new StringBuilder("{");
            foreach (string name in names)
            {
                bool ok = (bool)isAvailable.Invoke(null, new object[] { Enum.ToObject(heroTypeT, (byte)ParseHeroType(name)) });
                if (sb.Length > 1) sb.Append(",");
                sb.Append(Q(name)).Append(":").Append(B(ok));
            }
            rec.state = sb.Append("}").ToString();
            rec.detail = "IsAvailable " + rec.state;
        }

        // probe_double_click: Reset first (the click state is static), two RegisterClick calls at
        // the same point in the same frame, Reset again. Original (false, true); switch on (false, false).
        private static void ProbeDoubleClick(StepRecord rec)
        {
            Type t = Reflect.FindType("Hero+DoubleClickRecognission") ?? Reflect.FindType("DoubleClickRecognission");
            if (t == null) { rec.Fail("Hero/DoubleClickRecognission not found"); return; }
            MethodInfo reset = Reflect.Method(t, "Reset", 0);
            MethodInfo register = Reflect.Method(t, "RegisterClick", 1);
            var at = new Vector2(100f, 100f);
            reset.Invoke(null, null);
            bool first = (bool)register.Invoke(null, new object[] { at });
            bool second = (bool)register.Invoke(null, new object[] { at });
            reset.Invoke(null, null);
            rec.state = "{\"first\":" + B(first) + ",\"second\":" + B(second) + "}";
            rec.detail = "RegisterClick x2 -> " + first + ", " + second;
        }

        // probe_filters: every helper-side switch decision, called directly. Off (original) /
        // on: deadForExp_true true/false, mapDragFactor 1/8, raidIntroWait_5 5/2.5,
        // partyExpRate_0_3 0.3/0.6, repeatExpBonus_100_replay 100/300, areaClearFlasks false/true,
        // resourceSwap false/true, earnRouteActive true/false; priceLabel_passthrough is the label
        // text the shop shows for an original "$1.99" (itself when the swap is off).
        private static void ProbeFilters(StepRecord rec)
        {
            bool? skip = Flags.Get(Flags.SkipTutorialKey);
            rec.state = "{\"deadForExp_true\":" + B(Flags.DeadForExp(true))
                + ",\"mapDragFactor\":" + F(Flags.MapDragFactor())
                + ",\"raidIntroWait_5\":" + F(Flags.RaidIntroWait(5f))
                + ",\"partyExpRate_0_3\":" + F(Flags.PartyExpRate(0.3f))
                + ",\"repeatExpBonus_100_replay\":" + SaveManager.RepeatExpBonus(100, false)
                + ",\"repeatExpBonus_100_first\":" + SaveManager.RepeatExpBonus(100, true)
                + ",\"areaClearFlasks\":" + B(Flags.On(Flags.AreaClearFlasksKey))
                + ",\"resourceSwap\":" + B(Flags.On(Flags.ResourceSwapKey))
                + ",\"unlockAllHeroes\":" + B(Flags.On(Flags.UnlockAllHeroesKey))
                + ",\"earnRouteActive\":" + B(!Flags.On(Flags.UnlockAllHeroesKey))
                + ",\"skipTutorialSwitch\":" + (skip.HasValue ? B(skip.Value) : "null")
                + ",\"priceLabel_passthrough\":" + Q(SaveManager.PriceLabel("$1.99", 1))
                + "}";
            rec.detail = "filters recorded";
        }

        // probe_carousel: live (active) ChooseHeroMenu and SelectHeroSection objects; the premium
        // unlock carousel is unreachable offline, so both are expected to be 0 outside MainMenu.
        private static void ProbeCarousel(StepRecord rec)
        {
            var sb = new StringBuilder("{\"scene\":" + Q(Application.loadedLevelName));
            foreach (string name in new[] { "ChooseHeroMenu", "SelectHeroSection" })
            {
                Type t = Reflect.FindType(name);
                string count = t == null ? Q("type missing")
                             : !typeof(UnityEngine.Object).IsAssignableFrom(t) ? Q("not a UnityEngine.Object")
                             : UnityEngine.Object.FindObjectsOfType(t).Length.ToString();
                sb.Append(",").Append(Q(name)).Append(":").Append(count);
            }
            rec.state = sb.Append("}").ToString();
            rec.detail = rec.state;
        }

        // jit_selftest: invoke the patched private AccountState.AddExp(ref int, ExperienceType,
        // out HeroData) ITSELF (amount 100, ExperienceType.None, so it returns before the party loop),
        // which JIT-compiles the whole method; record the inner exception if any; then reset
        // FakeExp on the leader and the party the way SaveManager.ExpSelfTest does. Never uses
        // ExpSelfTest's return value (it returns true even on failure).
        private static void JitSelftest(StepRecord rec)
        {
            object hero = GameTypes.CurrentHero;
            if (hero == null) { rec.state = "{\"ok\":false,\"error\":\"no current hero\"}"; rec.Fail("no current hero"); return; }
            MethodInfo addExp = Reflect.Method(GameTypes.AccountStateT, "AddExp", 3);
            if (addExp == null) { rec.state = "{\"ok\":false,\"error\":\"AddExp not found\"}"; rec.Fail("AddExp not found"); return; }
            object none = Enum.Parse(GameTypes.T("ExperienceType"), "None");
            int before = GameTypes.HeroExp(hero), after = before;
            string error = null;
            try { addExp.Invoke(null, new object[] { 100, none, null }); after = GameTypes.HeroExp(hero); }
            catch (TargetInvocationException tie) { Exception inner = tie.InnerException ?? tie; error = inner.GetType().FullName + ": " + inner.Message; }
            catch (Exception ex) { error = ex.GetType().FullName + ": " + ex.Message; }
            finally { SaveManager.ResetFakeExpOf(hero); }
            int reset = GameTypes.HeroExp(hero);
            rec.state = "{\"ok\":" + B(error == null) + ",\"error\":" + (error == null ? "null" : Q(error))
                      + ",\"before\":" + before + ",\"after\":" + after + ",\"reset\":" + reset + "}";
            rec.detail = error == null ? "AddExp ran: " + before + " -> " + after + ", reset " + reset : "AddExp failed: " + error;
            if (error != null) rec.Fail(rec.detail);
        }


        // grant_exp <Type> <n>: adds n exp to that hero with set_Exp, then persists it the way a
        // mission finish does: SaveManager.PersistPremiumHeroExp for ids 4-6 (the helper the
        // SendResult injection calls), offline_hero_exp_<id> for ids 0-3; then ObscuredPrefs.Save.
        private static void GrantExp(string[] a, StepRecord rec)
        {
            int type = ParseHeroType(a[1]);
            int n = a.Length > 2 ? int.Parse(a[2]) : 1000;
            object hero = SaveManager.HeroByType(type);
            if (hero == null) { rec.Fail("no hero of type " + a[1]); return; }
            long id = GameTypes.HeroId(hero);
            int before = GameTypes.HeroExp(hero);
            GameTypes.SetHeroExp(hero, before + n);
            int after = GameTypes.HeroExp(hero);
            if (id >= CampaignRules.FirstPremiumHeroId) SaveManager.PersistPremiumHeroExp();
            else GameTypes.KeysSetInt(CampaignRules.ExpKey(id), after);
            GameTypes.ObscuredPrefsSave();
            object level = Reflect.Prop(hero.GetType(), "Level").GetValue(hero, null);
            rec.state = "{\"type\":" + type + ",\"id\":" + id + ",\"before\":" + before + ",\"after\":" + after + ",\"level\":" + level + "}";
            rec.detail = a[1] + " id " + id + " exp " + before + " -> " + after;
        }

        // earn_premium <Type>: the earn route's own function (SaveManager.EarnPremiumHero), as the
        // area-clear milestone calls it.
        private static void EarnPremium(string[] a, StepRecord rec)
        {
            int type = ParseHeroType(a[1]);
            bool present = SaveManager.EarnPremiumHero(type, "TestDriver earn_premium");
            rec.state = "{\"type\":" + type + ",\"id\":" + CampaignRules.FixedHeroId(type) + ",\"present\":" + B(present)
                      + ",\"earned\":" + B(SaveManager.IsHeroEarned(type)) + "}";
            rec.detail = a[1] + " present=" + present;
            if (!present) rec.Fail("earn_premium " + a[1] + ": hero not present afterwards");
        }

        // change_leader <Type>: the hero-profile "change leader" path (SaveManager.ChangeLeaderToProfileHero),
        // which persists the leader and reloads HomeScene (or Castle): follow it with wait_scene.
        private static void ChangeLeader(string[] a, StepRecord rec)
        {
            int type = ParseHeroType(a[1]);
            object hero = SaveManager.HeroByType(type);
            if (hero == null) { rec.Fail("no hero of type " + a[1]); return; }
            SaveManager.ChangeLeaderToProfileHero(hero);
            rec.state = "{\"type\":" + type + ",\"id\":" + GameTypes.HeroId(hero) + "}";
            rec.detail = "leader -> " + a[1];
        }

        // jit_prepare <Type> <Method>: asks the runtime to compile one method without running it,
        // for patched code no scenario reaches (FollowFinger.Update on the world map, the raid
        // intros' PerformIntro iterator bodies). <Type> may be a nested name ("Outer+Inner") or,
        // for an iterator, the outer type with Method "PerformIntro": then every compiler-made
        // nested type whose name contains "PerformIntro" has its MoveNext prepared. Records, per
        // method, PrepareMethod and GetFunctionPointer outcomes. WEAK EVIDENCE: whether Unity 4.6's
        // Mono really JIT-compiles on either call is unverified, so "ok" proves only that nothing
        // threw; an InvalidProgramException here, however, is a real failure.
        private static void JitPrepare(string[] a, StepRecord rec)
        {
            Type t = a.Length > 1 ? Reflect.FindType(a[1]) : null;
            if (t == null || a.Length < 3) { rec.Fail("usage: jit_prepare <Type> <Method>; type found=" + (t != null)); return; }
            var targets = new List<MethodInfo>();
            foreach (MethodInfo m in t.GetMethods(Reflect.All)) if (m.Name == a[2] && !m.IsAbstract && !m.ContainsGenericParameters) targets.Add(m);
            foreach (Type nested in t.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
                if (nested.Name.Contains(a[2]))
                {
                    MethodInfo moveNext = nested.GetMethod("MoveNext", Reflect.AllInstance);
                    if (moveNext != null) targets.Add(moveNext);
                }
            if (targets.Count == 0) { rec.Fail("no method " + a[1] + "." + a[2] + " (nor an iterator type for it)"); return; }
            var sb = new StringBuilder("{\"methods\":[");
            bool allOk = true;
            for (int i = 0; i < targets.Count; i++)
            {
                MethodInfo m = targets[i];
                string error = null;
                try
                {
                    System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(m.MethodHandle);
                    m.MethodHandle.GetFunctionPointer();
                }
                catch (Exception ex) { Exception e = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex; error = e.GetType().FullName + ": " + e.Message; }
                allOk &= error == null;
                if (i > 0) sb.Append(",");
                sb.Append("{\"method\":").Append(Q(m.DeclaringType.Name + "." + m.Name)).Append(",\"ok\":").Append(B(error == null))
                  .Append(",\"error\":").Append(error == null ? "null" : Q(error)).Append("}");
            }
            rec.state = sb.Append("],\"ok\":").Append(B(allOk)).Append("}").ToString();
            rec.detail = targets.Count + " method(s) prepared, ok=" + allOk;
            if (!allOk) rec.Fail(rec.state);
        }

        // ---- small helpers ----

        // "[5,6]": the premium types recorded as earned in the save.
        private static string EarnedTypes()
        {
            var parts = new List<string>();
            foreach (int type in CampaignRules.PremiumTypes())
                if (SaveManager.IsHeroEarned(type)) parts.Add(type.ToString());
            return "[" + string.Join(",", parts.ToArray()) + "]";
        }


        // A HeroType name (any case; "Monk" = Pandaren) or its number.
        private static int ParseHeroType(string name)
        {
            int n;
            if (int.TryParse(name, out n)) return n;
            if (string.Equals(name, "Monk", StringComparison.OrdinalIgnoreCase)) return CampaignRules.PandarenType;
            return Convert.ToInt32(Enum.Parse(GameTypes.T("HeroType"), name, true));
        }

        private static string[] Tail(string[] a)
        {
            var rest = new string[a.Length - 1];
            Array.Copy(a, 1, rest, 0, rest.Length);
            return rest;
        }

        private static string B(bool b) { return b ? "true" : "false"; }

        private static string F(float f) { return f.ToString("R", CultureInfo.InvariantCulture); }
    }
}
