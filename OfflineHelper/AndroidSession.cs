#if EEH_ANDROID
using System;
using System.Collections.Generic;
using UnityEngine;

namespace EEHOffline
{
    public static class AndroidSession
    {
        private static readonly string[] StarterHeroes = { "AxeMan", "SwordsMan", "Archer" };
        private static readonly int[] MissionBagItems = { 22, 23, 37 };
        private static long _loadedGuestId;

        public static void RestoreGuest() { LoadGuest(false); }

        public static void EnterGuest() { LoadGuest(true); }

        private static void LoadGuest(bool create)
        {
            Type account = Reflect.FindType("AccountState");
            object settings = Reflect.GetProp(null, account, "LocalSettings");
            Type settingsType = settings.GetType();
            long id = (long)Reflect.GetProp(settings, settingsType, "DeviceUserId");
            if (id == 0)
            {
                if (!create) return;
                id = DateTime.UtcNow.Ticks;
                Reflect.SetProp(settings, settingsType, "DeviceUserId", id);
            }

            object user = GameTypes.GetUserInfo();
            Type userType = user.GetType();
            if (_loadedGuestId == id) return;

            string name = (string)Reflect.GetProp(settings, settingsType, "DeviceUserName");
            if (name == null) name = string.Empty;
            Reflect.SetProp(user, userType, "PartyName", name);
            Reflect.SetProp(user, userType, "Id", id);
            RestoreAccount(user, userType);
            InitializeParty(account, id, name, Reflect.GetProp(settings, settingsType, "DeviceUserLastHeroType"));
            SaveManager.RestoreInventory();
            AndroidDungeon.Restore();
            SaveManager.PopulateLocalQuests(false);
            Reflect.SetProp(settings, settingsType, "LoggedInOnce", true);
            PlayerPrefs.Save();
            _loadedGuestId = id;
            Debug.Log("[EEHAndroid] Local guest initialized");
        }

        private static void InitializeParty(Type account, long id, string name, object preferredHero)
        {
            Type heroType = Reflect.FindType("HeroData");
            var createHero = Reflect.Method(heroType, "CreateNewHero", 3);
            var updateHero = Reflect.Method(account, "UpdateHero", 1);
            Reflect.Method(account, "ClearHeroes", 0).Invoke(null, null);
            for (int i = 0; i < StarterHeroes.Length; i++)
            {
                object kind = Enum.Parse(preferredHero.GetType(), StarterHeroes[i]);
                int heroId = i + 1;
                var companions = new long[] { ((i + 1) % StarterHeroes.Length) + 1, ((i + 2) % StarterHeroes.Length) + 1 };
                object hero = createHero.Invoke(null, new object[] { heroId, kind, companions });
                Reflect.SetProp(hero, heroType, "AccountId", id);
                Reflect.SetProp(hero, heroType, "AccountName", name);
                Reflect.SetProp(hero, heroType, "Exp", GameTypes.KeysGetInt("offline_hero_exp_" + heroId, 0));
                AndroidSkills.Restore(hero);
                updateHero.Invoke(null, new[] { hero });
            }
            long leaderId = GameTypes.GetHeroIdByType(preferredHero);
            Reflect.Method(account, "SetLeader", 1).Invoke(null, new object[] { leaderId > 0 ? leaderId : 1L });
        }

        public static void FlushOnPause(bool paused)
        {
            if (paused) SaveProgress();
        }

        public static int SettleReviveCost(int crystals)
        {
            if (crystals <= 0 || !GameTypes.TryDeduct(GameTypes.GetUserInfo(), GameTypes.NewFunds(0, crystals, 0)))
                return crystals;
            Debug.Log("[EEHAndroid] Revive paid, crystals=" + crystals);
            return 0;
        }

        public static void SavePotionCounts()
        {
            if (_loadedGuestId == 0) return;
            var user = GameTypes.GetUserInfo();
            CapturePotionCounts(user, user.GetType());
            GameTypes.ObscuredPrefsSave();
        }

        private static void RestoreAccount(object user, Type userType)
        {
            RestoreCounter(user, userType, "FinishedLevel", (short)GameTypes.KeysGetInt("offline_FinishedLevel", -1));
            RestoreCounter(user, userType, "HealthPotions", GameTypes.KeysGetInt("offline_HealthPotions", 0));
            RestoreCounter(user, userType, "ManaPotions", GameTypes.KeysGetInt("offline_ManaPotions", 0));
            RestoreCounter(user, userType, "LocalQuestStatus", GameTypes.LoadQuestMask());
            GameTypes.SetFunds(user, GameTypes.NewFunds(
                GameTypes.KeysGetInt("offline_Gold", 0),
                GameTypes.KeysGetInt("offline_Crystal", 0),
                GameTypes.KeysGetInt("offline_Teeth", 0)));
        }

        private static void RestoreCounter(object user, Type userType, string name, object value)
        {
            var property = Reflect.Prop(userType, name);
            property.SetValue(user, Reflect.Obscure(property.PropertyType, value), null);
        }

        public static void SaveProgress()
        {
            if (_loadedGuestId != 0)
            {
                object user = GameTypes.GetUserInfo();
                Type userType = user.GetType();
                SaveCounter(user, userType, "FinishedLevel");
                CapturePotionCounts(user, userType);
                var questMask = Reflect.Unobscure(Reflect.GetProp(user, userType, "LocalQuestStatus"));
                GameTypes.PersistQuestMask((long)questMask);
                Type account = Reflect.FindType("AccountState");
                var heroes = (System.Collections.IEnumerable)Reflect.Method(account, "GetMyHeroes", 0).Invoke(null, null);
                foreach (object hero in heroes)
                    GameTypes.KeysSetInt("offline_hero_exp_" + GameTypes.HeroId(hero), GameTypes.HeroExp(hero));
                GameTypes.PersistFunds(GameTypes.GetFunds(user));
                SaveManager.PersistInventory();
            }
            GameTypes.LocalDataSaveToDisk();
            PlayerPrefs.Save();
        }

        private static void CapturePotionCounts(object user, Type userType)
        {
            SaveCounter(user, userType, "HealthPotions");
            SaveCounter(user, userType, "ManaPotions");
        }

        private static void SaveCounter(object user, Type userType, string name)
        {
            var value = Reflect.Unobscure(Reflect.GetProp(user, userType, name));
            GameTypes.KeysSetInt("offline_" + name, Convert.ToInt32(value));
        }

        public static void SaveSelectedHero()
        {
            object hero = GameTypes.CurrentHero;
            if (hero == null) return;
            Type account = Reflect.FindType("AccountState");
            object settings = Reflect.GetProp(null, account, "LocalSettings");
            Reflect.SetProp(settings, settings.GetType(), "DeviceUserLastHeroType", GameTypes.HeroTypeOf(hero));
            PlayerPrefs.Save();
        }

        internal static HandlerResult GeneratedName()
        {
            return HandlerResult.Ok(new Dictionary<byte, object> { [58] = "AsterVale" });
        }

        internal static HandlerResult GeneratedNames()
        {
            string[] names = { "AsterVale", "CinderWard", "LumenWood", "MossVale", "FrostWard", "EmberAsh" };
            return HandlerResult.Ok(new Dictionary<byte, object> { [59] = names });
        }

        internal static HandlerResult FinishLevel(Dictionary<byte, object> request)
        {
            object seed;
            request.TryGetValue(Wire.C_FinishLevelCode, out seed);
            object won;
            bool completed = request.TryGetValue(Wire.C_IsCompleted, out won) && (bool)won;
            var items = new List<Dictionary<byte, object>>();
            int bags = completed ? RewardQuantity(request, Wire.C_Bags) : 0;
            for (int i = 0; i < bags; i++)
            {
                items.Add(CreateMysteryBagItem());
            }

            var result = HandlerResult.Ok(new Dictionary<byte, object>
            {
                [91] = 0,
                [Wire.C_FinishLevelCode] = seed ?? (byte)0,
                [Wire.C_ListOfItem] = items,
            });
            int gold = completed ? RewardQuantity(request, Wire.C_Gold) : 0;
            int crystal = completed ? RewardQuantity(request, Wire.C_Crystal) : 0;
            result.AndroidCommit = delegate
            {
                if (gold != 0 || crystal != 0)
                    GameTypes.Credit(GameTypes.GetUserInfo(), gold, crystal, 0);
                SaveProgress();
                Debug.Log("[EEHAndroid] Mission reward saved, gold=" + gold + ", crystals=" + crystal + ", bag items=" + items.Count);
            };
            return result;
        }

        internal static Dictionary<byte, object> CreateMysteryBagItem()
        {
            int id = MissionBagItems[UnityEngine.Random.Range(0, MissionBagItems.Length)];
            return Wire.ItemDict(GameTypes.ItemCreate(id, 1));
        }

        internal static int RewardQuantity(Dictionary<byte, object> request, byte key)
        {
            object value;
            return request.TryGetValue(key, out value) ? Math.Max(0, Convert.ToInt32(value)) : 0;
        }
    }

    public sealed class AndroidReplyQueue : MonoBehaviour
    {
        private static AndroidReplyQueue _instance;
        private readonly Queue<Action> _pending = new Queue<Action>();

        internal static void Initialize()
        {
            if (_instance != null) return;
            var host = new GameObject("EEH local replies");
            DontDestroyOnLoad(host);
            _instance = host.AddComponent<AndroidReplyQueue>();
        }

        internal static void Deliver(byte code, HandlerResult result, bool saveInventory)
        {
            _instance._pending.Enqueue(delegate
            {
                try
                {
                    if (result.AndroidCanDeliver != null && !result.AndroidCanDeliver()) return;
                    if (!Wire.Respond(code, result.ReturnCode, result.Params ?? Wire.Empty())) return;
                    if (saveInventory) SaveManager.PersistInventory();
                    if (result.AndroidCommit != null) result.AndroidCommit();
                }
                catch (Exception ex) { Debug.LogError("[LocalServer] response delivery failed for op=" + code + ": " + ex); }
            });
        }

        private void Update()
        {
            int count = _pending.Count;
            for (int i = 0; i < count; i++) _pending.Dequeue()();
        }
    }
}
#endif
