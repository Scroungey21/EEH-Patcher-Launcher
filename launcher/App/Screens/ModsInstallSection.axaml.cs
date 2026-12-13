// FILE: launcher/App/Screens/ModsInstallSection.axaml.cs
// WHAT: The Mods screen's install from ZIP (BUILD_PROMPT 5.4, plan D.7): a ZIP dropped on the zone or chosen in the system picker is read (mod-validate, nothing written), a newer or older version of an installed mod asks "Replace?" first, then mod-install unpacks it into the mod store, switched off; the steps go to the status line, a refused ZIP to the warn note (never a toast), and a success to a toast. Code mods are refused by the core ("Code mods are not supported yet.").
// ROLE: Screens
// TALKS TO: launcher/App/Screens/ModsInstallSection.axaml, launcher/App/Screens/ModsWording.cs, launcher/App/Design/PanelItem.cs, launcher/Core/Actions/ModsActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ModEntry.cs, launcher/Core/Shapes/ModManifest.cs, launcher/Core/Shapes/ModProblem.cs, launcher/Core/Shapes/ModArchiveArguments.cs, launcher/Core/Shapes/ModInstallArguments.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/Install.cs
// EDIT HERE: every action is a settable Func so the headless tests never read a ZIP; the picker gives a local path only (TryGetLocalPath): the core reads the file.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;

namespace EEH.Launcher.Screens;

public partial class ModsInstallSection : UserControl
{
    private const string OverClass = "drop-over";
    private const string ZipEnding = ".zip";

    private bool running;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public ModsInstallSection()
    {
        InitializeComponent();
        DropLead.Text = ModsWording.DropLead;
        DropOr.Text = ModsWording.DropOr;
        ChooseButton.Content = ModsWording.ChooseLabel;
        AutomationProperties.SetName(ChooseButton, ModsWording.ChooseName);
        ChooseButton.Click += async (_, _) => await ChooseAsync();
        DropZone.AddHandler(DragDrop.DragEnterEvent, (_, drag) => Over(drag, true));
        DropZone.AddHandler(DragDrop.DragOverEvent, (_, drag) => Over(drag, true));
        DropZone.AddHandler(DragDrop.DragLeaveEvent, (_, drag) => Over(drag, false));
        DropZone.AddHandler(DragDrop.DropEvent, (_, drag) => Dropped(drag));
    }

    // Raised after an install (the screen reads mod-list again).
    public event EventHandler? Changed;

    // The actions; the headless tests replace each one. Validate and Install run on a worker thread, the picker on the UI thread.
    public Func<string, ActionResult> ValidateAction { get; set; } = zip => ModsActions.Validate(new ModArchiveArguments(zip));

    public Func<string, bool, IProgress<ProgressLine>, ActionResult> InstallAction { get; set; } = (zip, replace, progress) => ModsActions.Install(new ModInstallArguments(zip, replace), progress);

    public Func<TopLevel?, Task<string?>> PickAction { get; set; } = PickZip;

    // The installed row of an id (the screen's load order), for the Replace question; the stage's sheet and toast.
    public Func<string, ModEntry?> FindInstalled { get; set; } = _ => null;

    public Func<string, string, string, bool, Task<bool>> ConfirmAction { get; set; } = (_, _, _, _) => Task.FromResult(false);

    public Action<string> ToastAction { get; set; } = _ => { };

    public Task LastInstall { get; private set; } = Task.CompletedTask;

    public string StatusLine => ZipStatus.IsVisible ? ZipStatus.Text ?? string.Empty : string.Empty;

    public string Problem => ProblemHost.IsVisible && ProblemHost.Content is Control note ? AutomationProperties.GetName(note) ?? string.Empty : string.Empty;

    public bool IsDropOver => DropZone.Classes.Contains(OverClass);

    public Button Choose => ChooseButton;

    private async Task ChooseAsync()
    {
        string? path = await PickAction(TopLevel.GetTopLevel(this));
        if (path is not null)
        {
            LastInstall = InstallFromAsync(path);
        }
    }

    // The system picker, ZIP files only; the local path only.
    private static async Task<string?> PickZip(TopLevel? top)
    {
        if (top?.StorageProvider is not { CanOpen: true } storage)
        {
            return null;
        }
        var options = new FilePickerOpenOptions
        {
            Title = ModsWording.ChooseName, AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(ModsWording.ChooseName) { Patterns = ["*.zip"] }],
        };
        IReadOnlyList<IStorageFile> files = await storage.OpenFilePickerAsync(options);
        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    // A file over the zone: the link edge and the soft accent, and a copy cursor (nothing for anything that is not a file).
    private void Over(DragEventArgs drag, bool over)
    {
        bool files = drag.DataTransfer.Contains(DataFormat.File);
        DropZone.Classes.Set(OverClass, over && files && !running);
        drag.DragEffects = files && !running ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void Dropped(DragEventArgs drag)
    {
        DropZone.Classes.Set(OverClass, false);
        string? path = drag.DataTransfer.TryGetFiles()?.FirstOrDefault()?.TryGetLocalPath();
        if (path is not null)
        {
            LastInstall = InstallFromAsync(path);
        }
    }

    // Read, ask Replace when another version is installed, then unpack; a refusal goes to the warn note.
    public async Task InstallFromAsync(string path)
    {
        if (running)
        {
            return;
        }
        ShowProblem(null);
        if (!path.EndsWith(ZipEnding, StringComparison.OrdinalIgnoreCase))
        {
            ShowProblem(ModsWording.NotZipLine);
            return;
        }
        SetRunning(true);
        Announce(ModsWording.ReadingLine(FileNameOf(path)));
        (ModManifest? manifest, string? refused) = await ValidateAsync(path);
        bool? replace = manifest is null ? null : await ReplaceWantedAsync(manifest);
        ActionResult? result = replace is bool wanted ? await InstallAsync(path, wanted) : null;
        if (result is { Ok: false, Error.Code: ErrorCode.ModVersionExists } && replace == false && await AskReplaceAsync(manifest!, null))
        {
            result = await InstallAsync(path, true);
        }
        SetRunning(false);
        ShowOutcome(manifest, refused, result);
    }

    private async Task<(ModManifest? Manifest, string? Refused)> ValidateAsync(string path)
    {
        var validate = ValidateAction;
        ActionResult read = await Task.Run(() => ActionResult.Guarded(() => validate(path), ModsWording.StoppedSentence));
        if (!read.Ok)
        {
            return (null, read.Error?.Message ?? ModsWording.NoResult);
        }
        var manifest = read.Data?.GetValueOrDefault(ModsActions.ManifestKey) as ModManifest;
        var problems = read.Data?.GetValueOrDefault(ModsActions.ProblemsKey) as IReadOnlyList<ModProblem> ?? [];
        bool valid = read.Data?.GetValueOrDefault(ModsActions.ValidKey) is true;
        return valid && manifest is not null ? (manifest, null) : (null, problems.Count == 0 ? ModsWording.NoResult : string.Join(" ", problems.Select(problem => problem.Message)));
    }

    // null: the user said no to Replace (nothing is installed).
    private async Task<bool?> ReplaceWantedAsync(ModManifest manifest)
    {
        ModEntry? installed = FindInstalled(manifest.Id);
        if (installed is not { Installed: true } || installed.Version == manifest.Version)
        {
            return false;
        }
        return await AskReplaceAsync(manifest, installed.Version) ? true : null;
    }

    private Task<bool> AskReplaceAsync(ModManifest manifest, string? old) =>
        ConfirmAction(ModsWording.ReplaceTitle(manifest.Name, old ?? FindInstalled(manifest.Id)?.Version, manifest.Version), ModsWording.ReplaceBody, ModsWording.ReplaceConfirm, false);

    private async Task<ActionResult> InstallAsync(string path, bool replace)
    {
        Announce(ModsWording.CheckingRulesLine);
        var install = InstallAction;
        var progress = new Progress<ProgressLine>(line => { if (running) Announce(ModsWording.StepSentence(line)); });
        return await Task.Run(() => ActionResult.Guarded(() => install(path, replace, progress), ModsWording.StoppedSentence));
    }

    private void ShowOutcome(ModManifest? manifest, string? refused, ActionResult? result)
    {
        if (result is { Ok: true })
        {
            string name = (result.Data?.GetValueOrDefault(ModsActions.ModKey) as ModEntry)?.Name ?? manifest!.Name;
            Announce(ModsWording.InstalledLine);
            ToastAction(ModsWording.InstalledToast(name));
            Changed?.Invoke(this, EventArgs.Empty);
            return;
        }
        Announce(string.Empty);
        ShowProblem(refused ?? result?.Error?.Message);
    }

    // The concept's .note.warn under the zone (a refused ZIP is never a green toast); null hides it.
    private void ShowProblem(string? message)
    {
        ProblemHost.Content = message is null ? null : PanelItem.WarningNote(this, message);
        ProblemHost.IsVisible = message is not null;
    }

    private void SetRunning(bool now)
    {
        running = now;
        ChooseButton.IsEnabled = !now;
        AutomationProperties.SetItemStatus(ChooseButton, now ? "Busy" : string.Empty);
    }

    private static string FileNameOf(string path) => path[(path.LastIndexOfAny(['\\', '/']) + 1)..];

    private void Announce(string sentence)
    {
        ZipStatus.IsVisible = sentence.Length > 0;
        ZipStatus.Text = sentence;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/App/Screens/ModsScreen.axaml.cs hosts this section and listens to Changed)
}
