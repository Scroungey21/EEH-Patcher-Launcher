// FILE: launcher/Core/Actions/SdkActions.cs
// WHAT: Builds the five SDK status rows and keeps explicit paths authoritative.
// ROLE: Actions
// TALKS TO: launcher/Core/Actions/AndroidPhoneActions.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Connections/SdkProbeConnection.cs, launcher/Core/Shapes/SdkStatusArguments.cs, launcher/Core/Shapes/SdkTool.cs, launcher/Core/Shapes/SdkToolOrigin.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

internal static class SdkActions
{
    private const string UnityId = "unity-editor";
    private const string UnityName = "Unity 4.6.3f1 editor";
    private const string JavaId = "java";
    private const string JavaName = "Java";
    private const string AndroidId = "android-sdk";
    private const string AndroidName = "Android SDK";
    private const string ApktoolId = "apktool";
    private const string ApktoolName = "apktool";
    private const string UnityVersionPrefix = "4.6.3";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static IReadOnlyList<SdkTool> Find(SdkStatusArguments arguments)
    {
        SdkTool java = Java(arguments.JavaHome);
        return [Unity(arguments.UnityEditor), java, Android(arguments.AndroidSdk),
            AndroidPhoneActions.FindAdb(arguments.Adb), Apktool(arguments.Apktool, java.Found)];
    }

    private static SdkTool Unity(string? argument)
    {
        var automatic = Tag(OperatingSystem.IsWindows() ? SdkProbeConnection.UnityRegistry() : [], SdkToolOrigin.WindowsRegistry)
            .Concat(Tag(SdkProbeConnection.UnityKnownFolders(), SdkToolOrigin.KnownFolder));
        var found = Candidates(argument, automatic).Select(candidate => UnityAt(candidate.Path, candidate.Origin))
            .OfType<SdkTool>().ToArray();
        return found.FirstOrDefault(tool => tool.Version?.StartsWith(UnityVersionPrefix, StringComparison.Ordinal) == true)
            ?? found.FirstOrDefault() ?? Missing(UnityId, UnityName, "Needed only to rebuild asset bundles.");
    }

    private static SdkTool? UnityAt(string path, SdkToolOrigin origin)
    {
        string editor = SdkProbeConnection.Extension(path)?.Equals(".exe", StringComparison.OrdinalIgnoreCase) == true
            ? path : SdkProbeConnection.Join(path, "Unity.exe");
        if (!FileSystemConnection.Exists(editor))
        {
            editor = SdkProbeConnection.Join(path, "Editor", "Unity.exe");
        }
        if (!FileSystemConnection.Exists(editor))
        {
            return null;
        }
        string? version = SdkProbeConnection.VersionOf(editor);
        string? note = version?.StartsWith(UnityVersionPrefix, StringComparison.Ordinal) == true ? null
            : $"Unity {version ?? "(version unknown)"} found. This game was built with 4.6.3f1.";
        return new SdkTool(UnityId, UnityName, true, editor, version, origin, note);
    }

    private static SdkTool Java(string? argument)
    {
        var onPath = SdkProbeConnection.OnPath("java.exe")
            .Select(path => SdkProbeConnection.Parent(SdkProbeConnection.Parent(path) ?? path)).OfType<string>();
        var automatic = EnvironmentPath("JAVA_HOME").Concat(Tag(onPath, SdkToolOrigin.Path))
            .Concat(Tag(OperatingSystem.IsWindows() ? SdkProbeConnection.JavaRegistry() : [], SdkToolOrigin.WindowsRegistry));
        return Candidates(argument, automatic).Select(candidate => JavaAt(candidate.Path, candidate.Origin)).OfType<SdkTool>().FirstOrDefault()
            ?? Missing(JavaId, JavaName, "Needed by apktool.");
    }

    private static SdkTool? JavaAt(string path, SdkToolOrigin origin)
    {
        string program = SdkProbeConnection.Join(path, "bin", "java.exe");
        if (!FileSystemConnection.Exists(program))
        {
            return null;
        }
        string? version = SdkProbeConnection.Property(SdkProbeConnection.Join(path, "release"), "JAVA_VERSION")
            ?? SdkProbeConnection.VersionOf(program);
        return new SdkTool(JavaId, JavaName, true, program, version, origin);
    }

    private static SdkTool Android(string? argument)
    {
        var automatic = EnvironmentPath("ANDROID_HOME").Concat(EnvironmentPath("ANDROID_SDK_ROOT"))
            .Concat(Tag(OperatingSystem.IsWindows() ? SdkProbeConnection.AndroidRegistry() : [], SdkToolOrigin.WindowsRegistry))
            .Append((SdkProbeConnection.AndroidKnownFolder(), SdkToolOrigin.KnownFolder));
        return Candidates(argument, automatic).Select(candidate => AndroidAt(candidate.Path, candidate.Origin)).OfType<SdkTool>().FirstOrDefault()
            ?? Missing(AndroidId, AndroidName, "Needed to rebuild the Android package.");
    }

    private static SdkTool? AndroidAt(string path, SdkToolOrigin origin)
    {
        string[] markers = ["platform-tools", "build-tools", "cmdline-tools", "platforms"];
        if (!markers.Any(name => FileSystemConnection.FolderExists(SdkProbeConnection.Join(path, name))))
        {
            return null;
        }
        var tools = FileSystemConnection.FolderNames(SdkProbeConnection.Join(path, "build-tools"));
        var platforms = FileSystemConnection.FolderNames(SdkProbeConnection.Join(path, "platforms"));
        string? tool = tools.Select(name => Version.TryParse(name, out Version? version) ? version : null).OfType<Version>().Max()?.ToString();
        int platform = platforms.Where(name => name.StartsWith("android-", StringComparison.Ordinal))
            .Select(name => int.TryParse(name.AsSpan(8), out int version) ? version : 0).DefaultIfEmpty().Max();
        string? commandLine = SdkProbeConnection.Property(SdkProbeConnection.Join(path, "cmdline-tools", "latest", "source.properties"), "Pkg.Revision");
        string versionLine = string.Join(", ", new[]
        {
            tool is null ? null : $"build-tools {tool}", platform == 0 ? null : $"platform android-{platform}",
            commandLine is null ? null : $"cmdline-tools {commandLine}",
        }.OfType<string>());
        return new SdkTool(AndroidId, AndroidName, true, path, versionLine.Length == 0 ? null : versionLine, origin);
    }

    private static SdkTool Apktool(string? argument, bool javaFound)
    {
        var automatic = Tag(SdkProbeConnection.OnPath("apktool.bat", "apktool.cmd", "apktool.jar"), SdkToolOrigin.Path);
        return Candidates(argument, automatic).Select(candidate => ApktoolAt(candidate.Path, candidate.Origin, javaFound))
            .OfType<SdkTool>().FirstOrDefault() ?? Missing(ApktoolId, ApktoolName, "Unpacks the Android package and needs Java.");
    }

    private static SdkTool? ApktoolAt(string path, SdkToolOrigin origin, bool javaFound)
    {
        if (!FileSystemConnection.Exists(path))
        {
            return null;
        }
        string jar = SdkProbeConnection.Extension(path)?.Equals(".jar", StringComparison.OrdinalIgnoreCase) == true
            ? path : SdkProbeConnection.Join(SdkProbeConnection.Parent(path)!, "apktool.jar");
        if (!FileSystemConnection.Exists(jar))
        {
            return null;
        }
        string name = SdkProbeConnection.Name(jar);
        string? version = name.StartsWith("apktool_", StringComparison.OrdinalIgnoreCase) ? name[8..]
            : SdkProbeConnection.JarVersion(jar);
        return new SdkTool(ApktoolId, ApktoolName, true, jar, version ?? "Version unknown", origin,
            javaFound ? null : "Needs Java.");
    }

    private static IEnumerable<(string Path, SdkToolOrigin Origin)> EnvironmentPath(string variable) =>
        Tag(SdkProbeConnection.FromEnvironment(variable), SdkToolOrigin.EnvironmentVariable);

    private static IEnumerable<(string Path, SdkToolOrigin Origin)> Tag(IEnumerable<string> paths, SdkToolOrigin origin) =>
        paths.Select(path => (path, origin));

    private static IEnumerable<(string Path, SdkToolOrigin Origin)> Candidates(string? argument,
        IEnumerable<(string Path, SdkToolOrigin Origin)> automatic)
    {
        var paths = argument is null ? automatic : Tag([argument], SdkToolOrigin.Argument);
        foreach (var (path, origin) in paths)
        {
            if (SdkProbeConnection.Full(path) is { } full)
            {
                yield return (full, origin);
            }
        }
    }

    private static SdkTool Missing(string id, string name, string purpose) => new(id, name, false, Note: $"Not found. {purpose}");

    // ===== 3. RUN: what executes when this file is used =====
    // Read on demand by Tools and the CLI.
}
