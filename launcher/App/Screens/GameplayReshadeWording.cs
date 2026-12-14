// FILE: launcher/App/Screens/GameplayReshadeWording.cs
// WHAT: The pure sentences of the ReShade row on the Gameplay and graphics screen (2026-12-13, the optional ReShade add-on): the row's title and line per owner (not installed: "Install ReShade (optional)", a separate add-on that changes how the game looks, not part of the restoration; installed by the launcher, with its version and an available update; installed by you, left alone), the buttons and their screen-reader names, the confirmation sheets (sources, approximate size and limit, "not affiliated", no list of file fingerprints), the progress lines and the toasts.
// ROLE: Screens
// TALKS TO: launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/ReshadeOwner.cs, launcher/Core/Shapes/ReshadePreview.cs, launcher/Core/Shapes/ReshadeStatus.cs, launcher/Core/Shapes/ReshadeState.cs
// EDIT HERE: every sentence is a constant in SETUP or a short function below.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using EEH.Core.Shapes;

namespace EEH.Launcher.Screens;

public static class GameplayReshadeWording
{
    public const string InstallTitle = "Install ReShade (optional)";
    public const string InstallLine = "A separate add-on by crosire that changes how the game looks; it is not part of the restoration. Nothing is downloaded until you press Install; Play works the same without it.";
    public const string InstallLabel = "Install";
    public const string InstallName = "Install ReShade";
    public const string UpdateName = "Update ReShade";
    public const string CheckLabel = "Check for update";
    public const string CheckName = "Check for a ReShade update";
    public const string RemoveLabel = "Remove";
    public const string RemoveName = "Remove ReShade";
    public const string ManageLabel = "Let the launcher manage ReShade";
    public const string StopLabel = "Stop";
    public const string StopName = "Stop the ReShade download";
    public const string UserLine = "The launcher leaves your ReShade alone. Let the launcher manage it to get updates; your files are backed up first.";
    public const string ConflictLine = "The game folder holds both d3d9.dll and the launcher's switched-off copy of it; remove one of them by hand before installing or updating.";
    public const string InterruptedLine = "An earlier ReShade install or remove was interrupted; the next ReShade action puts the game folder back first.";
    public const string NoStatusLine = "Choose the game folder in Game files to see ReShade.";
    public const string InstallSheetTitle = "Install ReShade?";
    public const string UpdateSheetTitle = "Update ReShade?";
    public const string ManageSheetTitle = "Let the launcher manage ReShade?";
    public const string RemoveSheetTitle = "Remove ReShade?";
    public const string RemoveBody = "The launcher deletes the ReShade files it installed and you have not changed (d3d9.dll, ReShade.ini, the shaders). A file you changed is left and named. If the launcher took over your own ReShade, your own d3d9.dll is put back.";
    public const string CheckingLine = "Checking reshade.me and GitHub for the newest ReShade";
    public const string WritingLine = "Writing ReShade into the game folder";
    public const string RemovingLine = "Removing ReShade";
    public const string InstalledToast = "ReShade installed and switched on for this profile";
    public const string UpdatedToast = "ReShade updated";
    public const string UpToDateLine = "ReShade is already the newest version.";
    public const string ManagedToast = "The launcher now manages ReShade; your files are in the data folder's backups\\reshade-adopted";
    public const string RemovedToast = "ReShade removed";
    public const string StoppedLine = "The download was stopped. Nothing was changed in the game folder.";
    public const string NoResult = "The ReShade action returned no result.";
    // The approximate size comes from general knowledge of the official setup and the slim shaders branch, not from a measured download.
    private const string SizeNote = "Usually a few megabytes in all; the launcher stops at {0} MiB for the setup and {1} MiB for the shaders.";
    private const string SheetBody = "Downloads the official ReShade setup from {0} and takes the 32-bit ReShade32.dll out of it as d3d9.dll, then the standard shaders from {1}. {2} It writes d3d9.dll, a minimal ReShade.ini (only if there is none) and reshade-shaders\\ in the game folder, never over a file it did not write. {3} {4}";
    private const string ManageBody = "Your d3d9.dll, ReShade.ini, ReShadePreset.ini and reshade-shaders\\ are copied to the launcher's backups first. Then only d3d9.dll is replaced and missing shaders are added; your settings, presets and shaders stay. Remove puts your d3d9.dll back. ";
    private const string ProgressDownloading = "Downloading ReShade: {0:0.0} MiB";
    private const string ProgressExtracting = "Unpacking the shaders: {0} of {1}";
    private const string ProgressWriting = "Writing ReShade into the game folder: {0} files";
    private const string KeptNote = " Left as they are: {0}.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The row's title: the install offer, or "ReShade <version>, installed by the launcher" / "by you".
    public static string TitleOf(ReshadeStatus? status) => status?.Owner switch
    {
        ReshadeOwner.Launcher => $"ReShade {status.Version}, installed by the launcher",
        ReshadeOwner.User => status.Version is null ? "ReShade, installed by you" : $"ReShade {status.Version}, installed by you",
        _ => InstallTitle,
    };

    // The row's line: an interrupted operation or a conflict first, then per owner.
    public static string LineOf(ReshadeStatus? status)
    {
        if (status is null)
        {
            return NoStatusLine;
        }
        if (status.Interrupted || status.State == ReshadeState.Conflict)
        {
            return status.Interrupted ? InterruptedLine : ConflictLine;
        }
        return status.Owner switch
        {
            ReshadeOwner.Launcher => LauncherLine(status),
            ReshadeOwner.User => UserLine,
            _ => InstallLine,
        };
    }

    // "ReShade x.y.z is available" with Update, else when it was last checked and whether files changed.
    private static string LauncherLine(ReshadeStatus status)
    {
        string changed = status.Changed.Count == 0 ? string.Empty : $" You changed {status.Changed.Count} of its files; Update and Remove leave them.";
        if (status.UpdateAvailable && status.Latest is not null)
        {
            return $"ReShade {status.Latest.Version} is available.{changed}";
        }
        string check = status.UpdateCheck ? "Checked for updates once a day at start." : "Automatic update check is off in Settings.";
        return $"From reshade.me and github.com/crosire/reshade-shaders. {check}{changed}";
    }

    public static string UpdateLabel(ReshadeStatus status) => status.Latest is null ? "Update" : $"Update to {status.Latest.Version}";

    // The confirmation sheet's body from the preview: sources, size, the two notices; adopt says what is backed up first.
    public static string SheetBodyOf(ReshadePreview preview, bool manage)
    {
        string size = string.Format(CultureInfo.InvariantCulture, SizeNote, preview.SetupLimitBytes / (1024 * 1024), preview.ShadersLimitBytes / (1024 * 1024));
        string body = string.Format(CultureInfo.InvariantCulture, SheetBody, preview.SetupSource, preview.ShadersSource, size, preview.Affiliation, preview.Checksums);
        return manage ? ManageBody + body : body;
    }

    public static string SheetTitleOf(string operation) => operation switch
    {
        "update" => UpdateSheetTitle,
        "adopt" => ManageSheetTitle,
        _ => InstallSheetTitle,
    };

    public static string ConfirmWordOf(string operation) => operation switch
    {
        "update" => "Download and update",
        "adopt" => "Back up and manage",
        _ => "Download and install",
    };

    // One progress line from the core: downloading in MiB received, extracting n of m, writing n files.
    public static string ProgressOf(ProgressLine line) => line.Step switch
    {
        "downloading" => string.Format(CultureInfo.InvariantCulture, ProgressDownloading, line.Done / 1024.0),
        "extracting" => string.Format(CultureInfo.InvariantCulture, ProgressExtracting, line.Done, line.Total),
        "writing" => string.Format(CultureInfo.InvariantCulture, ProgressWriting, line.Total),
        _ => CheckingLine,
    };

    // The status line after an action: the refusal's own message, or the files left as they were (empty when none).
    public static string OutcomeOf(ActionResult result, IReadOnlyList<string>? kept) => !result.Ok ? result.Error?.Message ?? NoResult
        : kept is { Count: > 0 } ? string.Format(CultureInfo.InvariantCulture, KeptNote, string.Join(", ", kept)).TrimStart() : string.Empty;

    public static string ToastOf(string operation) => operation switch
    {
        "update" => UpdatedToast,
        "adopt" => ManagedToast,
        "remove" => RemovedToast,
        _ => InstalledToast,
    };

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/App/Screens/GameplayReshadeSection.axaml.cs calls these)
}
