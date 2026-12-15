#if EEH_ANDROID
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace EEHOffline
{
    internal static class AndroidDungeon
    {
        private const string ProgressKey = "eeh_android_dungeon_progress";
        private const short FinishFailed = 32597;
        private const short UnlockFailed = 32611;
        private static int _settledRunId;

        private static Type Helper => GameTypes.T("Common.Helpers.DungeonLevelHelper");
        private static Type Manager => GameTypes.T("LevelDungeonGameManager");
        private static int Now => (int)Reflect.GetProp(null, Reflect.FindType("Zadzen.Common.CustomDate"), "Now");

        internal static void Restore()
        {
            string saved = PlayerPrefs.GetString(ProgressKey, string.Empty);
            if (saved.Length == 0) return;

            try
            {
                var defaults = (Array)Reflect.GetProp(null, Helper, "DefaultDungeonProgresses");
                var progress = (Array)Call("GetDungeonInfo", Convert.FromBase64String(saved));
                if (progress.Length != defaults.Length)
                    throw new FormatException("Unexpected dungeon count");
                Reflect.SetProp(null, Manager, "Progress", progress);
            }
            catch (FormatException)
            {
                Debug.LogWarning("[EEHAndroid] Ignoring unreadable local dungeon progress");
            }
            catch (TargetInvocationException)
            {
                Debug.LogWarning("[EEHAndroid] Dungeon progress could not be decoded");
            }
        }

        internal static HandlerResult Finish(Dictionary<byte, object> request)
        {
            object[] progress = ReadProgress();
            int slot = DungeonSlot(request, progress.Length);
            var game = Reflect.GetField(null, GameTypes.T("InfoGameManager"), "current") as UnityEngine.Object;
            if (slot < 0 || game == null) return Failure(FinishFailed);
            int runId = game.GetInstanceID();
            object completed;
            bool won = request.TryGetValue(Wire.C_IsCompleted, out completed) && completed is bool && (bool)completed;
            object type = Enum.ToObject(GameTypes.T("Common.Types.DungeonType"), slot / 2);
            int level = (int)progress[slot];
            var items = won ? MakeRewards(request, type) : new List<Dictionary<byte, object>>();
            int gold = Limit(request, Wire.C_Gold, "GetMaxGold", type);
            int fangs = won ? GameTypes.FundsTeeth(Call("GetTeethDrop", type, level)) : 0;
            if (won)
            {
                int nextLevel = checked(level + 1);
                int delay = Math.Max(0, (int)Call("TimeNextStart", nextLevel, type));
                progress[slot] = nextLevel;
                progress[slot + 1] = checked(Now + delay);
            }
            var result = Response(progress);
            result.Params[Wire.C_ListOfItem] = items;
            result.Params[91] = 0;
            result.AndroidCanDeliver = () => _settledRunId != runId;
            result.AndroidCommit = delegate
            {
                _settledRunId = runId;
                GameTypes.Credit(GameTypes.GetUserInfo(), gold, 0, fangs);
                Save(result);
                Debug.Log("[EEHAndroid] Dungeon result saved, level=" + progress[slot]
                    + ", gold=" + gold + ", fangs=" + fangs + ", bag items=" + items.Count);
            };
            return result;
        }

        internal static HandlerResult Unlock(Dictionary<byte, object> request)
        {
            object[] progress = ReadProgress();
            int slot = DungeonSlot(request, progress.Length);
            if (slot < 0) return Failure(UnlockFailed);
            int nextStart = (int)progress[slot + 1];
            if (nextStart <= Now) return Response(progress);

            object user = GameTypes.GetUserInfo();
            object price = Call("GetRestartPrice", nextStart);
            progress[slot + 1] = 0;
            var result = Response(progress);
            result.AndroidCanDeliver = delegate
            {
                if ((int)ReadProgress()[slot + 1] != nextStart) return false;
                if (!GameTypes.FundsHas(GameTypes.GetFunds(user), price))
                {
                    result.ReturnCode = UnlockFailed;
                    result.Params = Wire.Empty();
                    result.AndroidCommit = null;
                }
                return true;
            };
            result.AndroidCommit = delegate
            {
                GameTypes.TryDeduct(user, price);
                Save(result);
                Debug.Log("[EEHAndroid] Dungeon unlocked, crystal cost=" + GameTypes.FundsCrystal(price));
            };
            return result;
        }

        private static List<Dictionary<byte, object>> MakeRewards(Dictionary<byte, object> request, object type)
        {
            var items = new List<Dictionary<byte, object>>();
            int bags = Limit(request, Wire.C_Bags, "GetMaxBagsCount", type);
            for (int i = 0; i < bags; i++)
                items.Add(AndroidSession.CreateMysteryBagItem());

            int silverBags = Limit(request, Wire.C_SilverBags, "GetMaxSilverBagsCount", type);
            for (int i = 0; i < silverBags; i++)
                items.Add(SaveManager.CreateDungeonSilverBagItem());
            return items;
        }

        private static int Limit(Dictionary<byte, object> request, byte key, string method, object type)
            => Math.Min(AndroidSession.RewardQuantity(request, key), Convert.ToInt32(Call(method, type)));

        private static object[] ReadProgress()
        {
            var source = (Array)Reflect.GetProp(null, Manager, "Progress");
            var values = new object[source.Length * 2];
            for (int i = 0; i < source.Length; i++)
            {
                object entry = source.GetValue(i);
                values[i * 2] = Reflect.GetField(entry, entry.GetType(), "LevelNumber");
                values[i * 2 + 1] = Reflect.GetField(entry, entry.GetType(), "NextStartTime");
            }
            return values;
        }

        private static int DungeonSlot(Dictionary<byte, object> request, int valueCount)
        {
            object type;
            if (request == null || !request.TryGetValue(Wire.C_DungeonType, out type) || !(type is byte))
                return -1;
            int slot = (byte)type * 2;
            return slot + 1 < valueCount ? slot : -1;
        }

        private static HandlerResult Response(object[] progress)
            => HandlerResult.Ok(new Dictionary<byte, object>
            {
                [Wire.C_DungeonInfo] = Call("DungeonInfoToBytes", (object)progress)
            });

        private static void Save(HandlerResult result)
        {
            byte[] bytes = (byte[])result.Params[Wire.C_DungeonInfo];
            PlayerPrefs.SetString(ProgressKey, Convert.ToBase64String(bytes));
            AndroidSession.SaveProgress();
        }

        private static object Call(string method, params object[] arguments)
            => Reflect.Method(Helper, method, arguments.Length).Invoke(null, arguments);

        private static HandlerResult Failure(short code)
            => new HandlerResult { ReturnCode = code, Params = Wire.Empty() };
    }
}
#endif
