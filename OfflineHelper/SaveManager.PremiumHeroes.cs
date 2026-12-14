using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace EEHOffline
{
    // ===========================================================================
    // Premium heroes: the Monk (HeroType.Pandaren = 5), the Duelist (6) and the Engineer (7).
    // They were unreleased placeholders in the original client ("Coming soon", no stats, no
    // gear, no price); offline they play as reskins of Warrior, Knight and Archer (render shims in
    // SaveManager.PrefabPathFor / BaseHeroIndex).
    //
    // Phase 5 (BUILD_PROMPT 7.7, ISS-005; the earn route is the user's decision of 2026-12-07):
    //   * "All heroes available" ON (Flags.UnlockAllHeroesKey = true): all three exist, created
    //     at every Awake if missing, exactly as before Phase 5. Nothing is recorded as earned.
    //   * OFF (also the default when the key or the file is absent): the earn route. A premium
    //     hero exists only once EARNED by clearing its campaign area (CampaignRules: Desert 14 ->
    //     Monk, Swamp 23 -> Duelist, Winter 32 -> Engineer). The award happens on the Awake after
    //     the clear (the first return home) or, for a save already past the level, at the first
    //     Awake of the session. It creates the hero at its fixed id (4/5/6) and, only once the
    //     hero exists, writes offline_hero_earned_<type> = 1 (travels with the save) and queues the
    //     original "New character unlocked" alert (Screens:CharacterUnlocked.Confirm.*, formatted
    //     with HeroType.Name(), the original's call with its OK button), one hero per alert and one
    //     alert per home arrival (the hook SkipTutorialIfRequested). A hero created by the earn
    //     route in Awake gets the stored leader and party choices back (RestorePartyLeader again).
    //   * No grandfathering: heroes created by the ON switch are not earned; switching it off
    //     removes them until earned (their stored gear, exp and party choices stay in the save and
    //     come back with them).
    //   * Exp of ids 4-6 now persists (offline_hero_exp_<id>), like ids 0-3: RestorePremiumHeroExp
    //     after the Awake IL restore loop, PersistPremiumHeroExp from the mission-finish persist.
    //
    // EXISTENCE RULE: always ask the heroes dict (HeroById), never GetHeroView (it returns
    // CurrentHero for a missing id) or GetHeroIdByType (it filters on AccountId == UserInfo.Id,
    // which is not reconciled yet when CreateAllHeroesOffline runs in Awake).
    //
    // Patcher contract: CreateAllHeroesOffline (existing, right after SetLeader),
    // RestorePremiumHeroExp (after the 0-3 exp IL loop), GrantEarnedPremiumHeroes (right after
    // GrantAreaClearPotions), PersistPremiumHeroExp (in SendResult's persist list, before
    // ObscuredPrefs.Save); all public static void (), all never throw.
    // ===========================================================================
    public static partial class SaveManager
    {
        // Types whose "New character unlocked" alert is waiting for the next home arrival.
        private static List<int> _pendingHeroNotices;

        // The last notice shown ("<title>: <message>"), for the TestDriver snapshot; null if none.
        public static string LastHeroNotice;

        // ---- Injected entry points ----

        // Awake, right after SetLeader (before the exp/inventory/party restore): ensure the premium
        // heroes this session should have. ON: all three. OFF: only the earned ones.
        public static void CreateAllHeroesOffline()
        {
            try
            {
                bool all = Flags.On(Flags.UnlockAllHeroesKey);
                var present = new List<string>();
                foreach (int type in CampaignRules.PremiumTypes())
                {
                    if (!all && !IsHeroEarned(type)) continue;
                    if (EnsurePremiumHero(type) != null) present.Add(CampaignRules.EnglishName(type));
                }
                Debug.Log("[OfflinePatch] CreateAllHeroesOffline: unlock-all " + (all ? "on" : "off (earn route)")
                    + ", premium heroes present=[" + string.Join(",", present.ToArray()) + "]");
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] CreateAllHeroesOffline error: " + ex); }
        }

        // Awake, right after GrantAreaClearPotions (exp, party and inventory are restored by then):
        // the earn route. Inert while "All heroes available" is on.
        public static void GrantEarnedPremiumHeroes()
        {
            try
            {
                if (Flags.On(Flags.UnlockAllHeroesKey)) return;
                int finished = ReadFinishedLevel();
                if (finished < 0) return;
                bool created = false;
                foreach (int type in CampaignRules.PremiumTypes())
                {
                    if (!CampaignRules.EarnedNow(type, finished)) continue;
                    bool present = HeroById(CampaignRules.FixedHeroId(type)) != null;
                    if (IsHeroEarned(type) && present) continue;
                    if (EarnPremiumHero(type, "campaign area cleared (finished level " + finished + ")") && !present) created = true;
                }
                // RestorePartyLeader ran earlier in this Awake, before these heroes existed, so it
                // skipped them as leader and as party targets: run it again, or the next persist
                // would write Awake's defaults over the stored choices.
                if (created) RestorePartyLeader();
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] GrantEarnedPremiumHeroes error: " + ex); }
        }

        // Awake, after the IL loop that restores ids 0-3: the saved exp of every premium hero that
        // exists. A hero with no saved exp keeps what it has (no key is not "exp 0").
        public static void RestorePremiumHeroExp()
        {
            try
            {
                var sb = new System.Text.StringBuilder();
                for (long id = CampaignRules.FirstPremiumHeroId; id <= CampaignRules.LastHeroId; id++)
                {
                    object hero = HeroById(id);
                    if (hero == null) continue;
                    int saved = RestoreExpFor(hero, id);
                    sb.Append(" h").Append(id).Append("=").Append(saved < 0 ? "unsaved" : saved.ToString());
                }
                if (sb.Length > 0) Debug.Log("[OfflinePatch] RestorePremiumHeroExp:" + sb);
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] RestorePremiumHeroExp error: " + ex); }
        }

        // Mission finish (SendResult's persist list, next to the IL writes for ids 0-3), and the
        // TestDriver grant_exp command: write offline_hero_exp_<id> for every premium hero that
        // exists. Absent heroes keep their stored value. The caller saves (ObscuredPrefs.Save).
        public static void PersistPremiumHeroExp()
        {
            try
            {
                for (long id = CampaignRules.FirstPremiumHeroId; id <= CampaignRules.LastHeroId; id++)
                {
                    object hero = HeroById(id);
                    if (hero == null) continue;
                    GameTypes.KeysSetInt(CampaignRules.ExpKey(id), GameTypes.HeroExp(hero));
                }
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] PersistPremiumHeroExp error: " + ex); }
        }

        // ---- The earn function (milestone and the TestDriver earn_premium command) ----

        // Makes sure the premium hero exists at its fixed id; once it does, records the type as
        // earned, queues the unlock alert the first time and saves. A hero that cannot be created
        // (its fixed id held by another type) is neither recorded nor announced, so a later Awake
        // tries again. Returns true when the hero exists afterwards.
        public static bool EarnPremiumHero(int heroType, string reason)
        {
            try
            {
                if (!CampaignRules.IsPremiumType(heroType)) { Debug.Log("[OfflinePatch] EarnPremiumHero: type " + heroType + " is not a premium hero"); return false; }
                bool wasEarned = IsHeroEarned(heroType);
                object hero = EnsurePremiumHero(heroType);
                if (hero != null && !wasEarned)
                {
                    GameTypes.KeysSetInt(CampaignRules.EarnedKey(heroType), 1);
                    QueueHeroNotice(heroType);
                    GameTypes.ObscuredPrefsSave();
                }
                Debug.Log("[OfflinePatch] EarnPremiumHero: " + CampaignRules.EnglishName(heroType) + " (type " + heroType
                    + ", id " + CampaignRules.FixedHeroId(heroType) + ") " + (wasEarned ? "already earned" : "earned now")
                    + ", hero " + (hero != null ? "present" : "MISSING, not recorded as earned") + "; " + reason);
                return hero != null;
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] EarnPremiumHero error: " + ex); return false; }
        }

        public static bool IsHeroEarned(int heroType)
        {
            try { return GameTypes.KeysGetInt(CampaignRules.EarnedKey(heroType), 0) == 1; }
            catch { return false; }
        }

        // ---- Hero lookup and creation ----

        // The hero with this id, or null when the heroes dict has none (never CurrentHero).
        internal static object HeroById(long id)
        {
            IDictionary heroes = GameTypes.HeroesDict();
            if (heroes == null || !heroes.Contains(id)) return null;   // boxed long: the dict's key type
            return heroes[id];
        }

        // Any hero of this type wherever its id is, or null (also the TestDriver's hero lookup).
        internal static object HeroByType(int heroType)
        {
            IDictionary heroes = GameTypes.HeroesDict();
            if (heroes == null) return null;
            foreach (DictionaryEntry e in heroes)
                if (e.Value != null && Convert.ToInt32(GameTypes.HeroTypeOf(e.Value)) == heroType) return e.Value;
            return null;
        }

        // Makes sure one premium hero exists, at its fixed id when it has to be created. Returns it,
        // or null when it cannot be (another type already holds the fixed id). A hero created
        // mid-session (inventory already restored) gets its stored items back before the inventory
        // is persisted again, so the gear of a returning hero is not overwritten by starter gear.
        private static object EnsurePremiumHero(int heroType)
        {
            int id = CampaignRules.FixedHeroId(heroType);
            if (id < 0) return null;
            object existing = HeroByType(heroType);
            if (existing != null) return existing;
            if (HeroById(id) != null)
            {
                Debug.Log("[OfflinePatch] EnsurePremiumHero: id " + id + " is held by another hero type; " + CampaignRules.EnglishName(heroType) + " not created");
                return null;
            }
            object typeBoxed = Enum.ToObject(GameTypes.T("HeroType"), (byte)heroType);
            bool midSession = _inventoryReady;
            bool partyGuard = _partyRestoreInProgress;
            _inventoryReady = false;           // no persist during CreateNewHero's default-gear churn
            _partyRestoreInProgress = true;    // nor of the new hero's default party over its stored one
            try
            {
                object hero = GameTypes.CreateNewHero(id, typeBoxed, new long[] { 0L, 1L });
                if (hero == null) return null;
                GameTypes.UpdateHero(hero);
                GiveStarterGear(hero, typeBoxed);
                if (midSession) RestoreHeroItemsOf(hero);
                RestoreExpFor(hero, id);
                return hero;
            }
            finally
            {
                _partyRestoreInProgress = partyGuard;
                if (midSession) { _inventoryReady = true; PersistInventory(); }
            }
        }

        // Sets the hero's exp from offline_hero_exp_<id> when that key exists; returns the value
        // used, or -1 when nothing was saved (the hero keeps its exp).
        private static int RestoreExpFor(object hero, long id)
        {
            int saved = GameTypes.KeysGetInt(CampaignRules.ExpKey(id), -1);
            if (saved >= 0) GameTypes.SetHeroExp(hero, saved);
            return saved;
        }

        private static void RestoreHeroItemsOf(object hero)
        {
            try
            {
                var keysT = Asm.GetType("Keys");
                var getStringM = keysT.GetMethod("GetString", BindingFlags.Static | BindingFlags.Public, null, new Type[] { typeof(string), typeof(string) }, null);
                if ((string)getStringM.Invoke(null, new object[] { "offline_inv_saved", "" }) != "1") return;
                var deserToItems = Asm.GetType("ItemResponseData").GetMethod("DeserializeToGameItems", BindingFlags.Static | BindingFlags.Public);
                RestoreHeroItems(hero, getStringM, deserToItems);
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] RestoreHeroItemsOf error: " + ex); }
        }

        // Best-effort type-matching weapon + armor from InvDatabase (premium types have no default
        // gear; HeroData.AddDefaultItem is null-guarded by the patcher).
        private static void GiveStarterGear(object hero, object heroTypeBoxed)
        {
            try
            {
                object inv = GameTypes.HeroInventory(hero);
                if (inv == null) return;
                object invDb = GameTypes.InvDbInstance;
                if (invDb == null) return;
                var items = Reflect.Field(GameTypes.InvDatabaseT, "items").GetValue(invDb) as System.Collections.IEnumerable;
                if (items == null) return;
                var invBaseItemT = GameTypes.InvBaseItemT;
                var eqSlotT = GameTypes.T("EquippedSlotType");
                int wantType = Convert.ToInt32(heroTypeBoxed);
                for (int slot = 1; slot <= 2; slot++) // 1=Weapon, 2=Armor
                {
                    object best = null;
                    foreach (var it in items)
                    {
                        if (it == null) continue;
                        int itType = Convert.ToInt32(Reflect.Prop(invBaseItemT, "Type").GetValue(it, null));
                        int itSlot = Convert.ToInt32(Reflect.Field(invBaseItemT, "slot").GetValue(it));
                        if (itType == wantType && itSlot == slot) { best = it; break; }
                    }
                    if (best == null) continue;
                    object gi = Activator.CreateInstance(GameTypes.InvGameItemT, new object[] { best });
                    GameTypes.InventoryAddItem(inv, gi);
                    GameTypes.InventoryEquipItem(inv, gi, Enum.ToObject(eqSlotT, (byte)slot));
                }
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] GiveStarterGear error: " + ex); }
        }

        // UserInfo.FinishedLevel (an anti-cheat ObscuredShort) as a plain int, or -1 when unreadable.
        internal static int ReadFinishedLevel()
        {
            try
            {
                object ui = GameTypes.GetUserInfo();
                if (ui == null) return -1;
                object finishedObj = Reflect.Prop(GameTypes.UserInfoT, "FinishedLevel").GetValue(ui, null);
                if (finishedObj == null) return -1;
                var ft = finishedObj.GetType();
                var opImp = ft.GetMethod("op_Implicit", new Type[] { ft });
                return (opImp != null) ? Convert.ToInt32(opImp.Invoke(null, new object[] { finishedObj })) : Convert.ToInt32(finishedObj);
            }
            catch { return -1; }
        }

        // ---- The unlock alert ----

        private static void QueueHeroNotice(int heroType)
        {
            if (_pendingHeroNotices == null) _pendingHeroNotices = new List<int>();
            if (!_pendingHeroNotices.Contains(heroType)) _pendingHeroNotices.Add(heroType);
        }

        // Home arrival (SkipTutorialIfRequested's finally): the "New character unlocked" alert for
        // the first hero waiting, in the game's own words and language, one hero per alert as the
        // original shows it; the others wait for the next home arrivals (an alert replaces the one
        // on screen, so two in a row would show only the last). The hero leaves the queue (and
        // LastHeroNotice is set) only when the alert call succeeded. The queue lives in memory:
        // quitting before a home arrival drops the notice (never the hero, already saved as earned).
        public static void ShowPendingHeroNotices()
        {
            try
            {
                List<int> pending = _pendingHeroNotices;
                if (pending == null || pending.Count == 0) return;
                string name = HeroTypeName(pending[0]);
                string title = LanguageText("Screens:CharacterUnlocked.Confirm.Title", null, "New character unlocked");
                string message = LanguageText("Screens:CharacterUnlocked.Confirm.Message", name,
                    "You may now play with a new character. Find the " + name + " in the list of heroes and select it.");
                if (!UnlockAlert(title, message))
                {
                    Debug.Log("[OfflinePatch] HeroUnlockNotice NOT shown (alert unavailable), kept for the next home arrival: " + name);
                    return;
                }
                pending.RemoveAt(0);
                LastHeroNotice = title + ": " + message;
                Debug.Log("[OfflinePatch] HeroUnlockNotice shown: " + LastHeroNotice
                    + (pending.Count > 0 ? " (" + pending.Count + " more at the next home arrivals)" : ""));
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] ShowPendingHeroNotices error: " + ex); }
        }

        // The original's unlock alert call (ChooseHeroMenu): AlertManager.ShowAlert(title, message,
        // { AlertManager.HideAlert }, { Language.Get("General.OK") }, SoundType.Click). Falls back to
        // the two-argument ShowAlert when that overload or its types cannot be found. Never throws.
        private static bool UnlockAlert(string title, string message)
        {
            try
            {
                Type alertT = Asm.GetType("AlertManager");
                Type actionT = Asm.GetType("DelegateButton+ButtonAction");
                Type soundT = Asm.GetType("OnClickSound+SoundType");
                MethodInfo hide = alertT != null ? alertT.GetMethod("HideAlert", BindingFlags.Static | BindingFlags.Public, null, Type.EmptyTypes, null) : null;
                MethodInfo show = alertT != null && actionT != null && soundT != null
                    ? alertT.GetMethod("ShowAlert", BindingFlags.Static | BindingFlags.Public, null,
                        new Type[] { typeof(string), typeof(string), actionT.MakeArrayType(), typeof(string[]), soundT }, null)
                    : null;
                if (show == null || hide == null) return GameAlert(title, message);
                Array actions = Array.CreateInstance(actionT, 1);
                actions.SetValue(Delegate.CreateDelegate(actionT, hide.DeclaringType, hide.Name), 0);
                string ok = LanguageText("General.OK", null, "OK");
                show.Invoke(null, new object[] { title, message, actions, new string[] { ok }, Enum.Parse(soundT, "Click") });
                return true;
            }
            catch (Exception ex) { Debug.Log("[OfflinePatch] UnlockAlert failed: " + (ex.InnerException ?? ex).GetType().Name); return false; }
        }

        // The localized name the original uses in hero lists: EnumExtensions.Name(HeroType)
        // ("Monk" for Pandaren in English). Not GameType(), which prints "Pandaren" for types 5-7.
        private static string HeroTypeName(int heroType)
        {
            try
            {
                Type heroTypeT = GameTypes.T("HeroType");
                MethodInfo name = GameTypes.T("EnumExtensions").GetMethod("Name", BindingFlags.Static | BindingFlags.Public, null, new Type[] { heroTypeT }, null);
                string s = name != null ? (string)name.Invoke(null, new object[] { Enum.ToObject(heroTypeT, (byte)heroType) }) : null;
                if (!string.IsNullOrEmpty(s)) return s;
            }
            catch { }
            return CampaignRules.EnglishName(heroType);
        }

        // Language.Get(key) or, with an argument, Language.GetFormatted(key, arg); the fallback
        // when the lookup fails or returns nothing.
        private static string LanguageText(string key, string arg, string fallback)
        {
            try
            {
                Type langT = GameTypes.T("Language");
                object s = arg == null
                    ? langT.GetMethod("Get", BindingFlags.Static | BindingFlags.Public, null, new Type[] { typeof(string) }, null).Invoke(null, new object[] { key })
                    : langT.GetMethod("GetFormatted", BindingFlags.Static | BindingFlags.Public, null, new Type[] { typeof(string), typeof(object[]) }, null).Invoke(null, new object[] { key, new object[] { arg } });
                string text = s as string;
                if (!string.IsNullOrEmpty(text) && text != key) return text;
            }
            catch { }
            return fallback;
        }
    }
}
