using Mono.Cecil;
using Mono.Cecil.Cil;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

partial class Program
{
    // Usage: IlPatcher <original Assembly-CSharp.dll(.orig)> <output dll> [--report <json>]
    //                  [--helper <EEHOffline.dll>] [--catalogue <flags.json>]
    // The original is only ever read. The output path is chosen by the caller (launcher /
    // restoration pipeline stage it first, verify, then swap in), so nothing here hardcodes
    // an install location. The report lists every patch with applied / no-op / failed and the
    // methods it changed; restoration/tools generate the patch manifest from it.
    // Phase 5 (runtime flags, see the "Runtime switches" section near the end):
    //   --helper     the BUILT EEHOffline.dll the patched assembly will run against. When given,
    //                every EEHOffline member the patched IL references must exist in it with the
    //                same signature, and the switch keys / helper sites must match its Flags
    //                catalogue; any mismatch aborts BEFORE the output is written. Read only; it
    //                never changes the output bytes. Absent: that half of the check is skipped
    //                (logged), the game-side site check still runs.
    //   --catalogue  writes the switch catalogue {"keys":[...],"gameplay":[...]} (the launcher
    //                ships it as Patcher\flags.json); written only after a successful patch.
    //   Catalogue only: `IlPatcher --catalogue <flags.json>` with no other argument writes the
    //                catalogue and exits 0 without reading any assembly. launcher/Core/EEH.Core.csproj
    //                (BuildPatchTools) runs it after every patcher build, so Patcher\flags.json
    //                always comes from SwitchKeys / GameplaySwitchKeys below (one source).
    // The report gains "flags" (the declared key -> site table) and "flagsCheck".
    static string srcPath = "";
    static string dstPath = "";
    static string? helperPath;
    static ModuleDefinition module;

    record PatchResult(string name, string status, string? error, List<string> changedMethods);
    static readonly List<PatchResult> results = new();

    static void Apply(string name, Action patch)
    {
        var before = Fingerprints();
        try
        {
            patch();
            var after = Fingerprints();
            var changed = after.Where(kv => !before.TryGetValue(kv.Key, out var h) || h != kv.Value)
                               .Select(kv => kv.Key).OrderBy(x => x).ToList();
            results.Add(new PatchResult(name, changed.Count > 0 ? "applied" : "no-op", null, changed));
        }
        catch (Exception ex)
        {
            results.Add(new PatchResult(name, "failed", ex.Message, new List<string>()));
            throw;   // fail fast: never write a half-patched assembly
        }
    }

    // One hash per method body (opcodes + operands + locals + handlers) to see what a patch touched.
    static Dictionary<string, int> Fingerprints()
    {
        var d = new Dictionary<string, int>();
        foreach (var top in module.Types)
        foreach (var t in NestedTypes(top))
        foreach (var m in t.Methods)
        {
            if (!m.HasBody) continue;
            var hc = new HashCode();
            foreach (var i in m.Body.Instructions) { hc.Add(i.OpCode.Value); hc.Add(i.Operand is Instruction ti ? ti.Offset.ToString() : i.Operand?.ToString()); }
            hc.Add(m.Body.Variables.Count); hc.Add(m.Body.ExceptionHandlers.Count);
            d[m.FullName] = hc.ToHashCode();
        }
        return d;
    }

    static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--android")
        {
            RunAndroidCommand(args);
            return;
        }
        string? reportPath = null;
        string? cataloguePath = null;
        var pos = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--report" && i + 1 < args.Length) reportPath = args[++i];
            else if (args[i] == "--helper" && i + 1 < args.Length) helperPath = Path.GetFullPath(args[++i]);
            else if (args[i] == "--catalogue" && i + 1 < args.Length) cataloguePath = Path.GetFullPath(args[++i]);
            else pos.Add(args[i]);
        }
        if (pos.Count == 0 && cataloguePath != null && reportPath == null && helperPath == null)
        {
            WriteCatalogue(cataloguePath);   // catalogue only (the launcher build's Patcher\flags.json)
            return;
        }
        if (pos.Count != 2)
        {
            Console.WriteLine("Usage: IlPatcher <Assembly-CSharp.dll.orig> <output.dll> [--report <report.json>] [--helper <EEHOffline.dll>] [--catalogue <flags.json>]");
            Environment.Exit(2);
        }
        if (helperPath != null && !File.Exists(helperPath))
        {
            Console.WriteLine("ERROR: helper not found at " + helperPath);
            Environment.Exit(1);
        }
        srcPath = Path.GetFullPath(pos[0]);
        dstPath = Path.GetFullPath(pos[1]);
        if (string.Equals(srcPath, dstPath, StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine("ERROR: refusing to overwrite the original assembly");
            Environment.Exit(2);
        }
        if (!File.Exists(srcPath))
        {
            Console.WriteLine("ERROR: original backup not found at " + srcPath);
            Environment.Exit(1);
        }

        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(Path.GetDirectoryName(srcPath));

        module = ModuleDefinition.ReadModule(srcPath, new ReaderParameters { AssemblyResolver = resolver, ReadWrite = false });
        try
        {
            RunAll();
            if (cataloguePath != null) WriteCatalogue(cataloguePath);
        }
        finally
        {
            if (reportPath != null)
            {
                var json = System.Text.Json.JsonSerializer.Serialize(new
                {
                    source = srcPath,
                    sourceSha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(srcPath))),
                    output = dstPath,
                    patches = results,
                    flags = FlagSiteReport(),
                    flagsCheck
                }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(reportPath, json);
            }
            Console.WriteLine($"[report] {results.Count(r => r.status == "applied")} applied, {results.Count(r => r.status == "no-op")} no-op, {results.Count(r => r.status == "failed")} failed");
        }
    }

    static void RunAll()
    {

        Apply("Patch_SteamManager_Initialized", () => Patch_SteamManager_Initialized());
        Apply("Patch_SteamManager_Awake", () => Patch_SteamManager_Awake());
        Apply("Patch_CredentialsManager_Ctor", () => Patch_CredentialsManager_Ctor());
        Apply("Patch_CredentialsGuest_IsLoggedIn", () => Patch_CredentialsGuest_IsLoggedIn());
        Apply("Patch_PhotonSettings_GetPhotonServerSettings", () => Patch_PhotonSettings_GetPhotonServerSettings());
        Apply("Patch_SteamUserSession_StartSession", () => Patch_SteamUserSession_StartSession());
        Apply("Patch_Connection_SyncInfoWithServer", () => Patch_Connection_SyncInfoWithServer());
        Apply("Patch_Connection_SyncUserInfoIfNeed", () => Patch_Connection_SyncUserInfoIfNeed());
        Apply("Patch_Connection_SyncStorageIfNeed", () => Patch_Connection_SyncStorageIfNeed());
        Apply("Patch_Connection_SyncClientDataIfNeed", () => Patch_Connection_SyncClientDataIfNeed());
        Apply("Patch_Connection_ShowReconnect", () => Patch_Connection_ShowReconnect());
        Apply("Patch_Connection_HaveInternetConnection", () => Patch_Connection_HaveInternetConnection());
        Apply("Patch_Connection_ShowReconnectAlert", () => Patch_Connection_ShowReconnectAlert());
        Apply("Patch_ChooseHeroMenu_Start", () => Patch_ChooseHeroMenu_Start());
        Apply("Patch_EnterNameSection_OnCreateClick", () => Patch_EnterNameSection_OnCreateClick());
        Apply("Patch_PhotonNetwork_ConnectUsingSettings", () => Patch_PhotonNetwork_ConnectUsingSettings());
        Apply("Patch_AccountState_RollbackExp", () => Patch_AccountState_RollbackExp());
        Apply("Patch_BaseGameManager_Awake", () => Patch_BaseGameManager_Awake());
        Apply("Patch_BaseGameManager_Awake_RestoreHeroExp", () => Patch_BaseGameManager_Awake_RestoreHeroExp());
        Apply("Patch_BaseGameManager_SendResult", () => Patch_BaseGameManager_SendResult());
        Apply("Patch_LevelProgress_MakeSerializedRequest", () => Patch_LevelProgress_MakeSerializedRequest());

        Apply("Patch_AccountProgress_SynchronizeWithServer", () => Patch_AccountProgress_SynchronizeWithServer());
        Apply("Patch_AccountProgress_RecievedFirstSyncFromServer", () => Patch_AccountProgress_RecievedFirstSyncFromServer());
        Apply("Patch_BaseGameManager_FinishLevel_PersistProgress", () => Patch_BaseGameManager_FinishLevel_PersistProgress());
        Apply("Patch_SendResult_PersistFunds", () => Patch_SendResult_PersistFunds());
        Apply("Patch_HomeGameManager_SendCompleteQuest", () => Patch_HomeGameManager_SendCompleteQuest());

        // ===== party change, merchant prices+buy, sound default =====
        Apply("Patch_ChooseHeroMenu_OnHeroSelectionConfirm", () => Patch_ChooseHeroMenu_OnHeroSelectionConfirm());
        Apply("Patch_Connection_FinisConnection_SyncPrices", () => Patch_Connection_FinisConnection_SyncPrices());
        Apply("Patch_SceneLoader_NoPersistMuteOnLoad", () => Patch_SceneLoader_NoPersistMuteOnLoad());
        Apply("Patch_Inventory_BuyItem_ServerExchange", () => Patch_Inventory_BuyItem_ServerExchange());
        Apply("Patch_WingsSlot_OfflineBuy", () => Patch_WingsSlot_OfflineBuy());

        // ===== hero names + tutorial scroll grant =====
        Apply("Patch_HeroData_CreateNewHero_Name", () => Patch_HeroData_CreateNewHero_Name());
        Apply("Patch_ShopSlot_Confirm_GrantScroll", () => Patch_ShopSlot_Confirm_GrantScroll());
        Apply("Patch_HomeTutorial_BoughtScroll", () => Patch_HomeTutorial_BoughtScroll());

        // ===== optional full tutorial skip (toggled by skip_tutorial.flag) =====
        Apply("Patch_HomeTeleportArrive_SkipTutorial", () => Patch_HomeTeleportArrive_SkipTutorial());

        // ===== economy/UI bugfixes discovered via real gameplay =====
        Apply("Patch_AccountState_AddExp_FixPartyExp", () => Patch_AccountState_AddExp_FixPartyExp());
        Apply("Patch_UIInventory_OpenInventory_SafeTail", () => Patch_UIInventory_OpenInventory_SafeTail());
        Apply("Patch_UIInventory_OpenInventory_EnsureIdentity", () => Patch_UIInventory_OpenInventory_EnsureIdentity());
        Apply("Patch_Connection_ConnectToRoom_SkipNetworking", () => Patch_Connection_ConnectToRoom_SkipNetworking());

        // ===== merchant price race fix =====
        Apply("Patch_InvDatabase_Instance_SyncPrices", () => Patch_InvDatabase_Instance_SyncPrices());

        // ===== inventory-screen crash fix (item sort NRE when Hero.instance null) =====
        Apply("Patch_InvGameItem_CompareTo_SafeSort", () => Patch_InvGameItem_CompareTo_SafeSort());

        // ===== local server (file-backed offline backend) =====
        Apply("Patch_CustomNetwork_InstallLocalServer", () => Patch_CustomNetwork_InstallLocalServer());
        Apply("Patch_WWW_OfflineGuard", () => Patch_WWW_OfflineGuard());

        Console.WriteLine($"\nWriting to {dstPath} ...");

        // ===== popup suppression + party/leader persistence =====
        Apply("Patch_AlertManager_SuppressLoadingAlert", () => Patch_AlertManager_SuppressLoadingAlert());
        Apply("Patch_HeroData_ChangeParty_Persist", () => Patch_HeroData_ChangeParty_Persist());

        // ===== session 2: item persistence, profile leader-change, faster companion xp =====
        Apply("Patch_Inventory_PersistOnChange", () => Patch_Inventory_PersistOnChange());
        Apply("Patch_UIProfile_ShowChangeHero", () => Patch_UIProfile_ShowChangeHero());
        Apply("Patch_FinishLevelHelper_GetPartyExp_Rate", () => Patch_FinishLevelHelper_GetPartyExp_Rate());

        // ===== session 2b: unlock heroes, gem<->coin swap =====
        Apply("Patch_HeroData_AddDefaultItem_NullGuard", () => Patch_HeroData_AddDefaultItem_NullGuard());
        Apply("Patch_HeroType_IsAvailable_UnlockAll", () => Patch_HeroType_IsAvailable_UnlockAll());
        Apply("Patch_ResourcesShopItem_ButtonClicked", () => Patch_ResourcesShopItem_ButtonClicked());

        // ===== session 3: sky-island crash, premium hero render, quest rewards, robust persist =====
        Apply("Patch_NetworkGameManager_InstantiateHero_Offline", () => Patch_NetworkGameManager_InstantiateHero_Offline());
        Apply("Patch_BaseGameManager_PrefabPath_MapPremium", () => Patch_BaseGameManager_PrefabPath_MapPremium());
        Apply("Patch_EnumExtensions_HeroIcons_MapPremium", () => Patch_EnumExtensions_HeroIcons_MapPremium());
        Apply("Patch_Inventory_AddItem_Persist", () => Patch_Inventory_AddItem_Persist());
        Apply("Patch_GameManagers_OnApplicationPause_Persist", () => Patch_GameManagers_OnApplicationPause_Persist());
        Apply("Patch_UIQuestDetails_OnCompleteQuest_GrantReward", () => Patch_UIQuestDetails_OnCompleteQuest_GrantReward());

        // ===== session 4: sky-island cutscene =====
        Apply("Patch_TutorialScroll_SkipCastle", () => Patch_TutorialScroll_SkipCastle());

        // ===== session 5: left-click roll, map drag, solo raid entry, castle->map exit =====
        Apply("Patch_HeroControl_NoLeftRoll", () => Patch_HeroControl_NoLeftRoll());
        Apply("Patch_FollowFinger_MapDragSpeed", () => Patch_FollowFinger_MapDragSpeed());
        Apply("Patch_RaidTeleportManager_SoloReady", () => Patch_RaidTeleportManager_SoloReady());
        Apply("Patch_BaseGameManager_CastleExitToMap", () => Patch_BaseGameManager_CastleExitToMap());

        // ===== session 6: skyrock portal exit, solo raids end-to-end, resource-shop amounts =====
        Apply("Patch_Connection_LeaveRoom_FireCallback", () => Patch_Connection_LeaveRoom_FireCallback());
        Apply("Patch_Connection_LeaveAndCreateNewRoom_JoinOffline", () => Patch_Connection_LeaveAndCreateNewRoom_JoinOffline());
        Apply("PatchCanBeStartTrue(DarkTowerRaidGameManager)", () => PatchCanBeStartTrue("DarkTowerRaidGameManager"));
        Apply("PatchCanBeStartTrue(BossRaidGameManager)", () => PatchCanBeStartTrue("BossRaidGameManager"));
        Apply("Patch_NazgulArenaGameManager_OnFightAreaEntered_Solo", () => Patch_NazgulArenaGameManager_OnFightAreaEntered_Solo());
        Apply("Patch_ResourcesShopItem_SetProduct_ShowAmount", () => Patch_ResourcesShopItem_SetProduct_ShowAmount());
        Apply("Patch_ResourcesShopItem_SetProductInfo_ShowAmount", () => Patch_ResourcesShopItem_SetProductInfo_ShowAmount());

        // ===== session 7: revive gems, repeated-mission exp, solo-raid teleport, raid intro,
        //        premium sets bought with gems =====
        Apply("Patch_LevelProgress_UseRevive_PayCrystal", () => Patch_LevelProgress_UseRevive_PayCrystal());
        Apply("Patch_LevelProgress_GetLocalCrystal_Real", () => Patch_LevelProgress_GetLocalCrystal_Real());
        Apply("Patch_FinishLevelHelper_GetFullExp_RepeatBonus", () => Patch_FinishLevelHelper_GetFullExp_RepeatBonus());
        Apply("Patch_RaidTeleportManager_RequestAddNewPlayer_Offline", () => Patch_RaidTeleportManager_RequestAddNewPlayer_Offline());
        Apply("Patch_RaidIntroDelay_Halve(DarkTowerRaidGameManager)", () => Patch_RaidIntroDelay_Halve("DarkTowerRaidGameManager"));
        Apply("Patch_RaidIntroDelay_Halve(BossRaidGameManager)", () => Patch_RaidIntroDelay_Halve("BossRaidGameManager"));
        Apply("Patch_PremiumPackage_OnBuy_Gems", () => Patch_PremiumPackage_OnBuy_Gems());
        Apply("Patch_PremiumPackage_SetPackage_GemLabel", () => Patch_PremiumPackage_SetPackage_GemLabel());

        // ===== session 8: dead party members get exp, solo-raid spawner (offline room) =====
        Apply("Patch_AccountState_AddExp_DeadGetExp", () => Patch_AccountState_AddExp_DeadGetExp());
        Apply("Patch_RaidManager_EnsureOfflineRoom(DarkTowerRaidGameManager)", () => Patch_RaidManager_EnsureOfflineRoom("DarkTowerRaidGameManager"));
        Apply("Patch_RaidManager_EnsureOfflineRoom(BossRaidGameManager)", () => Patch_RaidManager_EnsureOfflineRoom("BossRaidGameManager"));
        Apply("Patch_RaidManager_EnsureOfflineRoom(NazgulArenaGameManager)", () => Patch_RaidManager_EnsureOfflineRoom("NazgulArenaGameManager"));

        // ===== diagnostics: entry-trace logging (MUST be last so no later body rewrite wipes it) =====
        Apply("InjectTraceLogging", () => InjectTraceLogging());

        ValidateAllMethods();
        CheckFlagSites();          // Phase 5: declared key -> site table vs the patched IL
        CheckHelperReferences();   // Phase 5: every EEHOffline member the IL uses exists (needs --helper)
        module.Write(dstPath);
        Console.WriteLine("Done.");
    }

    static TypeDefinition GetType(string name)
    {
        var t = module.GetType(name);
        if (t == null) throw new Exception($"Type not found: {name}");
        return t;
    }

    static MethodDefinition GetMethod(TypeDefinition t, string name)
    {
        var m = t.Methods.FirstOrDefault(x => x.Name == name);
        if (m == null) throw new Exception($"Method not found: {t.Name}.{name}");
        return m;
    }

    // ===========================================================================
    // Identity-preserving IL editing helpers. Mono.Cecil's ILProcessor.Replace is
    // InsertAfter+Remove, and Remove does NOT retarget branch/switch operands or
    // ExceptionHandler boundaries that referenced the removed instruction -> the
    // stale operand serializes to a bogus offset -> "Invalid IL code ... nop" at
    // JIT time. MutateInPlace edits the instruction object in place so its identity
    // (and every reference to it) survives. SafeRemove repoints all references to
    // ins.Next before removing. Prefer these over Replace/Remove whenever a touched
    // instruction could be a branch target or handler boundary.
    // ===========================================================================
    static void MutateInPlace(Instruction target, OpCode op, object operand = null)
    {
        target.OpCode = op;
        target.Operand = operand;
    }

    static void Retarget(MethodBody body, Instruction from, Instruction to)
    {
        foreach (var ins in body.Instructions)
        {
            if (ins.Operand == from) ins.Operand = to;
            else if (ins.Operand is Instruction[] arr)
                for (int i = 0; i < arr.Length; i++) if (arr[i] == from) arr[i] = to;
        }
        foreach (var h in body.ExceptionHandlers)
        {
            if (h.TryStart == from) h.TryStart = to;
            if (h.TryEnd == from) h.TryEnd = to;
            if (h.HandlerStart == from) h.HandlerStart = to;
            if (h.HandlerEnd == from) h.HandlerEnd = to;
            if (h.FilterStart == from) h.FilterStart = to;
        }
    }

    static void SafeRemove(MethodBody body, Instruction ins)
    {
        Retarget(body, ins, ins.Next);
        body.GetILProcessor().Remove(ins);
    }

    static IEnumerable<TypeDefinition> NestedTypes(TypeDefinition t)
    {
        yield return t;
        foreach (var n in t.NestedTypes) foreach (var x in NestedTypes(n)) yield return x;
    }

    // Pre-write guard. Two silent-corruption modes, both producing InvalidProgramException
    // at JIT time and neither catchable by the headless boot gate (most patched methods
    // never run at boot -- AddExp is the proof):
    //   (1) Orphaned target: a branch/switch operand or handler boundary references an
    //       instruction no longer in the body (Replace/Remove side effect).
    //   (2) Short-branch overflow: an insertion pushes a pre-existing br.s/brtrue.s/etc.
    //       span past +/-127; Cecil truncates the sbyte silently -> garbage offset. The
    //       operand is still present, so (1)'s containment check passes it.
    static void ValidateAllMethods()
    {
        var errors = new List<string>();
        foreach (var top in module.Types)
        foreach (var t in NestedTypes(top))
        foreach (var m in t.Methods)
        {
            if (!m.HasBody) continue;
            var body = m.Body;
            var present = new HashSet<Instruction>(body.Instructions);
            foreach (var ins in body.Instructions)
            {
                if (ins.Operand is Instruction ti && !present.Contains(ti))
                    errors.Add($"{t.FullName}.{m.Name}: branch {ins.OpCode} -> orphaned target");
                else if (ins.Operand is Instruction[] arr)
                    foreach (var a in arr) if (!present.Contains(a))
                        errors.Add($"{t.FullName}.{m.Name}: switch -> orphaned target");
            }
            foreach (var h in body.ExceptionHandlers)
                foreach (var b in new[] { h.TryStart, h.TryEnd, h.HandlerStart, h.HandlerEnd, h.FilterStart })
                    if (b != null && !present.Contains(b))
                        errors.Add($"{t.FullName}.{m.Name}: {h.HandlerType} handler boundary orphaned");

            int off = 0;
            var offOf = new Dictionary<Instruction, int>();
            foreach (var ins in body.Instructions) { offOf[ins] = off; off += ins.GetSize(); }
            foreach (var ins in body.Instructions)
            {
                if (ins.OpCode.OperandType == OperandType.ShortInlineBrTarget &&
                    ins.Operand is Instruction bt && present.Contains(bt))
                {
                    int delta = offOf[bt] - (offOf[ins] + ins.GetSize());
                    if (delta < sbyte.MinValue || delta > sbyte.MaxValue)
                        errors.Add($"{t.FullName}.{m.Name}: short branch {ins.OpCode} at IL_{offOf[ins]:X4} overflows sbyte (delta {delta}) -> expand to long form");
                }
            }
        }
        if (errors.Count > 0)
        {
            Console.WriteLine($"\n*** IL VALIDATION FAILED: {errors.Count} problem(s) ***");
            foreach (var e in errors.Distinct()) Console.WriteLine("  " + e);
            throw new Exception("Aborting write: IL would produce InvalidProgramException at runtime.");
        }
        Console.WriteLine("[validate] all branch/switch/handler targets present, no short-branch overflow.");
    }


    static void Patch_SteamManager_Initialized()
    {
        var t = GetType("SteamManager");
        var m = GetMethod(t, "get_Initialized");
        m.Body.Instructions.Clear();
        m.Body.Variables.Clear();
        m.Body.ExceptionHandlers.Clear();
        var il = m.Body.GetILProcessor();
        il.Append(Instruction.Create(OpCodes.Ldc_I4_1));
        il.Append(Instruction.Create(OpCodes.Ret));
    }

    static void Patch_SteamManager_Awake()
    {
        var t = GetType("SteamManager");
        var m = GetMethod(t, "Awake");
        var body = m.Body;

        var f_s_instance = module.ImportReference(t.Fields.First(f => f.Name == "s_instance"));
        var f_s_EverInialized = module.ImportReference(t.Fields.First(f => f.Name == "s_EverInialized"));
        var f_m_bInitialized = module.ImportReference(t.Fields.First(f => f.Name == "m_bInitialized"));

        MethodReference ddlMethodRef = null;
        var ueRef = module.AssemblyReferences.FirstOrDefault(a => a.Name == "UnityEngine");
        if (ueRef != null)
        {
            try
            {
                var ueAsm = module.AssemblyResolver.Resolve(ueRef);
                var ueObj = ueAsm?.MainModule.GetType("UnityEngine.Object");
                var ddl = ueObj?.Methods.FirstOrDefault(m2 => m2.Name == "DontDestroyOnLoad");
                if (ddl != null)
                    ddlMethodRef = module.ImportReference(ddl);
            }
            catch { }
        }
        if (ddlMethodRef == null)
            throw new Exception("Could not resolve UnityEngine.Object.DontDestroyOnLoad");

        body.Instructions.Clear();
        body.Variables.Clear();
        body.ExceptionHandlers.Clear();
        var processor = body.GetILProcessor();

        var notNullLabel = Instruction.Create(OpCodes.Nop);
        processor.Append(Instruction.Create(OpCodes.Ldsfld, f_s_instance));
        processor.Append(Instruction.Create(OpCodes.Brfalse_S, notNullLabel));
        processor.Append(Instruction.Create(OpCodes.Ret));
        processor.Append(notNullLabel);

        processor.Append(Instruction.Create(OpCodes.Ldarg_0));
        processor.Append(Instruction.Create(OpCodes.Stsfld, f_s_instance));
        processor.Append(Instruction.Create(OpCodes.Ldc_I4_1));
        processor.Append(Instruction.Create(OpCodes.Stsfld, f_s_EverInialized));
        processor.Append(Instruction.Create(OpCodes.Ldarg_0));
        processor.Append(Instruction.Create(OpCodes.Call, ddlMethodRef));
        processor.Append(Instruction.Create(OpCodes.Ldc_I4_1));
        processor.Append(Instruction.Create(OpCodes.Stsfld, f_m_bInitialized));
        processor.Append(Instruction.Create(OpCodes.Ret));
    }

    // NOT APPLIED (kept for reference): tried for ISS-015 (quit hang); the hang persisted, so it is
    // not the cause. SteamManager still calls SteamAPI.RunCallbacks()/Shutdown() on a never-
    // initialized API; harmless in testing so far. Re-evaluate only with evidence.
    static void Patch_SteamManager_NoApiPumpOrShutdown()
    {
        var t = GetType("SteamManager");
        foreach (var name in new[] { "Update", "OnDestroy" })
        {
            var m = GetMethod(t, name);
            m.Body.Instructions.Clear();
            m.Body.Variables.Clear();
            m.Body.ExceptionHandlers.Clear();
            m.Body.GetILProcessor().Append(Instruction.Create(OpCodes.Ret));
        }
    }

    // ISS-014 offline adaptation: route every `new WWW(...)` in the assembly (coroutine iterator
    // classes included) through EEHOffline.NetGuard.Open(<same args>), which blocks http/https
    // (the publisher CDN/backends are gone) and passes local schemes through. newobj and a static
    // call with the same parameters have the same stack effect, so only the opcode/operand change.
    static void Patch_WWW_OfflineGuard()
    {
        var helperAsmName = module.AssemblyReferences.FirstOrDefault(a => a.Name == "EEHOffline")
                            ?? throw new Exception("EEHOffline reference missing (InstallLocalServer must run first)");
        var guardType = new TypeReference("EEHOffline", "NetGuard", module, helperAsmName);
        var cache = new Dictionary<string, MethodReference>();
        int sites = 0;
        foreach (var top in module.Types)
        foreach (var t in NestedTypes(top))
        foreach (var m in t.Methods)
        {
            if (!m.HasBody) continue;
            foreach (var ins in m.Body.Instructions)
            {
                if (ins.OpCode != OpCodes.Newobj || ins.Operand is not MethodReference ctor) continue;
                if (ctor.DeclaringType.FullName != "UnityEngine.WWW") continue;
                string key = string.Join(",", ctor.Parameters.Select(p => p.ParameterType.FullName));
                if (!cache.TryGetValue(key, out var open))
                {
                    open = new MethodReference("Open", ctor.DeclaringType, guardType) { HasThis = false };
                    foreach (var p in ctor.Parameters) open.Parameters.Add(new ParameterDefinition(p.ParameterType));
                    cache[key] = open;
                }
                ins.OpCode = OpCodes.Call;
                ins.Operand = open;
                sites++;
                Console.WriteLine($"[patch] WWW guard: {t.FullName}.{m.Name} ({key})");
            }
        }
        if (sites == 0) throw new Exception("no new WWW(...) sites found");
    }

    static void Patch_CredentialsManager_Ctor()
    {
        var cm = GetType("CredentialsManager");
        var ctor = cm.Methods.First(m => m.Name == ".ctor");
        var guestCtor = GetType("CredentialsGuest").Methods.First(m => m.Name == ".ctor" && m.Parameters.Count == 0);

        foreach (var instr in ctor.Body.Instructions)
        {
            if (instr.OpCode == OpCodes.Newobj && instr.Operand is MethodReference mr && mr.DeclaringType.Name == "CredentialsSteam")
            {
                instr.Operand = guestCtor;
            }
        }
    }

    static void Patch_CredentialsGuest_IsLoggedIn()
    {
        var t = GetType("CredentialsGuest");
        var m = GetMethod(t, "get_IsLoggedIn");
        m.Body.Instructions.Clear();
        m.Body.Variables.Clear();
        m.Body.ExceptionHandlers.Clear();
        var il = m.Body.GetILProcessor();
        il.Append(Instruction.Create(OpCodes.Ldc_I4_1));
        il.Append(Instruction.Create(OpCodes.Ret));
    }

    static void Patch_PhotonSettings_GetPhotonServerSettings()
    {
        var photonSettingsType = GetType("PhotonSettings");
        var method = GetMethod(photonSettingsType, "GetPhotonServerSettings");
        var body = method.Body;

        body.Instructions.Clear();
        body.Variables.Clear();
        body.ExceptionHandlers.Clear();

        var il = body.GetILProcessor();
        var psType = module.GetType("PhotonServerSettings");

        var ueAsm = module.AssemblyResolver.Resolve(module.AssemblyReferences.First(a => a.Name == "UnityEngine"));
        var applicationType = ueAsm.MainModule.GetType("UnityEngine.Application");
        var resourcesType = ueAsm.MainModule.GetType("UnityEngine.Resources");

        var mscorlibRef = module.AssemblyReferences.First(a => a.Name == "mscorlib");
        var mscorlibAsm = module.AssemblyResolver.Resolve(mscorlibRef);
        var typeType = mscorlibAsm.MainModule.GetType("System.Type");
        var stringType = mscorlibAsm.MainModule.GetType("System.String");

        var getTypeFromHandle = module.ImportReference(typeType.Methods.First(m => m.Name == "GetTypeFromHandle" && m.Parameters.Count == 1));
        var stringConcat = module.ImportReference(stringType.Methods.First(m => m.Name == "Concat" && m.Parameters.Count == 2 && m.Parameters[0].ParameterType.Name == "String"));
        var resourcesLoad = module.ImportReference(resourcesType.Methods.First(m => m.Name == "Load" && m.Parameters.Count == 2 && m.Parameters[0].ParameterType.Name == "String"));
        var soType = ueAsm.MainModule.GetType("UnityEngine.ScriptableObject");
        var createInstance = module.ImportReference(soType.Methods.First(m => m.Name == "CreateInstance" && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.Name == "Type"));

        var suffixVar = new VariableDefinition(module.TypeSystem.String);
        body.Variables.Add(suffixVar);

        il.Append(Instruction.Create(OpCodes.Ldstr, "-dev"));
        il.Append(Instruction.Create(OpCodes.Stloc, suffixVar));
        il.Append(Instruction.Create(OpCodes.Ldstr, "PhotonServerSettings"));
        il.Append(Instruction.Create(OpCodes.Ldloc, suffixVar));
        il.Append(Instruction.Create(OpCodes.Call, stringConcat));
        il.Append(Instruction.Create(OpCodes.Ldtoken, psType));
        il.Append(Instruction.Create(OpCodes.Call, getTypeFromHandle));
        il.Append(Instruction.Create(OpCodes.Call, resourcesLoad));
        il.Append(Instruction.Create(OpCodes.Isinst, psType));
        il.Append(Instruction.Create(OpCodes.Dup));
        var notNull = Instruction.Create(OpCodes.Nop);
        il.Append(Instruction.Create(OpCodes.Brtrue_S, notNull));
        il.Append(Instruction.Create(OpCodes.Pop));
        il.Append(Instruction.Create(OpCodes.Ldtoken, psType));
        il.Append(Instruction.Create(OpCodes.Call, getTypeFromHandle));
        il.Append(Instruction.Create(OpCodes.Call, createInstance));
        il.Append(Instruction.Create(OpCodes.Isinst, psType));
        il.Append(notNull);
        il.Append(Instruction.Create(OpCodes.Ret));
    }

    static void Patch_SteamUserSession_StartSession()
    {
        var t = GetType("SteamUserSession");
        var m = GetMethod(t, "StartSession");
        var body = m.Body;

        MethodReference actionInvoke = null;
        foreach (var targetAsm in new[] { "System.Core", "mscorlib" })
        {
            var asmRef = module.AssemblyReferences.FirstOrDefault(a => a.Name == targetAsm);
            if (asmRef == null) continue;
            try
            {
                var asm = module.AssemblyResolver.Resolve(asmRef);
                if (asm != null)
                {
                    var actionDef = asm.MainModule.GetType("System.Action");
                    if (actionDef != null)
                    {
                        var invoke = actionDef.Methods.FirstOrDefault(m2 => m2.Name == "Invoke");
                        if (invoke != null)
                        {
                            actionInvoke = module.ImportReference(invoke);
                            break;
                        }
                    }
                }
            }
            catch { }
        }
        var onCompleteField = t.Fields.First(f => f.Name == "_onComplete");

        body.Instructions.Clear();
        body.Variables.Clear();
        body.ExceptionHandlers.Clear();
        var il = body.GetILProcessor();

        var endLabel = Instruction.Create(OpCodes.Nop);
        il.Append(Instruction.Create(OpCodes.Ldarg_0));
        il.Append(Instruction.Create(OpCodes.Ldfld, onCompleteField));
        il.Append(Instruction.Create(OpCodes.Brfalse_S, endLabel));
        il.Append(Instruction.Create(OpCodes.Ldarg_0));
        il.Append(Instruction.Create(OpCodes.Ldfld, onCompleteField));
        il.Append(Instruction.Create(OpCodes.Callvirt, actionInvoke));
        il.Append(Instruction.Create(OpCodes.Ldarg_0));
        il.Append(Instruction.Create(OpCodes.Ldnull));
        il.Append(Instruction.Create(OpCodes.Stfld, onCompleteField));
        il.Append(endLabel);
        il.Append(Instruction.Create(OpCodes.Ret));
    }

    static void Patch_Connection_SyncInfoWithServer()
    {
        var t = GetType("Connection");
        var m = GetMethod(t, "SyncInfoWithServer");
        m.Body.Instructions.Clear();
        m.Body.Variables.Clear();
        m.Body.ExceptionHandlers.Clear();
        var il = m.Body.GetILProcessor();
        il.Append(Instruction.Create(OpCodes.Ldarg_0));
        il.Append(Instruction.Create(OpCodes.Call, module.ImportReference(t.Methods.First(m2 => m2.Name == "FinisConnection"))));
        il.Append(Instruction.Create(OpCodes.Ret));
    }

    static void Patch_Connection_SyncUserInfoIfNeed()
    {
        var t = GetType("Connection");
        var m = GetMethod(t, "SyncUserInfoIfNeed");
        m.Body.Instructions.Clear();
        m.Body.Variables.Clear();
        m.Body.ExceptionHandlers.Clear();
        var il = m.Body.GetILProcessor();
        il.Append(Instruction.Create(OpCodes.Ldc_I4_0));
        il.Append(Instruction.Create(OpCodes.Ret));
    }

    static void Patch_Connection_SyncStorageIfNeed()
    {
        var t = GetType("Connection");
        var m = GetMethod(t, "SyncStorageIfNeed");
        m.Body.Instructions.Clear();
        m.Body.Variables.Clear();
        m.Body.ExceptionHandlers.Clear();
        var il = m.Body.GetILProcessor();
        il.Append(Instruction.Create(OpCodes.Ldc_I4_0));
        il.Append(Instruction.Create(OpCodes.Ret));
    }

    static void Patch_Connection_SyncClientDataIfNeed()
    {
        var t = GetType("Connection");
        var m = GetMethod(t, "SyncClientDataIfNeed");
        m.Body.Instructions.Clear();
        m.Body.Variables.Clear();
        m.Body.ExceptionHandlers.Clear();
        var il = m.Body.GetILProcessor();
        il.Append(Instruction.Create(OpCodes.Ldc_I4_0));
        il.Append(Instruction.Create(OpCodes.Ret));
    }

    static void Patch_Connection_HaveInternetConnection()
    {
        var t = GetType("Connection");
        var m = t.Methods.FirstOrDefault(x => x.Name == "HaveInternetConnection");
        if (m == null) { Console.WriteLine("[WARN] Connection.HaveInternetConnection not found"); return; }

        // result is Action<bool> (param 0). Offline: skip the 8.8.8.8 ping + "Connecting to
        // server" loading alert entirely and just report success immediately.
        // For a generic-instance delegate, Invoke's parameter is the generic parameter !0
        // (owned by Action`1), NOT a concrete System.Boolean, or the runtime can't resolve it.
        var actionType = (GenericInstanceType)m.Parameters[0].ParameterType;
        var actionDef = actionType.Resolve();
        var invokeDef = actionDef.Methods.First(x => x.Name == "Invoke");
        var invokeRef = new MethodReference("Invoke", module.ImportReference(invokeDef.ReturnType), actionType) { HasThis = true };
        foreach (var pd in invokeDef.Parameters)
            invokeRef.Parameters.Add(new ParameterDefinition(pd.ParameterType));

        m.Body.Instructions.Clear();
        m.Body.Variables.Clear();
        m.Body.ExceptionHandlers.Clear();
        var il = m.Body.GetILProcessor();
        il.Append(Instruction.Create(OpCodes.Ldarg_1));
        il.Append(Instruction.Create(OpCodes.Ldc_I4_1));
        il.Append(Instruction.Create(OpCodes.Callvirt, invokeRef));
        il.Append(Instruction.Create(OpCodes.Ret));
        Console.WriteLine("[patch] Connection.HaveInternetConnection -> result(true), skip ping + Connecting popup");
    }

    static void Patch_Connection_ShowReconnect()
    {
        var t = GetType("Connection");
        var m = t.Methods.FirstOrDefault(m2 => m2.Name == "ShowReconnect");
        if (m != null)
        {
            m.Body.Instructions.Clear();
            m.Body.Variables.Clear();
            m.Body.ExceptionHandlers.Clear();
            var il = m.Body.GetILProcessor();
            il.Append(Instruction.Create(OpCodes.Ret));
        }
    }

    static void Patch_Connection_ShowReconnectAlert()
    {
        var t = GetType("Connection");
        var m = t.Methods.FirstOrDefault(m2 => m2.Name == "ShowReconnectAlert");
        if (m != null)
        {
            m.Body.Instructions.Clear();
            m.Body.Variables.Clear();
            m.Body.ExceptionHandlers.Clear();
            var il = m.Body.GetILProcessor();
            il.Append(Instruction.Create(OpCodes.Ret));
        }
    }

    static void Patch_ChooseHeroMenu_Start()
    {
        var chmType = module.GetType("ChooseHeroMenu");
        if (chmType == null) return;
        var startMethod = chmType.Methods.FirstOrDefault(m => m.Name == "Start");
        if (startMethod == null) return;

        var accountStateType = GetType("AccountState");
        var localSettingsType = GetType("LocalSettings");
        var userInfoType = GetType("UserInfo");
        var sceneLoaderType = GetType("SceneLoader");
        var keysType = GetType("Keys");

        var get_LocalSettings = module.ImportReference(accountStateType.Methods.First(m => m.Name == "get_LocalSettings"));
        var set_NameChosen = module.ImportReference(localSettingsType.Methods.First(m => m.Name == "set_NameChosen"));
        var set_DeviceUserName = module.ImportReference(localSettingsType.Methods.First(m => m.Name == "set_DeviceUserName"));
        var set_HeroTypeChosen = module.ImportReference(localSettingsType.Methods.First(m => m.Name == "set_HeroTypeChosen"));
        var set_DeviceUserLastHeroType = module.ImportReference(localSettingsType.Methods.First(m => m.Name == "set_DeviceUserLastHeroType"));
        var set_LoggedInOnce = module.ImportReference(localSettingsType.Methods.First(m => m.Name == "set_LoggedInOnce"));

        var field_UserInfo = module.ImportReference(accountStateType.Fields.First(f => f.Name == "UserInfo"));
        var set_PartyName = module.ImportReference(userInfoType.Methods.First(m => m.Name == "set_PartyName"));
        var loadScene = module.ImportReference(sceneLoaderType.Methods.First(m => m.Name == "LoadScene"));

        var keysGetInt = module.ImportReference(keysType.Methods.First(x => x.Name == "GetInt" && x.Parameters.Count == 2));
        var set_FinishedLevel = module.ImportReference(userInfoType.Methods.First(x => x.Name == "set_FinishedLevel"));
        var set_Funds = module.ImportReference(userInfoType.Methods.First(x => x.Name == "set_Funds"));
        var set_HealthPotions = module.ImportReference(userInfoType.Methods.First(x => x.Name == "set_HealthPotions"));
        var set_ManaPotions = module.ImportReference(userInfoType.Methods.First(x => x.Name == "set_ManaPotions"));

        var obscuredShortType = GetType("CodeStage.AntiCheat.ObscuredTypes.ObscuredShort");
        var obscuredShortFromInt16 = module.ImportReference(obscuredShortType.Methods.First(x =>
            x.Name == "op_Implicit" && x.Parameters.Count == 1 && x.Parameters[0].ParameterType.FullName == "System.Int16"));

        var obscuredIntType = GetType("CodeStage.AntiCheat.ObscuredTypes.ObscuredInt");
        var obscuredIntFromInt32 = module.ImportReference(obscuredIntType.Methods.First(x =>
            x.Name == "op_Implicit" && x.Parameters.Count == 1 && x.Parameters[0].ParameterType.FullName == "System.Int32"));

        var fundsType = GetType("Common.Types.Funds");
        var fundsCtor = module.ImportReference(fundsType.Methods.First(x => x.Name == ".ctor" && x.Parameters.Count == 3));

        var body = startMethod.Body;
        body.Instructions.Clear();
        body.Variables.Clear();
        body.ExceptionHandlers.Clear();
        var il = body.GetILProcessor();

        // Base setup
        il.Append(Instruction.Create(OpCodes.Call, get_LocalSettings));
        il.Append(Instruction.Create(OpCodes.Ldc_I4_1));
        il.Append(Instruction.Create(OpCodes.Callvirt, set_NameChosen));

        il.Append(Instruction.Create(OpCodes.Call, get_LocalSettings));
        il.Append(Instruction.Create(OpCodes.Ldstr, "brakepie"));
        il.Append(Instruction.Create(OpCodes.Callvirt, set_DeviceUserName));

        il.Append(Instruction.Create(OpCodes.Ldsfld, field_UserInfo));
        il.Append(Instruction.Create(OpCodes.Ldstr, "brakepie"));
        il.Append(Instruction.Create(OpCodes.Callvirt, set_PartyName));

        il.Append(Instruction.Create(OpCodes.Call, get_LocalSettings));
        il.Append(Instruction.Create(OpCodes.Ldc_I4_1));
        il.Append(Instruction.Create(OpCodes.Callvirt, set_HeroTypeChosen));

        il.Append(Instruction.Create(OpCodes.Call, get_LocalSettings));
        il.Append(Instruction.Create(OpCodes.Ldc_I4_0));
        il.Append(Instruction.Create(OpCodes.Callvirt, set_DeviceUserLastHeroType));

        il.Append(Instruction.Create(OpCodes.Call, get_LocalSettings));
        il.Append(Instruction.Create(OpCodes.Ldc_I4_1));
        il.Append(Instruction.Create(OpCodes.Callvirt, set_LoggedInOnce));

        // RESTORE PERSISTED DATA
        il.Append(Instruction.Create(OpCodes.Ldsfld, field_UserInfo));
        il.Append(Instruction.Create(OpCodes.Ldstr, "offline_FinishedLevel"));
        il.Append(Instruction.Create(OpCodes.Ldc_I4_M1));
        il.Append(Instruction.Create(OpCodes.Call, keysGetInt));
        il.Append(Instruction.Create(OpCodes.Conv_I2));
        il.Append(Instruction.Create(OpCodes.Call, obscuredShortFromInt16));
        il.Append(Instruction.Create(OpCodes.Callvirt, set_FinishedLevel));

        il.Append(Instruction.Create(OpCodes.Ldsfld, field_UserInfo));
        il.Append(Instruction.Create(OpCodes.Ldstr, "offline_Gold"));
        il.Append(Instruction.Create(OpCodes.Ldc_I4_0));
        il.Append(Instruction.Create(OpCodes.Call, keysGetInt));
        il.Append(Instruction.Create(OpCodes.Ldstr, "offline_Crystal"));
        il.Append(Instruction.Create(OpCodes.Ldc_I4_0));
        il.Append(Instruction.Create(OpCodes.Call, keysGetInt));
        il.Append(Instruction.Create(OpCodes.Ldstr, "offline_Teeth"));
        il.Append(Instruction.Create(OpCodes.Ldc_I4_0));
        il.Append(Instruction.Create(OpCodes.Call, keysGetInt));
        il.Append(Instruction.Create(OpCodes.Newobj, fundsCtor));
        il.Append(Instruction.Create(OpCodes.Callvirt, set_Funds));

        il.Append(Instruction.Create(OpCodes.Ldsfld, field_UserInfo));
        il.Append(Instruction.Create(OpCodes.Ldstr, "offline_HealthPotions"));
        il.Append(Instruction.Create(OpCodes.Ldc_I4_5));
        il.Append(Instruction.Create(OpCodes.Call, keysGetInt));
        il.Append(Instruction.Create(OpCodes.Call, obscuredIntFromInt32));
        il.Append(Instruction.Create(OpCodes.Callvirt, set_HealthPotions));

        il.Append(Instruction.Create(OpCodes.Ldsfld, field_UserInfo));
        il.Append(Instruction.Create(OpCodes.Ldstr, "offline_ManaPotions"));
        il.Append(Instruction.Create(OpCodes.Ldc_I4_5));
        il.Append(Instruction.Create(OpCodes.Call, keysGetInt));
        il.Append(Instruction.Create(OpCodes.Call, obscuredIntFromInt32));
        il.Append(Instruction.Create(OpCodes.Callvirt, set_ManaPotions));

        // Load HomeScene
        il.Append(Instruction.Create(OpCodes.Ldstr, "HomeScene"));
        il.Append(Instruction.Create(OpCodes.Ldc_I4_1));
        il.Append(Instruction.Create(OpCodes.Call, loadScene));

        il.Append(Instruction.Create(OpCodes.Ret));
        Console.WriteLine("[patch] ChooseHeroMenu.Start -> skip UI, auto-setup player + restore offline data");
    }

    static void Patch_EnterNameSection_OnCreateClick()
    {
        var t = GetType("EnterNameSection");
        var m = GetMethod(t, "OnCreateClick");
        var body = m.Body;

        var method_OnChangeNameHandler = t.Methods.First(m2 => m2.Name == "OnChangeNameHandler");

        body.Instructions.Clear();
        body.Variables.Clear();
        body.ExceptionHandlers.Clear();
        var il = body.GetILProcessor();

        il.Append(Instruction.Create(OpCodes.Ldarg_0));
        il.Append(Instruction.Create(OpCodes.Ldnull));
        il.Append(Instruction.Create(OpCodes.Call, method_OnChangeNameHandler));
        il.Append(Instruction.Create(OpCodes.Ret));
    }

    static void Patch_PhotonNetwork_ConnectUsingSettings()
    {
        var networkType = GetType("PhotonNetwork");
        var method = GetMethod(networkType, "ConnectUsingSettings");
        var body = method.Body;
        var il = body.GetILProcessor();
        var instructions = body.Instructions;

        var hostTypeFieldName = module.GetType("ServerSettings").Fields.First(f => f.Name == "HostType").FullName;

        Instruction ldsfldInstr = null, bneUnInstr = null;
        for (int i = 0; i < instructions.Count - 3; i++)
        {
            var a = instructions[i];
            var b = instructions[i + 1];
            var c = instructions[i + 2];
            var d = instructions[i + 3];
            if (a.OpCode == OpCodes.Ldsfld &&
                b.OpCode == OpCodes.Ldfld &&
                b.Operand is FieldReference fr && fr.Resolve().FullName == hostTypeFieldName &&
                (c.OpCode == OpCodes.Ldc_I4_3 || (c.OpCode == OpCodes.Ldc_I4 && (int)c.Operand == 3)) &&
                d.OpCode == OpCodes.Bne_Un)
            {
                ldsfldInstr = a;
                bneUnInstr = d;
                break;
            }
        }
        if (bneUnInstr == null) throw new Exception("Could not find HostType==3 check in ConnectUsingSettings");

        var offlineStart = bneUnInstr.Next;
        il.InsertBefore(ldsfldInstr, il.Create(OpCodes.Br_S, offlineStart));

        var ldfldInstr2 = ldsfldInstr.Next;       
        var ldcI4Instr2 = ldfldInstr2.Next;       
        il.Remove(bneUnInstr);
        il.Remove(ldcI4Instr2);
        il.Remove(ldfldInstr2);
        il.Remove(ldsfldInstr);
    }

    static void Patch_AccountState_RollbackExp()
    {
        var t = GetType("AccountState");
        var m = GetMethod(t, "RollbackExp");
        m.Body.Instructions.Clear();
        m.Body.Variables.Clear();
        m.Body.ExceptionHandlers.Clear();
        var il = m.Body.GetILProcessor();
        il.Append(Instruction.Create(OpCodes.Ret));
    }

    static void Patch_BaseGameManager_Awake()
    {
        var t = GetType("BaseGameManager");
        var m = GetMethod(t, "Awake");
        var body = m.Body;
        var il = body.GetILProcessor();
        var instructions = body.Instructions;

        var pairs = new List<Instruction[]>();
        for (int i = 0; i < instructions.Count - 1; i++)
        {
            var a = instructions[i];
            var b = instructions[i + 1];
            if (a.OpCode == OpCodes.Ldarg_0 &&
                b.OpCode == OpCodes.Ldfld &&
                b.Operand is FieldReference fr && fr.Name == "offlineMode")
            {
                pairs.Add(new[] { a, b });
            }
        }

        foreach (var pair in pairs)
        {
            var ldarg0 = pair[0];
            var ldfld = pair[1];
            il.Replace(ldfld, Instruction.Create(OpCodes.Ldc_I4_1));
            il.Remove(ldarg0);
        }
    }

    static void Patch_BaseGameManager_SendResult()
    {
        try
        {
            var t = GetType("BaseGameManager");
            var m = t.Methods.First(x => x.Name == "SendResult");
            var il = m.Body.GetILProcessor();

            var sendRequestCall = FindSendRequestCall(m);
            if (sendRequestCall == null) return;

            var readFinishLevelResponce = module.ImportReference(t.Methods.First(x => x.Name == "ReadFinishLevelResponce"));

            var calledMethod = (MethodReference)sendRequestCall.Operand;
            int popsNeeded = calledMethod.HasThis ? calledMethod.Parameters.Count + 1 : calledMethod.Parameters.Count;

            var replacement = new List<Instruction>();
            for (int i = 0; i < popsNeeded; i++) replacement.Add(Instruction.Create(OpCodes.Pop));

            replacement.Add(Instruction.Create(OpCodes.Ldarg_0));
            replacement.Add(Instruction.Create(OpCodes.Ldnull));
            replacement.Add(Instruction.Create(OpCodes.Ldc_I4_0));
            replacement.Add(Instruction.Create(OpCodes.Callvirt, readFinishLevelResponce));

            ReplaceWithSequence(il, sendRequestCall, replacement);
        }
        catch (Exception) { NeutralizeSendRequestCall("BaseGameManager", "SendResult"); }
    }

    static void Patch_LevelProgress_MakeSerializedRequest()
    {
        try
        {
            var t = GetType("LevelProgress");
            var m = t.Methods.First(x => x.Name == "MakeSerializedRequest");
            var il = m.Body.GetILProcessor();

            var photonConnectedCall = m.Body.Instructions.FirstOrDefault(ins =>
                (ins.OpCode == OpCodes.Call || ins.OpCode == OpCodes.Callvirt) &&
                ins.Operand is MethodReference mr && mr.Name == "get_connected");
            if (photonConnectedCall != null)
                il.Replace(photonConnectedCall, Instruction.Create(OpCodes.Ldc_I4_1));

            var sendRequestCall = FindSendRequestCall(m);
            if (sendRequestCall == null) return;

            var responseType = GetType("Common.Operations.RequestAndResponse.FinishLevelResponse");
            var responseCtorDef = responseType.Methods.First(x => x.Name == ".ctor" && x.Parameters.Count == 0);
            var responseCtor = module.ImportReference(responseCtorDef);
            var onFinishLevelResponse = module.ImportReference(t.Methods.First(x => x.Name == "OnFinishLevelResponse"));

            var userInfoType = GetType("UserInfo");
            var accountStateType = GetType("AccountState");
            var fundsType = GetType("Common.Types.Funds");
            var obscuredIntType = GetType("CodeStage.AntiCheat.ObscuredTypes.ObscuredInt");

            var userInfoField = module.ImportReference(accountStateType.Fields.First(x => x.Name == "UserInfo"));
            var getFunds = module.ImportReference(userInfoType.Methods.First(x => x.Name == "get_Funds"));
            var setFunds = module.ImportReference(userInfoType.Methods.First(x => x.Name == "set_Funds"));
            var getGold = module.ImportReference(fundsType.Methods.First(x => x.Name == "get_Gold"));
            var getCrystal = module.ImportReference(fundsType.Methods.First(x => x.Name == "get_Crystal"));
            var getTeeth = module.ImportReference(fundsType.Methods.First(x => x.Name == "get_Teeth"));
            var fundsCtor = module.ImportReference(fundsType.Methods.First(x => x.Name == ".ctor" && x.Parameters.Count == 3));

            var lootedGoldField = module.ImportReference(t.Fields.First(x => x.Name == "LootedGold"));
            var lootedCrystalField = module.ImportReference(t.Fields.First(x => x.Name == "LootedCrystal"));
            var lootedTeethField = module.ImportReference(t.Fields.First(x => x.Name == "LootedTeeth"));
            var lootedExpField = module.ImportReference(t.Fields.First(x => x.Name == "LootedExp"));
            var getAdditionExp = module.ImportReference(t.Methods.First(x => x.Name == "get_AdditionExp"));

            var obscuredIntUnwrap = module.ImportReference(obscuredIntType.Methods.First(x =>
                x.Name == "op_Implicit" && x.Parameters.Count == 1 && x.Parameters[0].ParameterType.Name == "ObscuredInt"));

            var updateExp = module.ImportReference(accountStateType.Methods.First(x => x.Name == "UpdateExp"));

            var calledMethod = (MethodReference)sendRequestCall.Operand;
            int popsNeeded = calledMethod.HasThis ? calledMethod.Parameters.Count + 1 : calledMethod.Parameters.Count;

            var replacement = new List<Instruction>();
            for (int i = 0; i < popsNeeded; i++) replacement.Add(Instruction.Create(OpCodes.Pop));

            replacement.Add(Instruction.Create(OpCodes.Ldarg_0));
            replacement.Add(Instruction.Create(OpCodes.Newobj, responseCtor));
            replacement.Add(Instruction.Create(OpCodes.Callvirt, onFinishLevelResponse));

            replacement.Add(Instruction.Create(OpCodes.Ldsfld, userInfoField));
            replacement.Add(Instruction.Create(OpCodes.Ldsfld, userInfoField));
            replacement.Add(Instruction.Create(OpCodes.Callvirt, getFunds));
            replacement.Add(Instruction.Create(OpCodes.Callvirt, getGold));
            replacement.Add(Instruction.Create(OpCodes.Ldarg_0));
            replacement.Add(Instruction.Create(OpCodes.Ldfld, lootedGoldField));
            replacement.Add(Instruction.Create(OpCodes.Add));
            replacement.Add(Instruction.Create(OpCodes.Ldsfld, userInfoField));
            replacement.Add(Instruction.Create(OpCodes.Callvirt, getFunds));
            replacement.Add(Instruction.Create(OpCodes.Callvirt, getCrystal));
            replacement.Add(Instruction.Create(OpCodes.Ldarg_0));
            replacement.Add(Instruction.Create(OpCodes.Ldfld, lootedCrystalField));
            replacement.Add(Instruction.Create(OpCodes.Add));
            replacement.Add(Instruction.Create(OpCodes.Ldsfld, userInfoField));
            replacement.Add(Instruction.Create(OpCodes.Callvirt, getFunds));
            replacement.Add(Instruction.Create(OpCodes.Callvirt, getTeeth));
            replacement.Add(Instruction.Create(OpCodes.Ldarg_0));
            replacement.Add(Instruction.Create(OpCodes.Ldfld, lootedTeethField));
            replacement.Add(Instruction.Create(OpCodes.Call, obscuredIntUnwrap));
            replacement.Add(Instruction.Create(OpCodes.Add));
            replacement.Add(Instruction.Create(OpCodes.Newobj, fundsCtor));
            replacement.Add(Instruction.Create(OpCodes.Callvirt, setFunds));

            // XP is credited natively by the game's ShowTeleport on victory (kept by RollbackExp no-op) - do NOT re-credit here.
            ReplaceWithSequence(il, sendRequestCall, replacement);
            Console.WriteLine("[patch] LevelProgress.MakeSerializedRequest -> direct Funds/XP credit");
        }
        catch (Exception) { NeutralizeSendRequestCall("LevelProgress", "MakeSerializedRequest"); }
    }

    static void Patch_AccountProgress_SynchronizeWithServer()
    {
        var t = GetType("AccountProgress");
        var m = GetMethod(t, "SynchronizeWithServer");
        var body = m.Body;

        var localDataType = GetType("LocalData");
        var saveToDisk = module.ImportReference(localDataType.Methods.First(x => x.Name == "SaveToDisk"));

        body.Instructions.Clear();
        body.Variables.Clear();
        body.ExceptionHandlers.Clear();
        var il = body.GetILProcessor();

        il.Append(Instruction.Create(OpCodes.Call, saveToDisk));
        il.Append(Instruction.Create(OpCodes.Ret));
    }

    static void Patch_AccountProgress_RecievedFirstSyncFromServer()
    {
        var t = GetType("AccountProgress");
        var m = t.Methods.FirstOrDefault(x => x.Name == "get_RecievedFirstSyncFromServer");
        if (m == null) return;

        m.Body.Instructions.Clear();
        m.Body.Variables.Clear();
        m.Body.ExceptionHandlers.Clear();
        var il = m.Body.GetILProcessor();
        il.Append(Instruction.Create(OpCodes.Ldc_I4_1));
        il.Append(Instruction.Create(OpCodes.Ret));
    }

    static void Patch_BaseGameManager_FinishLevel_PersistProgress()
    {
        var t = GetType("BaseGameManager");
        var m = t.Methods.First(x => x.Name == "FinishLevel");
        var body = m.Body;
        var il = body.GetILProcessor();

        var userInfoType = GetType("UserInfo");
        Instruction setFinishedLevelCall = null;
        foreach (var ins in body.Instructions)
        {
            if ((ins.OpCode == OpCodes.Callvirt || ins.OpCode == OpCodes.Call) &&
                ins.Operand is MethodReference mr && mr.Name == "set_FinishedLevel" &&
                mr.DeclaringType.Name == "UserInfo")
            {
                setFinishedLevelCall = ins;
                break;
            }
        }
        if (setFinishedLevelCall == null) return;

        var keysType = GetType("Keys");
        var keysSetInt = module.ImportReference(keysType.Methods.First(x =>
            x.Name == "SetInt" && x.Parameters.Count == 2));

        var accountStateType = GetType("AccountState");
        var userInfoField = module.ImportReference(accountStateType.Fields.First(f => f.Name == "UserInfo"));
        var get_FinishedLevel = module.ImportReference(userInfoType.Methods.First(x => x.Name == "get_FinishedLevel"));

        var obscuredShortType = GetType("CodeStage.AntiCheat.ObscuredTypes.ObscuredShort");
        var obscuredShortToInt16 = module.ImportReference(obscuredShortType.Methods.First(x =>
            x.Name == "op_Implicit" && x.Parameters.Count == 1 && x.Parameters[0].ParameterType.Name == "ObscuredShort"));

        var obscuredPrefsType = module.GetType("CodeStage.AntiCheat.ObscuredTypes.ObscuredPrefs");
        var obscuredPrefsSave = module.ImportReference(obscuredPrefsType.Methods.First(x => x.Name == "Save"));

        var afterTarget = setFinishedLevelCall;
        var inj1 = Instruction.Create(OpCodes.Ldstr, "offline_FinishedLevel");
        il.InsertAfter(afterTarget, inj1); afterTarget = inj1;

        var inj2 = Instruction.Create(OpCodes.Ldsfld, userInfoField);
        il.InsertAfter(afterTarget, inj2); afterTarget = inj2;

        var inj3 = Instruction.Create(OpCodes.Callvirt, get_FinishedLevel);
        il.InsertAfter(afterTarget, inj3); afterTarget = inj3;

        var inj4 = Instruction.Create(OpCodes.Call, obscuredShortToInt16);
        il.InsertAfter(afterTarget, inj4); afterTarget = inj4;

        var inj5 = Instruction.Create(OpCodes.Conv_I4);
        il.InsertAfter(afterTarget, inj5); afterTarget = inj5;

        var inj6 = Instruction.Create(OpCodes.Call, keysSetInt);
        il.InsertAfter(afterTarget, inj6); afterTarget = inj6;

        var inj7 = Instruction.Create(OpCodes.Call, obscuredPrefsSave);
        il.InsertAfter(afterTarget, inj7);
    }

    static void Patch_SendResult_PersistFunds()
    {
        var t = GetType("BaseGameManager");
        var m = t.Methods.First(x => x.Name == "SendResult");
        var body = m.Body;
        var il = body.GetILProcessor();

        Instruction readFinishCall = null;
        foreach (var ins in body.Instructions)
        {
            if ((ins.OpCode == OpCodes.Callvirt || ins.OpCode == OpCodes.Call) &&
                ins.Operand is MethodReference mr && mr.Name == "ReadFinishLevelResponce")
            {
                readFinishCall = ins;
                break;
            }
        }
        if (readFinishCall == null) return;

        var keysType = GetType("Keys");
        var keysSetInt = module.ImportReference(keysType.Methods.First(x =>
            x.Name == "SetInt" && x.Parameters.Count == 2));

        var accountStateType = GetType("AccountState");
        var userInfoField = module.ImportReference(accountStateType.Fields.First(f => f.Name == "UserInfo"));
        var userInfoType = GetType("UserInfo");
        var getFunds = module.ImportReference(userInfoType.Methods.First(x => x.Name == "get_Funds"));
        var fundsType = GetType("Common.Types.Funds");
        var getGold = module.ImportReference(fundsType.Methods.First(x => x.Name == "get_Gold"));
        var getCrystal = module.ImportReference(fundsType.Methods.First(x => x.Name == "get_Crystal"));
        var getTeeth = module.ImportReference(fundsType.Methods.First(x => x.Name == "get_Teeth"));

        var getLevelProgress = module.ImportReference(t.Methods.First(x => x.Name == "get_LevelProgress"));
        var levelProgressType = GetType("LevelProgress");
        var lootedGoldField = module.ImportReference(levelProgressType.Fields.First(x => x.Name == "LootedGold"));
        var lootedCrystalField = module.ImportReference(levelProgressType.Fields.First(x => x.Name == "LootedCrystal"));
        var lootedTeethField = module.ImportReference(levelProgressType.Fields.First(x => x.Name == "LootedTeeth"));
        var lootedExpField = module.ImportReference(levelProgressType.Fields.First(x => x.Name == "LootedExp"));
        var getAdditionExp = module.ImportReference(levelProgressType.Methods.First(x => x.Name == "get_AdditionExp"));

        var obscuredIntType = GetType("CodeStage.AntiCheat.ObscuredTypes.ObscuredInt");
        var obscuredIntUnwrap = module.ImportReference(obscuredIntType.Methods.First(x =>
            x.Name == "op_Implicit" && x.Parameters.Count == 1 && x.Parameters[0].ParameterType.Name == "ObscuredInt"));

        var setFunds = module.ImportReference(userInfoType.Methods.First(x => x.Name == "set_Funds"));
        var fundsCtor = module.ImportReference(fundsType.Methods.First(x => x.Name == ".ctor" && x.Parameters.Count == 3));
        var updateExp = module.ImportReference(accountStateType.Methods.First(x => x.Name == "UpdateExp"));

        var obscuredPrefsSave = module.ImportReference(
            module.GetType("CodeStage.AntiCheat.ObscuredTypes.ObscuredPrefs").Methods.First(x => x.Name == "Save"));

        var afterTarget = readFinishCall;
        var injList = new List<Instruction>();

        injList.Add(Instruction.Create(OpCodes.Ldsfld, userInfoField));
        
        injList.Add(Instruction.Create(OpCodes.Ldsfld, userInfoField));
        injList.Add(Instruction.Create(OpCodes.Callvirt, getFunds));
        injList.Add(Instruction.Create(OpCodes.Callvirt, getGold));
        injList.Add(Instruction.Create(OpCodes.Ldarg_0));
        injList.Add(Instruction.Create(OpCodes.Call, getLevelProgress));
        injList.Add(Instruction.Create(OpCodes.Ldfld, lootedGoldField));
        injList.Add(Instruction.Create(OpCodes.Add));
        
        injList.Add(Instruction.Create(OpCodes.Ldsfld, userInfoField));
        injList.Add(Instruction.Create(OpCodes.Callvirt, getFunds));
        injList.Add(Instruction.Create(OpCodes.Callvirt, getCrystal));
        injList.Add(Instruction.Create(OpCodes.Ldarg_0));
        injList.Add(Instruction.Create(OpCodes.Call, getLevelProgress));
        injList.Add(Instruction.Create(OpCodes.Ldfld, lootedCrystalField));
        injList.Add(Instruction.Create(OpCodes.Add));
        
        injList.Add(Instruction.Create(OpCodes.Ldsfld, userInfoField));
        injList.Add(Instruction.Create(OpCodes.Callvirt, getFunds));
        injList.Add(Instruction.Create(OpCodes.Callvirt, getTeeth));
        injList.Add(Instruction.Create(OpCodes.Ldarg_0));
        injList.Add(Instruction.Create(OpCodes.Call, getLevelProgress));
        injList.Add(Instruction.Create(OpCodes.Ldfld, lootedTeethField));
        injList.Add(Instruction.Create(OpCodes.Call, obscuredIntUnwrap));
        injList.Add(Instruction.Create(OpCodes.Add));
        
        injList.Add(Instruction.Create(OpCodes.Newobj, fundsCtor));
        injList.Add(Instruction.Create(OpCodes.Callvirt, setFunds));

        // XP is credited natively by the game's ShowTeleport on victory (kept by RollbackExp no-op) - do NOT re-credit here.
        injList.Add(Instruction.Create(OpCodes.Ldstr, "offline_Gold"));
        injList.Add(Instruction.Create(OpCodes.Ldsfld, userInfoField));
        injList.Add(Instruction.Create(OpCodes.Callvirt, getFunds));
        injList.Add(Instruction.Create(OpCodes.Callvirt, getGold));
        injList.Add(Instruction.Create(OpCodes.Call, keysSetInt));
        
        injList.Add(Instruction.Create(OpCodes.Ldstr, "offline_Crystal"));
        injList.Add(Instruction.Create(OpCodes.Ldsfld, userInfoField));
        injList.Add(Instruction.Create(OpCodes.Callvirt, getFunds));
        injList.Add(Instruction.Create(OpCodes.Callvirt, getCrystal));
        injList.Add(Instruction.Create(OpCodes.Call, keysSetInt));
        
        injList.Add(Instruction.Create(OpCodes.Ldstr, "offline_Teeth"));
        injList.Add(Instruction.Create(OpCodes.Ldsfld, userInfoField));
        injList.Add(Instruction.Create(OpCodes.Callvirt, getFunds));
        injList.Add(Instruction.Create(OpCodes.Callvirt, getTeeth));
        injList.Add(Instruction.Create(OpCodes.Call, keysSetInt));
        
        // --- Save all 4 offline party heroes' Exp so hero level survives a full restart ---
        var heroDataType = GetType("HeroData");
        var heroDataExpGetter = module.ImportReference(heroDataType.Methods.First(x => x.Name == "get_Exp"));
        var getHeroView = module.ImportReference(accountStateType.Methods.First(x => x.Name == "GetHeroView"));
        var heroDataRef = module.ImportReference(heroDataType);
        for (int hid = 0; hid < 4; hid++)
        {
            injList.Add(Instruction.Create(OpCodes.Ldstr, "offline_hero_exp_" + hid));
            injList.Add(Instruction.Create(OpCodes.Ldc_I4, hid));
            injList.Add(Instruction.Create(OpCodes.Conv_I8));
            injList.Add(Instruction.Create(OpCodes.Call, getHeroView));
            injList.Add(Instruction.Create(OpCodes.Castclass, heroDataRef));
            injList.Add(Instruction.Create(OpCodes.Callvirt, heroDataExpGetter));
            injList.Add(Instruction.Create(OpCodes.Call, keysSetInt));
        }
        // Phase 5: the premium heroes 4-6 that exist, in the helper (existence-checked);
        // saved by the ObscuredPrefs.Save at the end of this list.
        injList.Add(Instruction.Create(OpCodes.Call, SaveMgrVoid("PersistPremiumHeroExp")));

        // --- Diagnostic: what did the mission credit + what are we about to persist? ---
        injList.Add(Instruction.Create(OpCodes.Ldstr, "persist"));
        injList.Add(Instruction.Create(OpCodes.Call, SaveMgrLogHeroExp()));

        // --- Clear the queued FinishResult so HomeGameManager.Init does NOT re-run
        //     MakeSerializedRequest on plaza return / restart (fixes the stuck
        //     "Connecting to server" popup AND the double funds/XP credit). ---
        var removeFinishedParams = module.ImportReference(accountStateType.Module.GetType("BaseGameManager").Methods.First(x => x.Name == "RemoveFinishedParams"));
        injList.Add(Instruction.Create(OpCodes.Call, removeFinishedParams));

        injList.Add(Instruction.Create(OpCodes.Call, obscuredPrefsSave));

        foreach (var instr in injList)
        {
            il.InsertAfter(afterTarget, instr);
            afterTarget = instr;
        }
    }

    // ===========================================================================
    // Restore each offline party hero's Exp (persisted per hero-id in SendResult)
    // right after BaseGameManager.Awake recreates the 4 default heroes + SetLeader.
    // Without this, the static heroes dict is rebuilt at level-1 every launch and
    // all earned hero XP/level is lost across a full game restart.
    // ===========================================================================
    static void Patch_BaseGameManager_Awake_RestoreHeroExp()
    {
        var t = GetType("BaseGameManager");
        var m = GetMethod(t, "Awake");
        var body = m.Body;
        var il = body.GetILProcessor();

        // Suppress inventory persistence during the hero recreation Awake is about to do
        // (CreateNewHero -> EquipItem(default gear) would clobber the save before restore).
        if (body.Instructions.Count > 0)
            il.InsertBefore(body.Instructions[0], Instruction.Create(OpCodes.Call, SaveMgrVoid("BeginInventoryLoad")));

        Instruction setLeaderCall = null;
        foreach (var ins in body.Instructions)
        {
            if ((ins.OpCode == OpCodes.Call || ins.OpCode == OpCodes.Callvirt) &&
                ins.Operand is MethodReference mr && mr.Name == "SetLeader" &&
                mr.DeclaringType != null && mr.DeclaringType.Name == "AccountState")
            {
                setLeaderCall = ins;
                break;
            }
        }
        if (setLeaderCall == null) { Console.WriteLine("[WARN] BaseGameManager.Awake: SetLeader call not found; hero-exp restore skipped"); return; }

        var accountStateType = GetType("AccountState");
        var keysType = GetType("Keys");
        var keysGetInt = module.ImportReference(keysType.Methods.First(x => x.Name == "GetInt" && x.Parameters.Count == 2));
        var getHeroView = module.ImportReference(accountStateType.Methods.First(x => x.Name == "GetHeroView"));
        var heroDataType = GetType("HeroData");
        var heroDataRef = module.ImportReference(heroDataType);
        var heroDataExpSetter = module.ImportReference(heroDataType.Methods.First(x => x.Name == "set_Exp"));

        var helperAsmName = module.AssemblyReferences.FirstOrDefault(a => a.Name == "EEHOffline");
        if (helperAsmName == null)
        {
            helperAsmName = new AssemblyNameReference("EEHOffline", new Version(1, 0, 0, 0));
            module.AssemblyReferences.Add(helperAsmName);
        }
        var helperType = new TypeReference("EEHOffline", "SaveManager", module, helperAsmName);
        var sanityClamp = new MethodReference("SanityClampPartyExp", module.TypeSystem.Void, helperType) { HasThis = false };
        var ensureIdentity = new MethodReference("EnsureAccountIdentity", module.TypeSystem.Void, helperType) { HasThis = false };

        var afterTarget = setLeaderCall;
        var injList = new List<Instruction>();
        // Premium heroes (Monk/Duelist/Engineer, ids 4-6) before exp/inventory restore. Phase 5:
        // the helper decides (switch Patch_HeroType_IsAvailable_UnlockAll on = all three as before;
        // off = only the ones earned by campaign areas, the user's decision).
        injList.Add(Instruction.Create(OpCodes.Call, new MethodReference("CreateAllHeroesOffline", module.TypeSystem.Void, helperType) { HasThis = false }));
        for (int hid = 0; hid < 4; hid++)
        {
            injList.Add(Instruction.Create(OpCodes.Ldc_I4, hid));
            injList.Add(Instruction.Create(OpCodes.Conv_I8));
            injList.Add(Instruction.Create(OpCodes.Call, getHeroView));
            injList.Add(Instruction.Create(OpCodes.Castclass, heroDataRef));
            injList.Add(Instruction.Create(OpCodes.Ldstr, "offline_hero_exp_" + hid));
            injList.Add(Instruction.Create(OpCodes.Ldc_I4_0));
            injList.Add(Instruction.Create(OpCodes.Call, keysGetInt));
            injList.Add(Instruction.Create(OpCodes.Callvirt, heroDataExpSetter));
        }
        // Phase 5: exp of the premium heroes 4-6 that exist, in the helper with existence
        // checks (widening the IL loop above would NRE in GetHeroView casts for a missing hero).
        injList.Add(Instruction.Create(OpCodes.Call, new MethodReference("RestorePremiumHeroExp", module.TypeSystem.Void, helperType) { HasThis = false }));
        // Repair any save corrupted by the (now-fixed) AddExp/GetPartyExp bug: runs right
        // after all 4 heroes' Exp is restored, before anything else in Awake proceeds.
        injList.Add(Instruction.Create(OpCodes.Call, sanityClamp));
        // Reconcile UserInfo.Id with the leader's AccountId so every AccountId==UserInfo.Id
        // "is this hero mine?" filter works (fixes inventory NRE + hero-switch KeyNotFound).
        injList.Add(Instruction.Create(OpCodes.Call, ensureIdentity));
        // Re-apply the persisted leader + party AFTER identity is reconciled (SetLeader needs it).
        var restorePartyLeader = new MethodReference("RestorePartyLeader", module.TypeSystem.Void, helperType) { HasThis = false };
        injList.Add(Instruction.Create(OpCodes.Call, restorePartyLeader));
        injList.Add(Instruction.Create(OpCodes.Call, new MethodReference("RestoreInventory", module.TypeSystem.Void, helperType) { HasThis = false }));
        // Area-clear flasks: Phase 5 switch GrantAreaClearPotions (helper-side, off = none).
        injList.Add(Instruction.Create(OpCodes.Call, new MethodReference("GrantAreaClearPotions", module.TypeSystem.Void, helperType) { HasThis = false }));
        // Phase 5: the premium-hero earn route, a SEPARATE call so it fires on an area
        // clear whatever the flask switch says; inert while the unlock-all switch is on.
        injList.Add(Instruction.Create(OpCodes.Call, new MethodReference("GrantEarnedPremiumHeroes", module.TypeSystem.Void, helperType) { HasThis = false }));
        injList.Add(Instruction.Create(OpCodes.Call, new MethodReference("RestoreQuestMask", module.TypeSystem.Void, helperType) { HasThis = false }));
        injList.Add(Instruction.Create(OpCodes.Call, new MethodReference("PopulateLocalQuests", module.TypeSystem.Void, helperType) { HasThis = false }));
        injList.Add(Instruction.Create(OpCodes.Ldstr, "restore"));
        injList.Add(Instruction.Create(OpCodes.Call, SaveMgrLogHeroExp()));

        foreach (var instr in injList)
        {
            il.InsertAfter(afterTarget, instr);
            afterTarget = instr;
        }
        Console.WriteLine("[patch] BaseGameManager.Awake -> restore 4 offline hero Exp values after SetLeader + SanityClampPartyExp + EnsureAccountIdentity");
    }

    static void Patch_HomeGameManager_SendCompleteQuest()
    {
        var t = GetType("HomeGameManager");
        var m = t.Methods.FirstOrDefault(x => x.Name == "SendCompleteQuest");
        if (m == null) return;
        var sendRequestCall = FindSendRequestCall(m);
        if (sendRequestCall == null) return;

        var il = m.Body.GetILProcessor();
        var calledMethod = (MethodReference)sendRequestCall.Operand;
        int popsNeeded = calledMethod.HasThis ? calledMethod.Parameters.Count + 1 : calledMethod.Parameters.Count;
        var pops = new List<Instruction>();
        for (int i = 0; i < popsNeeded; i++) pops.Add(Instruction.Create(OpCodes.Pop));
        ReplaceWithSequence(il, sendRequestCall, pops);
    }

    // ===========================================================================
    // Party change (Aisha NPC): ChooseHeroMenu.OnHeroSelectionConfirm normally fires
    // ChangeHeroOp.SendRequest and shows a loading alert that hangs offline. Replace
    // with a direct SetLeader(GetHeroIdByType(selectedType)) + fire the onHeroChanged
    // callback. Offline heroes already exist in AccountState.heroes, so this just
    // repoints the leader.
    // ===========================================================================
    static void Patch_ChooseHeroMenu_OnHeroSelectionConfirm()
    {
        var chmType = GetType("ChooseHeroMenu");
        var m = chmType.Methods.First(x => x.Name == "OnHeroSelectionConfirm");
        var body = m.Body;

        var accountStateType = GetType("AccountState");
        var selectedTypeField = module.ImportReference(chmType.Fields.First(f => f.Name == "selectedType"));
        var onHeroChangedField = chmType.Fields.First(f => f.Name == "_onHeroChanged");
        var onHeroChangedFieldRef = module.ImportReference(onHeroChangedField);
        var getHeroIdByType = module.ImportReference(accountStateType.Methods.First(x => x.Name == "GetHeroIdByType"));
        var setLeader = module.ImportReference(accountStateType.Methods.First(x => x.Name == "SetLeader"));

        // Action<bool>.Invoke on the closed generic (param !0), like HaveInternetConnection.
        var actionType = (GenericInstanceType)onHeroChangedField.FieldType;
        var actionDef = actionType.Resolve();
        var invokeDef = actionDef.Methods.First(x => x.Name == "Invoke");
        var invokeRef = new MethodReference("Invoke", module.ImportReference(invokeDef.ReturnType), module.ImportReference(actionType)) { HasThis = true };
        foreach (var pd in invokeDef.Parameters)
            invokeRef.Parameters.Add(new ParameterDefinition(pd.ParameterType));

        body.Instructions.Clear();
        body.Variables.Clear();
        body.ExceptionHandlers.Clear();
        var il = body.GetILProcessor();

        // _onHeroChanged = onHeroChanged; (arg1)
        il.Append(Instruction.Create(OpCodes.Ldarg_1));
        il.Append(Instruction.Create(OpCodes.Stsfld, onHeroChangedFieldRef));
        // selectedType = currentSelectedType; (arg0)
        il.Append(Instruction.Create(OpCodes.Ldarg_0));
        il.Append(Instruction.Create(OpCodes.Stsfld, selectedTypeField));
        // AccountState.SetLeader(AccountState.GetHeroIdByType(currentSelectedType));
        il.Append(Instruction.Create(OpCodes.Ldarg_0));
        il.Append(Instruction.Create(OpCodes.Call, getHeroIdByType));
        il.Append(Instruction.Create(OpCodes.Call, setLeader));
        il.Append(Instruction.Create(OpCodes.Call, SaveMgrVoid("PersistPartyLeader"))); // persist chosen leader
        // if (_onHeroChanged != null) { _onHeroChanged(true); _onHeroChanged = null; }
        var end = Instruction.Create(OpCodes.Ret);
        il.Append(Instruction.Create(OpCodes.Ldsfld, onHeroChangedFieldRef));
        il.Append(Instruction.Create(OpCodes.Brfalse_S, end));
        il.Append(Instruction.Create(OpCodes.Ldsfld, onHeroChangedFieldRef));
        il.Append(Instruction.Create(OpCodes.Ldc_I4_1));
        il.Append(Instruction.Create(OpCodes.Callvirt, invokeRef));
        il.Append(Instruction.Create(OpCodes.Ldnull));
        il.Append(Instruction.Create(OpCodes.Stsfld, onHeroChangedFieldRef));
        il.Append(end);

        Console.WriteLine("[patch] ChooseHeroMenu.OnHeroSelectionConfirm -> local SetLeader, skip ChangeHeroOp");
    }

    // ===========================================================================
    // Merchant prices: InvBaseItem.SyncStorage() falls back to the LOCAL Store.db
    // prices when server Storage is empty (offline), but it is only ever called from
    // the dead server-sync handler. Inject InvDatabase.Instance.GetItemInfoWithStorage()
    // at the start of Connection.FinisConnection so offline prices populate before any
    // shop opens. (FinisConnection runs after every offline room join.)
    // ===========================================================================
    static void Patch_Connection_FinisConnection_SyncPrices()
    {
        var connT = GetType("Connection");
        var m = connT.Methods.First(x => x.Name == "FinisConnection");
        var body = m.Body;
        var il = body.GetILProcessor();

        var invDbT = GetType("InvDatabase");
        var getInstance = module.ImportReference(invDbT.Methods.First(x => x.Name == "get_Instance"));
        var getItemInfo = module.ImportReference(invDbT.Methods.First(x => x.Name == "GetItemInfoWithStorage"));

        var first = body.Instructions[0];
        // wrap in try/catch-swallow is overkill; InvDatabase.Instance is DontDestroyOnLoad and
        // present by the time any room join completes in the home flow.
        var i1 = Instruction.Create(OpCodes.Call, getInstance);
        var i2 = Instruction.Create(OpCodes.Callvirt, getItemInfo);
        il.InsertBefore(first, i1);
        il.InsertBefore(first, i2);

        Console.WriteLine("[patch] Connection.FinisConnection -> InvDatabase.GetItemInfoWithStorage() (populate offline prices)");
    }

    // ===========================================================================
    // Sound default: SceneLoader.Load (an iterator coroutine) calls
    // EffectsManager.MuteSound(true) on every scene load, which PERSISTS
    // Keys.SetBool("sound", false) to disk and is never reliably restored -> sound
    // stuck OFF. The only MuteSound call whose argument is the constant `true`
    // (ldc.i4.1) is this scene-load temp-mute; replace that call with `pop` so the
    // pushed `true` is discarded (no mute, no persist). FadeOutSound already handles
    // the audio fade during load.
    // ===========================================================================
    static IEnumerable<TypeDefinition> AllTypes(TypeDefinition t)
    {
        yield return t;
        foreach (var n in t.NestedTypes)
            foreach (var x in AllTypes(n))
                yield return x;
    }

    static void Patch_SceneLoader_NoPersistMuteOnLoad()
    {
        int patched = 0;
        foreach (var top in module.Types)
        foreach (var t in AllTypes(top))
        {
            foreach (var m in t.Methods)
            {
                if (!m.HasBody) continue;
                var instrs = m.Body.Instructions;
                for (int i = 1; i < instrs.Count; i++)
                {
                    var ins = instrs[i];
                    if ((ins.OpCode == OpCodes.Call || ins.OpCode == OpCodes.Callvirt) &&
                        ins.Operand is MethodReference mr && mr.Name == "MuteSound" &&
                        mr.DeclaringType != null && mr.DeclaringType.Name == "EffectsManager" &&
                        instrs[i - 1].OpCode == OpCodes.Ldc_I4_1)
                    {
                        var il = m.Body.GetILProcessor();
                        il.Replace(ins, Instruction.Create(OpCodes.Pop));
                        patched++;
                    }
                }
            }
        }
        Console.WriteLine($"[patch] SceneLoader mute-on-load -> neutralized {patched} persisting MuteSound(true) call(s)");
    }

    // ===========================================================================
    // Inventory.BuyItem full server-exchange: keep the game's original BuyItemOp.SendRequest
    // round-trip, but delete the trailing `AlertManager.ShowLoadingAlert()`. LocalServer
    // responses are synchronous, so OnBuyItemHandler (which hides the alert + grants the item)
    // runs INSIDE SendRequest -- before ShowLoadingAlert would run -- leaving a stuck loading
    // popup. The purchase is instant locally, so no loading alert is needed at all. Original
    // tail IL is exactly: ldnull; ldc.i4.s 30; call AlertManager::ShowLoadingAlert; ret
    // (the two default args + the call). We remove those three, leaving `ret` after SendRequest.
    // ===========================================================================
    static void Patch_Inventory_BuyItem_ServerExchange()
    {
        var invT = GetType("Inventory");
        var m = invT.Methods.First(x => x.Name == "BuyItem" && x.Parameters.Count == 2);
        var body = m.Body;
        var il = body.GetILProcessor();

        Instruction showAlertCall = null;
        foreach (var ins in body.Instructions)
        {
            if (ins.OpCode == OpCodes.Call && ins.Operand is MethodReference mr && mr.Name == "ShowLoadingAlert")
            { showAlertCall = ins; break; }
        }
        if (showAlertCall == null)
        {
            Console.WriteLine("[WARN] Inventory.BuyItem: ShowLoadingAlert call not found; server-exchange alert removal skipped");
            return;
        }
        var argTimeout = showAlertCall.Previous;   // ldc.i4.s 30
        var argCallback = argTimeout?.Previous;    // ldnull
        if (argCallback == null || argCallback.OpCode != OpCodes.Ldnull ||
            (argTimeout.OpCode != OpCodes.Ldc_I4_S && argTimeout.OpCode != OpCodes.Ldc_I4))
        {
            throw new Exception("Inventory.BuyItem: unexpected ShowLoadingAlert arg pattern; refusing to produce invalid IL");
        }
        il.Remove(argCallback);
        il.Remove(argTimeout);
        il.Remove(showAlertCall);
        Console.WriteLine("[patch] Inventory.BuyItem -> drop ShowLoadingAlert (FULL server exchange: BuyItemOp round-trip via local server -> Handlers.BuyItem)");
    }

    // ===========================================================================
    // Merchant buy = FULL SERVER EXCHANGE (normal player mode).
    // Inventory.BuyItem [Alchemy/gear/general shops incl. Jahi] keeps its ORIGINAL body
    // (BuyItemOp.SendRequest -> OnBuyItemHandler) -- see Patch_Inventory_BuyItem_ServerExchange,
    // which only drops the trailing ShowLoadingAlert so the synchronous local-server response
    // (Handlers.BuyItem) can't hang an alert. Item grant + statistics + purchase-quest +
    // achievements all run via the game's own OnBuyItemHandler(BuyItemResponse).
    // WingsSlot.Confirm [wings shop] still uses the ad-hoc SaveManager.BuyOffline (its original
    // body differs and isn't a plain BuyItemOp round-trip).
    // ===========================================================================
    static void Patch_WingsSlot_OfflineBuy()
    {
        var helperAsmName = module.AssemblyReferences.FirstOrDefault(a => a.Name == "EEHOffline");
        if (helperAsmName == null)
        {
            helperAsmName = new AssemblyNameReference("EEHOffline", new Version(1, 0, 0, 0));
            module.AssemblyReferences.Add(helperAsmName);
        }
        var helperType = new TypeReference("EEHOffline", "SaveManager", module, helperAsmName);
        var buyOffline = new MethodReference("BuyOffline", module.TypeSystem.Void, helperType) { HasThis = false };
        buyOffline.Parameters.Add(new ParameterDefinition(module.TypeSystem.Int32));
        buyOffline.Parameters.Add(new ParameterDefinition(module.TypeSystem.Object));

        // --- WingsSlot.Confirm() ---
        var wingsT = module.GetType("WingsSlot");
        if (wingsT != null)
        {
            var confirm = wingsT.Methods.FirstOrDefault(x => x.Name == "Confirm" && x.Parameters.Count == 0);
            var gameItemField = wingsT.Fields.FirstOrDefault(f => f.Name == "gameItem");
            var invGameItemT = GetType("InvGameItem");
            var getBaseItemID = module.ImportReference(invGameItemT.Methods.First(x => x.Name == "get_baseItemID"));
            if (confirm != null && gameItemField != null)
            {
                var body = confirm.Body;
                body.Instructions.Clear();
                body.Variables.Clear();
                body.ExceptionHandlers.Clear();
                var il = body.GetILProcessor();
                il.Append(Instruction.Create(OpCodes.Ldarg_0));
                il.Append(Instruction.Create(OpCodes.Ldfld, module.ImportReference(gameItemField)));
                il.Append(Instruction.Create(OpCodes.Callvirt, getBaseItemID));
                il.Append(Instruction.Create(OpCodes.Ldnull));
                il.Append(Instruction.Create(OpCodes.Call, buyOffline));
                il.Append(Instruction.Create(OpCodes.Ret));
                Console.WriteLine("[patch] WingsSlot.Confirm -> EEHOffline.BuyOffline(gameItem.baseItemID, null)");
            }
        }
    }

    static Instruction FindSendRequestCall(MethodDefinition m)
    {
        foreach (var ins in m.Body.Instructions)
            if ((ins.OpCode == OpCodes.Callvirt || ins.OpCode == OpCodes.Call) && ins.Operand is MethodReference mr &&
                mr.Name == "SendRequest" && mr.DeclaringType != null && mr.DeclaringType.Name.StartsWith("BaseOperation"))
                return ins;
        return null;
    }

    static void ReplaceWithSequence(ILProcessor il, Instruction target, List<Instruction> replacement)
    {
        il.Replace(target, replacement[0]);
        var prev = replacement[0];
        for (int i = 1; i < replacement.Count; i++)
        {
            il.InsertAfter(prev, replacement[i]);
            prev = replacement[i];
        }
    }

    static MethodReference MakeGenericCtorReference(TypeReference closedGenericType, params TypeReference[] paramTypes)
    {
        var git = closedGenericType as GenericInstanceType;
        var ctorRef = new MethodReference(".ctor", module.TypeSystem.Void, git) { HasThis = true };
        foreach (var pt in paramTypes) ctorRef.Parameters.Add(new ParameterDefinition(pt));
        return module.ImportReference(ctorRef);
    }

    static void NeutralizeSendRequestCall(string typeName, string methodName)
    {
        var t = GetType("BaseGameManager");
        var m = t.Methods.FirstOrDefault(x => x.Name == methodName);
        if (m == null) return;
        var il = m.Body.GetILProcessor();
        var sendRequestCall = FindSendRequestCall(m);
        if (sendRequestCall == null) return;
        var calledMethod = (MethodReference)sendRequestCall.Operand;
        int popsNeeded = calledMethod.HasThis ? calledMethod.Parameters.Count + 1 : calledMethod.Parameters.Count;
        var pops = new List<Instruction>();
        for (int i = 0; i < popsNeeded; i++) pops.Add(Instruction.Create(OpCodes.Pop));
        ReplaceWithSequence(il, sendRequestCall, pops);
    }
    // ===========================================================================
    // Hero names: offline heroes come from HeroData.CreateNewHero, which hardcodes
    // AccountName = "offline" (online the server supplies the party name). Replace
    // that literal with the localized hero-type name (Warrior/Knight/Archer/Wizard).
    // ===========================================================================
    static void Patch_HeroData_CreateNewHero_Name()
    {
        var heroT = GetType("HeroData");
        var m = heroT.Methods.First(x => x.Name == "CreateNewHero");
        var enumExtT = GetType("EnumExtensions");
        var nameMethod = module.ImportReference(enumExtT.Methods.First(x =>
            x.Name == "Name" && x.IsStatic && x.Parameters.Count == 1 &&
            x.Parameters[0].ParameterType.Name == "HeroType"));

        var il = m.Body.GetILProcessor();
        var ldstr = m.Body.Instructions.First(i =>
            i.OpCode == OpCodes.Ldstr && (i.Operand as string) == "offline");
        var ldarg1 = Instruction.Create(OpCodes.Ldarg_1);            // HeroType type
        il.Replace(ldstr, ldarg1);                                   // was: ldstr "offline"
        il.InsertAfter(ldarg1, Instruction.Create(OpCodes.Call, nameMethod));
        Console.WriteLine("[patch] HeroData.CreateNewHero -> AccountName = type.Name()");
    }

    // ===========================================================================
    // Tutorial merchant (ScrollTrader / "Jahi"): the tutorial's fake buy deducts funds
    // and flips _shouldCheatScroll but never adds the starter scroll (item 37) the server
    // would have pre-seeded. Rather than a fragile mid-method inject in ShopSlot.Confirm,
    // hook HomeTutorialScript.BoughtScroll() -- the single canonical "scroll bought"
    // signal -- and route it to EEHOffline.SaveManager.GrantTutorialScroll(), which grants
    // item 37 via AccountState.AddGeneratedItems (+ CommonItems fallback) and logs the
    // runtime state to output_log.txt for verification.
    // ===========================================================================
    static void Patch_HomeTutorial_BoughtScroll()
    {
        var helperAsmName = module.AssemblyReferences.FirstOrDefault(a => a.Name == "EEHOffline");
        if (helperAsmName == null)
        {
            helperAsmName = new AssemblyNameReference("EEHOffline", new Version(1, 0, 0, 0));
            module.AssemblyReferences.Add(helperAsmName);
        }
        var helperType = new TypeReference("EEHOffline", "SaveManager", module, helperAsmName);
        var grantScroll = new MethodReference("GrantTutorialScroll", module.TypeSystem.Void, helperType) { HasThis = false };

        var t = GetType("HomeTutorialScript");
        var m = t.Methods.First(x => x.Name == "BoughtScroll" && x.Parameters.Count == 0);
        var il = m.Body.GetILProcessor();
        var first = m.Body.Instructions[0];
        il.InsertBefore(first, Instruction.Create(OpCodes.Call, grantScroll));
        Console.WriteLine("[patch] HomeTutorialScript.BoughtScroll -> EEHOffline.GrantTutorialScroll()");
    }

    // ===========================================================================
    // Tutorial merchant purchased-screen fix. In ShopSlot.Confirm, the tutorial scroll
    // branch calls AccountState.CurrentHero.HeroInventory.GetAnyItemByBaseId(37) and
    // hands the result to shop.OnBuyItem to show the "item purchased" screen. Offline
    // the hero starts without item 37, so GetAnyItemByBaseId returns null and the screen
    // never appears. Inject a GrantTutorialScroll() call at the START of the scroll branch
    // (the fall-through target of the `beq 24` test, before GetAnyItemByBaseId) so the item
    // exists first; the game then deducts funds, finds it, and shows the purchase screen.
    // GrantTutorialScroll is idempotent, so the later BoughtScroll hook is a no-op.
    // ===========================================================================
    static void Patch_ShopSlot_Confirm_GrantScroll()
    {
        var helperAsmName = module.AssemblyReferences.FirstOrDefault(a => a.Name == "EEHOffline");
        if (helperAsmName == null)
        {
            helperAsmName = new AssemblyNameReference("EEHOffline", new Version(1, 0, 0, 0));
            module.AssemblyReferences.Add(helperAsmName);
        }
        var helperType = new TypeReference("EEHOffline", "SaveManager", module, helperAsmName);
        var grantScroll = new MethodReference("GrantTutorialScroll", module.TypeSystem.Void, helperType) { HasThis = false };

        var t = GetType("ShopSlot");
        var m = t.Methods.First(x => x.Name == "Confirm");
        var il = m.Body.GetILProcessor();
        // Scroll branch = fall-through after the single `beq 24` (baseItemID == 24 -> potion).
        var beq = m.Body.Instructions.First(i => i.OpCode == OpCodes.Beq);
        var branchStart = beq.Next;
        il.InsertBefore(branchStart, Instruction.Create(OpCodes.Call, grantScroll));
        Console.WriteLine("[patch] ShopSlot.Confirm scroll branch -> EEHOffline.GrantTutorialScroll() (before GetAnyItemByBaseId)");
    }
    // ===========================================================================
    // Local server bootstrap. All game<->backend traffic funnels through the static
    // delegate Zadzen.Operations.BaseOperation.RequestAction, assigned once in
    // CustomNetwork's static ctor to the (dead) Photon send. Inject a call to
    // EEHOffline.LocalServer.Install() at the TAIL of CustomNetwork..cctor -- immediately
    // after RequestAction is set -- so our overwrite runs exactly once and always wins the
    // ordering. Install() reflectively repoints RequestAction at LocalServer.Dispatch.
    // ===========================================================================
    static void Patch_CustomNetwork_InstallLocalServer()
    {
        var helperAsmName = module.AssemblyReferences.FirstOrDefault(a => a.Name == "EEHOffline");
        if (helperAsmName == null)
        {
            helperAsmName = new AssemblyNameReference("EEHOffline", new Version(1, 0, 0, 0));
            module.AssemblyReferences.Add(helperAsmName);
        }
        var localServerType = new TypeReference("EEHOffline", "LocalServer", module, helperAsmName);
        var install = new MethodReference("Install", module.TypeSystem.Void, localServerType) { HasThis = false };

        var t = GetType("CustomNetwork");
        var m = t.Methods.First(x => x.Name == ".cctor");
        var il = m.Body.GetILProcessor();
        var ret = m.Body.Instructions.Last(i => i.OpCode == OpCodes.Ret);
        il.InsertBefore(ret, Instruction.Create(OpCodes.Call, install));
        Console.WriteLine("[patch] CustomNetwork..cctor tail -> EEHOffline.LocalServer.Install()");
    }

    // ===========================================================================
    // Optional full tutorial skip. HomeTeleportArrive.TeleportFinished() spawns the home
    // tutorial via `homeTutorial.gameObject.SetActive(true)` ONLY when
    // HomeTutorialScript.TotallyCompleted is false. The tutorial object is inactive by
    // default, so if we mark the tutorial complete before that gate, it never Awakes.
    // Inject a call to EEHOffline.SaveManager.SkipTutorialIfRequested() at the START of
    // HomeTeleportArrive.PlayScript() (runs on home arrival, before TeleportFinished): if the
    // skip_tutorial.flag marker exists it calls the game's own HomeTutorialScript.Skip(),
    // setting all HomeTutorial progress flags, so TotallyCompleted is true and the player lands
    // directly in the playable village. No marker -> the tutorial runs normally.
    // ===========================================================================
    static void Patch_HomeTeleportArrive_SkipTutorial()
    {
        var helperAsmName = module.AssemblyReferences.FirstOrDefault(a => a.Name == "EEHOffline");
        if (helperAsmName == null)
        {
            helperAsmName = new AssemblyNameReference("EEHOffline", new Version(1, 0, 0, 0));
            module.AssemblyReferences.Add(helperAsmName);
        }
        var helperType = new TypeReference("EEHOffline", "SaveManager", module, helperAsmName);
        var skip = new MethodReference("SkipTutorialIfRequested", module.TypeSystem.Void, helperType) { HasThis = false };

        var t = GetType("HomeTeleportArrive");
        var m = t.Methods.First(x => x.Name == "PlayScript");
        var il = m.Body.GetILProcessor();
        var first = m.Body.Instructions[0];
        il.InsertBefore(first, Instruction.Create(OpCodes.Call, skip));
        Console.WriteLine("[patch] HomeTeleportArrive.PlayScript -> EEHOffline.SkipTutorialIfRequested()");
    }
    // ===========================================================================
    // Party-hero over-leveling bugfix. AccountState.AddExp(ref int amount, ExperienceType
    // type, out HeroData data) computes `int exp = ExpHelper.GetExp(StorageItem.MaxHeroLevel)`
    // (the XP THRESHOLD for the level cap) to clamp the LEADER's gain, then for each party
    // member calls `FinishLevelHelper.GetPartyExp(exp)` -- reusing that SAME local variable
    // instead of the leader's actual (clamped) XP gain `amount`. GetPartyExp's own parameter
    // is literally named `leaderExp`, confirming the intent was `GetPartyExp(amount)`. Online
    // this is masked because the next authoritative HeroResponseData sync overwrites the
    // client's optimistic FakeExp with the server's real value; offline there is no such sync,
    // so party members permanently gain ~30% of the ENTIRE max-level XP requirement on every
    // single level completion, overshooting to absurd levels almost instantly. Fix: load the
    // dereferenced `amount` (ref int, arg 0) instead of the local `exp` at that call site.
    // ===========================================================================
    static void Patch_AccountState_AddExp_FixPartyExp()
    {
        var t = GetType("AccountState");
        var m = t.Methods.First(x => x.Name == "AddExp");
        var il = m.Body.GetILProcessor();

        var getPartyExpCall = m.Body.Instructions.First(i =>
            (i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt) &&
            i.Operand is MethodReference mr && mr.Name == "GetPartyExp");

        var wrongLoad = getPartyExpCall.Previous;
        if (wrongLoad.OpCode != OpCodes.Ldloc_0)
            throw new Exception($"AccountState.AddExp: expected ldloc.0 before GetPartyExp, found {wrongLoad.OpCode}");

        // MUST preserve identity: the `!IsDead` brfalse (session-8 DeadGetExp) branches
        // to this ldloc.0. il.Replace would Remove it and orphan that branch -> invalid
        // IL. Mutate in place (ldloc.0 -> ldarg.0) then insert the deref after it.
        MutateInPlace(wrongLoad, OpCodes.Ldarg_0);
        il.InsertAfter(wrongLoad, Instruction.Create(OpCodes.Ldind_I4));
        Console.WriteLine("[patch] AccountState.AddExp -> GetPartyExp(amount) instead of GetPartyExp(exp) [fixes party-hero over-leveling]");
    }

    // ===========================================================================
    // UIInventory.OpenInventory safe tail. CreateDoll (3D doll instantiation) has been
    // observed to throw NullReferenceException in practice; because it runs BEFORE
    // UpdateStatsLabel(), a failure there skips the stats-label update entirely, leaving
    // the Attributes panel showing whatever placeholder text ("1000") is baked into the NGUI
    // prefab. Replace the tail of OpenInventory (from the `unit != null` branch target
    // through `ret`) with a call to EEHOffline.SaveManager.OpenInventoryTail(this, heroType),
    // which attempts CreateDoll, logs the real exception on failure, and always computes the
    // stat labels (from storage-backed data) regardless of whether the doll succeeded.
    // ===========================================================================
    static void Patch_UIInventory_OpenInventory_SafeTail()
    {
        var helperAsmName = module.AssemblyReferences.FirstOrDefault(a => a.Name == "EEHOffline");
        if (helperAsmName == null)
        {
            helperAsmName = new AssemblyNameReference("EEHOffline", new Version(1, 0, 0, 0));
            module.AssemblyReferences.Add(helperAsmName);
        }
        var helperType = new TypeReference("EEHOffline", "SaveManager", module, helperAsmName);
        var openInventoryTail = new MethodReference("OpenInventoryTail", module.TypeSystem.Void, helperType) { HasThis = false };
        openInventoryTail.Parameters.Add(new ParameterDefinition(module.TypeSystem.Object));
        openInventoryTail.Parameters.Add(new ParameterDefinition(module.TypeSystem.Object));

        var t = GetType("UIInventory");
        var m = t.Methods.First(x => x.Name == "OpenInventory");
        var il = m.Body.GetILProcessor();
        var heroTypeRef = m.Parameters[0].ParameterType;

        var opInequality = m.Body.Instructions.First(i =>
            (i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt) &&
            i.Operand is MethodReference mr && mr.Name == "op_Inequality");
        var brfalse = opInequality.Next;
        if (brfalse.OpCode != OpCodes.Brfalse && brfalse.OpCode != OpCodes.Brfalse_S)
            throw new Exception("UIInventory.OpenInventory: expected brfalse after op_Inequality, found " + brfalse.OpCode);
        var tailStart = (Instruction)brfalse.Operand;

        var instructions = m.Body.Instructions;
        int startIdx = instructions.IndexOf(tailStart);
        if (startIdx < 0) throw new Exception("UIInventory.OpenInventory: tailStart not found in instruction list");
        for (int i = instructions.Count - 1; i >= startIdx; i--)
            il.Remove(instructions[i]);

        var newLdarg0 = Instruction.Create(OpCodes.Ldarg_0);
        var newLdarg1 = Instruction.Create(OpCodes.Ldarg_1);
        var newBox = Instruction.Create(OpCodes.Box, heroTypeRef);
        var newCall = Instruction.Create(OpCodes.Call, openInventoryTail);
        var newRet = Instruction.Create(OpCodes.Ret);

        brfalse.Operand = newLdarg0;   // retarget the branch to the new tail start

        il.Append(newLdarg0);
        il.Append(newLdarg1);
        il.Append(newBox);
        il.Append(newCall);
        il.Append(newRet);

        Console.WriteLine("[patch] UIInventory.OpenInventory tail -> EEHOffline.OpenInventoryTail (safe doll creation + fallback stats, fixes Attributes=placeholder)");
    }

    // ===========================================================================
    // Belt-and-suspenders identity guard: reconcile UserInfo.Id with the leader's
    // AccountId at the very first instruction of UIInventory.OpenInventory, before it
    // dereferences GetHeroViewByType(currentHeroType).HeroInventory.Items. The global
    // BaseGameManager.Awake hook already fixes identity at scene load; this guarantees the
    // inventory screen can never NRE from an identity mismatch regardless of how
    // AccountState was (re)initialized. Idempotent + null-safe (see SaveManager).
    // ===========================================================================
    static void Patch_UIInventory_OpenInventory_EnsureIdentity()
    {
        var helperAsmName = module.AssemblyReferences.FirstOrDefault(a => a.Name == "EEHOffline");
        if (helperAsmName == null)
        {
            helperAsmName = new AssemblyNameReference("EEHOffline", new Version(1, 0, 0, 0));
            module.AssemblyReferences.Add(helperAsmName);
        }
        var helperType = new TypeReference("EEHOffline", "SaveManager", module, helperAsmName);
        var ensureIdentity = new MethodReference("EnsureAccountIdentity", module.TypeSystem.Void, helperType) { HasThis = false };

        var t = GetType("UIInventory");
        var m = GetMethod(t, "OpenInventory");
        var il = m.Body.GetILProcessor();
        var first = m.Body.Instructions[0];
        il.InsertBefore(first, Instruction.Create(OpCodes.Call, ensureIdentity));
        Console.WriteLine("[patch] UIInventory.OpenInventory head -> EEHOffline.EnsureAccountIdentity() (inventory NRE insurance)");
    }
    // ===========================================================================
    // Stuck "Connecting to server" popup on every scene entry (home arrival, level entry,
    // castle floor change, etc). BaseGameManager.Start -> StartConnectIfCan calls the
    // (already-patched, instant-true) Connection.HaveInternetConnection, then
    // StartConnectToRoom -> Connection.ConnectToRoom(roomName, onConnect, onFail). THIS
    // method is unpatched: since PhotonNetwork.connected is false offline, it always takes
    // the `!PhotonNetwork.connected` branch -- AlertManager.ShowLoadingAlert(ShowReconnect)
    // (the exact "Connecting to server" / "stable connection" popup) then
    // ConnectToMaster(JoinOrCreateRoom), a real network handshake to the dead Photon master
    // server that never completes, so the popup never gets hidden. Every offline data flow
    // (hero/account state, inventory, prices) already routes through our own patches rather
    // than Photon's OnJoinedRoom callback, so ConnectToRoom's real handshake is unnecessary.
    // Rewrite it to just record roomName and invoke onConnect() immediately.
    // ===========================================================================
    static void Patch_Connection_ConnectToRoom_SkipNetworking()
    {
        var t = GetType("Connection");
        var m = t.Methods.First(x => x.Name == "ConnectToRoom" && x.Parameters.Count == 5);
        var roomNameField = t.Fields.First(f => f.Name == "_roomName");

        var body = m.Body;
        body.Instructions.Clear();
        body.Variables.Clear();
        body.ExceptionHandlers.Clear();
        var il = body.GetILProcessor();

        // _roomName = roomName;
        il.Append(Instruction.Create(OpCodes.Ldarg_0));
        il.Append(Instruction.Create(OpCodes.Ldarg_1));
        il.Append(Instruction.Create(OpCodes.Stfld, roomNameField));

        // if (onConnect != null) onConnect();
        var ret = Instruction.Create(OpCodes.Ret);
        il.Append(Instruction.Create(OpCodes.Ldarg_2));
        il.Append(Instruction.Create(OpCodes.Brfalse_S, ret));
        il.Append(Instruction.Create(OpCodes.Ldarg_2));
        var actionType = m.Parameters[1].ParameterType;
        var invokeDef = actionType.Resolve().Methods.First(x => x.Name == "Invoke");
        var invokeRef = module.ImportReference(invokeDef);
        il.Append(Instruction.Create(OpCodes.Callvirt, invokeRef));
        il.Append(ret);

        Console.WriteLine("[patch] Connection.ConnectToRoom -> skip Photon connect, invoke onConnect() immediately [fixes stuck 'Connecting to server' popup]");
    }

    // ===========================================================================
    // ROOT CAUSE: merchant prices showing blank/zero for some shops ("no prices, purchase
    // doesn't register" bug report). InvBaseItem.BuyPrice is LAZILY CACHED per-instance
    // (_buyPrice ?? (_buyPrice = ItemHelper.BuyPrice(...))) and only becomes correct AFTER
    // InvDatabase.GetItemInfoWithStorage() runs (which calls SyncStorage() on every item,
    // pulling real Gold/Crystal/Teeth from the offline Storage tables -- the item list's
    // OWN baked-in Gold/Crystal/Teeth fields are stale/placeholder until then). The existing
    // Patch_Connection_FinisConnection_SyncPrices call only fires "after every offline room
    // join" -- but ANY shop UI whose Awake()/Start() reads .BuyPrice BEFORE that room-join
    // cycle completes (plausible: Unity's Awake() order across a scene's hierarchy is
    // effectively arbitrary, and some merchant panels may be part of the initial Home scene
    // hierarchy while the "room join" is a separate, differently-timed async flow) PERMANENTLY
    // caches a wrong price for that item's InvBaseItem instance -- explaining why the bug
    // is inconsistent across merchants (whichever happens to initialize first, per scene, is
    // affected) rather than universal. Fix: sync at InvDatabase.Instance's FIRST access
    // instead -- since getting a reference to the singleton is a hard prerequisite for ANY
    // code path to call .GetItem(id).BuyPrice in the first place, this closes the race
    // window completely (no caller can observe a pre-sync item, ever). Also logs a
    // diagnostic sample of item prices post-sync so a future capture can directly confirm
    // the fix took effect (or reveal a different root cause if prices are still wrong).
    // ===========================================================================
    static void Patch_InvDatabase_Instance_SyncPrices()
    {
        var helperAsmName = module.AssemblyReferences.FirstOrDefault(a => a.Name == "EEHOffline");
        if (helperAsmName == null)
        {
            helperAsmName = new AssemblyNameReference("EEHOffline", new Version(1, 0, 0, 0));
            module.AssemblyReferences.Add(helperAsmName);
        }
        var helperType = new TypeReference("EEHOffline", "SaveManager", module, helperAsmName);
        var logSync = new MethodReference("LogInvDatabaseSync", module.TypeSystem.Void, helperType) { HasThis = false };
        logSync.Parameters.Add(new ParameterDefinition(module.TypeSystem.Object));

        var t = GetType("InvDatabase");
        var m = t.Methods.First(x => x.Name == "get_Instance");
        var body = m.Body;
        var il = body.GetILProcessor();

        var getItemInfo = module.ImportReference(t.Methods.First(x => x.Name == "GetItemInfoWithStorage"));
        var instanceField = module.ImportReference(t.Fields.First(f => f.Name == "instance"));

        var dontDestroy = body.Instructions.First(i =>
            (i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt) &&
            i.Operand is MethodReference mr && mr.Name == "DontDestroyOnLoad");

        var ldInst1 = Instruction.Create(OpCodes.Ldsfld, instanceField);
        var callSync = Instruction.Create(OpCodes.Callvirt, getItemInfo);
        var ldInst2 = Instruction.Create(OpCodes.Ldsfld, instanceField);
        var callLog = Instruction.Create(OpCodes.Call, logSync);

        il.InsertAfter(dontDestroy, ldInst1);
        il.InsertAfter(ldInst1, callSync);
        il.InsertAfter(callSync, ldInst2);
        il.InsertAfter(ldInst2, callLog);

        Console.WriteLine("[patch] InvDatabase.get_Instance -> GetItemInfoWithStorage() + LogInvDatabaseSync() on first access (fixes stale/zero merchant prices race)");
    }

    // ===========================================================================
    // ROOT CAUSE of the inventory-screen NullReferenceException cascade (user report:
    // "cannot get anything on inventory", bought items never appear). InvGameItem.CompareTo
    // -- the IComparer used by EVERY items.Sort() in UIInventory.OpenInventory AND
    // UIInventory.Filter -- opens with `int num = (int)Hero.instance.heroView.Type;`
    // UNCONDITIONALLY, and only AFTER that does `if (UIInventory.Instance != null) num =
    // UIInventory.Instance.currentHeroType;`. On any screen where Hero.instance is null/destroyed
    // (shop, chest-items list, the post-purchase "item bought" popup that opens a UIInventory),
    // the first line throws NRE -> Sort throws -> OpenInventory/Filter abort half-initialized ->
    // downstream GenericSlotContainer.ClearSlots / EquipmentSlot.RemoveItem NREs -> the whole
    // inventory UI is dead and the (correctly purchased, funds-deducted, in-memory-registered)
    // items never render. Confirmed from the windowed output_log.txt: repeated
    // `UIInventory.OpenInventory at UIInventory.Awake` + `GenericSlotContainer.ClearSlots at
    // UIInventory.Filter` NREs, all firing right after a successful BuyOffline.
    //
    // Fix: replace ONLY that first unconditional 3-instruction load
    // (ldsfld Hero::instance; ldfld heroView; callvirt get_Type) with a single call to
    // EEHOffline.SaveManager.SafeSortHeroType() (null-safe: prefers UIInventory.Instance.
    // currentHeroType, else Hero.instance.heroView.Type, else 0). The game's own subsequent
    // UIInventory.Instance override is left untouched. That first load is also a BRANCH TARGET
    // (the `obj is InvGameItem` check's brtrue lands on it), so the branch is explicitly
    // repointed to the new call instruction (Cecil does not auto-fix dangling branch operands).
    // ===========================================================================
    static void Patch_InvGameItem_CompareTo_SafeSort()
    {
        var helperAsmName = module.AssemblyReferences.FirstOrDefault(a => a.Name == "EEHOffline");
        if (helperAsmName == null)
        {
            helperAsmName = new AssemblyNameReference("EEHOffline", new Version(1, 0, 0, 0));
            module.AssemblyReferences.Add(helperAsmName);
        }
        var helperType = new TypeReference("EEHOffline", "SaveManager", module, helperAsmName);
        var safeSort = new MethodReference("SafeSortHeroType", module.TypeSystem.Int32, helperType) { HasThis = false };

        var t = GetType("InvGameItem");
        var m = t.Methods.First(x => x.Name == "CompareTo");
        var body = m.Body;
        var il = body.GetILProcessor();

        // Locate: ldsfld Hero::instance ; ldfld heroView ; callvirt get_Type
        var ldsfldInstance = body.Instructions.First(i =>
            i.OpCode == OpCodes.Ldsfld && i.Operand is FieldReference fr &&
            fr.Name == "instance" && fr.DeclaringType != null && fr.DeclaringType.Name == "Hero");
        var ldfldHeroView = ldsfldInstance.Next;
        if (!(ldfldHeroView.OpCode == OpCodes.Ldfld && ldfldHeroView.Operand is FieldReference hv && hv.Name == "heroView"))
            throw new Exception("InvGameItem.CompareTo: expected `ldfld heroView` after `ldsfld Hero::instance`, found " + ldfldHeroView.OpCode + " " + ldfldHeroView.Operand);
        var callGetType = ldfldHeroView.Next;
        if (!((callGetType.OpCode == OpCodes.Callvirt || callGetType.OpCode == OpCodes.Call) &&
              callGetType.Operand is MethodReference gt && gt.Name == "get_Type"))
            throw new Exception("InvGameItem.CompareTo: expected `callvirt get_Type` after `ldfld heroView`, found " + callGetType.OpCode + " " + callGetType.Operand);

        var newCall = Instruction.Create(OpCodes.Call, safeSort);

        // Repoint any branch (or switch) that targets the old ldsfld to the new call.
        foreach (var ins in body.Instructions)
        {
            if (ins.Operand == ldsfldInstance) ins.Operand = newCall;
            else if (ins.Operand is Instruction[] targets)
            {
                for (int k = 0; k < targets.Length; k++)
                    if (targets[k] == ldsfldInstance) targets[k] = newCall;
            }
        }

        il.Replace(ldsfldInstance, newCall);
        il.Remove(ldfldHeroView);
        il.Remove(callGetType);

        Console.WriteLine("[patch] InvGameItem.CompareTo -> null-safe SafeSortHeroType() (fixes inventory sort NRE cascade: OpenInventory/Filter crash offline)");
    }

    static MethodReference SaveMgrLogHeroExp()
    {
        var eeh = module.AssemblyReferences.FirstOrDefault(a => a.Name == "EEHOffline");
        if (eeh == null) { eeh = new AssemblyNameReference("EEHOffline", new Version(1, 0, 0, 0)); module.AssemblyReferences.Add(eeh); }
        var t = new TypeReference("EEHOffline", "SaveManager", module, eeh);
        var m = new MethodReference("LogHeroExp", module.TypeSystem.Void, t) { HasThis = false };
        m.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));
        return m;
    }

    static MethodReference SaveMgrVoid(string name)
    {
        var eeh = module.AssemblyReferences.FirstOrDefault(a => a.Name == "EEHOffline");
        if (eeh == null) { eeh = new AssemblyNameReference("EEHOffline", new Version(1, 0, 0, 0)); module.AssemblyReferences.Add(eeh); }
        var t = new TypeReference("EEHOffline", "SaveManager", module, eeh);
        return new MethodReference(name, module.TypeSystem.Void, t) { HasThis = false };
    }

    static MethodReference SaveMgrObjArg(string name)
    {
        var eeh = module.AssemblyReferences.FirstOrDefault(a => a.Name == "EEHOffline");
        if (eeh == null) { eeh = new AssemblyNameReference("EEHOffline", new Version(1, 0, 0, 0)); module.AssemblyReferences.Add(eeh); }
        var t = new TypeReference("EEHOffline", "SaveManager", module, eeh);
        var m = new MethodReference(name, module.TypeSystem.Void, t) { HasThis = false };
        m.Parameters.Add(new ParameterDefinition(module.TypeSystem.Object));
        return m;
    }

    static void Patch_AlertManager_SuppressLoadingAlert()
    {
        var t = GetType("AlertManager");
        int n = 0;
        foreach (var m in t.Methods.Where(x => x.Name == "ShowLoadingAlert" && x.HasBody).ToList())
        {
            m.Body.Instructions.Clear();
            m.Body.Variables.Clear();
            m.Body.ExceptionHandlers.Clear();
            m.Body.GetILProcessor().Append(Instruction.Create(OpCodes.Ret));
            n++;
        }
        Console.WriteLine("[patch] AlertManager.ShowLoadingAlert -> no-op x" + n + " (kills stuck 'Connecting to server' popup everywhere; offline responses are synchronous)");
    }

    static void Patch_HeroData_ChangeParty_Persist()
    {
        var t = GetType("HeroData");
        var m = t.Methods.First(x => x.Name == "ChangeParty");
        var il = m.Body.GetILProcessor();
        var ret = m.Body.Instructions.Last(i => i.OpCode == OpCodes.Ret);
        il.InsertBefore(ret, Instruction.Create(OpCodes.Call, SaveMgrVoid("PersistPartyLeader")));
        Console.WriteLine("[patch] HeroData.ChangeParty -> persist party/leader after swap");
    }

    static void AppendCallBeforeLastRet(MethodDefinition m, MethodReference call)
    {
        if (m == null || !m.HasBody) return;
        var il = m.Body.GetILProcessor();
        var ret = m.Body.Instructions.LastOrDefault(i => i.OpCode == OpCodes.Ret);
        if (ret == null) return;
        il.InsertBefore(ret, Instruction.Create(OpCodes.Call, call));
    }

    // Persist the full offline inventory (shared CommonItems + each hero's equipped list)
    // after any item gain/equip/unequip/remove, so purchases survive quitting the game.
    static void Patch_Inventory_PersistOnChange()
    {
        AppendCallBeforeLastRet(GetType("AccountState").Methods.FirstOrDefault(x => x.Name == "AddGeneratedItems"), SaveMgrVoid("PersistInventory"));
        var invT = GetType("Inventory");
        AppendCallBeforeLastRet(invT.Methods.FirstOrDefault(x => x.Name == "EquipItem"), SaveMgrVoid("PersistInventory"));
        AppendCallBeforeLastRet(invT.Methods.FirstOrDefault(x => x.Name == "UnequipItem"), SaveMgrVoid("PersistInventory"));
        AppendCallBeforeLastRet(invT.Methods.FirstOrDefault(x => x.Name == "RemoveItem"), SaveMgrVoid("PersistInventory"));
        Console.WriteLine("[patch] inventory persist hooks -> AddGeneratedItems/EquipItem/UnequipItem/RemoveItem");
    }

    // Profile-screen "change leader" (Aishe -> hero -> profile). Stock path opens the
    // MainMenu ChooseLeader carousel, which never shows offline -> leader never changed.
    // Replace body: SaveManager.ChangeLeaderToProfileHero(this.heroView) sets the viewed
    // hero as leader, persists, and reloads home.
    static void Patch_UIProfile_ShowChangeHero()
    {
        var t = GetType("UIProfile");
        var m = GetMethod(t, "ShowChangeHero");
        var heroViewField = module.ImportReference(t.Fields.First(f => f.Name == "heroView"));
        var eeh = module.AssemblyReferences.FirstOrDefault(a => a.Name == "EEHOffline");
        if (eeh == null) { eeh = new AssemblyNameReference("EEHOffline", new Version(1, 0, 0, 0)); module.AssemblyReferences.Add(eeh); }
        var helperType = new TypeReference("EEHOffline", "SaveManager", module, eeh);
        var mref = new MethodReference("ChangeLeaderToProfileHero", module.TypeSystem.Void, helperType) { HasThis = false };
        mref.Parameters.Add(new ParameterDefinition(module.TypeSystem.Object));
        var body = m.Body;
        body.Instructions.Clear(); body.Variables.Clear(); body.ExceptionHandlers.Clear();
        var il = body.GetILProcessor();
        il.Append(Instruction.Create(OpCodes.Ldarg_0));
        il.Append(Instruction.Create(OpCodes.Ldfld, heroViewField));
        il.Append(Instruction.Create(OpCodes.Call, mref));
        il.Append(Instruction.Create(OpCodes.Ret));
        Console.WriteLine("[patch] UIProfile.ShowChangeHero -> set viewed hero as leader directly (offline)");
    }

    // Faster companion leveling: party members earn a share of the leader's mission XP.
    // FinishLevelHelper.GetPartyExp returns leaderExp * 0.3f; bump to 0.6f (30% -> 60%).
    // Phase 5 switch (pattern A): the original `ldc.r4 0.3` stays and feeds
    // EEHOffline.Flags.PartyExpRate(float), which returns 0.6 when the switch is on and the
    // original 0.3 otherwise.
    static void Patch_FinishLevelHelper_GetPartyExp_Rate()
    {
        var t = GetType("Common.Helpers.FinishLevelHelper");
        var m = GetMethod(t, "GetPartyExp");
        var il = m.Body.GetILProcessor();
        bool done = false;
        foreach (var ins in m.Body.Instructions.ToList())
        {
            if (ins.OpCode == OpCodes.Ldc_R4 && ins.Operand is float f && Math.Abs(f - 0.3f) < 0.0001f)
            {
                il.InsertAfter(ins, Instruction.Create(OpCodes.Call, FlagsRef("PartyExpRate", module.TypeSystem.Single, module.TypeSystem.Single)));
                done = true;
                break;
            }
        }
        Console.WriteLine("[patch] FinishLevelHelper.GetPartyExp -> companion rate Flags.PartyExpRate(0.3) (0.6 when on) (" + (done ? "ok" : "CONST NOT FOUND") + ")");
    }

    static Instruction CloneLoad(Instruction i)
    {
        if (i.Operand is VariableDefinition vd) return Instruction.Create(i.OpCode, vd);
        if (i.Operand is ParameterDefinition pd) return Instruction.Create(i.OpCode, pd);
        return Instruction.Create(i.OpCode);
    }

    // Premium heroes (Pandaren/Duelist/Engineer) have no DefaultWeapon/Armor id (returns 0);
    // GetItem(0)==null -> new InvGameItem(null) NREs. Guard: skip if the resolved item is null.
    static void Patch_HeroData_AddDefaultItem_NullGuard()
    {
        var t = GetType("HeroData");
        var m = t.Methods.FirstOrDefault(x => x.Name == "AddDefaultItem");
        if (m == null || !m.HasBody) { Console.WriteLine("[WARN] AddDefaultItem not found"); return; }
        var body = m.Body;
        var il = body.GetILProcessor();
        var newobj = body.Instructions.FirstOrDefault(i => i.OpCode == OpCodes.Newobj && i.Operand is MethodReference mr && mr.DeclaringType != null && mr.DeclaringType.Name == "InvGameItem");
        if (newobj == null) { Console.WriteLine("[WARN] AddDefaultItem: InvGameItem newobj not found"); return; }
        var ldItem = newobj.Previous;
        var guardLd = CloneLoad(ldItem);
        var ret = Instruction.Create(OpCodes.Ret);
        il.InsertBefore(ldItem, guardLd);
        il.InsertBefore(ldItem, Instruction.Create(OpCodes.Brtrue_S, ldItem));
        il.InsertBefore(ldItem, ret);
        Console.WriteLine("[patch] HeroData.AddDefaultItem -> null-guard (premium heroes lack default gear)");
    }

    // Unlock premium heroes for selection: IsAvailable stops excluding Duelist/Engineer/Pandaren;
    // rely solely on !AccountState.HeroIsLocked (false once the hero is created offline).
    // Phase 5 switch (pattern C): the original 16-instruction body is KEPT and prefixed by
    //   ldstr <key>; call Flags.On(string); brfalse <original first instruction>;
    //   ldarg.0; call AccountState.HeroIsLocked; ldc.i4.0; ceq; ret
    // so off runs the original body verbatim. (Offline IsAvailable has no player-visible effect,
    // as planned; whether premium heroes EXIST is the helper's CreateAllHeroesOffline, same key.)
    static void Patch_HeroType_IsAvailable_UnlockAll()
    {
        var t = GetType("EnumExtensions");
        var m = t.Methods.First(x => x.Name == "IsAvailable" && x.Parameters.Count == 1);
        var accountStateT = GetType("AccountState");
        var heroIsLocked = module.ImportReference(accountStateT.Methods.First(x => x.Name == "HeroIsLocked"));
        var body = m.Body;
        var il = body.GetILProcessor();
        var original = body.Instructions[0];
        foreach (var ins in FlagOnPrefix(UnlockAllHeroesKey, original))
            il.InsertBefore(original, ins);
        il.InsertBefore(original, Instruction.Create(OpCodes.Ldarg_0));
        il.InsertBefore(original, Instruction.Create(OpCodes.Call, heroIsLocked));
        il.InsertBefore(original, Instruction.Create(OpCodes.Ldc_I4_0));
        il.InsertBefore(original, Instruction.Create(OpCodes.Ceq));
        il.InsertBefore(original, Instruction.Create(OpCodes.Ret));
        Console.WriteLine("[patch] EnumExtensions.IsAvailable -> switch on: allow all owned heroes; off: original body");
    }

    // Replace the real-money gem shop with a local gold<->gem swap (50 gold = 1 gem).
    // Phase 5 switch SwapResourcesForPackage (pattern D, IL unchanged): the helper checks it. Off
    // is deliberately NOT the original body, which is PurchasesTool.BuyProduct (a real-money Steam
    // microtransaction or a dead server request) that no switch may start: off = no exchange, no
    // funds change, one "Shop unavailable" alert.
    static void Patch_ResourcesShopItem_ButtonClicked()
    {
        var t = GetType("ResourcesShopItem");
        var m = t.Methods.First(x => x.Name == "ButtonClicked");
        var mref = SaveMgrObjArg("SwapResourcesForPackage");
        var body = m.Body;
        body.Instructions.Clear(); body.Variables.Clear(); body.ExceptionHandlers.Clear();
        var il = body.GetILProcessor();
        il.Append(Instruction.Create(OpCodes.Ldarg_0));
        il.Append(Instruction.Create(OpCodes.Call, mref));
        il.Append(Instruction.Create(OpCodes.Ret));
        Console.WriteLine("[patch] ResourcesShopItem.ButtonClicked -> local gold<->gem swap (no IAP)");
    }


    // ===========================================================================
    // Session 3 helper factories + patches
    // ===========================================================================
    static MethodReference SaveMgrIntToStr(string name)
    {
        var eeh = module.AssemblyReferences.FirstOrDefault(a => a.Name == "EEHOffline");
        if (eeh == null) { eeh = new AssemblyNameReference("EEHOffline", new Version(1, 0, 0, 0)); module.AssemblyReferences.Add(eeh); }
        var t = new TypeReference("EEHOffline", "SaveManager", module, eeh);
        var m = new MethodReference(name, module.TypeSystem.String, t) { HasThis = false };
        m.Parameters.Add(new ParameterDefinition(module.TypeSystem.Int32));
        return m;
    }

    static MethodReference SaveMgrIntToInt(string name)
    {
        var eeh = module.AssemblyReferences.FirstOrDefault(a => a.Name == "EEHOffline");
        if (eeh == null) { eeh = new AssemblyNameReference("EEHOffline", new Version(1, 0, 0, 0)); module.AssemblyReferences.Add(eeh); }
        var t = new TypeReference("EEHOffline", "SaveManager", module, eeh);
        var m = new MethodReference(name, module.TypeSystem.Int32, t) { HasThis = false };
        m.Parameters.Add(new ParameterDefinition(module.TypeSystem.Int32));
        return m;
    }

    static MethodReference SaveMgrResolveReward()
    {
        var eeh = module.AssemblyReferences.FirstOrDefault(a => a.Name == "EEHOffline");
        if (eeh == null) { eeh = new AssemblyNameReference("EEHOffline", new Version(1, 0, 0, 0)); module.AssemblyReferences.Add(eeh); }
        var t = new TypeReference("EEHOffline", "SaveManager", module, eeh);
        var m = new MethodReference("ResolveQuestReward", module.TypeSystem.Object, t) { HasThis = false };
        m.Parameters.Add(new ParameterDefinition(module.TypeSystem.Object));
        m.Parameters.Add(new ParameterDefinition(module.TypeSystem.Object));
        return m;
    }

    static Instruction CloneInstr(Instruction i)
    {
        if (i.Operand == null) return Instruction.Create(i.OpCode);
        if (i.Operand is MethodReference mr) return Instruction.Create(i.OpCode, mr);
        if (i.Operand is FieldReference fr) return Instruction.Create(i.OpCode, fr);
        if (i.Operand is TypeReference tr) return Instruction.Create(i.OpCode, tr);
        if (i.Operand is string s) return Instruction.Create(i.OpCode, s);
        if (i.Operand is VariableDefinition vd) return Instruction.Create(i.OpCode, vd);
        if (i.Operand is ParameterDefinition pd) return Instruction.Create(i.OpCode, pd);
        if (i.Operand is sbyte sb) return Instruction.Create(i.OpCode, sb);
        if (i.Operand is byte b) return Instruction.Create(i.OpCode, b);
        if (i.Operand is int n) return Instruction.Create(i.OpCode, n);
        if (i.Operand is long l) return Instruction.Create(i.OpCode, l);
        if (i.Operand is float f) return Instruction.Create(i.OpCode, f);
        if (i.Operand is double d) return Instruction.Create(i.OpCode, d);
        return Instruction.Create(i.OpCode);
    }

    // Sky island (Castle) crashes offline: CastleGameManager : NetworkGameManager, whose
    // InstantiateHero uses PhotonNetwork.Instantiate -> null when not in a Photon room ->
    // NRE in CreateHeroes. Clone BaseGameManager.InstantiateHero's body (local
    // UnityEngine.Object.Instantiate(LoadPrefab(type), heroPosition, identity)), dropping Photon.
    static void Patch_NetworkGameManager_InstantiateHero_Offline()
    {
        var baseM = GetType("BaseGameManager").Methods.First(x => x.Name == "InstantiateHero");
        var netM = GetType("NetworkGameManager").Methods.First(x => x.Name == "InstantiateHero");
        var body = netM.Body;
        body.Instructions.Clear(); body.Variables.Clear(); body.ExceptionHandlers.Clear();
        var il = body.GetILProcessor();
        foreach (var ins in baseM.Body.Instructions) il.Append(CloneInstr(ins));
        Console.WriteLine("[patch] NetworkGameManager.InstantiateHero -> local Instantiate (fixes sky-island/Castle offline crash)");
    }

    // Premium heroes have no 3D prefab; PrefabPath(type)=type.ToString() resolves a
    // nonexistent Resources name -> LoadPrefab null -> CreateDoll/InstantiateHero NRE.
    static void Patch_BaseGameManager_PrefabPath_MapPremium()
    {
        var m = GetType("BaseGameManager").Methods.First(x => x.Name == "PrefabPath");
        var mref = SaveMgrIntToStr("PrefabPathFor");
        var body = m.Body;
        body.Instructions.Clear(); body.Variables.Clear(); body.ExceptionHandlers.Clear();
        var il = body.GetILProcessor();
        il.Append(Instruction.Create(OpCodes.Ldarg_0));
        il.Append(Instruction.Create(OpCodes.Call, mref));
        il.Append(Instruction.Create(OpCodes.Ret));
        Console.WriteLine("[patch] BaseGameManager.PrefabPath -> premium heroes map to base prefab (render + play)");
    }

    // Premium heroes have no icon/sprite atlas entry -> blank profile picture. Remap the
    // heroIconNames/heroSpriteNames array index via SaveManager.BaseHeroIndex (5->0,6->1,7->2).
    static void Patch_EnumExtensions_HeroIcons_MapPremium()
    {
        var t = GetType("EnumExtensions");
        var idxRef = SaveMgrIntToInt("BaseHeroIndex");
        foreach (var name in new[] { "IconSpriteName", "SpriteName" })
        {
            var m = t.Methods.FirstOrDefault(x => x.Name == name && x.Parameters.Count == 1);
            if (m == null || !m.HasBody) { Console.WriteLine("[WARN] EnumExtensions." + name + " not found"); continue; }
            var ldsfld = m.Body.Instructions.FirstOrDefault(i => i.OpCode == OpCodes.Ldsfld);
            var arrField = ldsfld != null ? ldsfld.Operand as FieldReference : null;
            if (arrField == null) { Console.WriteLine("[WARN] EnumExtensions." + name + " array field not found"); continue; }
            var body = m.Body;
            body.Instructions.Clear(); body.Variables.Clear(); body.ExceptionHandlers.Clear();
            var il = body.GetILProcessor();
            il.Append(Instruction.Create(OpCodes.Ldsfld, arrField));
            il.Append(Instruction.Create(OpCodes.Ldarg_0));
            il.Append(Instruction.Create(OpCodes.Call, idxRef));
            il.Append(Instruction.Create(OpCodes.Ldelem_Ref));
            il.Append(Instruction.Create(OpCodes.Ret));
        }
        Console.WriteLine("[patch] EnumExtensions.IconSpriteName/SpriteName -> premium heroes borrow base icon/sprite");
    }

    // Universal item-add persistence: Inventory.AddItem is the choke point for every item
    // added to a hero's inventory or the shared pocket (buys, magicbox, loot).
    static void Patch_Inventory_AddItem_Persist()
    {
        var invT = GetType("Inventory");
        int n = 0;
        foreach (var m in invT.Methods.Where(x => x.Name == "AddItem" && x.HasBody).ToList())
        { AppendCallBeforeLastRet(m, SaveMgrVoid("PersistInventory")); n++; }
        Console.WriteLine("[patch] Inventory.AddItem -> persist inventory x" + n);
    }

    // Quit/background safety: persist inventory at the entry of every *GameManager's
    // OnApplicationPause (covers overrides that don't chain to base).
    static void Patch_GameManagers_OnApplicationPause_Persist()
    {
        int n = 0;
        var persist = SaveMgrVoid("PersistInventory");
        foreach (var t in module.GetTypes())
        {
            if (!t.Name.EndsWith("GameManager")) continue;
            var m = t.Methods.FirstOrDefault(x => x.Name == "OnApplicationPause" && x.HasBody && x.Parameters.Count == 1);
            if (m == null) continue;
            var il = m.Body.GetILProcessor();
            il.InsertBefore(m.Body.Instructions[0], Instruction.Create(OpCodes.Call, persist));
            n++;
        }
        Console.WriteLine("[patch] *GameManager.OnApplicationPause -> persist inventory x" + n + " (quit/background safety)");
    }

    // Server quests (CompleteQuest op 185 / TalkNpc op 175) get an empty server item list;
    // DeserializeToGameItems turns null into an empty (non-null) list so the client's own
    // `obj ?? quest.GetRewardItems()` fallback never fires. At UIQuestDetails.OnCompleteQuest
    // entry, resolve the client's computed reward + credit currency for NON-local quests.
    static void Patch_UIQuestDetails_OnCompleteQuest_GrantReward()
    {
        var t = GetType("UIQuestDetails");
        var m = t.Methods.First(x => x.Name == "OnCompleteQuest");
        var questField = module.ImportReference(t.Fields.First(f => f.Name == "quest"));
        var resolve = SaveMgrResolveReward();
        var listOpen = module.ImportReference(typeof(System.Collections.Generic.List<>));
        var listOfInv = new GenericInstanceType(listOpen);
        listOfInv.GenericArguments.Add(GetType("InvGameItem"));
        var body = m.Body;
        var il = body.GetILProcessor();
        var first = body.Instructions[0];
        il.InsertBefore(first, Instruction.Create(OpCodes.Ldarg_0));
        il.InsertBefore(first, Instruction.Create(OpCodes.Ldfld, questField));
        il.InsertBefore(first, Instruction.Create(OpCodes.Ldarg_1));
        il.InsertBefore(first, Instruction.Create(OpCodes.Call, resolve));
        il.InsertBefore(first, Instruction.Create(OpCodes.Castclass, listOfInv));
        il.InsertBefore(first, Instruction.Create(OpCodes.Starg_S, m.Parameters[0]));
        Console.WriteLine("[patch] UIQuestDetails.OnCompleteQuest -> grant client-computed reward for server quests");
    }


    // Castle (sky island) intro tutorial coroutine StartCastleTutorial NREs offline (fragile
    // NPC/navMesh/panel refs), leaving the player stuck (HUD hidden, dialog never completes).
    // Do() only runs it when !IsTutorialPassed(Castle); force IsTutorialPassed(Castle)=true so
    // the normal (playable) teleport path runs. Castle=3 in ScrollTutorials.
    static void Patch_TutorialScroll_SkipCastle()
    {
        var m = GetType("TutorialScroll").Methods.First(x => x.Name == "IsTutorialPassed");
        var il = m.Body.GetILProcessor();
        var first = m.Body.Instructions[0];
        il.InsertBefore(first, Instruction.Create(OpCodes.Ldarg_0));
        il.InsertBefore(first, Instruction.Create(OpCodes.Ldc_I4_3));
        il.InsertBefore(first, Instruction.Create(OpCodes.Bne_Un_S, first));
        il.InsertBefore(first, Instruction.Create(OpCodes.Ldc_I4_1));
        il.InsertBefore(first, Instruction.Create(OpCodes.Ret));
        Console.WriteLine("[patch] TutorialScroll.IsTutorialPassed(Castle) -> true (skip crashing sky-island intro cutscene)");
    }

    // Left-click click-to-move triggered dodge-ROLLS: HeroControl.HandleTouch sets
    // flag2 = enableDoubleTap && DoubleClickRecognission.RegisterClick(pos) for the LEFT button,
    // then flag2 -> ProcessDoubleClick -> Evasion (roll). Rapid click-to-move registers as a
    // double-click -> unwanted roll. Right-click sets flag2 = enableDoubleTap directly (no
    // RegisterClick), so forcing RegisterClick() -> false kills left-click roll while right-click
    // still rolls. (RegisterClick is only used by these two left-click sites.)
    // Phase 5 switch (pattern C): the original 19-instruction body is KEPT and prefixed by
    //   ldstr <key>; call Flags.On(string); brfalse <original first instruction>; ldc.i4.0; ret
    // so off runs the original double-click recognition verbatim.
    static void Patch_HeroControl_NoLeftRoll()
    {
        var t = module.Types.SelectMany(AllTypes).First(x => x.Name == "DoubleClickRecognission");
        var m = t.Methods.First(x => x.Name == "RegisterClick");
        var body = m.Body;
        var il = body.GetILProcessor();
        var original = body.Instructions[0];
        foreach (var ins in FlagOnPrefix(NoLeftRollKey, original))
            il.InsertBefore(original, ins);
        il.InsertBefore(original, Instruction.Create(OpCodes.Ldc_I4_0));
        il.InsertBefore(original, Instruction.Create(OpCodes.Ret));
        Console.WriteLine("[patch] DoubleClickRecognission.RegisterClick -> switch on: false (left-click never rolls; right-click still rolls); off: original body");
    }

    // Level/world map drag is far too slow. The map (MapController) is panned by FollowFinger.Update:
    // `pos -= delta * speed(3.5) * Time.deltaTime` -- GetAxis is already a per-frame delta, so the
    // extra * Time.deltaTime makes each frame's move tiny. `speed` is serialized in the prefab
    // (unreliable to patch), so multiply the movement vector by 8 right before the subtraction.
    // Result is clamped (Mathf.Clamp x/z) so over-boosting only snaps to bounds -> ~8x faster pan.
    // Phase 5 switch (pattern A): the factor is EEHOffline.Flags.MapDragFactor() = 8 when on, 1
    // when off; Vector3 * 1f is exact in IEEE (x*1 == x), so off moves exactly like the original.
    static void Patch_FollowFinger_MapDragSpeed()
    {
        var m = GetType("FollowFinger").Methods.First(x => x.Name == "Update");
        var il = m.Body.GetILProcessor();
        var subCall = m.Body.Instructions.FirstOrDefault(i => i.OpCode == OpCodes.Call && i.Operand is MethodReference mr && mr.Name == "op_Subtraction" && mr.DeclaringType != null && mr.DeclaringType.Name == "Vector3");
        if (subCall == null) { Console.WriteLine("[WARN] FollowFinger.Update op_Subtraction not found"); return; }
        var vec3 = ((MethodReference)subCall.Operand).DeclaringType;
        var opMul = new MethodReference("op_Multiply", vec3, vec3) { HasThis = false };
        opMul.Parameters.Add(new ParameterDefinition(vec3));
        opMul.Parameters.Add(new ParameterDefinition(module.TypeSystem.Single));
        il.InsertBefore(subCall, Instruction.Create(OpCodes.Call, FlagsRef("MapDragFactor", module.TypeSystem.Single)));
        il.InsertBefore(subCall, Instruction.Create(OpCodes.Call, opMul));
        Console.WriteLine("[patch] FollowFinger.Update -> map drag x Flags.MapDragFactor() (8 on, 1 off)");
    }

    // Raids are multiplayer: RaidTeleportManager gathers players onto spots and only teleports
    // when isMasterClient && IsAllReady (EVERY spot filled). Solo offline there is one player, so
    // IsAllReady is never true -> "not enough players", raid never starts. Allow solo entry with
    // the full team: IsAllReady -> (PlayersCount > 0), and IsPlayerAtSpot always sets createRoom=
    // true + returns true so the lone (master) client creates the raid room and loads the scene.
    static void Patch_RaidTeleportManager_SoloReady()
    {
        var t = GetType("RaidTeleportManager");
        var getReady = t.Methods.First(x => x.Name == "get_IsAllReady");
        var getPlayersCount = t.Methods.First(x => x.Name == "get_PlayersCount");
        var rb = getReady.Body;
        rb.Instructions.Clear(); rb.Variables.Clear(); rb.ExceptionHandlers.Clear();
        var ril = rb.GetILProcessor();
        ril.Append(Instruction.Create(OpCodes.Ldarg_0));
        ril.Append(Instruction.Create(OpCodes.Call, getPlayersCount));
        ril.Append(Instruction.Create(OpCodes.Ldc_I4_0));
        ril.Append(Instruction.Create(OpCodes.Cgt));
        ril.Append(Instruction.Create(OpCodes.Ret));
        var spot = t.Methods.First(x => x.Name == "IsPlayerAtSpot");
        var sb = spot.Body;
        sb.Instructions.Clear(); sb.Variables.Clear(); sb.ExceptionHandlers.Clear();
        var sil = sb.GetILProcessor();
        sil.Append(Instruction.Create(OpCodes.Ldarg_2));   // out createRoom (static: arg0=ids, arg1=index, arg2=createRoom)
        sil.Append(Instruction.Create(OpCodes.Ldc_I4_1));
        sil.Append(Instruction.Create(OpCodes.Stind_I1));
        sil.Append(Instruction.Create(OpCodes.Ldc_I4_1));
        sil.Append(Instruction.Create(OpCodes.Ret));
        Console.WriteLine("[patch] RaidTeleportManager: solo raid entry (IsAllReady=PlayersCount>0; IsPlayerAtSpot always creates room)");
    }

    // Exiting the Castle (skyrock) hub should return to the level map. BaseGameManager.LeaveLevel
    // sends isCastle exits through Connection.LeaveRoom(LoadMainMenu), whose callback is deferred
    // until a master-server reconnect that never happens offline -> the portal animation plays but
    // navigation never fires. Prepend: if (AccountState.isCastle) load "MapScene" directly + return.
    static void Patch_BaseGameManager_CastleExitToMap()
    {
        var t = GetType("BaseGameManager");
        var m = t.Methods.First(x => x.Name == "LeaveLevel");
        var accountStateT = GetType("AccountState");
        var get_isCastle = module.ImportReference(accountStateT.Methods.First(x => x.Name == "get_isCastle"));
        var sceneLoaderT = GetType("SceneLoader");
        var loadScene = module.ImportReference(sceneLoaderT.Methods.First(x => x.Name == "LoadScene" && x.Parameters.Count == 2));
        var il = m.Body.GetILProcessor();
        var first = m.Body.Instructions[0];
        il.InsertBefore(first, Instruction.Create(OpCodes.Call, get_isCastle));
        il.InsertBefore(first, Instruction.Create(OpCodes.Brfalse, first));
        il.InsertBefore(first, Instruction.Create(OpCodes.Ldstr, "MapScene"));
        il.InsertBefore(first, Instruction.Create(OpCodes.Ldc_I4_1));
        il.InsertBefore(first, Instruction.Create(OpCodes.Call, loadScene));
        il.InsertBefore(first, Instruction.Create(OpCodes.Ret));
        Console.WriteLine("[patch] BaseGameManager.LeaveLevel -> Castle exit loads MapScene directly (offline)");
    }

    // ===========================================================================
    // Session 6
    // ===========================================================================
    // The Castle ("skyrock") walk-in exit portal (CastleTeleport.DoTeleport) calls
    // Connection.LeaveRoom(LoadMap); LoadMap loads "MapScene". But Connection.LeaveRoom stashes
    // the callback in _onLeftRoom and calls PhotonNetwork.LeaveRoom() -- offline, OnLeftRoom only
    // re-parks the callback into _onConnectToMaster (fired only once per process on the first
    // offlineMode transition), so the callback never runs and the map never loads. Fire it
    // immediately instead. Also fixes the raid EXIT (LeaveLevel isRaid -> LeaveRoom(LoadCastle)).
    //
    // CRITICAL: the offline PhotonNetwork.LeaveRoom() we dropped ALSO nulls offlineModeRoom
    // (the actual "leave"). Without that, PhotonNetwork.room keeps pointing at the OLD room,
    // so Connection.JoinOrCreateRoom's "room exists but name differs" branch calls
    // LeaveRoom(JoinOrCreateRoom) which re-invokes JoinOrCreateRoom with the room UNCHANGED
    // -> unbounded synchronous recursion -> raid scene never loads (ENTER seems to do nothing).
    // So clear the offline room first (ClearOfflineRoom), then fire the callback.
    static void Patch_Connection_LeaveRoom_FireCallback()
    {
        var t = GetType("Connection");
        var m = t.Methods.First(x => x.Name == "LeaveRoom" && x.Parameters.Count == 1);
        var onLeftDef = t.Fields.First(f => f.Name == "_onLeftRoom");
        var onLeftRef = module.ImportReference(onLeftDef);
        var invokeRef = module.ImportReference(onLeftDef.FieldType.Resolve().Methods.First(x => x.Name == "Invoke"));
        var body = m.Body;
        body.Instructions.Clear(); body.Variables.Clear(); body.ExceptionHandlers.Clear();
        var il = body.GetILProcessor();
        var ret = Instruction.Create(OpCodes.Ret);
        il.Append(Instruction.Create(OpCodes.Call, SaveMgrVoid("ClearOfflineRoom")));
        il.Append(Instruction.Create(OpCodes.Ldarg_0));
        il.Append(Instruction.Create(OpCodes.Ldarg_1));
        il.Append(Instruction.Create(OpCodes.Stfld, onLeftRef));
        il.Append(Instruction.Create(OpCodes.Ldarg_1));
        il.Append(Instruction.Create(OpCodes.Brfalse, ret));
        il.Append(Instruction.Create(OpCodes.Ldarg_1));
        il.Append(Instruction.Create(OpCodes.Callvirt, invokeRef));
        il.Append(ret);
        Console.WriteLine("[patch] Connection.LeaveRoom -> clear offline room + invoke callback immediately (skyrock portal + raid enter/exit)");
    }

    // Solo raids never enter the raid scene: RaidTeleportManager.StartLeadTeleport ->
    // Connection.LeaveAndCreateNewRoom(roomName, LoadScene(raidScene), ...) sets
    // _onConnectToMaster=JoinOrCreateRoom then LeaveRoom(null); offline that master-reconnect
    // handoff never fires again, so JoinOrCreateRoom (and thus the scene load) never runs.
    // LeaveAndCreateNewRoom has exactly ONE caller (raid teleport). After LeaveRoom(null)
    // (which synchronously clears the offline room), call JoinOrCreateRoom() directly -- it
    // recreates the offline room and its OnJoinedRoom->SyncInfoWithServer->FinisConnection
    // chain fires _onComplete = LoadScene(raidScene). Mirrors how ConnectToRoom already works.
    static void Patch_Connection_LeaveAndCreateNewRoom_JoinOffline()
    {
        var t = GetType("Connection");
        var m = t.Methods.First(x => x.Name == "LeaveAndCreateNewRoom");
        var joinM = module.ImportReference(t.Methods.First(x => x.Name == "JoinOrCreateRoom" && x.Parameters.Count == 0));
        var body = m.Body;
        var il = body.GetILProcessor();
        var leaveCall = body.Instructions.First(i =>
            (i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt) &&
            i.Operand is MethodReference mr && mr.Name == "LeaveRoom");
        il.InsertAfter(leaveCall, Instruction.Create(OpCodes.Call, joinM));
        il.InsertAfter(leaveCall, Instruction.Create(OpCodes.Ldarg_0));
        Console.WriteLine("[patch] Connection.LeaveAndCreateNewRoom -> JoinOrCreateRoom() offline (raid scene load)");
    }

    // Raid-scene intro coroutines wait up to ~30s for CanBeStart() (CountPlayers <= room
    // playerCount), which never holds solo (CountPlayers is seeded from the raid's spot count,
    // room.playerCount==1). Force true so the ~10s scripted intro (WaitForSeconds 5+0.5+5)
    // runs then the spawner starts -- i.e. a ~10s grace then spawn with your own team.
    static void PatchCanBeStartTrue(string typeName)
    {
        var t = GetType(typeName);
        var m = t.Methods.First(x => x.Name == "CanBeStart");
        var body = m.Body;
        body.Instructions.Clear(); body.Variables.Clear(); body.ExceptionHandlers.Clear();
        var il = body.GetILProcessor();
        il.Append(Instruction.Create(OpCodes.Ldc_I4_1));
        il.Append(Instruction.Create(OpCodes.Ret));
        Console.WriteLine("[patch] " + typeName + ".CanBeStart -> true (solo raid ~10s intro then spawn)");
    }

    // Nazgul arena gates PerformIntro on PlayersInArea >= playerCount with NO timeout, so solo
    // it hangs forever. Rewrite OnFightAreaEntered to start the intro as soon as it's entered
    // (guarded by introStarted), dropping the player-count gate.
    static void Patch_NazgulArenaGameManager_OnFightAreaEntered_Solo()
    {
        var t = GetType("NazgulArenaGameManager");
        var m = t.Methods.First(x => x.Name == "OnFightAreaEntered");
        var introField = (FieldReference)m.Body.Instructions.First(i =>
            i.Operand is FieldReference fr && fr.Name == "introStarted").Operand;
        var startCo = (MethodReference)m.Body.Instructions.First(i =>
            i.Operand is MethodReference mr && mr.Name == "StartCoroutine").Operand;
        var body = m.Body;
        body.Instructions.Clear(); body.Variables.Clear(); body.ExceptionHandlers.Clear();
        var il = body.GetILProcessor();
        var ret = Instruction.Create(OpCodes.Ret);
        il.Append(Instruction.Create(OpCodes.Ldarg_0));
        il.Append(Instruction.Create(OpCodes.Ldfld, introField));
        il.Append(Instruction.Create(OpCodes.Brtrue, ret));
        il.Append(Instruction.Create(OpCodes.Ldarg_0));
        il.Append(Instruction.Create(OpCodes.Ldc_I4_1));
        il.Append(Instruction.Create(OpCodes.Stfld, introField));
        il.Append(Instruction.Create(OpCodes.Ldarg_0));
        il.Append(Instruction.Create(OpCodes.Ldstr, "PerformIntro"));
        il.Append(Instruction.Create(OpCodes.Callvirt, startCo));
        if (startCo.ReturnType != null && startCo.ReturnType.FullName != "System.Void")
            il.Append(Instruction.Create(OpCodes.Pop));
        il.Append(ret);
        Console.WriteLine("[patch] NazgulArenaGameManager.OnFightAreaEntered -> start intro solo (no player-count gate)");
    }

    // Resource shop price label shows a leftover dollar price (IAPProductInfo.PriceText).
    // Show the coins/gems NEEDED for the exchange instead (SaveManager.PackageCostText, at
    // 1 gem = 50 coins) -- the cost, matching what SwapResourcesForPackage charges. The
    // description label separately shows what you receive (PackageAmountText).
    // Phase 5 switch SwapResourcesForPackage (pattern B): the original `ldarg.1; callvirt
    // get_PriceText` stays; its string and the item type go through SaveManager.PriceLabel(string,
    // int): the exchange cost when the switch is on (as before), the original price text when off.
    static void Patch_ResourcesShopItem_SetProduct_ShowAmount()
    {
        var t = GetType("ResourcesShopItem");
        var m = t.Methods.First(x => x.Name == "SetProduct");
        var priceLabel = HelperRef("SaveManager", "PriceLabel", module.TypeSystem.String, module.TypeSystem.String, module.TypeSystem.Int32);
        var getItemType = (MethodReference)m.Body.Instructions.First(i =>
            i.Operand is MethodReference mr && mr.Name == "get_ItemType").Operand;
        var il = m.Body.GetILProcessor();
        var priceCall = m.Body.Instructions.First(i =>
            i.Operand is MethodReference mr && mr.Name == "get_PriceText");
        var ldarg1 = Instruction.Create(OpCodes.Ldarg_1);
        var getType = Instruction.Create(OpCodes.Callvirt, getItemType);
        il.InsertAfter(priceCall, ldarg1);
        il.InsertAfter(ldarg1, getType);
        il.InsertAfter(getType, Instruction.Create(OpCodes.Call, priceLabel));
        Console.WriteLine("[patch] ResourcesShopItem.SetProduct -> price label via PriceLabel (on: exchange cost; off: original price text)");
    }

    // The package description label (EmoticonsLabel) shows an asset-driven "$<amount>" string.
    // Route it through the same helper so it shows the same coin/gem amount as the price label
    // and the actual grant (single source of truth), with no stray dollar glyph.
    // Phase 5 switch SwapResourcesForPackage (pattern B): the original `ldloc.0` (amountString
    // from ResourcesShopLoader.ProductInfo) stays and goes through SaveManager.AmountLabel(string,
    // int): the exchange amount when on (as before), the original string when off.
    static void Patch_ResourcesShopItem_SetProductInfo_ShowAmount()
    {
        var t = GetType("ResourcesShopItem");
        var m = t.Methods.First(x => x.Name == "SetProductInfo");
        var amountLabel = HelperRef("SaveManager", "AmountLabel", module.TypeSystem.String, module.TypeSystem.String, module.TypeSystem.Int32);
        var il = m.Body.GetILProcessor();
        var setText = m.Body.Instructions.First(i =>
            i.Operand is MethodReference mr && mr.DeclaringType != null &&
            mr.DeclaringType.Name == "EmoticonsLabel" && mr.Name == "set_text");
        var valueInstr = setText.Previous; // ldloc.0 (amountString out of ProductInfo)
        var ldarg1 = Instruction.Create(OpCodes.Ldarg_1);
        il.InsertAfter(valueInstr, ldarg1);
        il.InsertAfter(ldarg1, Instruction.Create(OpCodes.Call, amountLabel));
        Console.WriteLine("[patch] ResourcesShopItem.SetProductInfo -> description via AmountLabel (on: exchange amount; off: original text)");
    }

    // ===========================================================================
    // Session 7 -- gameplay bugfixes found in real play.
    // ===========================================================================

    // Item 4: repeated missions award the same mob exp as first clear, but FinishLevelHelper
    // scales exp down as the hero out-levels the mission's mobs, so replays feel worthless.
    // Triple the exp on replays (isFirstTime==false): return RepeatExpBonus(num, isFirstTime).
    // Phase 5 switch (pattern D, IL unchanged): RepeatExpBonus triples only while the switch is on;
    // off returns the exp unchanged (x1, the original).
    static void Patch_FinishLevelHelper_GetFullExp_RepeatBonus()
    {
        var t = GetType("Common.Helpers.FinishLevelHelper");
        var m = GetMethod(t, "GetFullExp");
        var il = m.Body.GetILProcessor();
        var ret = m.Body.Instructions.Last(i => i.OpCode == OpCodes.Ret);
        il.InsertBefore(ret, Instruction.Create(OpCodes.Ldarg_2)); // isFirstTime
        il.InsertBefore(ret, Instruction.Create(OpCodes.Call, SaveMgrIntBoolToInt("RepeatExpBonus")));
        Console.WriteLine("[patch] FinishLevelHelper.GetFullExp -> x3 repeated-mission exp");
    }

    // Item 2: LevelProgress.UseRevive only bumped the cosmetic PaidForRevive counter; the real
    // UserInfo.Funds.Crystal was never reduced or persisted, so spent gems "came back" at the
    // lobby. After the paid-path ReviveCount++ (the free path returns early), deduct + persist
    // the real crystal via PayReviveFor(this).
    static void Patch_LevelProgress_UseRevive_PayCrystal()
    {
        var t = GetType("LevelProgress");
        var m = GetMethod(t, "UseRevive");
        var il = m.Body.GetILProcessor();
        var stfld = m.Body.Instructions.Last(i => i.OpCode == OpCodes.Stfld &&
            i.Operand is FieldReference fr && fr.Name == "ReviveCount");
        il.InsertAfter(stfld, Instruction.Create(OpCodes.Call, SaveMgrObjArg("PayReviveFor")));
        il.InsertAfter(stfld, Instruction.Create(OpCodes.Ldarg_0));
        Console.WriteLine("[patch] LevelProgress.UseRevive -> deduct+persist real revive crystal");
    }

    // Item 2 (cont.): GetLocalCrystal returned Funds.Crystal - PaidForRevive; now that the crystal
    // is actually deducted, that would double-subtract. Return the real persisted balance.
    static void Patch_LevelProgress_GetLocalCrystal_Real()
    {
        var t = GetType("LevelProgress");
        var m = GetMethod(t, "GetLocalCrystal");
        m.Body.Instructions.Clear();
        m.Body.Variables.Clear();
        m.Body.ExceptionHandlers.Clear();
        var il = m.Body.GetILProcessor();
        il.Append(Instruction.Create(OpCodes.Call, SaveMgrToInt("LocalCrystalReal")));
        il.Append(Instruction.Create(OpCodes.Ret));
        Console.WriteLine("[patch] LevelProgress.GetLocalCrystal -> real persisted crystal");
    }

    // Item 3: solo raid teleport (RequestAddNewPlayer -> AddNewPlayer RPC -> TeleportPlayersToXxx)
    // is all photonView.RPC(PhotonTargets.All), which only loops back locally when
    // PhotonNetwork.offlineMode is true. In normal-player mode the Castle hub isn't offline, so the
    // chain is dropped and the player is stuck on the prep spot. Force offlineMode on at entry.
    static void Patch_RaidTeleportManager_RequestAddNewPlayer_Offline()
    {
        var t = GetType("RaidTeleportManager");
        var m = GetMethod(t, "RequestAddNewPlayer");
        var il = m.Body.GetILProcessor();
        var first = m.Body.Instructions[0];
        il.InsertBefore(first, Instruction.Create(OpCodes.Call, SaveMgrVoid("EnsureRaidOffline")));
        Console.WriteLine("[patch] RaidTeleportManager.RequestAddNewPlayer -> force offlineMode (solo raid)");
    }

    // Items 5&6: the premium SET/bundle popup (PremiumPackage) bought for dollars via
    // PurchasesTool.BuyProduct (dead offline). Strip BuyProduct's 4 args and reroute the paid
    // branch to BuyPackageWithGems(currentPack) -- deduct gems, grant the pack's items, persist.
    // The gift branch (free) is left untouched.
    static void Patch_PremiumPackage_OnBuy_Gems()
    {
        var t = GetType("PremiumPackage");
        var m = GetMethod(t, "OnBuy");
        var il = m.Body.GetILProcessor();
        var call = m.Body.Instructions.First(i =>
            (i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt) &&
            i.Operand is MethodReference mr && mr.Name == "BuyProduct");
        var packField = t.Fields.First(f => f.Name == "currentPack");
        il.InsertBefore(call, Instruction.Create(OpCodes.Pop));
        il.InsertBefore(call, Instruction.Create(OpCodes.Pop));
        il.InsertBefore(call, Instruction.Create(OpCodes.Pop));
        il.InsertBefore(call, Instruction.Create(OpCodes.Pop));
        il.InsertBefore(call, Instruction.Create(OpCodes.Ldarg_0));
        il.InsertBefore(call, Instruction.Create(OpCodes.Ldfld, packField));
        call.OpCode = OpCodes.Call;
        call.Operand = SaveMgrObjArg("BuyPackageWithGems");
        Console.WriteLine("[patch] PremiumPackage.OnBuy -> paid set bought with gems");
    }

    // Items 5&6 (cont.): overwrite the SET popup's price label with the gem cost at the tail of
    // SetPackage so the dollar string never shows.
    static void Patch_PremiumPackage_SetPackage_GemLabel()
    {
        var t = GetType("PremiumPackage");
        var m = GetMethod(t, "SetPackage");
        var il = m.Body.GetILProcessor();
        var ret = m.Body.Instructions.Last(i => i.OpCode == OpCodes.Ret);
        il.InsertBefore(ret, Instruction.Create(OpCodes.Ldarg_0));
        il.InsertBefore(ret, Instruction.Create(OpCodes.Call, SaveMgrObjArg("SetPackagePriceLabel")));
        Console.WriteLine("[patch] PremiumPackage.SetPackage -> price label shows gem cost");
    }

    // Item 7: raid intro (DarkTower/Boss PerformIntro) has two WaitForSeconds(5f) waits around the
    // now-skipped CanBeStart poll loop (~10.5s total). Halve both 5f waits -> ~5.5s.
    // Phase 5 switch (pattern A, the user's choice): only a `ldc.r4 5` that feeds
    // `newobj WaitForSeconds::.ctor` is a site (2 per manager). The original 5f stays and goes
    // through EEHOffline.Flags.RaidIntroWait(float) (x0.5 when on, unchanged when off). Before
    // Phase 5 every `ldc.r4 5` was halved, which also cut the Boss raid's spawn-effect lifetime
    // (Object.Destroy(go, 5f)) to 2.5 s; that site is no longer touched (back to the original 5 s).
    static void Patch_RaidIntroDelay_Halve(string managerTypeName)
    {
        var mgr = module.GetType(managerTypeName);
        if (mgr == null) { Console.WriteLine("[patch] RaidIntroDelay: " + managerTypeName + " not found"); return; }
        int changed = 0;
        foreach (var nested in mgr.NestedTypes)
        {
            if (nested.Name.IndexOf("PerformIntro", StringComparison.Ordinal) < 0) continue;
            var mv = nested.Methods.FirstOrDefault(x => x.Name == "MoveNext" && x.HasBody);
            if (mv == null) continue;
            var il = mv.Body.GetILProcessor();
            foreach (var ins in mv.Body.Instructions.ToList())
            {
                if (ins.OpCode == OpCodes.Ldc_R4 && ins.Operand is float f && f == 5f &&
                    ins.Next != null && ins.Next.OpCode == OpCodes.Newobj &&
                    ins.Next.Operand is MethodReference ctor && ctor.Name == ".ctor" &&
                    ctor.DeclaringType != null && ctor.DeclaringType.Name == "WaitForSeconds")
                {
                    // InsertAfter keeps the ldc (a possible branch/switch target) first in the site.
                    il.InsertAfter(ins, Instruction.Create(OpCodes.Call, FlagsRef("RaidIntroWait", module.TypeSystem.Single, module.TypeSystem.Single)));
                    changed++;
                }
            }
        }
        Console.WriteLine("[patch] " + managerTypeName + ".PerformIntro -> intro waits through Flags.RaidIntroWait (5s, 2.5s when on) (" + changed + " waits)");
    }

    static MethodReference SaveMgrIntBoolToInt(string name)
    {
        var eeh = module.AssemblyReferences.FirstOrDefault(a => a.Name == "EEHOffline");
        if (eeh == null) { eeh = new AssemblyNameReference("EEHOffline", new Version(1, 0, 0, 0)); module.AssemblyReferences.Add(eeh); }
        var t = new TypeReference("EEHOffline", "SaveManager", module, eeh);
        var m = new MethodReference(name, module.TypeSystem.Int32, t) { HasThis = false };
        m.Parameters.Add(new ParameterDefinition(module.TypeSystem.Int32));
        m.Parameters.Add(new ParameterDefinition(module.TypeSystem.Boolean));
        return m;
    }

    static MethodReference SaveMgrToInt(string name)
    {
        var eeh = module.AssemblyReferences.FirstOrDefault(a => a.Name == "EEHOffline");
        if (eeh == null) { eeh = new AssemblyNameReference("EEHOffline", new Version(1, 0, 0, 0)); module.AssemblyReferences.Add(eeh); }
        var t = new TypeReference("EEHOffline", "SaveManager", module, eeh);
        return new MethodReference(name, module.TypeSystem.Int32, t) { HasThis = false };
    }

    // ===========================================================================
    // Session 8 -- dead-party exp, solo-raid spawner.
    // ===========================================================================

    // Party members whose unit died during the mission were denied mission exp
    // (AccountState.AddExp: `item is HeroData hd && !Hero.party[..].unit.IsDead`). Remove the
    // dead gate: replace the `get_IsDead` call with `pop; ldc.i4.0` so the value is always
    // "not dead" -> the exp body always runs for every HeroData party member. The Hero.party
    // slot exists for dead members (the original code already derefs it), so the pop is safe.
    // Phase 5 switch (pattern B): `callvirt get_IsDead` is no longer mutated. Its bool goes through
    // EEHOffline.Flags.DeadForExp(bool) (false = "alive" when on, the real value when off) right
    // before the original `brfalse`, whose target (FixPartyExp's mutated ldloc.0) is untouched.
    static void Patch_AccountState_AddExp_DeadGetExp()
    {
        var t = GetType("AccountState");
        var m = t.Methods.First(x => x.Name == "AddExp");
        var il = m.Body.GetILProcessor();
        var isDead = m.Body.Instructions.First(i =>
            i.OpCode == OpCodes.Callvirt && i.Operand is MethodReference mr && mr.Name == "get_IsDead");
        if (isDead.Next == null || (isDead.Next.OpCode != OpCodes.Brfalse && isDead.Next.OpCode != OpCodes.Brfalse_S))
            throw new Exception("AccountState.AddExp: get_IsDead is not followed by brfalse; the dead gate changed shape");
        foreach (var ins in m.Body.Instructions)
            if (ins.Operand == isDead.Next || (ins.Operand is Instruction[] arr && arr.Contains(isDead.Next)))
                throw new Exception("AccountState.AddExp: the dead-gate brfalse is a branch target; an insert before it would be skipped");
        il.InsertAfter(isDead, Instruction.Create(OpCodes.Call, FlagsRef("DeadForExp", module.TypeSystem.Boolean, module.TypeSystem.Boolean)));
        Console.WriteLine("[patch] AccountState.AddExp -> dead gate through Flags.DeadForExp (on: fallen members still receive mission exp)");
    }

    // Solo-raid spawner: the raid spawn chain (StartSpawnRPC's isMasterClient + PhotonTargets.All
    // RPC, SpawnWave's isMasterClient gates, StartSpawnWave's PhotonNetwork.InstantiateSceneObject)
    // only works when the client is "in a room" -- connectionStateDetailed==Joined, which requires
    // offlineMode==true AND offlineModeRoom!=null. Offline the raid scene has no such room, so
    // InstantiateSceneObject returns null (no mobs) and Init NREs on room.playerCount. Inject
    // EnsureRaidOfflineRoom() at the very start of each raid manager's Init (before the room
    // deref) to establish a local offline room -> native offline spawning works end-to-end.
    static void Patch_RaidManager_EnsureOfflineRoom(string typeName)
    {
        var t = module.GetType(typeName);
        if (t == null) { Console.WriteLine("[patch] EnsureOfflineRoom: " + typeName + " not found"); return; }
        var m = t.Methods.FirstOrDefault(x => x.Name == "Init" && x.HasBody && x.Parameters.Count == 0);
        if (m == null) { Console.WriteLine("[patch] EnsureOfflineRoom: " + typeName + ".Init not found"); return; }
        var il = m.Body.GetILProcessor();
        il.InsertBefore(m.Body.Instructions[0], Instruction.Create(OpCodes.Call, SaveMgrVoid("EnsureRaidOfflineRoom")));
        Console.WriteLine("[patch] " + typeName + ".Init -> EnsureRaidOfflineRoom (solo raid spawner)");
    }

    // ===========================================================================
    // Runtime switches (Phase 5: BUILD_PROMPT 7.7, ISS-005).
    //
    // Every gameplay_modification and qol change (plus the two former hidden core changes, user
    // decision) is switched at run time by <game>/eeh_flags.json through EEHOffline.Flags. A
    // switch is ON only for an explicit `"key": true`; absent/malformed = the original game. Four
    // IL patterns carry it:
    //   A  a constant goes through a helper filter (PartyExpRate, MapDragFactor, RaidIntroWait);
    //   B  a filter right after the original call/load (DeadForExp, PriceLabel, AmountLabel);
    //   C  an entry branch `ldstr key; call Flags.On; brfalse <original body>` (IsAvailable,
    //      RegisterClick): the original body is kept verbatim;
    //   D  IL unchanged, the helper member checks the switch (RepeatExpBonus,
    //      SkipTutorialIfRequested, CreateAllHeroesOffline/GrantEarnedPremiumHeroes,
    //      GrantAreaClearPotions, SwapResourcesForPackage).
    // FlagSites is the declared key -> site table. CheckFlagSites proves each declared game method
    // calls its declared helper member the declared number of times (and, for C, right after
    // `ldstr key`). CheckHelperReferences (needs --helper) proves every EEHOffline member the
    // patched IL references exists in the built helper with the same signature, that the keys
    // here equal the helper's Flags catalogue (its *Key constants and the order of All() and
    // Gameplay()), and that every declared helper member reads its key through Flags.On/Get.
    // Either check failing aborts BEFORE module.Write: a misnamed member would otherwise only
    // fail at JIT time in the game (MissingMethodException), which no boot test may reach.
    // ===========================================================================

    // The catalogue, character for character equal to EEHOffline.Flags' *Key constants, in its All()
    // order (gameplay modifications first, then comfort).
    const string PartyExpRateKey = "Patch_FinishLevelHelper_GetPartyExp_Rate";
    const string UnlockAllHeroesKey = "Patch_HeroType_IsAvailable_UnlockAll";
    const string RepeatExpBonusKey = "Patch_FinishLevelHelper_GetFullExp_RepeatBonus";
    const string DeadGetExpKey = "Patch_AccountState_AddExp_DeadGetExp";
    const string AreaClearFlasksKey = "GrantAreaClearPotions";
    const string ResourceSwapKey = "SwapResourcesForPackage";
    const string SkipTutorialKey = "Patch_HomeTeleportArrive_SkipTutorial";
    const string NoLeftRollKey = "Patch_HeroControl_NoLeftRoll";
    const string MapDragSpeedKey = "Patch_FollowFinger_MapDragSpeed";
    const string RaidIntroHalveKey = "Patch_RaidIntroDelay_Halve";

    static readonly string[] SwitchKeys =
    {
        PartyExpRateKey, UnlockAllHeroesKey, RepeatExpBonusKey, DeadGetExpKey, AreaClearFlasksKey, ResourceSwapKey,
        SkipTutorialKey, NoLeftRollKey, MapDragSpeedKey, RaidIntroHalveKey,
    };

    // The gameplay modifications (Faithful sets these false); the rest of SwitchKeys are comfort.
    static readonly string[] GameplaySwitchKeys =
    {
        PartyExpRateKey, UnlockAllHeroesKey, RepeatExpBonusKey, DeadGetExpKey, AreaClearFlasksKey, ResourceSwapKey,
    };

    // One declared site: in the game method `type`::`method` (Cecil full type name, '/' for nested;
    // a trailing '*' matches a compiler-named iterator type by prefix) the patched IL calls the
    // EEHOffline member `member` ("Type::Name") exactly `calls` times.
    record FlagSite(string key, string pattern, string type, string method, string member, int calls);

    static readonly FlagSite[] FlagSites =
    {
        new(PartyExpRateKey, "A", "Common.Helpers.FinishLevelHelper", "GetPartyExp", "Flags::PartyExpRate", 1),
        new(UnlockAllHeroesKey, "C", "EnumExtensions", "IsAvailable", "Flags::On", 1),
        new(UnlockAllHeroesKey, "D", "BaseGameManager", "Awake", "SaveManager::CreateAllHeroesOffline", 1),
        new(UnlockAllHeroesKey, "D", "BaseGameManager", "Awake", "SaveManager::GrantEarnedPremiumHeroes", 1),
        new(RepeatExpBonusKey, "D", "Common.Helpers.FinishLevelHelper", "GetFullExp", "SaveManager::RepeatExpBonus", 1),
        new(DeadGetExpKey, "B", "AccountState", "AddExp", "Flags::DeadForExp", 1),
        new(AreaClearFlasksKey, "D", "BaseGameManager", "Awake", "SaveManager::GrantAreaClearPotions", 1),
        new(ResourceSwapKey, "D", "ResourcesShopItem", "ButtonClicked", "SaveManager::SwapResourcesForPackage", 1),
        new(ResourceSwapKey, "B", "ResourcesShopItem", "SetProduct", "SaveManager::PriceLabel", 1),
        new(ResourceSwapKey, "B", "ResourcesShopItem", "SetProductInfo", "SaveManager::AmountLabel", 1),
        new(SkipTutorialKey, "D", "HomeTeleportArrive", "PlayScript", "SaveManager::SkipTutorialIfRequested", 1),
        new(NoLeftRollKey, "C", "Hero/DoubleClickRecognission", "RegisterClick", "Flags::On", 1),
        new(MapDragSpeedKey, "A", "FollowFinger", "Update", "Flags::MapDragFactor", 1),
        new(RaidIntroHalveKey, "A", "DarkTowerRaidGameManager/<PerformIntro>*", "MoveNext", "Flags::RaidIntroWait", 2),
        new(RaidIntroHalveKey, "A", "BossRaidGameManager/<PerformIntro>*", "MoveNext", "Flags::RaidIntroWait", 2),
    };

    // The outcome of the two checks, written into the report as "flagsCheck".
    class FlagsCheckResult
    {
        public string sites { get; set; } = "not run";
        public string helper { get; set; } = "not run";
        public string? helperPath { get; set; }
        public string? helperSha256 { get; set; }
        public int helperReferences { get; set; }
        public List<string> errors { get; set; } = new();
    }
    static readonly FlagsCheckResult flagsCheck = new();

    // The EEHOffline assembly reference of the patched module (added once when missing).
    static AssemblyNameReference HelperAssembly()
    {
        var eeh = module.AssemblyReferences.FirstOrDefault(a => a.Name == "EEHOffline");
        if (eeh == null) { eeh = new AssemblyNameReference("EEHOffline", new Version(1, 0, 0, 0)); module.AssemblyReferences.Add(eeh); }
        return eeh;
    }

    // A static method of EEHOffline.<typeName> with the exact return and parameter types.
    static MethodReference HelperRef(string typeName, string name, TypeReference returnType, params TypeReference[] parameters)
    {
        var t = new TypeReference("EEHOffline", typeName, module, HelperAssembly());
        var m = new MethodReference(name, returnType, t) { HasThis = false };
        foreach (var p in parameters) m.Parameters.Add(new ParameterDefinition(p));
        return m;
    }

    // A static method of EEHOffline.Flags (the switch filters and On/Get).
    static MethodReference FlagsRef(string name, TypeReference returnType, params TypeReference[] parameters)
        => HelperRef("Flags", name, returnType, parameters);

    // Pattern C's entry test: `ldstr key; call Flags.On(string); brfalse original`. The caller
    // inserts these, then the switch-on body ending in ret, before `original` (the method's
    // original first instruction), so off falls into the untouched original body.
    static Instruction[] FlagOnPrefix(string key, Instruction original)
    {
        return new[]
        {
            Instruction.Create(OpCodes.Ldstr, key),
            Instruction.Create(OpCodes.Call, FlagsRef("On", module.TypeSystem.Boolean, module.TypeSystem.String)),
            Instruction.Create(OpCodes.Brfalse, original),
        };
    }

    static bool IsHelperScope(TypeReference? t)
        => t != null && t.Scope is AssemblyNameReference a && a.Name == "EEHOffline";

    static bool IsHelperCall(Instruction ins, string member)
    {
        if ((ins.OpCode != OpCodes.Call && ins.OpCode != OpCodes.Callvirt) || ins.Operand is not MethodReference mr) return false;
        int sep = member.IndexOf("::", StringComparison.Ordinal);
        return IsHelperScope(mr.DeclaringType) && mr.DeclaringType.FullName == "EEHOffline." + member[..sep] && mr.Name == member[(sep + 2)..];
    }

    static IEnumerable<MethodDefinition> SiteMethods(FlagSite site)
    {
        bool prefix = site.type.EndsWith("*");
        string want = prefix ? site.type[..^1] : site.type;
        return module.Types.SelectMany(AllTypes)
            .Where(t => prefix ? t.FullName.StartsWith(want, StringComparison.Ordinal) : t.FullName == want)
            .SelectMany(t => t.Methods).Where(m => m.Name == site.method && m.HasBody);
    }

    // Game side: every declared site is present in the patched IL. Runs on every patch.
    static void CheckFlagSites()
    {
        var errors = new List<string>();
        foreach (var key in SwitchKeys)
            if (!FlagSites.Any(s => s.key == key)) errors.Add($"key {key} has no declared site");
        foreach (var site in FlagSites)
        {
            if (!SwitchKeys.Contains(site.key)) errors.Add($"site {site.type}::{site.method} names an unknown key {site.key}");
            var methods = SiteMethods(site).ToList();
            if (methods.Count == 0) { errors.Add($"{site.key}: method {site.type}::{site.method} not found"); continue; }
            var calls = methods.SelectMany(m => m.Body.Instructions).Where(i => IsHelperCall(i, site.member)).ToList();
            if (calls.Count != site.calls)
                errors.Add($"{site.key}: {site.type}::{site.method} calls EEHOffline.{site.member} {calls.Count} time(s), declared {site.calls}");
            if (site.pattern == "C")
                foreach (var call in calls)
                    if (call.Previous == null || call.Previous.OpCode != OpCodes.Ldstr || (string)call.Previous.Operand != site.key)
                        errors.Add($"{site.key}: {site.type}::{site.method} calls Flags.On without `ldstr {site.key}` right before it");
        }
        flagsCheck.sites = errors.Count == 0 ? "passed" : "failed";
        flagsCheck.errors.AddRange(errors);
        if (errors.Count > 0) FailFlags("FLAG SITE CHECK", errors);
        Console.WriteLine($"[flags] site check passed: {SwitchKeys.Length} keys, {FlagSites.Length} declared sites present");
    }

    // Helper side (needs --helper): references resolve, keys equal the helper catalogue, and each
    // declared helper member reads its key.
    static void CheckHelperReferences()
    {
        if (helperPath == null)
        {
            flagsCheck.helper = "skipped";
            Console.WriteLine("[flags] helper check skipped: no --helper given (EEHOffline member references not resolved)");
            return;
        }
        flagsCheck.helperPath = helperPath;
        flagsCheck.helperSha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(helperPath)));
        using var helper = ModuleDefinition.ReadModule(helperPath, new ReaderParameters { ReadWrite = false });
        var errors = new List<string>();
        int references = ResolveHelperReferences(helper, errors);
        CheckHelperCatalogue(helper, errors);
        CheckHelperMembersReadKeys(helper, errors);
        flagsCheck.helperReferences = references;
        flagsCheck.helper = errors.Count == 0 ? "passed" : "failed";
        flagsCheck.errors.AddRange(errors);
        if (errors.Count > 0) FailFlags("HELPER CHECK", errors);
        Console.WriteLine($"[flags] helper check passed: {references} distinct EEHOffline member references resolve in {Path.GetFileName(helperPath)}, catalogue of {SwitchKeys.Length} keys matches Flags");
    }

    // Every Method/Field/Type reference into EEHOffline in every patched method body (the
    // in-memory IL: the module's metadata tables still describe the .orig and hold none of them)
    // must exist in the helper, public, with the same static-ness, return and parameter types.
    static int ResolveHelperReferences(ModuleDefinition helper, List<string> errors)
    {
        var seen = new HashSet<string>();
        foreach (var m in module.Types.SelectMany(AllTypes).SelectMany(t => t.Methods).Where(m => m.HasBody))
            foreach (var ins in m.Body.Instructions)
            {
                if (ins.Operand is MethodReference mr && IsHelperScope(mr.DeclaringType)) { if (seen.Add("M " + mr.FullName)) ResolveMethod(helper, mr, errors); }
                else if (ins.Operand is FieldReference fr && IsHelperScope(fr.DeclaringType)) { if (seen.Add("F " + fr.FullName)) ResolveField(helper, fr, errors); }
                else if (ins.Operand is TypeReference tr && IsHelperScope(tr)) { if (seen.Add("T " + tr.FullName) && helper.GetType(tr.FullName) is not { IsPublic: true }) errors.Add("type not found or not public in the helper: " + tr.FullName); }
            }
        if (seen.Count == 0) errors.Add("the patched IL references no EEHOffline member (nothing to resolve: the scan is broken)");
        return seen.Count;
    }

    static void ResolveMethod(ModuleDefinition helper, MethodReference mr, List<string> errors)
    {
        var td = helper.GetType(mr.DeclaringType.FullName);
        bool ok = td != null && td.IsPublic && td.Methods.Any(d => d.Name == mr.Name && d.IsPublic && d.IsStatic == !mr.HasThis
            && d.ReturnType.FullName == mr.ReturnType.FullName && d.Parameters.Count == mr.Parameters.Count
            && d.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(mr.Parameters.Select(p => p.ParameterType.FullName)));
        if (!ok) errors.Add("method not found in the helper (name, public, static, return and parameter types): " + mr.FullName);
    }

    static void ResolveField(ModuleDefinition helper, FieldReference fr, List<string> errors)
    {
        var td = helper.GetType(fr.DeclaringType.FullName);
        bool ok = td != null && td.IsPublic && td.Fields.Any(d => d.Name == fr.Name && d.IsPublic && d.FieldType.FullName == fr.FieldType.FullName);
        if (!ok) errors.Add("field not found in the helper (name, public, type): " + fr.FullName);
    }

    // The helper's Flags catalogue: its public const string *Key fields hold exactly SwitchKeys,
    // and the string literals of All() and Gameplay() come in SwitchKeys / GameplaySwitchKeys order.
    static void CheckHelperCatalogue(ModuleDefinition helper, List<string> errors)
    {
        var flags = helper.GetType("EEHOffline.Flags");
        if (flags == null) { errors.Add("EEHOffline.Flags not found in the helper"); return; }
        var constants = flags.Fields.Where(f => f.IsLiteral && f.HasConstant && f.Name.EndsWith("Key") && f.Constant is string)
                                    .Select(f => (string)f.Constant).ToList();
        foreach (var key in SwitchKeys.Except(constants)) errors.Add("key not in the helper's Flags constants: " + key);
        foreach (var key in constants.Except(SwitchKeys)) errors.Add("helper Flags key has no patcher site: " + key);
        CompareLiterals(flags, "All", SwitchKeys, errors);
        CompareLiterals(flags, "Gameplay", GameplaySwitchKeys, errors);
    }

    static void CompareLiterals(TypeDefinition flags, string methodName, string[] expected, List<string> errors)
    {
        var m = flags.Methods.FirstOrDefault(x => x.Name == methodName && x.HasBody && x.Parameters.Count == 0);
        var literals = m?.Body.Instructions.Where(i => i.OpCode == OpCodes.Ldstr).Select(i => (string)i.Operand).ToList();
        if (literals == null || !literals.SequenceEqual(expected))
            errors.Add($"Flags.{methodName}() does not list the keys in the patcher's order: [{string.Join(",", literals ?? new List<string>())}]");
    }

    // Each declared helper member (other than Flags.On/Get themselves, which the IL feeds with
    // `ldstr key`) contains `ldstr <its key>` immediately followed by a call to Flags.On or Get.
    static void CheckHelperMembersReadKeys(ModuleDefinition helper, List<string> errors)
    {
        foreach (var site in FlagSites.Where(s => s.member != "Flags::On" && s.member != "Flags::Get"))
        {
            int sep = site.member.IndexOf("::", StringComparison.Ordinal);
            var td = helper.GetType("EEHOffline." + site.member[..sep]);
            var bodies = td?.Methods.Where(x => x.Name == site.member[(sep + 2)..] && x.HasBody).ToList() ?? new List<MethodDefinition>();
            bool reads = bodies.SelectMany(b => b.Body.Instructions).Any(i =>
                i.OpCode == OpCodes.Ldstr && (string)i.Operand == site.key && i.Next != null &&
                (i.Next.OpCode == OpCodes.Call || i.Next.OpCode == OpCodes.Callvirt) && i.Next.Operand is MethodReference mr &&
                mr.DeclaringType.FullName == "EEHOffline.Flags" && (mr.Name == "On" || mr.Name == "Get"));
            if (!reads) errors.Add($"helper member EEHOffline.{site.member} does not read the switch {site.key} through Flags.On/Get");
        }
    }

    static void FailFlags(string what, List<string> errors)
    {
        Console.WriteLine($"\n*** {what} FAILED: {errors.Count} problem(s) ***");
        foreach (var e in errors.Distinct()) Console.WriteLine("  " + e);
        throw new Exception($"Aborting write: {what.ToLowerInvariant()} failed (a switch would be missing or fail at JIT time in the game).");
    }

    // The report's "flags": the declared key -> site table, one entry per key in catalogue order.
    static object FlagSiteReport()
    {
        return SwitchKeys.Select(key => new
        {
            key,
            kind = GameplaySwitchKeys.Contains(key) ? "gameplay" : "comfort",
            sites = FlagSites.Where(s => s.key == key).Select(s => new { s.pattern, method = s.type + "::" + s.method, member = "EEHOffline." + s.member, s.calls }).ToList(),
        }).ToList();
    }

    // The shipped catalogue (Patcher\flags.json): {"keys":[...],"gameplay":[...]}, UTF-8, no BOM.
    static void WriteCatalogue(string path)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(new { keys = SwitchKeys, gameplay = GameplaySwitchKeys },
            new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(path, json + "\n");
        Console.WriteLine("[flags] catalogue written: " + path);
    }

    // ===========================================================================
    // Diagnostics: prepend a `LocalServer.Trace("Type.Method")` call to the entry of
    // the connection / scene / finish-level / alert methods. Entry trace is stack-neutral
    // (ldstr pushes 1, the void call pops 1) and never a branch target at index 0, so it
    // cannot alter control flow. Runs LAST in Main so it lands on the final (already
    // rewritten) method bodies. Lets a windowed mission-cycle capture pinpoint the exact
    // origin of the stuck "Connecting to server" popup and the second-mission portal freeze.
    // ===========================================================================
    static MethodReference _traceRef;
    static MethodReference _traceStackRef;

    static void InitTraceRef()
    {
        var eehAsm = module.AssemblyReferences.FirstOrDefault(a => a.Name == "EEHOffline");
        if (eehAsm == null)
        {
            eehAsm = new AssemblyNameReference("EEHOffline", new Version(1, 0, 0, 0));
            module.AssemblyReferences.Add(eehAsm);
        }
        var localServerType = new TypeReference("EEHOffline", "LocalServer", module, eehAsm);
        _traceRef = new MethodReference("Trace", module.TypeSystem.Void, localServerType) { HasThis = false };
        _traceRef.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));
        _traceStackRef = new MethodReference("TraceStack", module.TypeSystem.Void, localServerType) { HasThis = false };
        _traceStackRef.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));
    }

    static void TraceEntry(MethodDefinition m, string tag)
    {
        if (m == null || m.Body == null || m.Body.Instructions.Count == 0) return;
        var il = m.Body.GetILProcessor();
        var first = m.Body.Instructions[0];
        il.InsertBefore(first, Instruction.Create(OpCodes.Ldstr, tag));
        il.InsertBefore(first, Instruction.Create(OpCodes.Call, _traceRef));
    }

    static void TraceNamed(string typeName, params string[] methodNames)
    {
        var t = module.GetType(typeName);
        if (t == null) { Console.WriteLine("[trace] type not found: " + typeName); return; }
        foreach (var mn in methodNames)
        {
            var hits = t.Methods.Where(x => x.Name == mn && x.HasBody).ToList();
            if (hits.Count == 0) { Console.WriteLine("[trace] method not found: " + typeName + "." + mn); continue; }
            foreach (var m in hits) TraceEntry(m, typeName + "." + mn);
        }
    }

    static void TraceStackNamed(string typeName, params string[] methodNames)
    {
        var t = module.GetType(typeName);
        if (t == null) { Console.WriteLine("[trace] type not found: " + typeName); return; }
        foreach (var mn in methodNames)
        {
            var hits = t.Methods.Where(x => x.Name == mn && x.HasBody).ToList();
            if (hits.Count == 0) { Console.WriteLine("[trace] method not found: " + typeName + "." + mn); continue; }
            foreach (var m in hits)
            {
                var il = m.Body.GetILProcessor();
                var first = m.Body.Instructions[0];
                il.InsertBefore(first, Instruction.Create(OpCodes.Ldstr, typeName + "." + mn));
                il.InsertBefore(first, Instruction.Create(OpCodes.Call, _traceStackRef));
            }
        }
    }

    static void TraceAllNamed(string methodName)
    {
        int n = 0;
        foreach (var top in module.Types)
            foreach (var t in AllTypes(top))
                foreach (var m in t.Methods.Where(x => x.Name == methodName && x.HasBody).ToList())
                { TraceEntry(m, t.Name + "." + methodName); n++; }
        Console.WriteLine("[trace] " + methodName + " -> " + n + " override(s) instrumented");
    }

    static void InjectTraceLogging()
    {
        InitTraceRef();
        // Alert show/hide -- reveals which call raises "Connecting to server" and if/when it hides.
        TraceNamed("AlertManager", "HideLoadingAlert", "HideAlert");
        TraceStackNamed("AlertManager", "ShowLoadingAlert"); // capture the caller of the stuck popup
        // Connection state machine.
        TraceNamed("Connection", "ConnectToRoom", "FinisConnection", "LeaveRoom", "OnLeftRoom",
            "OnJoinedRoom", "Disconnect", "ConnectToMaster", "JoinOrCreateRoom", "ShowReconnect",
            "OnConnectedToMaster", "OnDisconnectedFromPhoton", "StartRecconectIfNeed");
        // StartConnectToRoom / StartConnectIfCan: virtual on BaseGameManager + subclass overrides.
        TraceAllNamed("StartConnectToRoom");
        TraceAllNamed("StartConnectIfCan");
        // Level entry + finish (mission cycle).
        TraceNamed("BaseGameManager", "Init", "SubmitResults", "SendResult", "ReadFinishLevelResponce",
            "OnFinishFailed", "FinishSyncServer", "OnConnectFail");
        TraceNamed("LevelProgress", "MakeSerializedRequest", "OnFinishLevelResponse");
        // Scene loading.
        TraceNamed("SceneLoader", "LoadScene", "Load", "HideIfLoadingComplete");
        // Home/Map init.
        TraceNamed("HomeGameManager", "Init");
        TraceNamed("MapGameManager", "Init");
        Console.WriteLine("[patch] trace logging injected (alert/connection/scene/finish-level)");
    }
}
