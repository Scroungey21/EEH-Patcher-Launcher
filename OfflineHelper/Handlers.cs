using System;
using System.Collections.Generic;

namespace EEHOffline
{
    public sealed class HandlerResult
    {
        public short ReturnCode;
        public Dictionary<byte, object> Params;
#if EEH_ANDROID
        internal Action AndroidCommit;
#endif

        public static HandlerResult Ok(Dictionary<byte, object> p = null)
            => new HandlerResult { ReturnCode = 0, Params = p ?? new Dictionary<byte, object>() };
    }

    // Per-op local-server handlers. Handle() is a pure dispatch switch -- it deliberately has
    // no try/catch of its own; LocalServer.Dispatch wraps the whole call, so any handler
    // exception falls back to the safe P0 log-only behavior for that single request without
    // touching any other op or crashing the game. Returning null means "not implemented yet"
    // (same fallback).
    public static partial class Handlers
    {
        public static HandlerResult Handle(byte code, string opName, Dictionary<byte, object> req)
        {
            switch (opName)
            {
                // ==== Tier 1: economy ====
                case "SellItem": return SellItem(req);
                case "ExtendItem": return ExtendItem(req);
                case "UseItem": return UseItem(req);
                case "UpdateInventory": return UpdateInventory(req);
                case "UpgradeSkill": return UpgradeSkill(req);
                case "Revive": return Revive(req);
                case "MagicBox": return MagicBox(req);
                case "UnlockHero": return UnlockHero(req);
                case "ChangeHero": return ChangeHero(req);
                case "BuyResources": return BuyResources(req);
                case "StartBuyResources": return StartBuyResources(req);
                case "BuyItem": return BuyItem(req);

                // ==== Tier 1: progression / game modes ====
                case "FinishRaid": return FinishRaid(req);
                case "FinishTheDungeon": return FinishTheDungeon(req);
                case "FinishSingleArena": return FinishSingleArena(req);
                case "EnterTheTower": return EnterTheTower(req);
                case "FinishTowerLevel": return FinishTowerLevel(req);
                // UnlockTheDungeon: still NOT implemented. Its response DTO requires a
                // non-optional DungeonInfo byte[] built via a schema-driven serializer
                // (Methods.ToByteArray(DungeonInfoDescription, DungeonProgress[])) whose exact
                // DungeonProgress[] contents (per-DungeonType default state) weren't pinned down
                // this session -- DungeonLevelHelper.DungeonInfoToBytes(object[]) DOES exist and
                // could be called via reflection to produce a byte-correct payload without
                // guessing the wire format by hand; left as a concrete next step. Falls through
                // to the safe P0 log-only path (unchanged from before, no regression).

                // ==== Tier 2: multiplayer/social features with no offline equivalent
                // (no other players exist to hire/duel/defend against) ====
                case "BuyHeroForParty": return HandlerResult.Ok();
                case "StartSingleArena": return HandlerResult.Ok();
                case "GetSingleArenaHeroes": return HandlerResult.Ok(new Dictionary<byte, object> { [Wire.C_ListOfItem] = new List<Dictionary<byte, object>>() });
                case "SetHeroForDefenderArena": return HandlerResult.Ok(new Dictionary<byte, object> { [Wire.C_PartyIds] = new List<long>() });

                // ==== Tier 1: quests ====
                case "ChangeLocalQuest": return ChangeLocalQuest(req);
                case "AcceptQuest": return AcceptQuest(req);
                case "CompleteQuest": return CompleteQuest(req);
                case "CancelQuest": return CancelQuest(req);
                case "TalkNpc": return TalkNpc(req);
                case "QuestList": return QuestList(req);

                // ==== Tier 2: identity / load (mostly unreachable -- bootstrap already
                // patched -- implemented anyway for completeness/robustness) ====
                case "ConnectAuth": return HandlerResult.Ok();
                case "DisConnectAuth": return HandlerResult.Ok();
                case "ChangeName": return ChangeName(req);
#if EEH_ANDROID
                case "GetGeneratedName": return AndroidSession.GeneratedName();
                case "GetGeneratedNames": return AndroidSession.GeneratedNames();
                case "FinishLevel": return AndroidSession.FinishLevel(req);
                case "Equip":
                case "UnEquip": return HandlerResult.Ok();
#endif
                case "SyncStorage": return HandlerResult.Ok();

                // ==== Tier 2: social / rating / telemetry / ads stubs ====
                case "RelationList": return HandlerResult.Ok(new Dictionary<byte, object> { [Wire.C_Relations] = new List<Dictionary<byte, object>>() });
                case "ChangeRelation": return HandlerResult.Ok();
                case "OnlineFriends": return HandlerResult.Ok(new Dictionary<byte, object> { [Wire.C_ListOfItem] = new List<long>() });
                case "UpdateFBFrieds": return HandlerResult.Ok();
                case "SendMessage": return HandlerResult.Ok();
                case "RatingList": return HandlerResult.Ok(new Dictionary<byte, object> { [Wire.C_Ratings] = new List<Dictionary<byte, object>>() });
                case "HeroProfile": return HeroProfile(req);
                case "HeroesForParty": return HandlerResult.Ok(new Dictionary<byte, object>
                {
                    [Wire.C_FriendsHeroes] = new List<Dictionary<byte, object>>(),
                    [Wire.C_TopHeroes] = new List<Dictionary<byte, object>>(),
                });
                case "GetRecommendedCastle": return HandlerResult.Ok(new Dictionary<byte, object> { [Wire.C_Floor] = (short)0 });
                case "CastleLevelInfo": return HandlerResult.Ok(new Dictionary<byte, object> { [Wire.C_ListOfItem] = new List<Dictionary<byte, object>>() });
                case "SocialShare": return HandlerResult.Ok();
                case "Achievements": return HandlerResult.Ok();
                case "UploadClientLog": return HandlerResult.Ok();
                case "Fyber": return HandlerResult.Ok();
                case "FyberTransaction": return HandlerResult.Ok(new Dictionary<byte, object> { [Wire.C_TransactionId] = "" });
                case "GameEventList": return HandlerResult.Ok();
                case "GameEventInfoList": return HandlerResult.Ok();
                case "GameEventReward": return HandlerResult.Ok();
                case "ChangeLanguage": return HandlerResult.Ok();
                case "UpdateBaseItems": return HandlerResult.Ok();
                case "Cheat": return HandlerResult.Ok();

                default: return null; // not implemented: Authenticate/Registrate/UserInfo/UserHeroes/
                                       // GetClientData/UpdateClientData/FinishLevel -- confirmed dead
                                       // call sites (bypassed by existing full-method IL patches), so
                                       // left as log-only rather than risk a second, possibly
                                       // conflicting, source of truth.
            }
        }
    }
}
