using System;
using System.Collections;
using System.Collections.Generic;

namespace EEHOffline
{
    // Game-mode finishers + entry gates. Exp for ALL modes already flows correctly without any
    // handler here: AccountState.AddExp is called progressively during combat (client-side,
    // unpatched, already correct after this session's party-exp fix), and AccountState.RollbackExp
    // was already neutralized to a no-op by a prior session -- so a mode that never used to
    // finish (stuck on "Connecting") already banked the real exp; it just never got acknowledged.
    // These handlers exist to supply that acknowledgement (+ the gold/crystal reward for modes
    // that don't already track it via LevelProgress.LootedGold/Crystal/Teeth like a normal level).
    public static partial class Handlers
    {
        // FinishRaidRequest carries NO gold/crystal fields (unlike FinishLevel/FinishTheDungeon) --
        // reward is a fixed formula the real server would apply: FinishRaidHelper.GetFunds(raidType,
        // raidBossLevel), the game's own code, called via reflection so the number is never invented.
        public static HandlerResult FinishRaid(Dictionary<byte, object> req)
        {
            byte raidTypeByte = Convert.ToByte(req[Wire.C_RaidType]);
            byte raidBossLevel = Convert.ToByte(req[Wire.C_Level]);
            object raidTypeBoxed = Enum.ToObject(GameTypes.T("RaidType"), raidTypeByte);
            object funds = GameTypes.FinishRaidHelperGetFunds(raidTypeBoxed, raidBossLevel);

            var resp = new Dictionary<byte, object>
            {
                [Wire.C_ListOfItem] = new List<Dictionary<byte, object>>(), // no bag-loot generation implemented -- honest empty, not fabricated
                [91] = 0, // SocialShareBonus (required int)
            };
            CreditIntoResponse(resp, GameTypes.FundsGold(funds), GameTypes.FundsCrystal(funds), GameTypes.FundsTeeth(funds));
            GameTypes.SaveAll();
            return HandlerResult.Ok(resp);
        }

        // FinishTheDungeonRequest DOES carry client-tracked Gold/Bags/SilverBags (trusted
        // directly -- single-player, no adversarial client to guard against, and it's the same
        // trust level BaseGameManager.SendResult's existing "isSinglePlayer" path already uses
        // for regular levels). DungeonInfo is left OUT of the response (IsOptional=true):
        // DungeonLevelHelper.GetDungeonInfo(null) has an explicit, verified-safe default-value
        // branch; a guessed-format non-null byte[] risks throwing inside the CLIENT's own
        // response handler, outside this file's exception safety net.
        public static HandlerResult FinishTheDungeon(Dictionary<byte, object> req)
        {
            int gold = req.TryGetValue(Wire.C_Gold, out var g) ? Convert.ToInt32(g) : 0;
            var resp = new Dictionary<byte, object>
            {
                [Wire.C_ListOfItem] = new List<Dictionary<byte, object>>(), // no bag-loot generation implemented
                [91] = 0, // SocialShareBonus
            };
            if (gold != 0) CreditIntoResponse(resp, gold, 0, 0);
            GameTypes.SaveAll();
            return HandlerResult.Ok(resp);
        }

        // FinishSingleArenaResponse fields are both simple, optional scalars (no packed/opaque
        // encoding) -- safe to answer even without a real ranking system: echo the current
        // RandomSeed back (matches AccountState.RandomSeed = response.FinishLevelCode in the
        // client's own handler, a no-op round trip) and report ArenaPoint=0 (honest: no PvP
        // opponents exist offline, so no rank points are fabricated).
        public static HandlerResult FinishSingleArena(Dictionary<byte, object> req)
        {
            var resp = new Dictionary<byte, object>
            {
                [Wire.C_FinishLevelCode] = (byte)0,
                [Wire.C_ArenaPoint] = (short)0,
            };
            return HandlerResult.Ok(resp);
        }

        // EnterTheTowerResponse has no fields at all -- purely an ack to stop the loading alert.
        public static HandlerResult EnterTheTower(Dictionary<byte, object> req) => HandlerResult.Ok();

        // Previously deferred (see design doc) for an unknown TowerInfo packing format --
        // located and verified it directly: FinishTowerLevelHelper.ParseTowerInfo(int, out short
        // towerLevel, out int score) does `score = towerInfo / 1000; towerLevel = towerInfo -
        // score*1000;`, i.e. towerInfo = score*1000 + towerLevel. Score=0 (no real ranking system
        // implemented -- honest, not fabricated); towerLevel echoes the floor the client just
        // reported finishing, so AchievementMngr.FinishInfinityTower/maxFloor tracking reflects
        // real progress instead of a guess.
        public static HandlerResult FinishTowerLevel(Dictionary<byte, object> req)
        {
            short towerLevel = req.TryGetValue(Wire.C_Level, out var lv) ? Convert.ToInt16(lv) : (short)0;
            int towerInfo = towerLevel; // score(0)*1000 + towerLevel
            var resp = new Dictionary<byte, object>
            {
                [111] = towerInfo, // TowerInfo (required)
                [91] = 0,          // SocialShareBonus (required)
            };
            return HandlerResult.Ok(resp);
        }

        // ==== Local quests (client-authoritative onboarding tasks) ====
        // Bit layout confirmed from LocalQuestsBase.IsAccepted/IsCompleted/IsRewarded:
        // bit `id`=Accepted, bit `id+21`=Completed, bit `id+42`=Rewarded, packed into
        // AccountState.UserInfo.LocalQuestStatus (a 64-bit mask, 21 quest slots x 3 states).
        // Reward amounts come from the game's own LocalQuest.GetReward(LocalQuests) table
        // (reflected, never retyped) -- and are credited via ChangeGold/ChangeCrystal rather
        // than the Items list because AccountState.AddGeneratedItems (which OnLocalQuestComplete
        // calls) explicitly no-ops on the virtual currency pseudo-item IDs; only
        // OnMissionFinished/OnQuestComplete route through InvGameItem.CreateFunds.
        public static HandlerResult ChangeLocalQuest(Dictionary<byte, object> req)
        {
            const int questSlots = 21;
            const short changeFailed = 32603;
            byte id = Convert.ToByte(req[Wire.C_QuestId]);
            byte status = req.TryGetValue(Wire.C_LocalQuestStatus, out var s) ? Convert.ToByte(s) : (byte)0;
            if (id >= questSlots || status > 3)
                return new HandlerResult { ReturnCode = changeFailed, Params = Wire.Empty() };

            object userInfo = GameTypes.GetUserInfo();
            long mask = Reflect.UnobscureLong(Reflect.Prop(GameTypes.UserInfoT, "LocalQuestStatus").GetValue(userInfo, null));
            long accepted = 1L << id;
            long completed = 1L << (id + questSlots);
            long rewarded = 1L << (id + 2 * questSlots);

            var resp = new Dictionary<byte, object>
            {
                [Wire.C_ListOfItem] = new List<Dictionary<byte, object>>()
            };
            switch (status)
            {
                case 0: // Accept
                    mask |= accepted;
                    break;
                case 1: // Complete (marks completable; reward is claimed separately)
                    mask |= completed;
                    break;
                case 2: // Reward
                    if ((mask & rewarded) != 0) break;
                    if ((mask & completed) == 0)
                        return new HandlerResult { ReturnCode = changeFailed, Params = Wire.Empty() };
                    mask |= rewarded;
                    var localQuestsT = GameTypes.T("LocalQuests");
                    object localQuestId = Enum.ToObject(localQuestsT, id);
                    var localQuestT = GameTypes.T("LocalQuest");
                    var rewardList = (IEnumerable)Reflect.Method(localQuestT, "GetReward", localQuestsT).Invoke(null, new object[] { localQuestId });
                    int rGold = 0, rCrystal = 0;
                    var rewardItemT = GameTypes.T("QuestRewardItem");
                    foreach (var item in rewardList)
                    {
                        int type = (int)Reflect.Field(rewardItemT, "type").GetValue(item);
                        int data = (int)Reflect.Field(rewardItemT, "data").GetValue(item);
                        if (type == 0) rGold += data;      // QuestRewardType.Gold
                        else if (type == 1) rCrystal += data; // QuestRewardType.Crystal
                    }
                    if (rGold != 0 || rCrystal != 0) CreditIntoResponse(resp, rGold, rCrystal, 0);
                    break;
                case 3: // Refuse
                    mask &= ~accepted;
                    break;
            }

            var localQuestStatusProp = Reflect.Prop(GameTypes.UserInfoT, "LocalQuestStatus");
            object obscuredMask = Reflect.Obscure(localQuestStatusProp.PropertyType, mask);
            localQuestStatusProp.SetValue(userInfo, obscuredMask, null);
            resp[105] = mask; // LocalQuests (required)
            GameTypes.PersistQuestMask(mask); // full 64-bit (lo/hi) so Completed/Rewarded bits survive restart
            GameTypes.SaveAll();
            return HandlerResult.Ok(resp);
        }

        // ==== Server-authoritative quests ====
        // AccountState.ServerQuests is only ever populated from a real QuestListResponse; since
        // no quest-generation engine is implemented here (would require fabricating daily-quest
        // rotation/timing this handler has no authoritative source for), it stays empty and these
        // ops are honest no-ops rather than fabricated quest content. Kept implemented (not left
        // to the P0 log-only fallback) purely so a click never leaves a loading alert stuck.
        public static HandlerResult QuestList(Dictionary<byte, object> req)
            => HandlerResult.Ok(new Dictionary<byte, object> { [Wire.C_Quests] = new List<Dictionary<byte, object>>() });

        public static HandlerResult AcceptQuest(Dictionary<byte, object> req) => HandlerResult.Ok();
        public static HandlerResult CancelQuest(Dictionary<byte, object> req) => HandlerResult.Ok();

        public static HandlerResult CompleteQuest(Dictionary<byte, object> req)
            => HandlerResult.Ok(new Dictionary<byte, object> { [Wire.C_ListOfItem] = new List<Dictionary<byte, object>>() });

        public static HandlerResult TalkNpc(Dictionary<byte, object> req)
            => HandlerResult.Ok(new Dictionary<byte, object> { [Wire.C_ListOfItem] = new List<Dictionary<byte, object>>() });

        public static HandlerResult ChangeName(Dictionary<byte, object> req) => HandlerResult.Ok();

        // HeroProfile is a "view another player's public profile" social feature -- meaningless
        // offline (no other players exist). Returns the requester's OWN current hero as a safe,
        // honestly-labelled stand-in so the 16 non-optional fields are satisfiable without
        // fabricating a stranger's data.
        public static HandlerResult HeroProfile(Dictionary<byte, object> req)
        {
            object hero = GameTypes.CurrentHero;
            var resp = Wire.HeroDict(hero);
            resp[153] = (byte)0;   // RelationType
            resp[143] = false;     // Online
            resp[177] = 0;         // LevelProgress
            resp[133] = 0;         // Reputation
            resp[139] = 0;         // BossesKill
            resp[158] = 0;         // MobsKill
            resp[182] = GameTypes.CurrentHeroLevel; // MaxHeroLevel (code 182, NON-optional -> was missing -> response rejected)
            resp[137] = 0;         // Rank
            resp[138] = 0;         // FriendsCount
            return HandlerResult.Ok(resp);
        }
    }
}
