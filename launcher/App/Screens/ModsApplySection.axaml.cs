// FILE: launcher/App/Screens/ModsApplySection.axaml.cs
// WHAT: The Mods screen's Apply group (BUILD_PROMPT 5.4, plan D.7, critique C2 and M2): shows mod-list's state (applied, waiting for Play, none, damaged files) and runs Apply now with its progress; one row per damaged file with Redeploy and Keep (mod-resolve); the set-aside groups with Restore and Remove for good (after a sheet that says it cannot be undone); the record note with Use it here, Set it aside and Rebuild (mod-record-resolve, each after a sheet). One operation at a time, off the UI thread, its result in the status line and a toast after a success; the writes wait while a game session runs.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/ModsApplySection.axaml, launcher/App/Screens/ModsWording.cs, launcher/App/Design/PanelItem.cs, launcher/Core/Actions/ModListActions.cs, launcher/Core/Actions/ModApplyActions.cs, launcher/Core/Actions/ModResolveActions.cs, launcher/Core/Actions/ModRecordActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ModListState.cs, launcher/Core/Shapes/ModPlan.cs, launcher/Core/Shapes/DeployedRecord.cs, launcher/Core/Shapes/DisplacedGroup.cs, launcher/Core/Shapes/ModOperationResult.cs, launcher/Core/Shapes/ModApplyArguments.cs, launcher/Core/Shapes/ModResolveArguments.cs, launcher/Core/Shapes/ModResolveChoice.cs, launcher/Core/Shapes/DisplacedArguments.cs, launcher/Core/Shapes/ModRecordArguments.cs, launcher/Core/Shapes/ModRecordChoice.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/App/Design/IconGlyph.cs, launcher/App/Design/Toast.cs, launcher/Core/Shapes/DeployedOwner.cs, launcher/Core/Shapes/ModEntry.cs
// EDIT HERE: every action is a settable Func so the headless tests never touch a game folder; the sentences are in launcher/App/Screens/ModsWording.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;

namespace EEH.Launcher.Screens;

public partial class ModsApplySection : UserControl
{
    private readonly ScaleTransform progressScale;
    private string? installFolder;
    private ModListState state = ModListState.None;
    private ErrorCode? recordProblem;
    private int enabledCount;
    private bool listed;
    private bool running;
    private bool locked;
    // What an operation's result line was shown for (review finding 19): the state and the enabled mods in order; the line goes once mod-list reports
    // anything else.
    private string? resultFor;
    private bool resultFresh;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public ModsApplySection()
    {
        InitializeComponent();
        progressScale = (ScaleTransform)ProgressFill.RenderTransform!;
        ApplyButton.Click += (_, _) => LastOperation = ApplyAsync();
        AdoptButton.Click += (_, _) => LastOperation = RecordAsync(AdoptButton, ModRecordChoice.Adopt);
        SetAsideButton.Click += (_, _) => LastOperation = RecordAsync(SetAsideButton, ModRecordChoice.SetAside);
        RebuildButton.Click += (_, _) => LastOperation = RecordAsync(RebuildButton, ModRecordChoice.Rebuild);
        ShowProblem(ModsWording.NoInstallLine);
    }

    // Raised after every operation (the screen reads mod-list again and tells the stage).
    public event EventHandler? Changed;

    // The actions; the headless tests replace each one. They run on a worker thread.
    public Func<ModApplyArguments, IProgress<ProgressLine>, ActionResult> ApplyAction { get; set; } = (arguments, progress) => ModApplyActions.Apply(arguments, progress);

    public Func<ModResolveArguments, IProgress<ProgressLine>, ActionResult> ResolveAction { get; set; } = (arguments, progress) => ModResolveActions.Resolve(arguments, progress);

    public Func<DisplacedArguments, IProgress<ProgressLine>, ActionResult> RestoreDisplacedAction { get; set; } = (arguments, progress) => ModResolveActions.RestoreDisplaced(arguments, progress);

    public Func<DisplacedArguments, ActionResult> RemoveDisplacedAction { get; set; } = ModResolveActions.RemoveDisplaced;

    public Func<ModRecordArguments, IProgress<ProgressLine>, ActionResult> RecordAction { get; set; } = (arguments, progress) => ModRecordActions.Resolve(arguments, progress);

    // The stage's sheet and toast (handed down by the screen).
    public Func<string, string, string, bool, Task<bool>> ConfirmAction { get; set; } = (_, _, _, _) => Task.FromResult(false);

    public Action<string> ToastAction { get; set; } = _ => { };

    public Task LastOperation { get; private set; } = Task.CompletedTask;

    public bool IsRunning => running;

    public ModListState State => state;

    public string Title => StateTitle.Text ?? string.Empty;

    public string StatusLine => ApplyStatus.IsVisible ? ApplyStatus.Text ?? string.Empty : string.Empty;

    public Button Apply => ApplyButton;

    public bool RecordNoteShown => RecordNote.IsVisible;

    public StackPanel DamagedRows => DamagedList;

    public StackPanel SetAsideRows => SetAsideList;

    public bool IsLocked
    {
        get => locked;
        set
        {
            locked = value;
            SetEnabled();
        }
    }

    // A mod-list that worked: the state, the damaged files, the set-aside groups and, when the plan refuses with a record problem, the record note.
    public void Show(string folder, ActionResult listing, int enabled)
    {
        installFolder = folder;
        enabledCount = enabled;
        listed = true;
        IReadOnlyDictionary<string, object?> data = listing.Data!;
        state = data.GetValueOrDefault(ModListActions.StateKey) as ModListState? ?? ModListState.None;
        var damaged = data.GetValueOrDefault(ModListActions.DamagedKey) as IReadOnlyList<string> ?? [];
        var record = data.GetValueOrDefault(ModListActions.DeployedKey) as DeployedRecord;
        var plan = data.GetValueOrDefault(ModListActions.PlanKey) as ModPlan;
        KeepOrClearResult($"{state}|{string.Join(',', (data.GetValueOrDefault(ModListActions.ModsKey) as IReadOnlyList<ModEntry> ?? []).Where(entry => entry.Enabled).Select(entry => entry.Id))}");
        StateTitle.Text = ModsWording.StateTitle(state, damaged.Count);
        StateLine.Text = data.GetValueOrDefault(ModListActions.UnfinishedKey) is true ? ModsWording.UnfinishedLine : ModsWording.StateLine(state, record?.Files.Count(file => !file.Kept) ?? 0, record?.Files.Count(file => file.Kept) ?? 0);
        StateIcon.Classes.Set("ok", state == ModListState.Applied);
        StateIcon.Classes.Set("bad", state == ModListState.Damaged);
        StateGlyph.Data = this.FindResource(state == ModListState.Damaged ? "IconAlert" : state == ModListState.Applied ? "IconCheck" : "IconPuzzle") as Geometry;
        var names = (data.GetValueOrDefault(ModListActions.ModsKey) as IReadOnlyList<ModEntry> ?? []).ToDictionary(entry => entry.Id, entry => entry.Name);
        ShowDamaged(damaged.Select(path => (path, record?.Files.FirstOrDefault(file => string.Equals(file.Path, path, StringComparison.OrdinalIgnoreCase))?.Owner)).ToList(), names);
        ShowSetAside(data.GetValueOrDefault(ModListActions.DisplacedKey) as IReadOnlyList<DisplacedGroup> ?? []);
        ShowRecord(plan?.Refusal is { Code: ErrorCode.ModInstallMismatch or ErrorCode.ModRecordInvalid } refusal ? (refusal.Code, refusal.Message) : null);
        SetEnabled();
    }

    // The first mod-list after an operation keeps its result line and remembers what it showed; a later one with another state or other enabled mods
    // clears it (a mod switched or moved, Play applied, a file changed), so an old "Applied: 2 mods" line never sits under a list that says otherwise.
    private void KeepOrClearResult(string shown)
    {
        if (resultFresh)
        {
            (resultFor, resultFresh) = (shown, false);
        }
        else if (resultFor is not null && resultFor != shown)
        {
            resultFor = null;
            Announce(string.Empty);
        }
    }

    // mod-list refused or no install: the reason as the state, nothing to apply; a record that does not read gets the record note.
    public void ShowProblem(string message, string? folder = null, ErrorCode? code = null)
    {
        installFolder = folder;
        listed = false;
        StateTitle.Text = ModsWording.NoneTitle;
        StateLine.Text = message;
        DamagedList.Children.Clear();
        ShowSetAside([]);
        ShowRecord(code == ErrorCode.ModRecordInvalid && folder is not null ? (code.Value, message) : null);
        SetEnabled();
    }

    private void ShowRecord((ErrorCode Code, string Message)? problem)
    {
        recordProblem = problem?.Code;
        RecordNote.IsVisible = problem is not null;
        RecordTitle.Text = problem is null ? string.Empty : ModsWording.RecordTitle(problem.Value.Code);
        RecordText.Text = problem?.Message ?? string.Empty;
        AdoptButton.IsVisible = problem?.Code == ErrorCode.ModInstallMismatch;
    }

    // One row per damaged file: the alert, the path, its owner and version with the sentence, Redeploy and Keep.
    private void ShowDamaged(IReadOnlyList<(string Path, DeployedOwner? Owner)> damaged, IReadOnlyDictionary<string, string> names)
    {
        DamagedList.Children.Clear();
        foreach ((string path, DeployedOwner? owner) in damaged)
        {
            Button redeploy = PanelItem.Action(ModsWording.RedeployLabel, ModsWording.RedeployName(path), danger: false);
            Button keep = PanelItem.Action(ModsWording.KeepLabel, ModsWording.KeepName(path), danger: false);
            redeploy.Click += (_, _) => LastOperation = ResolveAsync(redeploy, path, ModResolveChoice.Redeploy);
            keep.Click += (_, _) => LastOperation = ResolveAsync(keep, path, ModResolveChoice.Keep);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            buttons.Children.AddRange([redeploy, keep]);
            string line = owner is null ? ModsWording.DamagedLine : ModsWording.DamagedOwnerLine(names.GetValueOrDefault(owner.Id, owner.Id), owner.Version);
            Border row = PanelItem.Build(PanelItem.Icon(this, "IconAlert", "bad"), path, line, buttons);
            row.Classes.Add("mono-title");
            DamagedList.Children.Add(row);
        }
    }

    // Critique M2: each set-aside group with Restore and Remove for good; the group is hidden while there is none.
    private void ShowSetAside(IReadOnlyList<DisplacedGroup> groups)
    {
        SetAsideList.Children.Clear();
        foreach (DisplacedGroup group in groups)
        {
            Button restore = PanelItem.Action(ModsWording.RestoreLabel, $"{ModsWording.RestoreLabel} {ModsWording.GroupTitle(group)}", danger: false);
            Button purge = PanelItem.Action(ModsWording.PurgeLabel, $"{ModsWording.PurgeLabel}: {ModsWording.GroupTitle(group)}", danger: true);
            restore.Click += (_, _) => LastOperation = RestoreGroupAsync(restore, group);
            purge.Click += (_, _) => LastOperation = PurgeGroupAsync(purge, group);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            buttons.Children.AddRange([restore, purge]);
            SetAsideList.Children.Add(PanelItem.Build(PanelItem.Icon(this, "IconUndo", null), ModsWording.GroupTitle(group), ModsWording.GroupLine(group), buttons));
        }
        SetAsideView.IsVisible = groups.Count > 0;
    }

    private void SetEnabled()
    {
        bool idle = !running && !locked && installFolder is not null;
        // A damaged file waits for Redeploy or Keep first, as the state line says ("Play and Apply now wait until then").
        ApplyButton.IsEnabled = idle && listed && recordProblem is null && state != ModListState.Damaged;
        AutomationProperties.SetHelpText(ApplyButton, locked ? ModsWording.SessionHelp : string.Empty);
        foreach (Button button in DamagedList.GetLogicalDescendants().Concat(SetAsideList.GetLogicalDescendants()).OfType<Button>()
            .Concat([AdoptButton, SetAsideButton, RebuildButton]))
        {
            button.IsEnabled = idle;
        }
    }

    // Apply now: the reconcile of BUILD_PROMPT 5.4 for the active profile, with the progress bar; the result and the toast "Mods applied".
    public Task ApplyAsync()
    {
        string folder = installFolder ?? string.Empty;
        int mods = enabledCount;
        return RunAsync(ApplyButton, progress => ApplyAction(new ModApplyArguments(folder), progress), result =>
        {
            var operation = result.Data?.GetValueOrDefault(ModApplyActions.OperationKey) as ModOperationResult;
            int files = (result.Data?.GetValueOrDefault(ModApplyActions.DeployedKey) as DeployedRecord)?.Files.Count ?? 0;
            return operation is null ? (ModsWording.NoResult, null) : (ModsWording.AppliedLine(mods, files, operation), operation.Complete ? ModsWording.AppliedToast : null);
        });
    }

    public Task ResolveAsync(Button trigger, string path, ModResolveChoice choice)
    {
        string folder = installFolder ?? string.Empty;
        return RunAsync(trigger, progress => ResolveAction(new ModResolveArguments(folder, path, choice), progress), _ => (ModsWording.ResolvedLine(path, choice), null));
    }

    public Task RestoreGroupAsync(Button trigger, DisplacedGroup group)
    {
        string folder = installFolder ?? string.Empty;
        return RunAsync(trigger, progress => RestoreDisplacedAction(new DisplacedArguments(folder, group.Stamp), progress), _ => (ModsWording.RestoredLine, ModsWording.RestoredToast));
    }

    // Remove for good asks first, with its own sheet that says it cannot be undone (rust confirm, Cancel focused).
    public async Task PurgeGroupAsync(Button trigger, DisplacedGroup group)
    {
        if (running || !await ConfirmAction(ModsWording.PurgeTitle(group), ModsWording.PurgeBody(group), ModsWording.PurgeConfirm, true))
        {
            return;
        }
        string folder = installFolder ?? string.Empty;
        await RunAsync(trigger, _ => RemoveDisplacedAction(new DisplacedArguments(folder, group.Stamp)), _ => (ModsWording.PurgedToast, ModsWording.PurgedToast));
    }

    // The record note's three ways out (critique C2), each after a sheet that says what it does.
    public async Task RecordAsync(Button trigger, ModRecordChoice choice)
    {
        (string title, string body) = ModsWording.RecordQuestion(choice);
        if (running || !await ConfirmAction(title, body, trigger.Content as string ?? title, false))
        {
            return;
        }
        string folder = installFolder ?? string.Empty;
        await RunAsync(trigger, progress => RecordAction(new ModRecordArguments(folder, choice), progress),
            result => (result.Data?.GetValueOrDefault(ModRecordActions.WarningKey) as string ?? ModsWording.RecordDoneLine, null));
    }

    // One operation at a time off the UI thread: the progress bar and steps, then the result (a refusal is the core's sentence, never a toast).
    private async Task RunAsync(Button trigger, Func<IProgress<ProgressLine>, ActionResult> work, Func<ActionResult, (string Line, string? Toast)> outcome)
    {
        if (running || locked || installFolder is null)
        {
            return;
        }
        SetRunning(true, trigger);
        var progress = new Progress<ProgressLine>(ShowStep);
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => work(progress), ModsWording.StoppedSentence));
        SetRunning(false, trigger);
        (string line, string? toast) = result.Ok ? outcome(result) : (result.Error?.Message ?? ModsWording.NoResult, null);
        Announce(line);
        resultFresh = true;
        if (toast is not null)
        {
            ToastAction(toast);
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void SetRunning(bool now, Button trigger)
    {
        running = now;
        AutomationProperties.SetItemStatus(trigger, now ? "Busy" : string.Empty);
        ProgressRow.IsVisible = now;
        progressScale.ScaleX = 0;
        if (now)
        {
            Announce(ModsWording.StepSentence(new ProgressLine(ModApplyActions.CheckingModsStep, 0, 0)));
        }
        SetEnabled();
    }

    // A late progress line (Progress posts) never overwrites the result.
    private void ShowStep(ProgressLine line)
    {
        if (running)
        {
            progressScale.ScaleX = line.Total <= 0 ? progressScale.ScaleX : Math.Clamp((double)line.Done / line.Total, 0, 1);
            Announce(ModsWording.StepSentence(line));
        }
    }

    public void Announce(string sentence)
    {
        ApplyStatus.IsVisible = sentence.Length > 0;
        ApplyStatus.Text = sentence;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/App/Screens/ModsScreen.axaml.cs hosts this section, hands it mod-list and listens to Changed)
}
