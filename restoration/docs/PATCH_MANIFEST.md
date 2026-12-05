# Patch manifest (generated)

Source assembly SHA-256 `B1FE16AB7CD4E50645F21EAC5E01959625D7B4AE07B2433C250B3669CF5DE3B2` (Steam build, `Assembly-CSharp.dll.orig`).
Generated from the patcher's own report (`IlPatcher ... --report`) and `data/patch_classes.json`.
'applied' is a static check (the patch changed IL). Whether the gameplay it targets works is tracked per feature in INVENTORY.md / BENCHMARK.md.

Classes: offline_adaptation 64, restoration 8, qol 5, gameplay_modification 4, diagnostic 1

| Patch | Class | Static | Toggle | Methods changed | Why |
|---|---|---|---|---|---|
| Patch_SteamManager_Initialized | offline_adaptation | applied | core | `SteamManager::get_Initialized` | SteamAPI cannot init without Steam; gate forced true |
| Patch_SteamManager_Awake | offline_adaptation | applied | core | `SteamManager::Awake` | skip SteamAPI.Init, keep singleton/DontDestroyOnLoad |
| Patch_CredentialsManager_Ctor | offline_adaptation | applied | core | `CredentialsManager::.ctor` | Steam credentials -> guest credentials |
| Patch_CredentialsGuest_IsLoggedIn | offline_adaptation | applied | core | `CredentialsGuest::get_IsLoggedIn` | no auth server; always logged in |
| Patch_PhotonSettings_GetPhotonServerSettings | offline_adaptation | applied | core | `PhotonSettings::GetPhotonServerSettings` | load Photon settings without host manipulation |
| Patch_SteamUserSession_StartSession | offline_adaptation | applied | core | `SteamUserSession::StartSession` | skip Steam auth ticket |
| Patch_Connection_SyncInfoWithServer | offline_adaptation | applied | core | `Connection::SyncInfoWithServer` | skip server sync RPCs |
| Patch_Connection_SyncUserInfoIfNeed | offline_adaptation | applied | core | `Connection::SyncUserInfoIfNeed` | no user-info sync |
| Patch_Connection_SyncStorageIfNeed | offline_adaptation | applied | core | `Connection::SyncStorageIfNeed` | no storage sync |
| Patch_Connection_SyncClientDataIfNeed | offline_adaptation | applied | core | `Connection::SyncClientDataIfNeed` | no client-data sync |
| Patch_Connection_ShowReconnect | offline_adaptation | applied | core | `Connection::ShowReconnect` | suppress reconnect UI for a server that never exists |
| Patch_Connection_HaveInternetConnection | offline_adaptation | applied | core | `Connection::HaveInternetConnection` | internet check irrelevant offline |
| Patch_Connection_ShowReconnectAlert | offline_adaptation | no-op | core | `` | intended to suppress reconnect alert; target method does not exist on Connection (no-op, see ISS-003) |
| Patch_ChooseHeroMenu_Start | offline_adaptation (review) | applied | core | `ChooseHeroMenu::Start` | server-side hero creation replaced; auto onboarding |
| Patch_EnterNameSection_OnCreateClick | offline_adaptation | applied | core | `EnterNameSection::OnCreateClick` | name registration RPC skipped |
| Patch_PhotonNetwork_ConnectUsingSettings | offline_adaptation | applied | core | `PhotonNetwork::ConnectUsingSettings` | force Photon offline mode |
| Patch_AccountState_RollbackExp | restoration | applied | core | `AccountState::RollbackExp` | KeyNotFoundException on missing hero data |
| Patch_BaseGameManager_Awake | offline_adaptation | applied | core | `BaseGameManager::Awake` | offlineMode=true at both read sites |
| Patch_BaseGameManager_Awake_RestoreHeroExp | offline_adaptation | applied | core | `BaseGameManager::Awake` | server used to supply hero exp; restore locally |
| Patch_BaseGameManager_SendResult | offline_adaptation | applied | core | `BaseGameManager::SendResult` | local level-finish logic instead of FinishLevelOp |
| Patch_LevelProgress_MakeSerializedRequest | offline_adaptation | applied | core | `LevelProgress::MakeSerializedRequest` | root cause of 'Connecting to server' hangs |
| Patch_AccountProgress_SynchronizeWithServer | offline_adaptation | applied | core | `AccountProgress::SynchronizeWithServer` | no server progress sync |
| Patch_AccountProgress_RecievedFirstSyncFromServer | offline_adaptation | applied | core | `AccountProgress::get_RecievedFirstSyncFromServer` | first-sync gate satisfied locally |
| Patch_BaseGameManager_FinishLevel_PersistProgress | offline_adaptation | applied | core | `BaseGameManager::FinishLevel` | server persisted progress; now local save |
| Patch_SendResult_PersistFunds | offline_adaptation | applied | core | `BaseGameManager::SendResult` | server persisted funds; now local save |
| Patch_HomeGameManager_SendCompleteQuest | offline_adaptation | applied | core | `HomeGameManager::SendCompleteQuest` | quest completion handled locally |
| Patch_ChooseHeroMenu_OnHeroSelectionConfirm | offline_adaptation | applied | core | `ChooseHeroMenu::OnHeroSelectionConfirm` | party change without server |
| Patch_Connection_FinisConnection_SyncPrices | offline_adaptation | applied | core | `Connection::FinisConnection` | merchant prices came from server sync |
| Patch_SceneLoader_NoPersistMuteOnLoad | restoration (review) | applied | core | `SceneLoader/<Load>c__Iterator9F::MoveNext` | sound setting overwritten on scene load |
| Patch_Inventory_BuyItem_ServerExchange | offline_adaptation | applied | core | `Inventory::BuyItem` | merchant buy routed through local server exchange |
| Patch_WingsSlot_OfflineBuy | offline_adaptation | applied | core | `WingsSlot::Confirm` | wings purchase without server |
| Patch_HeroData_CreateNewHero_Name | offline_adaptation (review) | applied | core | `HeroData::CreateNewHero` | hero names normally assigned by server |
| Patch_ShopSlot_Confirm_GrantScroll | offline_adaptation | applied | core | `ShopSlot::Confirm` | tutorial scroll purchase grant |
| Patch_HomeTutorial_BoughtScroll | offline_adaptation | applied | core | `HomeTutorialScript::BoughtScroll` | tutorial step completion after offline buy |
| Patch_HomeTeleportArrive_SkipTutorial | qol | applied | optional (flag) | `HomeTeleportArrive::PlayScript` | optional tutorial skip, only when skip_tutorial.flag exists |
| Patch_AccountState_AddExp_FixPartyExp | restoration (review) | applied | core | `AccountState::AddExp` | party exp bug found in play |
| Patch_UIInventory_OpenInventory_SafeTail | restoration | applied | core | `UIInventory::OpenInventory` | inventory screen crash |
| Patch_UIInventory_OpenInventory_EnsureIdentity | offline_adaptation | applied | core | `UIInventory::OpenInventory` | account identity mismatch made inventory empty offline |
| Patch_Connection_ConnectToRoom_SkipNetworking | offline_adaptation | applied | core | `Connection::ConnectToRoom` | no Photon rooms |
| Patch_InvDatabase_Instance_SyncPrices | offline_adaptation | applied | core | `InvDatabase::get_Instance` | merchant price race without server sync |
| Patch_InvGameItem_CompareTo_SafeSort | restoration | applied | core | `InvGameItem::CompareTo` | item sort NRE when Hero.instance null |
| Patch_CustomNetwork_InstallLocalServer | offline_adaptation | applied | core | `CustomNetwork::.cctor` | install in-process local server (EEHOffline.dll) |
| Patch_WWW_OfflineGuard | offline_adaptation | applied | core | `CustomHttpRequest/<HttpRequest>c__Iterator67::MoveNext, DownloadTexture/<Start>c__Iterator4B::MoveNext, ImageCache/<LoadTexture>c__Iterator9E::MoveNext, WebTexture/<RequestProfilePicture>c__Iterator9A::MoveNext (+4)` | all 8 new WWW(...) sites go through EEHOffline.NetGuard: http/https blocked (publisher CDN files are 404), local schemes pass through; ISS-014 |
| Patch_AlertManager_SuppressLoadingAlert | offline_adaptation | applied | core | `AlertManager::ShowLoadingAlert, AlertManager::ShowLoadingAlert` | global 'Connecting' popup suppression |
| Patch_HeroData_ChangeParty_Persist | offline_adaptation | applied | core | `HeroData::ChangeParty` | party/leader persisted locally |
| Patch_Inventory_PersistOnChange | offline_adaptation | applied | core | `Inventory::UnequipItem, AccountState::AddGeneratedItems, Inventory::EquipItem, Inventory::RemoveItem` | inventory persisted locally on change |
| Patch_UIProfile_ShowChangeHero | offline_adaptation (review) | applied | core | `UIProfile::ShowChangeHero` | profile leader-change flow |
| Patch_FinishLevelHelper_GetPartyExp_Rate | gameplay_modification | applied | always on | `Common.Helpers.FinishLevelHelper::GetPartyExp` | companions get 60% exp (balance change) |
| Patch_HeroData_AddDefaultItem_NullGuard | restoration | applied | core | `HeroData::AddDefaultItem` | null default item crash |
| Patch_HeroType_IsAvailable_UnlockAll | gameplay_modification | applied | always on | `EnumExtensions::IsAvailable` | all heroes available (premium heroes were paid) |
| Patch_ResourcesShopItem_ButtonClicked | offline_adaptation | applied | core | `ResourcesShopItem::ButtonClicked` | real-money resource shop converted to in-game gem/coin exchange (economy change) |
| Patch_NetworkGameManager_InstantiateHero_Offline | offline_adaptation | applied | core | `NetworkGameManager::InstantiateHero` | sky-island crash: network instantiate without room |
| Patch_BaseGameManager_PrefabPath_MapPremium | offline_adaptation (review) | applied | core | `BaseGameManager::PrefabPath` | premium hero prefabs mapped (render fix) |
| Patch_EnumExtensions_HeroIcons_MapPremium | offline_adaptation (review) | applied | core | `EnumExtensions::IconSpriteName, EnumExtensions::SpriteName` | premium hero icons mapped |
| Patch_Inventory_AddItem_Persist | offline_adaptation | applied | core | `Inventory::AddItem` | item grants persisted locally |
| Patch_GameManagers_OnApplicationPause_Persist | offline_adaptation | applied | core | `BaseGameManager::OnApplicationPause, TutorialGameManager::OnApplicationPause` | save on pause/quit |
| Patch_UIQuestDetails_OnCompleteQuest_GrantReward | offline_adaptation | applied | core | `UIQuestDetails::OnCompleteQuest` | quest rewards granted locally |
| Patch_TutorialScroll_SkipCastle | restoration (review) | applied | core | `TutorialScroll::IsTutorialPassed` | castle cutscene crash |
| Patch_HeroControl_NoLeftRoll | qol | applied | always on | `Hero/DoubleClickRecognission::RegisterClick` | left-click double-click no longer rolls (mouse control) |
| Patch_FollowFinger_MapDragSpeed | qol | applied | always on | `FollowFinger::Update` | world map drag speed for mouse |
| Patch_RaidTeleportManager_SoloReady | offline_adaptation | applied | core | `RaidTeleportManager::get_IsAllReady, RaidTeleportManager::IsPlayerAtSpot` | raids startable solo (no other players exist) |
| Patch_BaseGameManager_CastleExitToMap | restoration (review) | applied | core | `BaseGameManager::LeaveLevel` | castle exit portal path |
| Patch_Connection_LeaveRoom_FireCallback | offline_adaptation | applied | core | `Connection::LeaveRoom` | leave-room callback without Photon |
| Patch_Connection_LeaveAndCreateNewRoom_JoinOffline | offline_adaptation | applied | core | `Connection::LeaveAndCreateNewRoom` | room transitions offline |
| PatchCanBeStartTrue(DarkTowerRaidGameManager) | offline_adaptation | applied | core | `DarkTowerRaidGameManager::CanBeStart` | solo raid start |
| PatchCanBeStartTrue(BossRaidGameManager) | offline_adaptation | applied | core | `BossRaidGameManager::CanBeStart` | solo raid start |
| Patch_NazgulArenaGameManager_OnFightAreaEntered_Solo | offline_adaptation | applied | core | `NazgulArenaGameManager::OnFightAreaEntered` | solo arena |
| Patch_ResourcesShopItem_SetProduct_ShowAmount | offline_adaptation | applied | core | `ResourcesShopItem::SetProduct` | show amounts instead of real-money prices |
| Patch_ResourcesShopItem_SetProductInfo_ShowAmount | offline_adaptation | applied | core | `ResourcesShopItem::SetProductInfo` | show amounts instead of real-money prices |
| Patch_LevelProgress_UseRevive_PayCrystal | offline_adaptation | applied | core | `LevelProgress::UseRevive` | revive charged locally |
| Patch_LevelProgress_GetLocalCrystal_Real | offline_adaptation | applied | core | `LevelProgress::GetLocalCrystal` | crystal balance read locally |
| Patch_FinishLevelHelper_GetFullExp_RepeatBonus | gameplay_modification | applied | always on | `Common.Helpers.FinishLevelHelper::GetFullExp` | x3 exp on replayed missions (balance change) |
| Patch_RaidTeleportManager_RequestAddNewPlayer_Offline | offline_adaptation | applied | core | `RaidTeleportManager::RequestAddNewPlayer` | solo raid teleport |
| Patch_RaidIntroDelay_Halve(DarkTowerRaidGameManager) | qol | applied | always on | `DarkTowerRaidGameManager/<PerformIntro>c__Iterator3A::MoveNext` | raid intro 10s -> 5s |
| Patch_RaidIntroDelay_Halve(BossRaidGameManager) | qol | applied | always on | `BossRaidGameManager/<PerformIntro>c__Iterator82::MoveNext` | raid intro 10s -> 5s |
| Patch_PremiumPackage_OnBuy_Gems | offline_adaptation | applied | core | `PremiumPackage::OnBuy` | premium (real-money) sets bought with gems (economy change) |
| Patch_PremiumPackage_SetPackage_GemLabel | offline_adaptation | applied | core | `PremiumPackage::SetPackage` | label shows gem price |
| Patch_AccountState_AddExp_DeadGetExp | gameplay_modification | applied | always on | `AccountState::AddExp` | dead party members still receive exp |
| Patch_RaidManager_EnsureOfflineRoom(DarkTowerRaidGameManager) | offline_adaptation | applied | core | `DarkTowerRaidGameManager::Init` | raid spawner needs a room |
| Patch_RaidManager_EnsureOfflineRoom(BossRaidGameManager) | offline_adaptation | applied | core | `BossRaidGameManager::Init` | raid spawner needs a room |
| Patch_RaidManager_EnsureOfflineRoom(NazgulArenaGameManager) | offline_adaptation | applied | core | `NazgulArenaGameManager::Init` | raid spawner needs a room |
| InjectTraceLogging | diagnostic | applied | always on | `SceneLoader::Load, AlertManager::HideAlert, AlertManager::HideLoadingAlert, AlertManager::ShowLoadingAlert (+31)` | entry-trace logging in alert/connection/scene/finish-level methods |
