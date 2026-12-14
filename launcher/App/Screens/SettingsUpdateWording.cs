// FILE: launcher/App/Screens/SettingsUpdateWording.cs
// WHAT: Every sentence of the launcher's own update row in Settings and of Home's "Launcher <version> is available" button (2026-12-13): the row's title and line for each status (up to date, a newer release, not installed from a release ZIP, the last swap's outcome, an interrupted swap), the button labels and accessible names, the progress lines of a download, the sheet before "Download and restart" and "Go back", and the switch's two lines. Pure text; no colours.
// ROLE: Screens
// TALKS TO: launcher/Core/Shapes/LauncherUpdateStatus.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Actions/LauncherDownloadActions.cs, launcher/Core/Actions/LauncherUpdateActions.cs, launcher/Core/Actions/HealthActions.cs
// EDIT HERE: change a sentence here; launcher/App/Screens/SettingsUpdateSection.axaml.cs uses them.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using EEH.Core.Actions;
using EEH.Core.Shapes;

namespace EEH.Launcher.Screens;

public static class SettingsUpdateWording
{
    public const string SwitchName = "Check for launcher updates";
    public const string SwitchOnLine = "Once a day at start the launcher asks GitHub whether a newer launcher was released.";
    public const string AutoName = "Install launcher updates automatically";
    public const string AutoOnLine = "A newer launcher found at start is downloaded, checked and installed when you close the launcher; the old version is kept so you can go back once.";
    public const string AutoOffLine = "A newer launcher is only shown; Download and restart installs it.";
    public const string SwitchOffLine = "The launcher checks for its own updates only when you press Check now.";
    public const string CheckLabel = "Check now";
    public const string CheckName = "Check now for a launcher update";
    public const string DownloadLabel = "Download and restart";
    public const string PageLabel = "Open release page";
    public const string PageName = "Open the launcher's release page in the browser";
    public const string StopLabel = "Stop";
    public const string StopName = "Stop the launcher download";
    public const string CheckingLine = "Asking GitHub for the newest launcher release...";
    public const string UpToDateLine = "This launcher is the newest release.";
    public const string NoReleaseLine = "No launcher release was found on GitHub yet.";
    public const string RestartingLine = "Closing the launcher to swap its files; it starts again by itself.";
    public const string NoResult = "The launcher could not read its update status.";
    public const string SheetTitle = "Update the launcher?";
    public const string BackSheetTitle = "Go back to the older launcher?";
    private const string TitleText = "Launcher {0}";
    private const string AvailableText = "Launcher {0} is available";
    private const string AvailableLine = "Download and restart replaces only the launcher's own files; the game, your saves and your settings stay. The old version is kept so you can go back once.";
    private const string UnmanagedLine = "This launcher was built from source, not installed from a release ZIP, so it does not replace its own files. Get release {0} from the release page.";
    private const string CurrentLine = "Up to date as far as the last check knows ({0}).";
    private const string NeverLine = "Not checked yet.";
    private const string InterruptedLine = "A launcher update was interrupted and could not be put back completely. Download the launcher again from its release page.";
    private const string ReadyLine = "Launcher {0} is downloaded and checked; it is installed when you close the launcher.";
    private const string FailedLine = "The last update did not complete: {0}";
    private const string DownloadText = "Downloading launcher {0}: {1:0.0} of {2:0.0} MB";
    private const string ExtractText = "Unpacking launcher files: {0} of {1}";
    private const string BackLabelText = "Go back to {0}";
    private const string SheetText = "The launcher downloads release {0} from GitHub (about {1:0} MB), checks it against the release's list of file fingerprints, closes, swaps its own files and starts again. The game, your saves and your settings are not touched. {2}";
    private const string BackSheetText = "The launcher closes, puts back version {0} that the last update kept, and starts again. The game, your saves and your settings are not touched.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string TitleOf(LauncherUpdateStatus? status) => status is null ? string.Format(CultureInfo.InvariantCulture, TitleText, HealthActions.CoreVersion)
        : status.UpdateAvailable ? AvailableOf(status.Latest!.Version) : string.Format(CultureInfo.InvariantCulture, TitleText, status.Version);

    // Home's button and the row's title when a newer release is known.
    public static string AvailableOf(string version) => string.Format(CultureInfo.InvariantCulture, AvailableText, version);

    public static string LineOf(LauncherUpdateStatus? status)
    {
        if (status is null)
        {
            return NoResult;
        }
        if (status.Interrupted)
        {
            return InterruptedLine;
        }
        if (status.LastSwap is { Ok: false, Problem: not null } failed && !status.UpdateAvailable)
        {
            return string.Format(CultureInfo.InvariantCulture, FailedLine, failed.Problem);
        }
        if (status.UpdateAvailable && status.Managed && status.AutoInstall && status.ReadyVersion == status.Latest?.Version)
        {
            return string.Format(CultureInfo.InvariantCulture, ReadyLine, status.ReadyVersion);
        }
        return status.UpdateAvailable ? (status.Managed ? AvailableLine : string.Format(CultureInfo.InvariantCulture, UnmanagedLine, status.Latest!.Version))
            : status.Latest is null ? NeverLine : string.Format(CultureInfo.InvariantCulture, CurrentLine, status.Latest.CheckedUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture));
    }

    public static string BackLabelOf(string version) => string.Format(CultureInfo.InvariantCulture, BackLabelText, version);

    public static string SheetBodyOf(LauncherUpdateStatus status) =>
        string.Format(CultureInfo.InvariantCulture, SheetText, status.Latest!.Version, Math.Max(1, status.Latest.ZipSize / 1_048_576.0), LauncherUpdateActions.Integrity);

    public static string BackSheetBodyOf(string version) => string.Format(CultureInfo.InvariantCulture, BackSheetText, version);

    // A progress line of update-download as one sentence.
    public static string ProgressOf(ProgressLine line, string version) => line.Step switch
    {
        LauncherDownloadActions.DownloadingStep => string.Format(CultureInfo.InvariantCulture, DownloadText, version, line.Done / 1024.0, Math.Max(line.Total, 1) / 1024.0),
        LauncherDownloadActions.ExtractingStep => string.Format(CultureInfo.InvariantCulture, ExtractText, line.Done + 1, line.Total),
        _ => CheckingLine,
    };

    // ===== 3. RUN: what executes when this file is used =====
    // (none: used by launcher/App/Screens/SettingsUpdateSection.axaml.cs and launcher/App/MainWindowWiring.cs)
}
