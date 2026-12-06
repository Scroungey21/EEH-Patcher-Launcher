// FILE: launcher/App/Screens/GameFilesScreen.axaml.cs
// WHAT: The Game files screen's behaviour: shows the detected install, its engine line and the offline patch state handed in by the stage; runs Check files off the UI thread with live progress, a Cancel, and a plain result announced to screen readers; lets the user choose the game folder (stored by InstallActions.Remember); offers Steam's Verify integrity only for a Steam-library install.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/GameFilesScreen.axaml, launcher/App/Design/Spring.cs, launcher/Core/Actions/InstallActions.cs, launcher/Core/Actions/PatchActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/InstallSource.cs, launcher/Core/Shapes/FileCheckResult.cs, launcher/Core/Shapes/FileDifference.cs, launcher/Core/Shapes/FileDifferenceKind.cs, launcher/Core/Shapes/PatchCounts.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/PatchStatus.cs, launcher/Core/Shapes/ProgressLine.cs
// EDIT HERE: the sentences are the constants in SETUP and the small text functions below them; Phase 2 enables Verify, Repair and Remove patch and fills Roll back.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;

namespace EEH.Launcher.Screens;

public partial class GameFilesScreen : UserControl
{
    private const string MonoClass = "mono";
    private const string ItemClass = "item";
    private const string NotChecked = "Not checked in this session";
    private const string ChooseFirst = "Choose the game folder first.";
    private const string PickerTitle = "Choose the game folder (the one that holds epic.exe and epic_Data)";
    private const string VolatileNote = " The game's own log changed, as it does at every start.";
    private const string CheckLabel = "Check files";
    private const string CancelLabel = "Cancel";
    private const string StoppingLine = "Stopping after the current file";
    private const int ShortHash = 16;
    private static readonly string[] ToneClasses = ["ok", "warn", "bad"];

    private readonly Spring bar;
    private readonly ScaleTransform barScale;
    private Install? install;
    private bool checking;
    private CancellationTokenSource? stopping;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public GameFilesScreen()
    {
        InitializeComponent();
        barScale = (ScaleTransform)CheckBar.RenderTransform!;
        bar = new Spring(CheckBar, 0, scale => barScale.ScaleX = scale);
        ChangeButton.Click += OnChangeClick;
        CheckButton.Click += async (_, _) => await CheckOrCancelAsync();
        SteamVerifyButton.Click += OnSteamVerifyClick;
        Show(null);
    }

    // Raised after the user chose a folder that holds the game and it was stored as the last used folder; the stage then re-reads the patch state.
    public event EventHandler<Install>? InstallChanged;

    // Check files itself; a test replaces it with a stub. Runs on a worker thread; Cancel cancels the token.
    public Func<string, IProgress<ProgressLine>, CancellationToken, ActionResult> CheckFilesAction { get; set; } = InstallActions.CheckFiles;

    public Install? CurrentInstall => install;

    public bool IsChecking => checking;

    // The state words the concept uses; Home's chip shows the same ones. PatchedOutdated covers an earlier build and a staged build whose run is not proved.
    public static string TitleOf(PatchState state) => state switch
    {
        PatchState.PatchedVerified => "Applied and verified",
        PatchState.PatchedOutdated => "Applied, not verified",
        PatchState.Original => "Not applied",
        PatchState.Modified => "Changed outside the launcher",
        _ => "Not found",
    };

    // null while the stage runs patch-state; otherwise its result (a failure is a detect failure, its message shown in the install row).
    public void Show(ActionResult? inspection)
    {
        install = inspection?.Ok == true ? inspection.Data?.GetValueOrDefault(InstallActions.InstallKey) as Install : null;
        var patch = install is null ? null : inspection!.Data?.GetValueOrDefault(PatchActions.PatchKey) as PatchStatus;
        ShowInstall(inspection, install);
        ShowPatch(patch, inspection is null);
        CheckButton.IsEnabled = install is not null || checking;
        if (!checking)
        {
            CheckStatus.Text = install is null && inspection is not null ? ChooseFirst : NotChecked;
            bar.Jump(0);
            ClearDifferences();
        }
    }

    private void ShowInstall(ActionResult? inspection, Install? found)
    {
        InstallTitle.Text = found is not null ? "Install found" : inspection is null ? "Looking for the install" : "Game not found";
        InstallLine.Text = found?.Folder ?? inspection?.Error?.Message ?? string.Empty;
        InstallLine.Classes.Set(MonoClass, found is not null);
        SetTone(InstallIcon, found is not null ? "ok" : inspection is null ? null : "warn");
        ChangeButton.Content = found is null ? "Choose folder" : "Change";
        AutomationProperties.SetName(ChangeButton, found is null ? "Choose the game folder" : "Change the game folder");
        EngineItem.IsVisible = found is not null;
        EngineLine.Text = found is null ? string.Empty : EngineText(found);
        SteamVerifyButton.IsVisible = found?.Source == InstallSource.SteamLibrary;
        SteamVerifyWarning.IsVisible = SteamVerifyButton.IsVisible;
    }

    // "Unity 4.6.3f1, 32-bit"; a part that could not be read is left out.
    public static string EngineText(Install found)
    {
        var parts = new List<string>();
        if (found.EngineVersion is not null)
        {
            parts.Add($"Unity {found.EngineVersion}");
        }
        if (found.ExecutableBits is int bits)
        {
            parts.Add($"{bits}-bit");
        }
        return parts.Count == 0 ? "The engine version could not be read." : string.Join(", ", parts);
    }

    private void ShowPatch(PatchStatus? patch, bool loading)
    {
        PatchTitle.Text = patch is not null ? TitleOf(patch.State) : loading ? "Checking" : "Not checked";
        PatchHashes.Text = patch is null ? string.Empty : HashLine(patch);
        PatchHashes.IsVisible = patch is not null;
        PatchReason.Text = patch?.Reason ?? (loading ? "Reading the patch state." : "Choose the game folder to check the offline patch.");
        PatchSummary.Text = patch?.Counts is PatchCounts counts ? CountsText(counts) : string.Empty;
        SetTone(PatchIcon, patch?.State switch
        {
            PatchState.PatchedVerified => "ok",
            PatchState.Modified => "bad",
            null => null,
            _ => "warn",
        });
    }

    // "Assembly-CSharp 7dea6f83b04b54eb   EEHOffline c445e6ed772199d7": the first 16 hex digits in lower case, as the concept shows them.
    public static string HashLine(PatchStatus patch)
    {
        static string Short(string? hash) => hash is null ? "missing" : hash[..Math.Min(ShortHash, hash.Length)].ToLowerInvariant();
        return $"Assembly-CSharp {Short(patch.LiveSha256)}   EEHOffline {Short(patch.HelperSha256)}";
    }

    // "82 patches: 81 change the game, 1 has no effect (ISS-003)", singular and plural right; failed patches are named when there are any.
    public static string CountsText(PatchCounts counts)
    {
        string text = $"{counts.Total} patches: {counts.Applied} {(counts.Applied == 1 ? "changes" : "change")} the game";
        if (counts.NoOp > 0)
        {
            text += $", {counts.NoOp} {(counts.NoOp == 1 ? "has" : "have")} no effect (ISS-003)";
        }
        return counts.Failed > 0 ? $"{text}, {counts.Failed} failed" : text;
    }

    private static void SetTone(Border icon, string? tone)
    {
        foreach (string name in ToneClasses)
        {
            icon.Classes.Set(name, name == tone);
        }
    }

    // The one button: Check files when idle, Cancel while a check runs.
    public async Task CheckOrCancelAsync()
    {
        if (checking)
        {
            stopping?.Cancel();
            Announce(StoppingLine);
            return;
        }
        await CheckFilesAsync();
    }

    // Hashes the baseline's files on a worker thread; progress arrives on the UI thread (Progress<T> posts to it). Always the known folder, never a search.
    // A result for a folder that is no longer the shown install (the stage re-read the install meanwhile) is dropped.
    public async Task CheckFilesAsync()
    {
        if (install is null || checking)
        {
            return;
        }
        using var cancel = new CancellationTokenSource();
        stopping = cancel;
        SetChecking(true);
        ClearDifferences();
        bar.Jump(0);
        Announce("Hashing game files");
        var progress = new Progress<ProgressLine>(ShowProgress);
        string folder = install.Folder;
        Func<string, IProgress<ProgressLine>, CancellationToken, ActionResult> check = CheckFilesAction;
        ActionResult result = await Task.Run(() => Guarded(() => check(folder, progress, cancel.Token)));
        stopping = null;
        SetChecking(false);
        if (install?.Folder == folder)
        {
            ShowCheckResult(result);
        }
    }

    // Each file's count is shown without being announced (the status line is a live region only for the start and the result).
    public void ShowProgress(ProgressLine line)
    {
        if (!checking || line.Total <= 0 || stopping?.IsCancellationRequested == true)
        {
            return;
        }
        bar.To((double)line.Done / line.Total);
        AutomationProperties.SetLiveSetting(CheckStatus, AutomationLiveSetting.Off);
        CheckStatus.Text = line.Done < line.Total
            ? $"Hashing game files: {line.Done} of {line.Total}"
            : "Comparing with the baseline manifest";
    }

    // Sets the status line as a polite live region, so a screen reader reads it once (the concept's aria-live="polite").
    private void Announce(string sentence)
    {
        AutomationProperties.SetLiveSetting(CheckStatus, AutomationLiveSetting.Polite);
        CheckStatus.Text = sentence;
    }

    private void SetChecking(bool running)
    {
        checking = running;
        CheckButton.IsEnabled = running || install is not null;
        CheckButton.Content = running ? CancelLabel : CheckLabel;
        AutomationProperties.SetName(CheckButton, running ? "Cancel the file check" : CheckLabel);
        ChangeButton.IsEnabled = !running;
    }

    private void ShowCheckResult(ActionResult result)
    {
        if (!result.Ok || result.Data?.GetValueOrDefault(InstallActions.FilesKey) is not FileCheckResult files)
        {
            bar.To(0);
            Announce(result.Error?.Message ?? "Check files returned no result.");
            return;
        }
        bar.To(1);
        Announce(ResultSentence(files));
        foreach (FileDifference difference in files.Unexpected)
        {
            CheckItems.Children.Add(DifferenceRow(difference));
        }
    }

    // The plain result: how many files were checked and what differs, from the real lists.
    public static string ResultSentence(FileCheckResult files)
    {
        if (files.Unexpected.Count > 0)
        {
            return files.Unexpected.Count == 1
                ? "1 file changed that nothing should change:"
                : $"{files.Unexpected.Count} files changed that nothing should change:";
        }
        string checkedAll = $"All {files.Checked} files checked against the restoration baseline.";
        if (files.Expected.Count > 0)
        {
            return checkedAll + " Only files owned by the patch differ." + (files.Volatile.Count > 0 ? VolatileNote : string.Empty);
        }
        return checkedAll + (files.Volatile.Count > 0 ? VolatileNote : " None of them differ.");
    }

    // The badge word of each kind: a file that is there but locked or denied is "could not be read", never "missing".
    public static string BadgeOf(FileDifferenceKind kind) => kind switch
    {
        FileDifferenceKind.Missing => "missing",
        FileDifferenceKind.Unreadable => "could not be read",
        _ => "changed",
    };

    private static Border DifferenceRow(FileDifference difference)
    {
        var badge = new Border { Child = new TextBlock { Text = BadgeOf(difference.Kind) } };
        badge.Classes.AddRange(["badge", difference.Kind == FileDifferenceKind.Missing ? "bad" : "warn"]);
        DockPanel.SetDock(badge, Dock.Right);
        var path = new TextBlock { Text = difference.Path, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 12, 0) };
        path.Classes.AddRange(["item-sub", MonoClass]);
        var row = new Border { Child = new DockPanel { Children = { badge, path } } };
        row.Classes.Add(ItemClass);
        return row;
    }

    // Keeps the first row (the progress row); removes the list of a previous check.
    private void ClearDifferences()
    {
        while (CheckItems.Children.Count > 1)
        {
            CheckItems.Children.RemoveAt(CheckItems.Children.Count - 1);
        }
    }

    private static ActionResult Guarded(Func<ActionResult> run)
    {
        try
        {
            return run();
        }
        catch (Exception problem)
        {
            return ActionResult.Failure(ErrorCode.Internal, $"Check files stopped: {problem.Message}");
        }
    }

    // The folder picker, then InstallActions.Remember on a worker thread (it checks the folder, then stores it in the data folder's settings.json).
    private async void OnChangeClick(object? sender, RoutedEventArgs arguments)
    {
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null || checking)
        {
            return;
        }
        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = PickerTitle, AllowMultiple = false });
        string? path = folders.Count == 0 ? null : folders[0].TryGetLocalPath();
        if (path is null)
        {
            return;
        }
        ChangeButton.IsEnabled = false;
        ActionResult remembered = await Task.Run(() => Guarded(() => InstallActions.Remember(path)));
        ChangeButton.IsEnabled = true;
        if (!remembered.Ok || remembered.Data?.GetValueOrDefault(InstallActions.InstallKey) is not Install chosen)
        {
            InstallLine.Classes.Set(MonoClass, false);
            InstallLine.Text = remembered.Error?.Message ?? "The folder could not be used.";
            return;
        }
        InstallChanged?.Invoke(this, chosen);
    }

    private async void OnSteamVerifyClick(object? sender, RoutedEventArgs arguments)
    {
        ActionResult opened = await Task.Run(InstallActions.OpenSteamVerify);
        Announce(opened.Ok ? "Steam is verifying the game files; its own window shows the result." : opened.Error!.Message);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: the stage, launcher/App/MainWindow.axaml.cs, hosts this screen and calls Show)
}
