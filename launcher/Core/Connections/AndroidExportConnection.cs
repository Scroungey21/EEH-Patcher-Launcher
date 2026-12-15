// FILE: launcher/Core/Connections/AndroidExportConnection.cs
// WHAT: Stages, patches, aligns, signs and verifies a user's local Android export.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/IlPatcherConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/ProcessJobConnection.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/AndroidBuild.cs, launcher/Core/Shapes/AndroidBuildFile.cs, launcher/Core/Shapes/AndroidExportArguments.cs, launcher/Core/Shapes/AndroidFileRole.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ProgressLine.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

public static class AndroidExportConnection
{
    private const string StorePassword = "EEH_ANDROID_KEYSTORE_PASSWORD";
    private const string KeyPassword = "EEH_ANDROID_KEY_PASSWORD";
    private const string FinalApk = "elements-offline.apk";
    private static readonly TimeSpan SdkToolLimit = TimeSpan.FromMinutes(2);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // WHY LONG: this owns the staging lifetime, source and destination guards, and the atomic publish.
    public static ActionResult Write(string source, AndroidBuild build, AndroidExportArguments args, IProgress<ProgressLine>? progress,
        string? signingPassword, string? privateKeyPassword, Func<string, string, int>? applyWorkspace = null)
    {
        string? staging = null;
        try
        {
            string destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(args.DestinationFolder!));
            string? parent = Path.GetDirectoryName(destination);
            string relative = Path.GetRelativePath(source, destination);
            bool insideSource = !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
            if (parent is null || insideSource || Directory.Exists(destination) || File.Exists(destination))
                return ActionResult.Failure(ErrorCode.InvalidArgument, "The export destination must be a new folder.");
            if (!IlPatcherConnection.ToolsPresent(IlPatcherConnection.ShippedPatcherPath, IlPatcherConnection.ShippedAndroidHelperPath))
                return ActionResult.Failure(ErrorCode.PatcherMissing, "The Android patcher or helper is missing from this launcher build.");

            string zipalign = Path.Combine(args.BuildToolsFolder!, "zipalign.exe");
            string apksigner = Path.Combine(args.BuildToolsFolder!, "lib", "apksigner.jar");
            if (!File.Exists(zipalign) || !File.Exists(apksigner) || !File.Exists(args.JavaPath) || !File.Exists(args.KeyStorePath))
                return ActionResult.Failure(ErrorCode.NotFound, "The Android SDK tools, Java executable or keystore could not be found.");
            signingPassword ??= Environment.GetEnvironmentVariable(StorePassword);
            privateKeyPassword ??= Environment.GetEnvironmentVariable(KeyPassword);
            if (string.IsNullOrEmpty(signingPassword))
                return ActionResult.Failure(ErrorCode.InvalidArgument, $"Provide the signing passphrase through {StorePassword}.");

            progress?.Report(new ProgressLine("Checking Android source files", 0, 4));
            if (build.Files.Any(file => !Matches(Path.Combine(source, file.Name), file)))
                return ActionResult.Failure(ErrorCode.AndroidSourceInvalid, "An imported file has changed. Repair the Android import before exporting it.");

            staging = Path.Combine(parent, ".eeh-export-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            int textures = ExportInto(source, build, args, staging, zipalign, apksigner, progress, signingPassword, privateKeyPassword, applyWorkspace);
            Directory.Move(staging, destination);
            staging = null;
            progress?.Report(new ProgressLine("Android export ready", 4, 4));
            var data = new Dictionary<string, object?> { ["folder"] = destination, ["apk"] = Path.Combine(destination, FinalApk) };
            if (applyWorkspace is not null) data["workspaceTextures"] = textures;
            return ActionResult.Success(data);
        }
        catch (Exception failure) when (failure is InvalidDataException or FormatException)
        {
            return ActionResult.Failure(ErrorCode.AndroidSourceInvalid, failure.Message);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or Win32Exception)
        {
            return ActionResult.Failure(ErrorCode.Internal, failure.Message);
        }
        finally
        {
            if (staging is not null) DeleteStaging(staging);
        }
    }

    private static int ExportInto(string source, AndroidBuild build, AndroidExportArguments args, string staging,
        string zipalign, string apksigner, IProgress<ProgressLine>? progress, string signingPassword, string? privateKeyPassword,
        Func<string, string, int>? applyWorkspace)
    {
        var obb = build.Files.Single(file => file.Role == AndroidFileRole.MainObb);
        string expansion = Path.Combine(source, obb.Name);
        bool embedExpansion = args.EmbedExpansion || applyWorkspace is not null;
        if (!embedExpansion)
        {
            string copied = Path.Combine(staging, obb.Name);
            File.Copy(expansion, copied);
            if (!Matches(copied, obb)) throw new IOException("The copied Android expansion failed its checksum check.");
        }

        progress?.Report(new ProgressLine("Building offline APK", 1, 4));
        string unsigned = Path.Combine(staging, "unsigned.apk");
        var patch = IlPatcherConnection.RunAndroid(Path.Combine(source, "base.apk"), unsigned, embedExpansion ? expansion : null);
        if (patch.ExitCode != 0 || !File.Exists(unsigned))
            throw new IOException("The Android patch failed. " + (patch.Problem ?? patch.Text.Trim()));

        int textures = 0;
        if (applyWorkspace is not null)
        {
            progress?.Report(new ProgressLine("Applying Android texture edits", 1, 4));
            textures = applyWorkspace(unsigned, staging);
        }
        SignExport(args, staging, unsigned, zipalign, apksigner, progress, signingPassword, privateKeyPassword);
        return textures;
    }

    private static void SignExport(AndroidExportArguments args, string staging, string unsigned, string zipalign, string apksigner,
        IProgress<ProgressLine>? progress, string signingPassword, string? privateKeyPassword)
    {
        progress?.Report(new ProgressLine("Aligning and signing APK", 2, 4));
        string aligned = Path.Combine(staging, "aligned.apk");
        string signed = Path.Combine(staging, FinalApk);
        RunSdk(zipalign, "-p", "4", unsigned, aligned);
        var credentials = (Store: signingPassword, Key: string.IsNullOrEmpty(privateKeyPassword) ? signingPassword : privateKeyPassword);
        ExecuteSdk(args.JavaPath!, credentials, ["-jar", apksigner, "sign", "--v4-signing-enabled", "false", "--ks", args.KeyStorePath!,
            "--ks-key-alias", args.KeyAlias!, "--ks-pass", "env:" + StorePassword, "--key-pass", "env:" + KeyPassword, "--out", signed, aligned]);

        progress?.Report(new ProgressLine("Verifying signed APK", 3, 4));
        RunSdk(args.JavaPath!, "-jar", apksigner, "verify", signed);
        RunSdk(zipalign, "-c", "-p", "4", signed);
        File.Delete(unsigned);
        File.Delete(aligned);
    }

    private static bool Matches(string path, AndroidBuildFile file) =>
        FileSystemConnection.SizeOf(path) == file.Size &&
        string.Equals(FileSystemConnection.Sha256OfFile(path), file.Sha256, StringComparison.OrdinalIgnoreCase);

    private static void RunSdk(string program, params string[] arguments)
        => ExecuteSdk(program, null, arguments);

    private static void ExecuteSdk(string program, (string Store, string Key)? credentials, IReadOnlyList<string> arguments)
    {
        var start = new ProcessStartInfo(Path.GetFullPath(program))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.Environment.Remove(StorePassword);
        start.Environment.Remove(KeyPassword);
        if (credentials is { } passwords)
        {
            start.Environment[StorePassword] = passwords.Store;
            start.Environment[KeyPassword] = passwords.Key;
        }
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using var child = Process.Start(start) ?? throw new IOException("The Android SDK tool could not start.");
        using var job = ProcessJobConnection.TieToLauncher(child);
        var output = child.StandardOutput.ReadToEndAsync();
        var error = child.StandardError.ReadToEndAsync();
        if (!child.WaitForExit((int)SdkToolLimit.TotalMilliseconds))
        {
            child.Kill(entireProcessTree: true);
            throw new IOException("The Android SDK tool took too long to finish.");
        }
        if (child.ExitCode != 0)
            throw new IOException($"The Android SDK tool exited with code {child.ExitCode}. {(error.Result + output.Result).Trim()}");
    }

    private static void DeleteStaging(string staging)
    {
        try { Directory.Delete(staging, recursive: true); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        { DataFolderConnection.AppendLogLine($"AndroidExport could not remove its staging folder {staging}: {failure.Message}"); }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // AndroidExportActions calls Write with the validated library entry under its lock.
}
