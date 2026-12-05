# Master inventory (generated - do not edit)

Regenerate with `python restoration/tools/inventory.py`. Status comes only from `data/results.jsonl` (automated tests) and `data/status_notes.json` (documented decisions).

| Kind | Total | untested | working | broken | blocked | partial | modified | unavailable |
|---|---|---|---|---|---|---|---|---|
| achievement | 20 | 20 | 0 | 0 | 0 | 0 | 0 | 0 |
| dungeon | 2 | 2 | 0 | 0 | 0 | 0 | 0 | 0 |
| hero | 7 | 7 | 0 | 0 | 0 | 0 | 0 | 0 |
| local_quest | 19 | 19 | 0 | 0 | 0 | 0 | 0 | 0 |
| mission_type | 6 | 6 | 0 | 0 | 0 | 0 | 0 | 0 |
| npc | 26 | 26 | 0 | 0 | 0 | 0 | 0 | 0 |
| patch | 82 | 0 | 81 | 1 | 0 | 0 | 0 | 0 |
| raid | 4 | 4 | 0 | 0 | 0 | 0 | 0 | 0 |
| real_money_purchase | 3 | 3 | 0 | 0 | 0 | 0 | 0 | 0 |
| scene | 50 | 47 | 3 | 0 | 0 | 0 | 0 | 0 |
| server_op | 75 | 75 | 0 | 0 | 0 | 0 | 0 | 0 |
| shop_item | 70 | 70 | 0 | 0 | 0 | 0 | 0 | 0 |
| system | 46 | 31 | 12 | 0 | 0 | 3 | 0 | 0 |

## Items

| ID | Category | Status | Detail |
|---|---|---|---|
| `scene:Intro` | core | untested |  |
| `scene:Loading` | core | untested |  |
| `scene:MainMenu` | core | untested |  |
| `scene:Tutorial` | core | untested |  |
| `scene:HomeScene` | core | working |  |
| `scene:Castle` | content | untested |  |
| `scene:BrokenCastle` | content | untested |  |
| `scene:SyncArena` | content | untested |  |
| `scene:LevelInfiniteTower` | content | untested |  |
| `scene:MapScene` | core | working |  |
| `scene:LevelForest1` | content | working |  |
| `scene:BossArena` | content | untested |  |
| `scene:FightingArena` | content | untested |  |
| `scene:LevelSurvival2` | content | untested |  |
| `scene:LevelSurvival3` | content | untested |  |
| `scene:LevelSurvival4` | content | untested |  |
| `scene:BossArena2` | content | untested |  |
| `scene:LevelDesert1` | content | untested |  |
| `scene:LevelDesert2` | content | untested |  |
| `scene:LevelDesert3` | content | untested |  |
| `scene:LevelDesert4` | content | untested |  |
| `scene:LevelDesert5` | content | untested |  |
| `scene:LevelDesert6` | content | untested |  |
| `scene:LevelDesert7` | content | untested |  |
| `scene:LevelDesert8` | content | untested |  |
| `scene:LevelSwamp1` | content | untested |  |
| `scene:LevelSwamp2` | content | untested |  |
| `scene:LevelSwamp3` | content | untested |  |
| `scene:LevelSwamp4` | content | untested |  |
| `scene:LevelSwamp5` | content | untested |  |
| `scene:LevelSwamp6` | content | untested |  |
| `scene:LevelSwamp7` | content | untested |  |
| `scene:LevelSwamp8` | content | untested |  |
| `scene:LevelSwamp9` | content | untested |  |
| `scene:LevelWinter1` | content | untested |  |
| `scene:LevelWinter2` | content | untested |  |
| `scene:LevelWinter3` | content | untested |  |
| `scene:LevelWinter4` | content | untested |  |
| `scene:LevelWinter5` | content | untested |  |
| `scene:LevelWinter6` | content | untested |  |
| `scene:LevelWinter7` | content | untested |  |
| `scene:LevelWinter8` | content | untested |  |
| `scene:LevelWinter9` | content | untested |  |
| `scene:LevelDungeon1` | content | untested |  |
| `scene:LevelDungeon2` | content | untested |  |
| `scene:BossRaid.Forest` | content | untested |  |
| `scene:BossRaid.Desert` | content | untested |  |
| `scene:BossRaid.Swamp` | content | untested |  |
| `scene:DarkTowerRaid` | content | untested |  |
| `scene:SingleArena` | content | untested |  |
| `op:Join` | offline | untested | photon_primitive |
| `op:Leave` | offline | untested | photon_primitive |
| `op:RaiseEvent` | offline | untested | photon_primitive |
| `op:SetProperties` | offline | untested | photon_primitive |
| `op:GetProperties` | offline | untested | photon_primitive |
| `op:Ping` | offline | untested | photon_primitive |
| `op:ChangeGroups` | offline | untested | photon_primitive |
| `op:Authenticate` | offline | untested | bypassed |
| `op:JoinLobby` | offline | untested | photon_primitive |
| `op:LeaveLobby` | offline | untested | photon_primitive |
| `op:CreateGame` | offline | untested | photon_primitive |
| `op:JoinGame` | offline | untested | photon_primitive |
| `op:JoinRandomGame` | offline | untested | photon_primitive |
| `op:DebugGame` | offline | untested | photon_primitive |
| `op:FiendFriends` | offline | untested | photon_primitive |
| `op:Registrate` | offline | untested | bypassed |
| `op:UserInfo` | offline | untested | bypassed |
| `op:ChangeHero` | offline | untested | handler |
| `op:ChangeName` | offline | untested | handler |
| `op:BuyItem` | offline | untested | handler |
| `op:SellItem` | offline | untested | handler |
| `op:ExtendItem` | offline | untested | handler |
| `op:UpdateInventory` | offline | untested | handler |
| `op:UseItem` | offline | untested | handler |
| `op:FinishLevel` | offline | untested | bypassed |
| `op:UpdateBaseItems` | offline | untested | stub |
| `op:QuestList` | offline | untested | handler |
| `op:CompleteQuest` | offline | untested | handler |
| `op:CancelQuest` | offline | untested | handler |
| `op:BuyResources` | offline | untested | handler |
| `op:UpgradeSkill` | offline | untested | handler |
| `op:Revive` | offline | untested | handler |
| `op:SendMessage` | offline | untested | stub |
| `op:RelationList` | offline | untested | stub |
| `op:ChangeRelation` | offline | untested | stub |
| `op:RatingList` | offline | untested | stub |
| `op:AcceptQuest` | offline | untested | handler |
| `op:TalkNpc` | offline | untested | handler |
| `op:HeroProfile` | offline | untested | handler |
| `op:Cheat` | offline | untested | stub |
| `op:CastleLevelInfo` | offline | untested | stub |
| `op:OnlineFriends` | offline | untested | stub |
| `op:HeroesForParty` | offline | untested | stub |
| `op:JoinRecommendCastleGame` | offline | untested | photon_primitive |
| `op:FinishRaid` | offline | untested | handler |
| `op:BuyHeroForParty` | offline | untested | stub |
| `op:MagicBox` | offline | untested | handler |
| `op:GameEventList` | offline | untested | stub |
| `op:GameEventInfoList` | offline | untested | stub |
| `op:GameEventReward` | offline | untested | stub |
| `op:ConnectAuth` | offline | untested | stub |
| `op:ChangeLanguage` | offline | untested | stub |
| `op:DisConnectAuth` | offline | untested | stub |
| `op:FinishTowerLevel` | offline | untested | handler |
| `op:EnterTheTower` | offline | untested | handler |
| `op:UpdateClientData` | offline | untested | bypassed |
| `op:GetClientData` | offline | untested | bypassed |
| `op:ChangeLocalQuest` | offline | untested | handler |
| `op:SocialShare` | offline | untested | stub |
| `op:UpdateFBFrieds` | offline | untested | stub |
| `op:Achievements` | offline | untested | stub |
| `op:UploadClientLog` | offline | untested | stub |
| `op:SyncStorage` | offline | untested | stub |
| `op:UnlockTheDungeon` | offline | untested | unhandled |
| `op:FinishTheDungeon` | offline | untested | handler |
| `op:UnlockHero` | offline | untested | handler |
| `op:GetRecommendedCastle` | offline | untested | stub |
| `op:FyberTransaction` | offline | untested | stub |
| `op:Fyber` | offline | untested | stub |
| `op:StartBuyResources` | offline | untested | handler |
| `op:SetHeroForDefenderArena` | offline | untested | stub |
| `op:FinishSingleArena` | offline | untested | handler |
| `op:GetSingleArenaHeroes` | offline | untested | stub |
| `op:UserHeroes` | offline | untested | bypassed |
| `op:StartSingleArena` | offline | untested | stub |
| `hero:AxeMan` | core | untested |  |
| `hero:SwordsMan` | core | untested |  |
| `hero:Archer` | core | untested |  |
| `hero:Mage` | core | untested |  |
| `hero:Pandaren` | core | untested |  |
| `hero:Duelist` | core | untested |  |
| `hero:Engineer` | core | untested |  |
| `local_quest:ChangeLeader` | quests | untested |  |
| `local_quest:UpgradeAxe` | quests | untested |  |
| `local_quest:UpgradeSword` | quests | untested |  |
| `local_quest:UpgradeBow` | quests | untested |  |
| `local_quest:BuyScroll` | quests | untested |  |
| `local_quest:BuyRing1` | quests | untested |  |
| `local_quest:BuyRing3` | quests | untested |  |
| `local_quest:BuyRing5` | quests | untested |  |
| `local_quest:BuyRing7` | quests | untested |  |
| `local_quest:BuyArmorWarrior` | quests | untested |  |
| `local_quest:BuyArmorSwordsman` | quests | untested |  |
| `local_quest:BuyArmorArcher` | quests | untested |  |
| `local_quest:BuyAxe` | quests | untested |  |
| `local_quest:BuySword` | quests | untested |  |
| `local_quest:BuyBow` | quests | untested |  |
| `local_quest:UpgradeSkillAxeman` | quests | untested |  |
| `local_quest:UpgradeSkillSwordsman` | quests | untested |  |
| `local_quest:UpgradeSkillArcher` | quests | untested |  |
| `local_quest:Elevator` | quests | untested |  |
| `npc:Mage` | quests | untested |  |
| `npc:ChangeLeader` | quests | untested |  |
| `npc:Tavern` | quests | untested |  |
| `npc:ScrollTrader` | quests | untested |  |
| `npc:WeaponTrader` | quests | untested |  |
| `npc:ResourceTrader` | quests | untested |  |
| `npc:SkillUpgrade` | quests | untested |  |
| `npc:WeaponUpgrade` | quests | untested |  |
| `npc:Father` | quests | untested |  |
| `npc:Wife` | quests | untested |  |
| `npc:Kid` | quests | untested |  |
| `npc:Angel` | quests | untested |  |
| `npc:Elrond` | quests | untested |  |
| `npc:Griffon` | quests | untested |  |
| `npc:Lifter` | quests | untested |  |
| `npc:CastleScrollTrader` | quests | untested |  |
| `npc:RatingManager` | quests | untested |  |
| `npc:DragonValkyrieManager` | quests | untested |  |
| `npc:NazgulValkyrieManager` | quests | untested |  |
| `npc:ElevatorPlace` | quests | untested |  |
| `npc:LegendaryVendor` | quests | untested |  |
| `npc:Message` | quests | untested |  |
| `npc:BossRaidValkyrieManager` | quests | untested |  |
| `npc:CastleWeaponSmith` | quests | untested |  |
| `npc:CastleWeaponShop` | quests | untested |  |
| `npc:DarkTowerValkyieManager` | quests | untested |  |
| `achievement:NotStudent` | quests | untested |  |
| `achievement:MonsterKiller` | quests | untested |  |
| `achievement:MasterOfSingle` | quests | untested |  |
| `achievement:DungeonKeeper` | quests | untested |  |
| `achievement:FightForTower` | quests | untested |  |
| `achievement:ForestBrotherhood` | quests | untested |  |
| `achievement:SnowAndFangs` | quests | untested |  |
| `achievement:DungeonKeeper2` | quests | untested |  |
| `achievement:FightForTower2` | quests | untested |  |
| `achievement:Dentist` | quests | untested |  |
| `achievement:Ranger` | quests | untested |  |
| `achievement:GloriousFighter` | quests | untested |  |
| `achievement:KingOfSand` | quests | untested |  |
| `achievement:ShieldOfKingdom` | quests | untested |  |
| `achievement:PathFinder` | quests | untested |  |
| `achievement:TheDarkKnight` | quests | untested |  |
| `achievement:AdvetureIsComin` | quests | untested |  |
| `achievement:Berserker` | quests | untested |  |
| `achievement:TheSignOfDragon` | quests | untested |  |
| `achievement:LegendaryHero` | quests | untested |  |
| `dungeon:Desert` | content | untested |  |
| `dungeon:Swamp` | content | untested |  |
| `raid:Nazgul` | content | untested |  |
| `raid:Dragon` | content | untested |  |
| `raid:Boss` | content | untested |  |
| `raid:Dark` | content | untested |  |
| `mission_type:SinglePlayer` | content | untested |  |
| `mission_type:Raid` | content | untested |  |
| `mission_type:InfiniteTower` | content | untested |  |
| `mission_type:DungeonDesert` | content | untested |  |
| `mission_type:DungeonSwamp` | content | untested |  |
| `mission_type:SingleArena` | content | untested |  |
| `shop_item:StackOfCrystals` | economy | untested |  |
| `shop_item:BagOfCrystals` | economy | untested |  |
| `shop_item:ChestOfCrystals` | economy | untested |  |
| `shop_item:CartOfCrystals` | economy | untested |  |
| `shop_item:ShipOfCrystals` | economy | untested |  |
| `shop_item:ZeppelinOfCrystals` | economy | untested |  |
| `shop_item:StackOfGold` | economy | untested |  |
| `shop_item:BagOfGold` | economy | untested |  |
| `shop_item:ChestOfGold` | economy | untested |  |
| `shop_item:CartOfGold` | economy | untested |  |
| `shop_item:ShipOfGold` | economy | untested |  |
| `shop_item:ZeppelinOfGold` | economy | untested |  |
| `shop_item:EarthGear` | economy | untested |  |
| `shop_item:FierySet` | economy | untested |  |
| `shop_item:KnightsAscension` | economy | untested |  |
| `shop_item:KnightsEmbrace` | economy | untested |  |
| `shop_item:KnightsVigilance` | economy | untested |  |
| `shop_item:WarriorsCalling` | economy | untested |  |
| `shop_item:WarriorsTenacity` | economy | untested |  |
| `shop_item:WarriorsWrath` | economy | untested |  |
| `shop_item:ArchersWish` | economy | untested |  |
| `shop_item:ArchersGuidance` | economy | untested |  |
| `shop_item:ArchersFervor` | economy | untested |  |
| `shop_item:BattleRings` | economy | untested |  |
| `shop_item:DefensiveRings` | economy | untested |  |
| `shop_item:UniqueRings` | economy | untested |  |
| `shop_item:AirForce` | economy | untested |  |
| `shop_item:MagickSet` | economy | untested |  |
| `shop_item:WizardsMind` | economy | untested |  |
| `shop_item:WizardsPower` | economy | untested |  |
| `shop_item:WizardsMiracles` | economy | untested |  |
| `shop_item:MagePackage` | economy | untested |  |
| `shop_item:KnightsEpicSet` | economy | untested |  |
| `shop_item:KnightsKillSet` | economy | untested |  |
| `shop_item:KnightsPowerSet` | economy | untested |  |
| `shop_item:KnightsHistorySet` | economy | untested |  |
| `shop_item:WarriorsEpicSet` | economy | untested |  |
| `shop_item:WarriorsWatchword` | economy | untested |  |
| `shop_item:WarriorsPath` | economy | untested |  |
| `shop_item:WarriorsLegends` | economy | untested |  |
| `shop_item:ArchersEpicSet` | economy | untested |  |
| `shop_item:ArchersInsomnia` | economy | untested |  |
| `shop_item:ArchersDream` | economy | untested |  |
| `shop_item:ArchersStory` | economy | untested |  |
| `shop_item:WizardsEpicSet` | economy | untested |  |
| `shop_item:WizardsMystery` | economy | untested |  |
| `shop_item:WizardsEnergy` | economy | untested |  |
| `shop_item:WizardsMaster` | economy | untested |  |
| `shop_item:GoldRush` | economy | untested |  |
| `shop_item:GoldMountains` | economy | untested |  |
| `shop_item:RiversOfGold` | economy | untested |  |
| `shop_item:GoldFever` | economy | untested |  |
| `shop_item:CrystalMess` | economy | untested |  |
| `shop_item:CrystalDesire` | economy | untested |  |
| `shop_item:CrystalMadness` | economy | untested |  |
| `shop_item:CrystalPower` | economy | untested |  |
| `shop_item:PotionsThirst` | economy | untested |  |
| `shop_item:WellbrewedElixirs` | economy | untested |  |
| `shop_item:PotionMaster` | economy | untested |  |
| `shop_item:AlchemistsWonder` | economy | untested |  |
| `shop_item:TheSuccessfulAcquisition` | economy | untested |  |
| `shop_item:GoodDeal` | economy | untested |  |
| `shop_item:VipProposal` | economy | untested |  |
| `shop_item:FreeGift` | economy | untested |  |
| `shop_item:FreeCrystals` | economy | untested |  |
| `shop_item:FreeGold` | economy | untested |  |
| `shop_item:FreeTeeth` | economy | untested |  |
| `shop_item:FreeChest` | economy | untested |  |
| `shop_item:FreeRevive` | economy | untested |  |
| `shop_item:StartPackage` | economy | untested |  |
| `real_money_purchase:GoldPurchase` | economy | untested |  |
| `real_money_purchase:CrystalsPurchase` | economy | untested |  |
| `real_money_purchase:PromotionPurchase` | economy | untested |  |
| `patch:Patch_SteamManager_Initialized` | patch_integrity | working | applied |
| `patch:Patch_SteamManager_Awake` | patch_integrity | working | applied |
| `patch:Patch_CredentialsManager_Ctor` | patch_integrity | working | applied |
| `patch:Patch_CredentialsGuest_IsLoggedIn` | patch_integrity | working | applied |
| `patch:Patch_PhotonSettings_GetPhotonServerSettings` | patch_integrity | working | applied |
| `patch:Patch_SteamUserSession_StartSession` | patch_integrity | working | applied |
| `patch:Patch_Connection_SyncInfoWithServer` | patch_integrity | working | applied |
| `patch:Patch_Connection_SyncUserInfoIfNeed` | patch_integrity | working | applied |
| `patch:Patch_Connection_SyncStorageIfNeed` | patch_integrity | working | applied |
| `patch:Patch_Connection_SyncClientDataIfNeed` | patch_integrity | working | applied |
| `patch:Patch_Connection_ShowReconnect` | patch_integrity | working | applied |
| `patch:Patch_Connection_HaveInternetConnection` | patch_integrity | working | applied |
| `patch:Patch_Connection_ShowReconnectAlert` | patch_integrity | broken | no-op |
| `patch:Patch_ChooseHeroMenu_Start` | patch_integrity | working | applied |
| `patch:Patch_EnterNameSection_OnCreateClick` | patch_integrity | working | applied |
| `patch:Patch_PhotonNetwork_ConnectUsingSettings` | patch_integrity | working | applied |
| `patch:Patch_AccountState_RollbackExp` | patch_integrity | working | applied |
| `patch:Patch_BaseGameManager_Awake` | patch_integrity | working | applied |
| `patch:Patch_BaseGameManager_Awake_RestoreHeroExp` | patch_integrity | working | applied |
| `patch:Patch_BaseGameManager_SendResult` | patch_integrity | working | applied |
| `patch:Patch_LevelProgress_MakeSerializedRequest` | patch_integrity | working | applied |
| `patch:Patch_AccountProgress_SynchronizeWithServer` | patch_integrity | working | applied |
| `patch:Patch_AccountProgress_RecievedFirstSyncFromServer` | patch_integrity | working | applied |
| `patch:Patch_BaseGameManager_FinishLevel_PersistProgress` | patch_integrity | working | applied |
| `patch:Patch_SendResult_PersistFunds` | patch_integrity | working | applied |
| `patch:Patch_HomeGameManager_SendCompleteQuest` | patch_integrity | working | applied |
| `patch:Patch_ChooseHeroMenu_OnHeroSelectionConfirm` | patch_integrity | working | applied |
| `patch:Patch_Connection_FinisConnection_SyncPrices` | patch_integrity | working | applied |
| `patch:Patch_SceneLoader_NoPersistMuteOnLoad` | patch_integrity | working | applied |
| `patch:Patch_Inventory_BuyItem_ServerExchange` | patch_integrity | working | applied |
| `patch:Patch_WingsSlot_OfflineBuy` | patch_integrity | working | applied |
| `patch:Patch_HeroData_CreateNewHero_Name` | patch_integrity | working | applied |
| `patch:Patch_ShopSlot_Confirm_GrantScroll` | patch_integrity | working | applied |
| `patch:Patch_HomeTutorial_BoughtScroll` | patch_integrity | working | applied |
| `patch:Patch_HomeTeleportArrive_SkipTutorial` | patch_integrity | working | applied |
| `patch:Patch_AccountState_AddExp_FixPartyExp` | patch_integrity | working | applied |
| `patch:Patch_UIInventory_OpenInventory_SafeTail` | patch_integrity | working | applied |
| `patch:Patch_UIInventory_OpenInventory_EnsureIdentity` | patch_integrity | working | applied |
| `patch:Patch_Connection_ConnectToRoom_SkipNetworking` | patch_integrity | working | applied |
| `patch:Patch_InvDatabase_Instance_SyncPrices` | patch_integrity | working | applied |
| `patch:Patch_InvGameItem_CompareTo_SafeSort` | patch_integrity | working | applied |
| `patch:Patch_CustomNetwork_InstallLocalServer` | patch_integrity | working | applied |
| `patch:Patch_WWW_OfflineGuard` | patch_integrity | working | applied |
| `patch:Patch_AlertManager_SuppressLoadingAlert` | patch_integrity | working | applied |
| `patch:Patch_HeroData_ChangeParty_Persist` | patch_integrity | working | applied |
| `patch:Patch_Inventory_PersistOnChange` | patch_integrity | working | applied |
| `patch:Patch_UIProfile_ShowChangeHero` | patch_integrity | working | applied |
| `patch:Patch_FinishLevelHelper_GetPartyExp_Rate` | patch_integrity | working | applied |
| `patch:Patch_HeroData_AddDefaultItem_NullGuard` | patch_integrity | working | applied |
| `patch:Patch_HeroType_IsAvailable_UnlockAll` | patch_integrity | working | applied |
| `patch:Patch_ResourcesShopItem_ButtonClicked` | patch_integrity | working | applied |
| `patch:Patch_NetworkGameManager_InstantiateHero_Offline` | patch_integrity | working | applied |
| `patch:Patch_BaseGameManager_PrefabPath_MapPremium` | patch_integrity | working | applied |
| `patch:Patch_EnumExtensions_HeroIcons_MapPremium` | patch_integrity | working | applied |
| `patch:Patch_Inventory_AddItem_Persist` | patch_integrity | working | applied |
| `patch:Patch_GameManagers_OnApplicationPause_Persist` | patch_integrity | working | applied |
| `patch:Patch_UIQuestDetails_OnCompleteQuest_GrantReward` | patch_integrity | working | applied |
| `patch:Patch_TutorialScroll_SkipCastle` | patch_integrity | working | applied |
| `patch:Patch_HeroControl_NoLeftRoll` | patch_integrity | working | applied |
| `patch:Patch_FollowFinger_MapDragSpeed` | patch_integrity | working | applied |
| `patch:Patch_RaidTeleportManager_SoloReady` | patch_integrity | working | applied |
| `patch:Patch_BaseGameManager_CastleExitToMap` | patch_integrity | working | applied |
| `patch:Patch_Connection_LeaveRoom_FireCallback` | patch_integrity | working | applied |
| `patch:Patch_Connection_LeaveAndCreateNewRoom_JoinOffline` | patch_integrity | working | applied |
| `patch:PatchCanBeStartTrue(DarkTowerRaidGameManager)` | patch_integrity | working | applied |
| `patch:PatchCanBeStartTrue(BossRaidGameManager)` | patch_integrity | working | applied |
| `patch:Patch_NazgulArenaGameManager_OnFightAreaEntered_Solo` | patch_integrity | working | applied |
| `patch:Patch_ResourcesShopItem_SetProduct_ShowAmount` | patch_integrity | working | applied |
| `patch:Patch_ResourcesShopItem_SetProductInfo_ShowAmount` | patch_integrity | working | applied |
| `patch:Patch_LevelProgress_UseRevive_PayCrystal` | patch_integrity | working | applied |
| `patch:Patch_LevelProgress_GetLocalCrystal_Real` | patch_integrity | working | applied |
| `patch:Patch_FinishLevelHelper_GetFullExp_RepeatBonus` | patch_integrity | working | applied |
| `patch:Patch_RaidTeleportManager_RequestAddNewPlayer_Offline` | patch_integrity | working | applied |
| `patch:Patch_RaidIntroDelay_Halve(DarkTowerRaidGameManager)` | patch_integrity | working | applied |
| `patch:Patch_RaidIntroDelay_Halve(BossRaidGameManager)` | patch_integrity | working | applied |
| `patch:Patch_PremiumPackage_OnBuy_Gems` | patch_integrity | working | applied |
| `patch:Patch_PremiumPackage_SetPackage_GemLabel` | patch_integrity | working | applied |
| `patch:Patch_AccountState_AddExp_DeadGetExp` | patch_integrity | working | applied |
| `patch:Patch_RaidManager_EnsureOfflineRoom(DarkTowerRaidGameManager)` | patch_integrity | working | applied |
| `patch:Patch_RaidManager_EnsureOfflineRoom(BossRaidGameManager)` | patch_integrity | working | applied |
| `patch:Patch_RaidManager_EnsureOfflineRoom(NazgulArenaGameManager)` | patch_integrity | working | applied |
| `patch:InjectTraceLogging` | patch_integrity | working | applied |
| `system:boot.no_steam` | offline | untested |  |
| `system:boot.first_launch` | core | working |  |
| `system:boot.returning` | core | working |  |
| `system:local_server.install` | offline | working |  |
| `system:photon.offline_mode` | offline | working |  |
| `system:quit.clean` | core | working |  |
| `system:hero.creation` | core | untested |  |
| `system:hero.switch_leader` | core | untested |  |
| `system:hero.exp_levelup` | core | untested |  |
| `system:combat.basic` | core | untested |  |
| `system:combat.revive` | core | untested |  |
| `system:skills.upgrade` | core | untested |  |
| `system:settings.audio` | core | untested |  |
| `system:settings.graphics` | core | untested |  |
| `system:tutorial.home` | quests | untested |  |
| `system:tutorial.scrolls` | quests | untested |  |
| `system:quests.server_list` | quests | untested |  |
| `system:quests.daily` | quests | untested |  |
| `system:map.progression` | quests | working | next mission opened from its map flag and finished with a forced victory; combat is not exercised |
| `system:inventory.open` | economy | untested |  |
| `system:inventory.equip` | economy | untested |  |
| `system:merchant.buy` | economy | working | driven through Inventory.BuyItem (the call the shop's Buy button makes) with no shop UI open; the shop screen itself is not exercised |
| `system:merchant.sell` | economy | untested |  |
| `system:item.extend_upgrade` | economy | untested |  |
| `system:resource_shop` | economy | untested |  |
| `system:premium_packages` | economy | untested |  |
| `system:magic_box` | economy | untested |  |
| `system:hero.unlock_premium` | economy | untested |  |
| `system:wings` | economy | untested |  |
| `system:currency.consistency` | economy | untested |  |
| `system:save.persist_progress` | save | partial | restart tested on FinishedLevel only (10 -> 11 survived); hero exp/level did not change in the run (forced victory, no kills), so their persistence is unproven |
| `system:save.persist_inventory` | save | partial | restart tested on the shared item bag (common items, bought item came back); equipped items did not change in the run |
| `system:save.persist_currency` | save | partial | restart tested on gold only (merchant purchase); crystal and teeth did not change in the run |
| `system:save.kill_resilience` | save | working | hard kill (TerminateProcess) after the purchase and mission finish; a kill landing inside a write is not timed or tested |
| `system:save.reset` | save | working |  |
| `system:regression.patcher_reproducible` | compat | working |  |
| `system:regression.helper_reproducible` | compat | working |  |
| `system:regression.il_valid` | compat | working |  |
| `system:compat.linux_proton` | compat | untested |  |
| `system:compat.windowed` | compat | untested |  |
| `system:modding.patch_install` | modding | untested |  |
| `system:modding.patch_uninstall` | modding | untested |  |
| `system:modding.texture_swap` | modding | untested |  |
| `system:modding.asset_extract` | modding | untested |  |
| `system:modding.launcher` | modding | untested |  |
| `system:modding.mod_manager` | modding | untested |  |
