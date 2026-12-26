// FILE: launcher/App/Screens/HomeAndroidSection.axaml.cs
// WHAT: Home's Android cluster behaviour (BUILD_PROMPT 5.1, 5.1.1): reads the imported builds (android-list) at start-up and after every import or removal and shows the newest one (or the waiting line), its first warning and "Add the OBB file" when the main OBB is missing; "Add the Android build" presents the import section in the stage's sheet and drives it: Import runs android-import off the UI thread with the progress bar and Stop (Escape too), then shows the result with its warnings ("Add the OBB file" there too), asks the rust replace question for ANDROID_VERSION_EXISTS and repeats with replace, shows any other refusal under the sources, and asks the rust remove question before android-remove. "Add the OBB file" lists every stored APK of the newest build under Separate files, so the OBB the user adds completes it.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/HomeAndroidSection.axaml, launcher/App/Screens/HomeAndroidExportSection.axaml, launcher/App/Screens/HomeAndroidExportSection.axaml.cs, launcher/Core/Actions/AndroidExportActions.cs, launcher/Core/Shapes/AndroidExportArguments.cs, launcher/App/Screens/HomeAndroidImportSection.axaml, launcher/App/Screens/HomeAndroidImportSection.axaml.cs, launcher/App/Screens/HomeAndroidWording.cs, launcher/App/Design/Sheet.axaml, launcher/App/Design/Sheet.axaml.cs, launcher/Core/Actions/AndroidActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/AndroidImportArguments.cs, launcher/Core/Shapes/AndroidVersionArguments.cs, launcher/Core/Shapes/AndroidImportResult.cs, launcher/Core/Shapes/AndroidBuildEntry.cs, launcher/Core/Shapes/AndroidFileRole.cs, launcher/Core/Shapes/AndroidSourceKind.cs, launcher/Core/Shapes/AndroidWarning.cs, launcher/Core/Shapes/AndroidWarningKind.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Actions/ProfilesActions.cs, launcher/Core/Actions/AndroidCompatibilityActions.cs, launcher/Core/Shapes/AndroidCompatibilityArguments.cs, launcher/Core/Shapes/AndroidCompatibilityReport.cs
// EDIT HERE: every action is a settable Func and the sheet is handed in by the stage, so the headless tests never import, remove or open a dialog; what each sheet button means in each state is the answer handler set by ShowChoose, RunImportAsync, ShowResult, ShowReplace and ShowRemove.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Automation;
using Avalonia.Controls;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;

namespace EEH.Launcher.Screens;

public partial class HomeAndroidSection : UserControl
{
    private const string PrimaryClass = "btn-primary";
    private const char FolderSeparator = '\\';

    private readonly HomeAndroidImportSection importer = new();
    private IReadOnlyList<AndroidBuildEntry> builds = [];
    private Action<bool>? answer;
    private CancellationTokenSource? stopping;
    private int loadGeneration;
    private bool choosing;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public HomeAndroidSection()
    {
        InitializeComponent();
        AddButton.Click += (_, _) => LastOpen = OpenAsync(obb: false);
        ObbButton.Click += (_, _) => LastOpen = OpenAsync(obb: true);
        ExportButton.Click += (_, _) => LastOpen = OpenExportAsync();
        CompatibilityButton.Click += (_, _) => LastCompatibility = CheckCompatibilityAsync();
        importer.InputsChanged += (_, _) => FollowInputs();
        importer.RemoveChosen += (_, entry) => ShowRemove(entry);
        ShowHome();
    }

    // The stage's one sheet (launcher/App/MainWindow.axaml.cs hands it in); without it the buttons do nothing.
    public Sheet? ImportSheet { get; set; }

    // The actions; the headless tests replace each one. They run on a worker thread.
    public Func<ActionResult> ListAction { get; set; } = AndroidActions.List;

    public Func<AndroidImportArguments, IProgress<ProgressLine>, CancellationToken, ActionResult> ImportAction { get; set; } =
        (arguments, progress, cancellation) => AndroidActions.Import(arguments, progress, cancellation);

    public Func<AndroidVersionArguments, ActionResult> RemoveAction { get; set; } = AndroidActions.Remove;
    public Func<AndroidExportArguments, IProgress<ProgressLine>, string, string, ActionResult> ExportAction { get; set; } = AndroidExportActions.Export;
    public Func<ActionResult> ListProfilesAction { get; set; } = ProfilesActions.List;
    public Func<AndroidCompatibilityArguments, ActionResult> CompatibilityAction { get; set; } = AndroidCompatibilityActions.Check;

    // The sheet's content (its phone list and pickers are its own settable Funcs).
    public HomeAndroidImportSection ImportSection => importer;

    // The last list, sheet, import and removal started here (the headless tests wait for them).
    public Task LastLoad { get; private set; } = Task.CompletedTask;

    public Task LastOpen { get; private set; } = Task.CompletedTask;

    public Task LastImport { get; private set; } = Task.CompletedTask;

    public Task LastRemove { get; private set; } = Task.CompletedTask;
    public Task LastExport { get; private set; } = Task.CompletedTask;
    public Task LastCompatibility { get; private set; } = Task.CompletedTask;

    public string Line => MainLine.Text ?? string.Empty;

    public string Detail => DetailLine.IsVisible ? DetailLine.Text ?? string.Empty : string.Empty;

    public string Warning => WarningLine.IsVisible ? WarningLine.Text ?? string.Empty : string.Empty;

    public Button Add => AddButton;

    public Button AddObb => ObbButton;

    // Reads the imported builds (the stage calls it at start-up; the cluster after every import and removal); only the newest read is shown.
    public Task LoadAsync() => LastLoad = RunLoadAsync();

    private async Task RunLoadAsync()
    {
        int mine = ++loadGeneration;
        var list = ListAction;
        ActionResult result = await Task.Run(() => ActionResult.Guarded(list, HomeAndroidWording.StoppedSentence));
        if (mine != loadGeneration)
        {
            return;
        }
        builds = result.Ok ? result.Data?.GetValueOrDefault(AndroidActions.BuildsKey) as IReadOnlyList<AndroidBuildEntry> ?? [] : [];
        importer.ShowBuilds(builds);
        ShowHome();
    }

    // The newest build's line, the patch sentence, its first warning, and the buttons; the waiting line while nothing is imported.
    private void ShowHome()
    {
        AndroidBuildEntry? newest = builds.FirstOrDefault();
        MainLine.Text = newest is null ? HomeAndroidWording.WaitingLine : HomeAndroidWording.BuildLine(newest.Build);
        DetailLine.Text = HomeAndroidWording.PatchLine;
        DetailLine.IsVisible = true;
        WarningLine.Text = newest?.Build.Warnings.FirstOrDefault()?.Message ?? string.Empty;
        WarningLine.IsVisible = WarningLine.Text.Length > 0;
        ObbButton.IsVisible = newest is not null && LacksMainObb(newest.Build.Warnings);
        ExportButton.IsVisible = ExportableBuild() is not null;
        CompatibilityButton.IsVisible = ExportButton.IsVisible;
        AutomationProperties.SetName(ObbButton, newest is null ? HomeAndroidWording.AddObbName : HomeAndroidWording.AddObbNameFor(newest.Build));
        AddButton.Classes.Set(PrimaryClass, newest is null);
    }

    private static bool LacksMainObb(IReadOnlyList<AndroidWarning> warnings) => warnings.Any(warning => warning.Code == AndroidWarningKind.MainObbMissing);

    private AndroidBuildEntry? ExportableBuild() => builds.FirstOrDefault(entry => AndroidExportActions.CanExport(entry.Build));

    private async Task CheckCompatibilityAsync()
    {
        if (ImportSheet is not { IsOpen: false } sheet || ExportableBuild() is not { } entry || !LastCompatibility.IsCompleted) return;
        int generation = loadGeneration;
        CompatibilityButton.IsEnabled = false;
        CompatibilityButton.Content = HomeAndroidWording.CompatibilityRunning;
        try
        {
            string body = await ReadCompatibilityAsync(entry.Build.VersionCode);
            if (generation != loadGeneration || !IsVisible || sheet.IsOpen) return;
            var reportText = new TextBlock { Text = body, Classes = { "sheet-body" }, Margin = new Avalonia.Thickness(0, 12, 0, 0) };
            Task shown = sheet.PresentAsync(HomeAndroidWording.CompatibilityTitle, string.Empty, reportText,
                HomeAndroidWording.DoneWord, sheet.Confirm, _ => sheet.Finish());
            sheet.Change(HomeAndroidWording.CompatibilityTitle, string.Empty, HomeAndroidWording.DoneWord, false, null, null);
            await shown;
        }
        finally
        {
            CompatibilityButton.Content = HomeAndroidWording.CompatibilityWord;
            CompatibilityButton.IsEnabled = true;
        }
    }

    private async Task<string> ReadCompatibilityAsync(int versionCode)
    {
        var arguments = new AndroidCompatibilityArguments(versionCode);
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => CompatibilityAction(arguments), HomeAndroidWording.StoppedSentence));
        return result.Data?.GetValueOrDefault(AndroidCompatibilityActions.ReportKey) is AndroidCompatibilityReport report
            ? HomeAndroidWording.CompatibilityText(report) : result.Error?.Message ?? HomeAndroidWording.CompatibilityUnavailable;
    }

    private async Task OpenExportAsync()
    {
        if (ImportSheet is not { IsOpen: false } sheet || ExportableBuild() is not { } entry) return;
        var form = new HomeAndroidExportSection
        {
            ReadCompatibility = () => ReadCompatibilityAsync(entry.Build.VersionCode),
        };
        bool done = false;
        form.InputsChanged += (_, _) => sheet.SetConfirmEnabled(LastExport.IsCompleted && form.Ready);
        Task shown = sheet.PresentAsync(HomeAndroidWording.ExportWord, HomeAndroidWording.ExportBody, form,
            HomeAndroidWording.ExportWord, form.FirstStop, confirmed =>
            {
                if (!LastExport.IsCompleted) return;
                if (!confirmed || done)
                {
                    sheet.Finish();
                    return;
                }
                if (!form.Ready) return;
                LastExport = RunExportAsync(sheet, form, entry.Build.VersionCode, () => done = true);
            });
        sheet.SetConfirmEnabled(false);
        await form.LoadProfilesAsync(ListProfilesAction);
        await shown;
        form.ClearPassphrases();
    }

    private async Task RunExportAsync(Sheet sheet, HomeAndroidExportSection form, int version, Action finished)
    {
        AndroidExportArguments arguments = form.Arguments(version);
        (string store, string key) = form.ReadPassphrases();
        form.ClearPassphrases();
        sheet.SetConfirmEnabled(false);
        sheet.Change(HomeAndroidWording.ExportWord, HomeAndroidWording.ExportBody, HomeAndroidWording.ExportWord, false, null, null);
        form.ShowStatus(HomeAndroidWording.ExportRunning, editable: false);
        var progress = new Progress<ProgressLine>(line => form.ShowStatus(line.Step, editable: false));
        ActionResult result = await Task.Run(() => ActionResult.Guarded(
            () => ExportAction(arguments, progress, store, key), HomeAndroidWording.StoppedSentence));
        if (result.Ok)
        {
            finished();
            string status = result.Data?.GetValueOrDefault("workspaceTextures") is int textures
                ? $"{HomeAndroidWording.ExportDone} Applied {textures} {(textures == 1 ? "texture edit" : "texture edits")}."
                : HomeAndroidWording.ExportDone;
            form.ShowStatus($"{status}\n{result.Data?.GetValueOrDefault("folder")}", editable: false, showFields: false);
            sheet.Change(HomeAndroidWording.ExportWord, HomeAndroidWording.ExportBody, "Done", false, null, null);
            sheet.SetConfirmEnabled(true);
            return;
        }
        form.ShowStatus(result.Error?.Message ?? HomeAndroidWording.ExportFailed, editable: true);
        sheet.Change(HomeAndroidWording.ExportWord, HomeAndroidWording.ExportBody, HomeAndroidWording.ExportWord, false, HomeAndroidWording.CancelWord, form.FirstStop);
    }

    // Presents the import section in the stage's sheet (obb: straight to Separate files with the newest build's stored APKs listed).
    private async Task OpenAsync(bool obb)
    {
        if (ImportSheet is not { IsOpen: false } sheet)
        {
            return;
        }
        importer.ShowSources(null);
        Task presented = sheet.PresentAsync(HomeAndroidWording.AddName, HomeAndroidWording.SheetBody, importer, HomeAndroidWording.ImportWord,
            importer.FirstStop, yes => answer?.Invoke(yes));
        if (obb && builds.FirstOrDefault() is { } newest)
        {
            PrefillObb(newest);
        }
        else
        {
            ShowChoose(null, importer.FirstStop);
        }
        await presented;
        answer = null;
    }

    // The sources: Import while the inputs are complete, Cancel closes the sheet. warning shows status as a refusal (the warn note).
    private void ShowChoose(string? status, Control? focus, bool warning = false)
    {
        importer.ShowSources(status, warning);
        choosing = true;
        ImportSheet?.Change(HomeAndroidWording.AddName, HomeAndroidWording.SheetBody, HomeAndroidWording.ImportWord, false, HomeAndroidWording.CancelWord, focus);
        answer = yes =>
        {
            if (!yes)
            {
                Finish();
            }
            else if (importer.Arguments is { } arguments)
            {
                LastImport = RunImportAsync(arguments);
            }
        };
        FollowInputs();
    }

    private void FollowInputs()
    {
        if (choosing && ImportSheet?.IsPresenting == true)
        {
            ImportSheet.SetConfirmEnabled(importer.Arguments is not null);
        }
    }

    // Every stored APK of the build (base.apk and each split_*.apk) under Separate files, so the OBB the user adds completes the build (a files import
    // that left a split out would be a different build: ANDROID_VERSION_EXISTS).
    private void PrefillObb(AndroidBuildEntry entry)
    {
        IEnumerable<string> apks = entry.Build.Files.Where(file => file.Role is AndroidFileRole.Base or AndroidFileRole.Split)
            .Select(file => entry.Folder.TrimEnd(FolderSeparator) + FolderSeparator + file.Name);
        importer.Prefill(AndroidSourceKind.Files, string.Join(HomeAndroidWording.FilesSeparator, apks) + HomeAndroidWording.FilesSeparator, HomeAndroidWording.ObbHint);
        ShowChoose(HomeAndroidWording.ObbHint, importer.PathField);
    }

    // android-import off the UI thread: the progress bar and step line, Stop (and Escape) cancel it; then the outcome.
    private async Task RunImportAsync(AndroidImportArguments arguments)
    {
        if (ImportSheet is not { } sheet || stopping is not null)
        {
            return;
        }
        using var stop = new CancellationTokenSource();
        stopping = stop;
        choosing = false;
        importer.StartProgress();
        sheet.SetConfirmEnabled(false);
        sheet.Change(HomeAndroidWording.ImportingTitle, HomeAndroidWording.ImportingBody(arguments.Source!.Value), HomeAndroidWording.ImportWord, false, HomeAndroidWording.StopWord, sheet.Cancel);
        answer = yes => Stop(yes);
        var progress = new Progress<ProgressLine>(line => ShowProgress(stop, line));
        var import = ImportAction;
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => import(arguments, progress, stop.Token), HomeAndroidWording.StoppedSentence));
        stopping = null;
        await LoadAsync();
        ShowOutcome(result, arguments);
    }

    // A late progress line (Progress posts) never overwrites what came after the import.
    private void ShowProgress(CancellationTokenSource running, ProgressLine line)
    {
        if (ReferenceEquals(stopping, running))
        {
            importer.ShowProgress(line);
        }
    }

    // Stop (Cancel's place while importing, and Escape): cancels once; the button says "Stopping" until the action ends. The confirm button is off.
    private void Stop(bool yes)
    {
        if (yes || stopping is not { IsCancellationRequested: false } running)
        {
            return;
        }
        running.Cancel();
        ImportSheet?.Change(HomeAndroidWording.ImportingTitle, ImportSheet.Body, HomeAndroidWording.ImportWord, false, HomeAndroidWording.StoppingWord, null);
    }

    private void ShowOutcome(ActionResult result, AndroidImportArguments arguments)
    {
        if (result.Ok && result.Data?.GetValueOrDefault(AndroidActions.ImportKey) is AndroidImportResult imported)
        {
            ShowResult(imported);
        }
        else if (result.Error?.Code == ErrorCode.AndroidVersionExists && !arguments.Replace)
        {
            ShowReplace(arguments, result.Error.Message);
        }
        else
        {
            ShowChoose(result.Error?.Message ?? HomeAndroidWording.NoResult, importer.FirstStop, warning: true);
        }
    }

    // The result with its files and warnings; with no main OBB the confirm button is "Add the OBB file" and Cancel's place says Done.
    private void ShowResult(AndroidImportResult result)
    {
        choosing = false;
        importer.ShowResult(result);
        (string title, string line) = HomeAndroidWording.Outcome(result.Outcome, result.Build);
        bool lacksObb = LacksMainObb(result.Build.Warnings);
        string confirm = lacksObb ? HomeAndroidWording.AddObbName : HomeAndroidWording.DoneWord;
        ImportSheet?.SetConfirmEnabled(true);
        ImportSheet?.Change(title, line, confirm, false, lacksObb ? HomeAndroidWording.DoneWord : null, ImportSheet.Confirm);
        var entry = new AndroidBuildEntry(result.Folder, result.Build);
        answer = yes =>
        {
            if (yes && lacksObb)
            {
                PrefillObb(entry);
            }
            else
            {
                Finish();
            }
        };
    }

    // ANDROID_VERSION_EXISTS: the core's sentence with the rust "Replace", Cancel first; Replace repeats the import with replace, Cancel goes back.
    private void ShowReplace(AndroidImportArguments arguments, string message)
    {
        choosing = false;
        importer.ShowNothing();
        ImportSheet?.SetConfirmEnabled(true);
        ImportSheet?.Change(HomeAndroidWording.ReplaceTitle, message, HomeAndroidWording.ReplaceWord, true, HomeAndroidWording.CancelWord, ImportSheet.Cancel);
        answer = yes =>
        {
            if (yes)
            {
                LastImport = RunImportAsync(arguments with { Replace = true });
            }
            else
            {
                ShowChoose(null, importer.FirstStop);
            }
        };
    }

    // Remove asks first (rust "Remove build", Cancel first), inside the same sheet: a second sheet cannot open over it.
    private void ShowRemove(AndroidBuildEntry entry)
    {
        if (stopping is not null)
        {
            return;
        }
        (string title, string body) = HomeAndroidWording.RemoveQuestion(entry.Build);
        choosing = false;
        importer.ShowNothing();
        ImportSheet?.SetConfirmEnabled(true);
        ImportSheet?.Change(title, body, HomeAndroidWording.RemoveConfirmWord, true, HomeAndroidWording.CancelWord, ImportSheet.Cancel);
        answer = yes =>
        {
            if (yes)
            {
                LastRemove = RunRemoveAsync(entry);
            }
            else
            {
                ShowChoose(null, importer.FirstStop);
            }
        };
    }

    private async Task RunRemoveAsync(AndroidBuildEntry entry)
    {
        answer = null;
        ImportSheet?.SetConfirmEnabled(false);
        var remove = RemoveAction;
        var arguments = new AndroidVersionArguments(entry.Build.VersionCode);
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => remove(arguments), HomeAndroidWording.StoppedSentence));
        await LoadAsync();
        ShowChoose(result.Ok ? HomeAndroidWording.RemovedLine(entry.Build) : result.Error?.Message ?? HomeAndroidWording.NoResult, importer.FirstStop, warning: !result.Ok);
    }

    private void Finish()
    {
        answer = null;
        choosing = false;
        ImportSheet?.Finish();
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/App/Screens/HomeScreen.axaml.cs hosts the cluster; launcher/App/MainWindow.axaml.cs hands in the sheet and launcher/App/App.axaml.cs calls LoadAsync at start-up)
}
