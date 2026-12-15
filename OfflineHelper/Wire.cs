using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace EEHOffline
{
    // Wire-protocol codec + response routing for the local server.
    //
    // Every Request/Response DTO in the game is [DataMember(Code=N)] over a SHARED byte
    // registry (Common.Operations.CustomParameterCode); ServerOperationMapper (in
    // Zadzen.Operations) builds/reads DTOs from Dictionary<byte,object> purely via that
    // reflection -- so a handler only needs to produce a dict with the right codes/types,
    // never construct the concrete Response type itself. Codes below are copied from that
    // enum (verified byte-for-byte against the decompiled source).
    public static class Wire
    {
        // ---- CustomParameterCode (subset actually used by LocalServer handlers) ----
        public const byte C_PartyName = 195, C_Token = 194, C_HeroId = 193, C_Gold = 192, C_Crystal = 191,
            C_HealthPotionCount = 190, C_ManaPotionCount = 189, C_HeroType = 188, C_Experience = 187,
            C_PartyIds = 186, C_ItemId = 185, C_BaseItemId = 184, C_Slot = 183, C_Level = 182,
            C_User = 181, C_Heroes = 180, C_Inventory = 179, C_ListOfItem = 175, C_Bags = 176, C_SilverBags = 174,
            C_MinHeroLevel = 172, C_QuestId = 170, C_QuestTextId = 169, C_IsCompleted = 168,
            C_Available = 167, C_QuestRewardLevel = 166, C_QuestData = 165, C_QuestType = 164,
            C_Quests = 163, C_SkillNumber = 161, C_ReviveCount = 160, C_Skills = 159, C_MobsKill = 158,
            C_QuestNpc = 155, C_CastleLevel = 146, C_RaidType = 135, C_NewHeroId = 134,
            C_ChangeGold = 100, C_ChangeCrystal = 99, C_ChangeReputation = 98, C_ClientData = 108,
            C_LocalQuestStatus = 104, C_ExtendItemId = 103, C_Teeth = 83, C_ChangeTeeth = 82,
            C_DungeonType = 76, C_DungeonInfo = 80, C_StorageVersion = 77, C_FinishLevelCode = 71, C_ChangeHeroExp = 70,
            C_ForHero = 84, C_ArenaPoint = 63,
            C_Relations = 154, C_FriendsHeroes = 142, C_TopHeroes = 141, C_Ratings = 151,
            C_TransactionId = 88, C_Floor = 146;

        public static Dictionary<byte, object> Empty() => new Dictionary<byte, object>();

        // ---- item / hero wire encoding (matches ItemResponseData / HeroResponseData exactly) ----
        public static Dictionary<byte, object> ItemDict(object invGameItem)
        {
            return new Dictionary<byte, object>
            {
                [C_ItemId] = GameTypes.ItemUid(invGameItem),
                [C_BaseItemId] = GameTypes.ItemBaseId(invGameItem),
                [C_Slot] = (byte)Convert.ToInt32(GameTypes.ItemSlot(invGameItem)),
                [C_Level] = GameTypes.ItemLevelOrCount(invGameItem),
            };
        }

        public static List<Dictionary<byte, object>> ItemDictList(IEnumerable items)
        {
            var list = new List<Dictionary<byte, object>>();
            if (items == null) return list;
            foreach (var it in items) list.Add(ItemDict(it));
            return list;
        }

        // Skills wire-pack: skill0 + skill1*100 + skill2*10000 (matches HeroData ctor unpacking).
        public static long PackSkills(byte s0, byte s1, byte s2) => s0 + s1 * 100L + s2 * 10000L;

        public static Dictionary<byte, object> HeroDict(object hero)
        {
            byte s0 = GameTypes.GetSkillLevel(hero, 0), s1 = GameTypes.GetSkillLevel(hero, 1), s2 = GameTypes.GetSkillLevel(hero, 2);
            var inv = GameTypes.HeroInventory(hero);
            return new Dictionary<byte, object>
            {
                [C_HeroId] = GameTypes.HeroId(hero), // Id (code 193, same wire slot as HeroId per HeroDTO)
                [225] = GameTypes.HeroAccountId(hero), // UserId
                [C_PartyName] = GameTypes.HeroAccountName(hero), // AccountName (code 195, same wire slot as account PartyName)
                [C_HeroType] = (byte)Convert.ToInt32(GameTypes.HeroTypeOf(hero)),
                [C_Experience] = GameTypes.HeroExp(hero),
                [C_PartyIds] = new long[0],
                [C_Skills] = PackSkills(s0, s1, s2),
                [C_Inventory] = ItemDictList(GameTypes.InventoryItems(inv)),
            };
        }

        // ---- response routing ----
        private static Type _operationsType, _baseOperationType, _customOpResponseType;
        private static object _operationsInstance;

        private static void EnsureResolved()
        {
            if (_baseOperationType != null) return;
            _baseOperationType = Reflect.FindType("Zadzen.Operations.CustomOperations.BaseOperation");
            _customOpResponseType = Reflect.FindType("Zadzen.Operations.CustomOperations.CustomOperationResponse");
            var customNetworkType = Reflect.FindType("CustomNetwork");
            if (customNetworkType != null)
            {
                var opsField = Reflect.Field(customNetworkType, "Operations");
                if (opsField != null)
                {
                    _operationsInstance = opsField.GetValue(null);
                    _operationsType = _operationsInstance != null ? _operationsInstance.GetType() : null;
                }
            }
        }

        // Routes (opCode, returnCode, params) back through the game's OWN operation pipeline:
        // Operations.TryGetOperation(code, out op); op.OnOperationResponse(new CustomOperationResponse(code, rc, dict));
        // This makes the caller's normal OnResponse/OnFail handler fire exactly as it would for
        // a real server reply (hides loading alerts, updates UI, applies PostProcess/ChangePropertiesDTO).
        public static bool Respond(byte opCode, short returnCode, Dictionary<byte, object> respParams)
        {
            EnsureResolved();
            if (_operationsType == null || _customOpResponseType == null)
            {
                Debug.Log("[LocalServer] Respond: Operations/CustomOperationResponse type not resolved, op=" + opCode);
                return false;
            }
            var tryGet = Reflect.Method(_operationsType, "TryGetOperation", 2);
            var args = new object[] { opCode, null };
            bool found = (bool)tryGet.Invoke(_operationsInstance, args);
            if (!found || args[1] == null)
            {
                Debug.Log("[LocalServer] Respond: no operation registered for op=" + opCode);
                return false;
            }
            object operation = args[1];
            object response = Activator.CreateInstance(_customOpResponseType, new object[] { opCode, returnCode, respParams });
            var onResp = Reflect.Method(_baseOperationType, "OnOperationResponse", 1);
            onResp.Invoke(operation, new object[] { response });
            return true;
        }
    }
}
