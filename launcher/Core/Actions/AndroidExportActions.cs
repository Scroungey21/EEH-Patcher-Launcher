// FILE: launcher/Core/Actions/AndroidExportActions.cs
// WHAT: Exports an intact Android library entry through the local offline patch, alignment and signing.
// ROLE: Actions
// TALKS TO: launcher/Core/Actions/AndroidProfileTextureActions.cs, launcher/Core/Actions/ModStoreActions.cs, launcher/Core/Connections/AndroidExportConnection.cs, launcher/Core/Connections/AndroidFolderConnection.cs, launcher/Core/Connections/ModRecordConnection.cs, launcher/Core/Rules/ModOrderRules.cs, launcher/Core/Rules/ModRules.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/AndroidBuild.cs, launcher/Core/Shapes/AndroidExportArguments.cs, launcher/Core/Shapes/AndroidFileRole.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/InstalledMod.cs, launcher/Core/Shapes/ModPlatform.cs, launcher/Core/Shapes/ModProblem.cs, launcher/Core/Shapes/ProgressLine.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class AndroidExportActions
{
    private const int SupportedVersion = 914;
    private const string SupportedPackage = "com.gamevil.elements";
    private const string MainExpansion = "main.914.com.gamevil.elements.obb";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static ActionResult Export(AndroidExportArguments arguments, IProgress<ProgressLine>? progress) =>
        Export(arguments, progress, null, null);

    public static ActionResult Export(AndroidExportArguments arguments, IProgress<ProgressLine>? progress, string? signingPassword, string? keyPassword)
    {
        if (arguments.VersionCode != SupportedVersion || string.IsNullOrWhiteSpace(arguments.DestinationFolder) ||
            string.IsNullOrWhiteSpace(arguments.BuildToolsFolder) || string.IsNullOrWhiteSpace(arguments.JavaPath) ||
            string.IsNullOrWhiteSpace(arguments.KeyStorePath) || string.IsNullOrWhiteSpace(arguments.KeyAlias))
            return ActionResult.Failure(ErrorCode.InvalidArgument, "Choose Android version 914 and provide the destination, Android build-tools, Java, keystore and key alias.");

        using IDisposable? held = AndroidFolderConnection.LockImports();
        if (held is null) return ActionResult.Failure(ErrorCode.OperationInProgress, "The Android library is busy.");

        string folder = AndroidFolderConnection.BuildFolder(arguments.VersionCode);
        AndroidBuild? build = AndroidFolderConnection.ReadBuild(folder, out bool unreadable);
        if (build is null)
            return unreadable
                ? ActionResult.Failure(ErrorCode.AndroidSourceInvalid, "The imported Android build record could not be read.")
                : ActionResult.Failure(ErrorCode.NotFound, "Import Android 1.6.7 with its main expansion before exporting it.");

        if (!CanExport(build))
            return ActionResult.Failure(ErrorCode.AndroidSourceInvalid, "The offline exporter expects one 1.6.7 base APK and its version 914 main expansion.");

        return Write(folder, build, arguments, progress, signingPassword, keyPassword);
    }

    private static ActionResult Write(string folder, AndroidBuild build, AndroidExportArguments arguments, IProgress<ProgressLine>? progress,
        string? signingPassword, string? keyPassword)
    {
        using IDisposable? modLock = arguments.ProfileId is null ? null : ModRecordConnection.LockOperation();
        if (arguments.ProfileId is not null && modLock is null) return ModStoreActions.BusyFailure();
        var (mods, failure) = ProfileMods(arguments.ProfileId);
        if (failure is not null) return failure;

        string? workspace = arguments.WorkspaceFolder;
        Func<string, string, int>? applyWorkspace = mods.Count == 0 && string.IsNullOrWhiteSpace(workspace) ? null :
            (apk, staging) => AndroidProfileTextureActions.Apply(mods, workspace, apk, staging);
        return AndroidExportConnection.Write(folder, build, arguments, progress, signingPassword, keyPassword, applyWorkspace);
    }

    private static (IReadOnlyList<InstalledMod> Mods, ActionResult? Failure) ProfileMods(string? profileId)
    {
        if (profileId is null) return ([], null);
        var (profile, failure) = ModStoreActions.ProfileOf(profileId);
        if (failure is not null) return ([], failure);
        IReadOnlyList<InstalledMod> installed = ModStoreActions.Installed();
        if (profile!.Mods.FirstOrDefault(row => row.Enabled && installed.All(mod => row.Id != mod.Manifest.Id)) is { } missing)
            return ([], ActionResult.Failure(ErrorCode.ModNotFound, $"The selected profile needs {missing.Id}. Reinstall it or turn it off in Mods."));
        ModProblem? blocked = ModOrderRules.BlockedProblem(profile.Mods, installed, ModRules.RestorationVersion(), ModPlatform.Android);
        return blocked is not null
            ? ([], ActionResult.Failure(blocked.Code, blocked.Message))
            : (ModOrderRules.EnabledOf(profile.Mods, installed, ModPlatform.Android), null);
    }

    public static bool CanExport(AndroidBuild build) =>
        build.Package == SupportedPackage && build.VersionCode == SupportedVersion && build.Files.Count == 2 &&
        build.Files.Any(file => file is { Role: AndroidFileRole.Base, Name: "base.apk" }) &&
        build.Files.Any(file => file is { Role: AndroidFileRole.MainObb, Name: MainExpansion });

    // ===== 3. RUN: what executes when this file is used =====
    // eeh-core calls Export from its android-export command.
}
