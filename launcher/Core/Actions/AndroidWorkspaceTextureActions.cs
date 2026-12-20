// FILE: launcher/Core/Actions/AndroidWorkspaceTextureActions.cs
// WHAT: Connects shared indexed texture edits to the Android APK's private staged containers.
// ROLE: Actions
// TALKS TO: launcher/Core/Actions/WorkspaceTextureActions.cs, launcher/Core/Connections/AndroidUnityAssetsConnection.cs, launcher/Core/Connections/ExtractOutputConnection.cs, launcher/Core/Connections/UnityWorkspaceConnection.cs, launcher/Core/Shapes/ExtractManifest.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

internal static class AndroidWorkspaceTextureActions
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static IReadOnlyList<WorkspaceTextureActions.Edit> ReadWorkspace(string workspace)
    {
        if (ExtractOutputConnection.FullFolder(workspace) is not string full)
        {
            throw new FormatException("Choose the absolute path to an Android Unity workspace.");
        }
        return ReadEdits(ExtractOutputConnection.FinalPath(full));
    }

    public static int ApplyEdits(IEnumerable<WorkspaceTextureActions.Edit> changes, string apk, string staging)
    {
        var edits = changes.GroupBy(item => item.Asset.Source, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        int applied = AndroidUnityAssetsConnection.ApplyEdits(apk, AndroidUnityAssetsConnection.SourceFolder(staging), edits.Keys,
            (folder, source) => WorkspaceTextureActions.ApplyContainer(folder, source, edits[source], "android",
                (offset, pixels) => AndroidUnityAssetsConnection.WriteImagePayload(folder, source, offset, pixels), default));
        return applied > 0 ? applied : throw new FormatException("The selected PNG edits do not change any stored texture pixels.");
    }

    public static IReadOnlyList<WorkspaceTextureActions.Edit> ReadEdits(string workspace, string? indexHash = null,
        IReadOnlyDictionary<string, string>? expectedPngs = null)
    {
        ExtractManifest? index = UnityWorkspaceConnection.ReadIndex(workspace, indexHash);
        return WorkspaceTextureActions.ReadIndexedEdits(workspace, index, "android", expectedPngs, null, default);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // AndroidExportActions applies the winning profile edits before signing.
}
