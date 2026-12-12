// FILE: launcher/Core/Actions/FlagFileActions.cs
// WHAT: The low half of the runtime-switch group (Phase 5, BUILD_PROMPT 7.7), internal with no CLI command of its own: the shipped switch catalogue (Patcher\flags.json) read now, and the write and delete of a game folder's eeh_flags.json that Play, flags-write and remove-patch use (the earlier bytes kept in backups\flags first, the write read back). It calls no other action file, so the actions that need it (FlagsActions, PatchActions, PlayActions, ProfilesActions, ProfileStoreActions, LaunchOptionsActions) form no cycle through it.
// ROLE: Actions
// TALKS TO: launcher/Core/Shapes/FlagCatalogue.cs, launcher/Core/Rules/FlagFileRules.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Connections/FlagFileConnection.cs, launcher/Core/Connections/IlPatcherConnection.cs
// EDIT HERE: the sentences are the constants in SETUP; the write order (read, keep the old bytes, write, read back) is WriteFile.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

internal static class FlagFileActions
{
    private const string UnreadableMessage = "{0} is there but cannot be read, so it was not replaced (see launcher.log). Close what holds it, or delete it, and try again.";
    private const string KeepMessage = "The earlier {0} could not be kept in {1}, so it was not replaced.";
    private const string WriteMessage = "{0} could not be written, or did not read back as written (see launcher.log).";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The shipped catalogue (Patcher\flags.json next to the launcher), read now; null when it is missing or does not read. Without it the launcher
    // cannot write a switch file, so Play and profile-create refuse (FLAGS_UNSUPPORTED) and the Gameplay rows stay locked.
    internal static FlagCatalogue? Catalogue() => FlagFileRules.ParseCatalogue(IlPatcherConnection.ReadCatalogueText());

    // Play's and flags-write's write (the caller holds the install's lock): null once the file holds exactly the map's bytes, else the sentence. The same
    // bytes already there are left alone; other earlier bytes are kept in backups\flags first (no write without the copy); the file is read back.
    internal static string? WriteFile(string installFolder, IReadOnlyDictionary<string, bool> flags, FlagCatalogue catalogue)
    {
        byte[] bytes = FlagFileRules.BytesOf(FlagFileRules.TextOf(flags, catalogue));
        string path = FlagFileConnection.PathOf(installFolder);
        (bool exists, byte[]? earlier) = FlagFileConnection.Read(installFolder);
        string? problem = exists && earlier is null ? string.Format(UnreadableMessage, path)
            : earlier is not null && earlier.AsSpan().SequenceEqual(bytes) ? null
            : earlier is not null && FlagFileConnection.KeepCopy(earlier) is null ? string.Format(KeepMessage, path, FlagFileConnection.BackupFolder)
            : FlagFileConnection.Write(installFolder, bytes) && FlagFileConnection.SameBytes(path, bytes) ? null
            : string.Format(WriteMessage, path);
        DataFolderConnection.AppendLogLine($"FlagFileActions.WriteFile: {path}: {(problem is null ? $"holds the map, sha256 {FlagFileRules.Sha256Of(bytes)}" : problem)}");
        return problem;
    }

    // remove-patch's delete (the caller holds the install's lock): true when the file is gone; an existing file is kept in backups\flags first (not
    // deleted without the copy; a file that cannot be read is deleted, as it can do nothing without the helper). False is logged; remove-patch turns it
    // into its warning.
    internal static bool DeleteFile(string installFolder)
    {
        (bool exists, byte[]? earlier) = FlagFileConnection.Read(installFolder);
        if (!exists)
        {
            return true;
        }
        if (earlier is not null && FlagFileConnection.KeepCopy(earlier) is null)
        {
            DataFolderConnection.AppendLogLine($"FlagFileActions.DeleteFile: {FlagFileConnection.PathOf(installFolder)} not deleted: no copy could be kept (it does nothing without the helper)");
            return false;
        }
        return FlagFileConnection.Delete(installFolder);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/FlagsActions.cs, launcher/Core/Actions/LaunchOptionsActions.cs, launcher/Core/Actions/PatchActions.cs, launcher/Core/Actions/PlayActions.cs, launcher/Core/Actions/ProfilesActions.cs, launcher/Core/Actions/ProfileStoreActions.cs)
}
