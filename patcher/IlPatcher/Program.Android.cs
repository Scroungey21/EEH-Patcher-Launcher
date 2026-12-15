using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using EEH.Core.Rules;
using Mono.Cecil;
using Mono.Cecil.Cil;

partial class Program
{
    private const string AndroidManaged = "assets/bin/Data/Managed/";
    private const string AndroidMainHash = "68D5A6C5164F53C9DB9B2FA6FED307FD1621752B9AAC60C9B5FA38A839D6EC61";
    private const string AndroidExpansionHash = "91C999DD4BB2DEB2641B1849F4569EF1CB8448AC3FA37F789F2E7E028534FBC0";
    private const string UnityAndroidSettings = "assets/bin/Data/settings.xml";
    private const string MainDll = "Assembly-CSharp.dll";
    private const string HelperDll = "EEHOffline.dll";
    private const string ManifestEntry = "AndroidManifest.xml";
    private static readonly HashSet<string> OfflineRemovedPermissions =
    [
        "android.permission.INTERNET",
        "android.permission.GET_ACCOUNTS",
        "android.permission.READ_PHONE_STATE",
        "android.permission.ACCESS_FINE_LOCATION",
    ];

    private static void RunAndroidCommand(string[] args)
    {
        if (args.Length is not (4 or 5))
        {
            Console.Error.WriteLine("Usage: IlPatcher --android <original.apk> <Android EEHOffline.dll> <unsigned-output.apk> [main.914.com.gamevil.elements.obb]");
            Environment.ExitCode = 2;
            return;
        }

        try
        {
            BuildAndroidApk(args[1], args[2], Path.GetFullPath(args[3]), args.Length == 5 ? args[4] : null);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[android] {ex.Message}");
            Environment.ExitCode = 1;
        }
    }

    private static void BuildAndroidApk(string source, string helper, string output, string? expansion)
    {
        if (File.Exists(output)) throw new IOException("APK output already exists");
        using var apk = ZipFile.OpenRead(source);
        using var expansionStream = expansion is null ? null : File.OpenRead(expansion);
        using var obb = expansionStream is null ? null : ReadAndroidExpansion(expansionStream);
        byte[] offlineManifest = AndroidOfflineManifest(apk, embeddedExpansion: obb is not null);
        byte[]? embeddedSettings = obb is null ? null : EmbeddedAndroidSettings(apk);
        string scratch = Directory.CreateTempSubdirectory("eeh-android-").FullName;
        string? staged = null;
        try
        {
            foreach (var entry in apk.Entries)
            {
                if (!entry.FullName.StartsWith(AndroidManaged, StringComparison.Ordinal) ||
                    !entry.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (entry.FullName != AndroidManaged + entry.Name || entry.Name == HelperDll)
                    throw new InvalidDataException($"Unexpected managed entry {entry.FullName}");
                entry.ExtractToFile(Path.Combine(scratch, entry.Name));
            }

            string original = Path.Combine(scratch, MainDll);
            using (var stream = File.OpenRead(original))
            {
                string hash = Convert.ToHexString(SHA256.HashData(stream));
                if (hash != AndroidMainHash)
                    throw new InvalidDataException($"Unsupported Android game assembly SHA-256 {hash}");
            }

            string scratchHelper = Path.Combine(scratch, HelperDll);
            File.Copy(helper, scratchHelper);
            string patched = Path.Combine(scratch, "patched.dll");
            using (var resolver = new AndroidAssemblyResolver(scratch))
            using (var androidModule = ModuleDefinition.ReadModule(original, new ReaderParameters { AssemblyResolver = resolver }))
            {
                module = androidModule;
                using var helperModule = ModuleDefinition.ReadModule(scratchHelper, new ReaderParameters { AssemblyResolver = resolver });
                ValidateAndroidHelper(helperModule);
                PatchAndroid(helperModule);
                ValidateAllMethods();
                module.Write(patched);
            }

            string destination = Path.GetDirectoryName(output)!;
            Directory.CreateDirectory(destination);
            staged = Path.Combine(destination, $".eeh-{Guid.NewGuid():N}.apk");
            using (var rebuilt = ZipFile.Open(staged, ZipArchiveMode.Create))
            {
                foreach (var entry in apk.Entries)
                {
                    if (entry.FullName == AndroidManaged + MainDll || entry.FullName == ManifestEntry ||
                        IsPreviousApkSignature(entry.FullName)) continue;
                    using var input = entry.Open();
                    using var copy = rebuilt.CreateEntry(entry.FullName, CompressionLevel.Fastest).Open();
                    if (embeddedSettings is not null && entry.FullName == UnityAndroidSettings)
                        copy.Write(embeddedSettings);
                    else
                        input.CopyTo(copy);
                }
                if (obb is not null)
                    CopyAndroidExpansion(apk, obb, rebuilt);
                rebuilt.CreateEntryFromFile(patched, AndroidManaged + MainDll);
                rebuilt.CreateEntryFromFile(scratchHelper, AndroidManaged + HelperDll);
                using var manifest = rebuilt.CreateEntry(ManifestEntry).Open();
                manifest.Write(offlineManifest);
            }
            File.Move(staged, output);
            Console.WriteLine($"[android] Wrote unsigned APK {output}");
        }
        finally
        {
            if (staged != null) File.Delete(staged);
            Directory.Delete(scratch, recursive: true);
        }
    }

    private static ZipArchive ReadAndroidExpansion(Stream expansion)
    {
        if (Convert.ToHexString(SHA256.HashData(expansion)) != AndroidExpansionHash)
            throw new InvalidDataException("Embedding requires the original Android version 914 main expansion");
        expansion.Position = 0;
        return new ZipArchive(expansion, ZipArchiveMode.Read, leaveOpen: true);
    }

    private static byte[] EmbeddedAndroidSettings(ZipArchive apk)
    {
        const string useObb = "<bool name=\"useObb\">True</bool>";
        var settings = apk.Entries.Single(entry => entry.FullName == UnityAndroidSettings);
        if (settings.Length > 16_384)
            throw new InvalidDataException("Unity settings.xml is too large");
        using var reader = new StreamReader(settings.Open(), Encoding.UTF8);
        string text = reader.ReadToEnd();
        int first = text.IndexOf(useObb, StringComparison.Ordinal);
        if (first < 0 || first != text.LastIndexOf(useObb, StringComparison.Ordinal))
            throw new InvalidDataException("Expected one Unity useObb setting in the original APK");
        return Encoding.UTF8.GetBytes(text.Replace(useObb, "<bool name=\"useObb\">False</bool>", StringComparison.Ordinal));
    }

    private static void CopyAndroidExpansion(ZipArchive apk, ZipArchive obb, ZipArchive rebuilt)
    {
        foreach (var entry in obb.Entries)
        {
            if (entry.Name.Length == 0) continue;
            if (apk.GetEntry(entry.FullName) is not null || !entry.FullName.StartsWith("assets/", StringComparison.Ordinal))
                throw new InvalidDataException($"Unexpected expansion entry {entry.FullName}");
            using var source = entry.Open();
            using var destination = rebuilt.CreateEntry(entry.FullName, CompressionLevel.Optimal).Open();
            source.CopyTo(destination);
        }
    }

    private static byte[] AndroidOfflineManifest(ZipArchive apk, bool embeddedExpansion)
    {
        var manifest = apk.Entries.Single(entry => entry.FullName == ManifestEntry);
        if (manifest.Length > AndroidManifestRules.MaximumBytes)
            throw new InvalidDataException("AndroidManifest.xml is too large");
        byte[] bytes = new byte[(int)manifest.Length];
        using (var stream = manifest.Open()) stream.ReadExactly(bytes);
        var (facts, problem) = AndroidManifestRules.Read(bytes);
        if (facts is not { Package: "com.gamevil.elements", VersionCode: 914, Split: null })
            throw new InvalidDataException(problem ?? "Expected the base com.gamevil.elements APK with version code 914");
        HashSet<string> permissions = embeddedExpansion
            ? [.. OfflineRemovedPermissions, "android.permission.READ_EXTERNAL_STORAGE", "android.permission.WRITE_EXTERNAL_STORAGE"]
            : OfflineRemovedPermissions;
        var (offline, removalProblem) = AndroidManifestRules.RemovePermissions(bytes, permissions);
        if (offline == null || offline.Length == bytes.Length)
            throw new InvalidDataException(removalProblem ?? "Expected legacy network and personal data permissions in the original APK");
        return offline;
    }

    private static bool IsPreviousApkSignature(string name)
    {
        if (!name.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase)) return false;
        string extension = Path.GetExtension(name);
        return name.Equals("META-INF/MANIFEST.MF", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".SF", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".RSA", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".DSA", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".EC", StringComparison.OrdinalIgnoreCase);
    }

    private static void ValidateAndroidHelper(ModuleDefinition helper)
    {
        if (helper.Assembly.Name.Name != "EEHOffline" || helper.GetType("EEHOffline.AndroidSession") == null)
            throw new InvalidDataException("Build the helper with EEH_ANDROID_MANAGED pointing at the APK's managed folder");

        foreach (var type in helper.GetTypeReferences())
            if (type.Resolve() == null)
                throw new InvalidDataException($"Android helper type is unavailable in the APK: {type.FullName}");

        foreach (var member in helper.GetMemberReferences())
        {
            bool found = member switch
            {
                MethodReference method => method.Resolve() != null,
                FieldReference field => field.Resolve() != null,
                _ => false
            };
            if (!found) throw new InvalidDataException($"Android helper member is unavailable in the APK: {member.FullName}");
        }
    }

    private static void PatchAndroid(ModuleDefinition helper)
    {
        var session = helper.GetType("EEHOffline.AndroidSession");
        MethodReference Hook(string name) => module.ImportReference(GetMethod(session, name));
        MethodDefinition Method(string type, string name) => GetMethod(GetType(type), name);

        ApplyAndroid("local request dispatcher", Patch_CustomNetwork_InstallLocalServer);
        ApplyAndroid("preserve local WWW reads and route remote URLs offline", Patch_WWW_OfflineGuard);
        ApplyAndroid("bypass the internet probe in scene and room startup", Patch_Connection_HaveInternetConnection);
        ApplyAndroid("load merchant inventory from local storage", Patch_InvDatabase_Instance_SyncPrices);
        ApplyAndroid("mobile guest and internet check", () =>
        {
            var start = Method("ChooseHeroMenu", "StartConnectIfCan");
            RewriteAndroid(start, Instruction.Create(OpCodes.Call, Hook("RestoreGuest")),
                Instruction.Create(OpCodes.Ldarg_0), Instruction.Create(OpCodes.Call, Method("ChooseHeroMenu", "Connect")),
                Instruction.Create(OpCodes.Ret));

            var credentials = Method("CredentialsManager", "get_ActiveCredentials");
            var guest = (byte)GetType("Common.Types.LoginInfoKind").Fields.Single(f => f.Name == "Guest").Constant;
            RewriteAndroid(credentials, Instruction.Create(OpCodes.Ldarg_0), Instruction.Create(OpCodes.Ldc_I4, (int)guest),
                Instruction.Create(OpCodes.Call, Method("CredentialsManager", "GetCredentials")), Instruction.Create(OpCodes.Ret));

            var login = Method("LoginSection", "OnConnect");
            login.Body.GetILProcessor().InsertBefore(login.Body.Instructions[0], Instruction.Create(OpCodes.Call, Hook("EnterGuest")));

            var select = Method("ChooseHeroMenu", "OnChangeHeroHandler");
            var selectedLeader = select.Body.Instructions.Single(instruction =>
                instruction.Operand is MethodReference called && called.Name == "SetLeader");
            select.Body.GetILProcessor().InsertAfter(selectedLeader, Instruction.Create(OpCodes.Call, Hook("SaveSelectedHero")));
        });

        ApplyAndroid("offline Photon and local room synchronization", () =>
        {
            var connect = Method("Connection", "ConnectToMaster");
            var setMode = Method("PhotonNetwork", "set_offlineMode");
            var getMode = Method("PhotonNetwork", "get_offlineMode");
            var callback = Method("Connection", "OnConnectedToMaster");
            var callbackField = GetType("Connection").Fields.Single(f => f.Name == "_onConnectToMaster");
            var alreadyOffline = Instruction.Create(OpCodes.Ldarg_0);
            RewriteAndroid(connect, Instruction.Create(OpCodes.Ldarg_0), Instruction.Create(OpCodes.Ldarg_1),
                Instruction.Create(OpCodes.Stfld, callbackField), Instruction.Create(OpCodes.Call, getMode),
                Instruction.Create(OpCodes.Brtrue, alreadyOffline), Instruction.Create(OpCodes.Ldc_I4_1),
                Instruction.Create(OpCodes.Call, setMode), Instruction.Create(OpCodes.Ret),
                alreadyOffline, Instruction.Create(OpCodes.Call, callback), Instruction.Create(OpCodes.Ret));

            var sync = Method("Connection", "SyncInfoWithServer");
            RewriteAndroid(sync, Instruction.Create(OpCodes.Ldarg_0),
                Instruction.Create(OpCodes.Call, Method("Connection", "FinishConnection")), Instruction.Create(OpCodes.Ret));
        });

        ApplyAndroid("dispatch offline room changes after leaving the old room", () =>
        {
            var leave = Method("Connection", "LeaveRoom");
            var done = leave.Body.Instructions.Single(instruction => instruction.OpCode == OpCodes.Ret);
            var il = leave.Body.GetILProcessor();

            // Offline Photon sends OnLeftRoom synchronously, then returns without OnConnectedToMaster.
            // Let all leave listeners finish before running the queued room change.
            il.InsertBefore(done, Instruction.Create(OpCodes.Ldarg_1));
            il.InsertBefore(done, Instruction.Create(OpCodes.Brfalse, done));
            il.InsertBefore(done, Instruction.Create(OpCodes.Call, Method("PhotonNetwork", "get_offlineMode")));
            il.InsertBefore(done, Instruction.Create(OpCodes.Brfalse, done));
            il.InsertBefore(done, Instruction.Create(OpCodes.Ldarg_0));
            il.InsertBefore(done, Instruction.Create(OpCodes.Call, Method("Connection", "OnConnectedToMaster")));
        });

        ApplyAndroid("clear a destroyed hero only when it owns the active slot", PatchAndroidHeroSlot);
        ApplyAndroid("remove the previous hero after an offline Skyrock move", PatchAndroidSkyrockHero);

        ApplyAndroid("source the village tutorial scroll locally", () =>
        {
            var confirm = Method("ShopSlot", "Confirm");
            var lookup = confirm.Body.Instructions.Single(instruction =>
                instruction.Operand is MethodReference called && called.Name == "GetAnyItemByBaseId");
            var grant = GetMethod(helper.GetType("EEHOffline.SaveManager"), "GrantTutorialScroll");
            confirm.Body.GetILProcessor().InsertBefore(lookup, Instruction.Create(OpCodes.Call, module.ImportReference(grant)));
        });

        ApplyAndroid("save locally purchased items after the grant", () =>
        {
            var purchased = Method("Inventory", "OnBuyItemHandler");
            var grant = purchased.Body.Instructions.Single(instruction =>
                instruction.Operand is MethodReference called && called.DeclaringType.Name == "AccountState" && called.Name == "AddGeneratedItems");
            purchased.Body.GetILProcessor().InsertAfter(grant, Instruction.Create(OpCodes.Call, Hook("SaveProgress")));
        });

        ApplyAndroid("save locally sold items after removal", () =>
        {
            var sold = Method("Inventory", "OnSellItemHandler");
            var removal = sold.Body.Instructions.Single(instruction =>
                instruction.Operand is MethodReference called && called.DeclaringType.Name == "Inventory" && called.Name == "RemoveItem");
            sold.Body.GetILProcessor().InsertAfter(removal, Instruction.Create(OpCodes.Call, Hook("SaveProgress")));
        });

        ApplyAndroid("save the crystal cost of an offline revive", () =>
        {
            var revive = Method("LevelProgress", "UseRevive");
            var setPendingCost = revive.Body.Instructions.Single(instruction =>
                instruction.Operand is MethodReference called && called.DeclaringType.Name == "LevelProgress" && called.Name == "set_PaidForRevive");
            // The paid branch supplies the stock crystal cost. Store only the amount still owed.
            revive.Body.GetILProcessor().InsertBefore(setPendingCost, Instruction.Create(OpCodes.Call, Hook("SettleReviveCost")));
        });

        ApplyAndroid("save potion counts after use", () =>
        {
            foreach (var (button, setter) in new[] { ("HealthButton", "set_HealthPotions"), ("ManaButton", "set_ManaPotions") })
            {
                var use = Method(button, "OnUseItem");
                var spend = use.Body.Instructions.Single(instruction =>
                    instruction.Operand is MethodReference called && called.DeclaringType.Name == "UserInfo" && called.Name == setter);
                use.Body.GetILProcessor().InsertAfter(spend, Instruction.Create(OpCodes.Call, Hook("SavePotionCounts")));
            }
        });

        ApplyAndroid("local progress and Android background saves", () =>
        {
            var syncProgress = Method("AccountProgress", "SynchronizeWithServer");
            RewriteAndroid(syncProgress, Instruction.Create(OpCodes.Call, Hook("SaveProgress")), Instruction.Create(OpCodes.Ret));
            Patch_AccountProgress_RecievedFirstSyncFromServer();
            Patch_BaseGameManager_FinishLevel_PersistProgress();

            var pause = Method("Connection", "OnApplicationPause");
            var il = pause.Body.GetILProcessor();
            var first = pause.Body.Instructions[0];
            il.InsertBefore(first, Instruction.Create(OpCodes.Ldarg_1));
            il.InsertBefore(first, Instruction.Create(OpCodes.Call, Hook("FlushOnPause")));
        });
    }

    private static void PatchAndroidSkyrockHero()
    {
        var elevator = GetType("Elevator");
        var hero = GetType("Hero");
        var instance = hero.Fields.Single(field => field.Name == "instance");
        var photon = GetType("PhotonNetwork");
        var destroy = photon.Methods.Single(method => method.Name == "Destroy" && method.Parameters.Count == 1 &&
            method.Parameters[0].ParameterType.FullName == "UnityEngine.GameObject");
        var getObject = GetMethod(hero, "SetHero").Body.Instructions.Select(instruction => instruction.Operand)
            .OfType<MethodReference>().First(method => method.Name == "get_gameObject" && method.DeclaringType.FullName == "UnityEngine.Component");
        var isUnityNull = GetMethod(hero, "get_Unit").Body.Instructions.Select(instruction => instruction.Operand)
            .OfType<MethodReference>().Single(method => method.Name == "op_Equality" && method.DeclaringType.FullName == "UnityEngine.Object");
        var arrival = GetMethod(elevator, "OnConnectToNewFloor");
        var first = arrival.Body.Instructions[0];
        var finishLift = arrival.Body.Instructions.Single(instruction => instruction.Operand is MethodReference method && method.Name == "LiftCallback");
        var restoreMovement = finishLift.Previous;
        if (restoreMovement.OpCode != OpCodes.Ldarg_0)
            throw new InvalidDataException("Unexpected Skyrock arrival instruction layout.");
        var previous = new VariableDefinition(hero);
        arrival.Body.Variables.Add(previous);
        var il = arrival.Body.GetILProcessor();

        // Keep the replacement and movement setup in the stock callback. Offline Photon leaves the old avatar in the scene.
        il.InsertBefore(first, Instruction.Create(OpCodes.Ldsfld, instance));
        il.InsertBefore(first, Instruction.Create(OpCodes.Stloc, previous));
        il.InsertBefore(restoreMovement, Instruction.Create(OpCodes.Call, GetMethod(photon, "get_offlineMode")));
        il.InsertBefore(restoreMovement, Instruction.Create(OpCodes.Brfalse, restoreMovement));
        il.InsertBefore(restoreMovement, Instruction.Create(OpCodes.Ldloc, previous));
        il.InsertBefore(restoreMovement, Instruction.Create(OpCodes.Ldnull));
        il.InsertBefore(restoreMovement, Instruction.Create(OpCodes.Call, isUnityNull));
        il.InsertBefore(restoreMovement, Instruction.Create(OpCodes.Brtrue, restoreMovement));
        il.InsertBefore(restoreMovement, Instruction.Create(OpCodes.Ldloc, previous));
        il.InsertBefore(restoreMovement, Instruction.Create(OpCodes.Ldsfld, instance));
        il.InsertBefore(restoreMovement, Instruction.Create(OpCodes.Beq, restoreMovement));
        il.InsertBefore(restoreMovement, Instruction.Create(OpCodes.Ldloc, previous));
        il.InsertBefore(restoreMovement, Instruction.Create(OpCodes.Callvirt, getObject));
        il.InsertBefore(restoreMovement, Instruction.Create(OpCodes.Call, destroy));
    }

    private static void PatchAndroidHeroSlot()
    {
        var cleanup = GetMethod(GetType("Hero"), "OnDestroy");
        var clear = cleanup.Body.Instructions.Single(instruction => instruction.OpCode == OpCodes.Stsfld &&
            instruction.Operand is FieldReference field && field.Name == "instance");
        var done = clear.Next;
        if (clear.Previous.OpCode != OpCodes.Ldnull || done.OpCode != OpCodes.Ret)
            throw new InvalidDataException("Unexpected active hero cleanup instruction layout.");
        var il = cleanup.Body.GetILProcessor();
        var assignNull = clear.Previous;
        il.InsertBefore(assignNull, Instruction.Create(OpCodes.Ldsfld, (FieldReference)clear.Operand));
        il.InsertBefore(assignNull, Instruction.Create(OpCodes.Ldarg_0));
        il.InsertBefore(assignNull, Instruction.Create(OpCodes.Bne_Un, done));
    }

    private static void ApplyAndroid(string label, Action patch)
    {
        Apply(label, patch);
        if (results[^1].status != "applied") throw new InvalidDataException($"Required Android patch did not apply: {label}");
        Console.WriteLine($"[android] {label} ({results[^1].changedMethods.Count} methods)");
    }

    private static void RewriteAndroid(MethodDefinition method, params Instruction[] instructions)
    {
        method.Body.Instructions.Clear();
        method.Body.Variables.Clear();
        method.Body.ExceptionHandlers.Clear();
        foreach (var instruction in instructions) method.Body.Instructions.Add(instruction);
    }

    private sealed class AndroidAssemblyResolver(string directory) : IAssemblyResolver
    {
        private readonly Dictionary<string, AssemblyDefinition> _cache = new();

        public AssemblyDefinition Resolve(AssemblyNameReference name) => Resolve(name, new ReaderParameters());

        public AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters)
        {
            if (_cache.TryGetValue(name.Name, out var definition)) return definition;
            var path = Path.Combine(directory, name.Name + ".dll");
            if (!File.Exists(path)) throw new AssemblyResolutionException(name);
            parameters.AssemblyResolver = this;
            definition = AssemblyDefinition.ReadAssembly(path, parameters);
            _cache.Add(name.Name, definition);
            return definition;
        }

        public void Dispose()
        {
            foreach (var assembly in _cache.Values) assembly.Dispose();
        }
    }
}
