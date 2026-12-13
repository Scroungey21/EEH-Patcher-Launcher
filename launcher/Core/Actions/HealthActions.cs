// FILE: launcher/Core/Actions/HealthActions.cs
// WHAT: The Health action group; for now it holds the one action Phase 0 needs, reporting the core version.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/ActionResult.cs
// EDIT HERE: the version number itself is <Version> in launcher/Directory.Build.props (one version for every project since Phase 6, H9); the health checks of Phase 8 join this file.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Reflection;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

public static class HealthActions
{
    private const string VersionKey = "version";
    private const string UnknownVersion = "unknown";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The core version is the informational version stamped into this assembly at build time.
    public static ActionResult GetVersion()
    {
        var stamp = typeof(HealthActions).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
        string version = stamp?.InformationalVersion ?? UnknownVersion;
        return ActionResult.Success(new Dictionary<string, object?> { [VersionKey] = version });
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: actions run only when a screen or the CLI calls them)
}
