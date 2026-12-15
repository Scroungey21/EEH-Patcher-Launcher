// FILE: launcher/App/Screens/ModsScreen.axaml.cs
// WHAT: The Mods screen's behaviour (BUILD_PROMPT 5.4, plan D.1): the Installed / Browse segment with the concept's two hints; reads mod-list for the install the stage found off the UI thread (only the newest read is shown) and hands it to the Apply group and the load order; uninstalls after the sheet "Remove {name}?"; shows Browse and refreshes its repositories once each time the view is opened; presents the download sheet (launcher/App/Screens/ModsDownloadSection.axaml.cs) in the stage's sheet; tells the stage the enabled count (the rail badge) and when the profile's list changed (Gameplay's mode, decision H1); the writes wait while a game session runs.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/ModsScreen.axaml, launcher/App/Screens/ModsApplySection.axaml, launcher/App/Screens/ModsApplySection.axaml.cs, launcher/App/Screens/ModsInstalledSection.axaml, launcher/App/Screens/ModsInstalledSection.axaml.cs, launcher/App/Screens/ModsInstallSection.axaml, launcher/App/Screens/ModsInstallSection.axaml.cs, launcher/App/Screens/ModsBrowseSection.axaml, launcher/App/Screens/ModsBrowseSection.axaml.cs, launcher/App/Screens/ModsDownloadSection.axaml, launcher/App/Screens/ModsDownloadSection.axaml.cs, launcher/App/Screens/ModsWording.cs, launcher/App/Design/SegmentedControl.cs, launcher/App/Design/Sheet.axaml.cs, launcher/Core/Actions/ModListActions.cs, launcher/Core/Actions/ModsActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/DeployedRecord.cs, launcher/Core/Shapes/ModEntry.cs, launcher/Core/Shapes/ModListArguments.cs, launcher/Core/Shapes/ModIdentityArguments.cs, launcher/App/Design/Sheet.axaml, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/Install.cs, launcher/Core/Shapes/ModPlatform.cs
// EDIT HERE: the actions are settable Funcs (here and on each section) so the headless tests never touch a game folder, the data folder or the network; the sentences are in launcher/App/Screens/ModsWording.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Controls;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;

namespace EEH.Launcher.Screens;

public partial class ModsScreen : UserControl
{
    private readonly ModsDownloadSection download = new();
    private Func<string, string, string, bool, Task<bool>> confirm = (_, _, _, _) => Task.FromResult(false);
    private Action<string> toast = _ => { };
    private int loadGeneration;
    private bool deployed;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public ModsScreen()
    {
        InitializeComponent();
        ViewSwitch.AddSegment(ModsWording.InstalledKey, "Installed", null);
        ViewSwitch.AddSegment(ModsWording.BrowseKey, "Browse", null);
        ViewSwitch.SelectionChanged += (_, key) => ShowView(key);
        ViewHint.Text = ModsWording.InstalledHint;
        Installed.RemoveChosen += (_, entry) => LastUninstall = UninstallAsync(entry);
        Installed.Saved += async (_, _) => await AfterProfileChangeAsync();
        Apply.Changed += async (_, _) => await RefreshAsync();
        Install.Changed += async (_, _) => await RefreshAsync();
        Install.FindInstalled = Find;
        Browse.FindInstalled = Find;
        Browse.InstallRequested += (_, request) => download.OpenAsync(request.Listing, request.Mod, request.Replace);
        download.Changed += async (_, _) => await RefreshAsync();
        download.Refused += (_, message) => Browse.Announce(message);
        ConfirmAction = confirm;
        ToastAction = toast;
    }

    // After every read: the active profile's enabled mods (the rail badge, BUILD_PROMPT 5.4); after a switch, a move, an uninstall: the list was stored
    // (the stage reads Gameplay again, because a gameplay mod makes the mode Custom, decision H1).
    public event EventHandler<int>? ModsChanged;

    public event EventHandler? ProfileChanged;

    // mod-list and mod-uninstall; the headless tests replace them. They run on a worker thread.
    public Func<ModListArguments, ActionResult> ListAction { get; set; } = ModListActions.List;

    public Func<ModIdentityArguments, ActionResult> UninstallAction { get; set; } = arguments => ModsActions.Uninstall(arguments);

    // The stage's sheet question and toast stack, handed to every section.
    public Func<string, string, string, bool, Task<bool>> ConfirmAction
    {
        get => confirm;
        set => (confirm, Apply.ConfirmAction, Install.ConfirmAction, Browse.ConfirmAction) = (value, value, value, value);
    }

    public Action<string> ToastAction
    {
        get => toast;
        set => (toast, Installed.ToastAction, Apply.ToastAction, Install.ToastAction, Browse.ToastAction, download.ToastAction) = (value, value, value, value, value, value);
    }

    // The stage's one sheet, in whose slot the download sheet is presented.
    public Sheet? DownloadSheet
    {
        get => download.DownloadSheet;
        set => download.DownloadSheet = value;
    }

    // The install the stage found (null: none), set before RefreshAsync.
    public string? InstallFolder { get; set; }
    public bool AndroidMode { get; set; }

    public Task Loading { get; private set; } = Task.CompletedTask;

    public Task LastUninstall { get; private set; } = Task.CompletedTask;

    public ModsApplySection ApplyView => Apply;

    public ModsInstalledSection InstalledView => Installed;

    public ModsInstallSection InstallView => Install;

    public ModsBrowseSection BrowseView => Browse;

    public ModsDownloadSection DownloadView => download;

    public SegmentedControl View => ViewSwitch;

    public string Hint => ViewHint.Text ?? string.Empty;

    // Files the mods own in the game folder now (Remove patch then offers "Also revert all mods first", on).
    public bool HasDeployedFiles => deployed;

    // While Home's game session runs (plan D.4, critique H2): switches, order, Remove, Apply now and the record and set-aside buttons wait.
    public bool IsLocked
    {
        get => Installed.IsLocked;
        set => (Installed.IsLocked, Apply.IsLocked) = (value, value);
    }

    // The segment: Installed or Browse with the concept's hint; opening Browse refreshes its repositories once (none added: nothing is contacted).
    public void ShowView(string key)
    {
        if (ViewSwitch.SelectedKey != key)
        {
            ViewSwitch.Choose(key);
            return;
        }
        bool browse = key == ModsWording.BrowseKey;
        InstalledPart.IsVisible = !browse;
        Browse.IsVisible = browse;
        ViewHint.Text = browse ? ModsWording.BrowseHint : ModsWording.InstalledHint;
        if (browse)
        {
            _ = Browse.OpenAsync();
        }
    }

    // The stage opened the Mods panel: the newest list, and a Browse view shown again counts as an opening.
    public Task OpenAsync()
    {
        if (ViewSwitch.SelectedKey == ModsWording.BrowseKey)
        {
            _ = Browse.OpenAsync();
        }
        return RefreshAsync();
    }

    // Start-up (desktop only): the cached repository lists, then the one unprompted check when the user switched it on (BUILD_PROMPT 5.9, off by default).
    public async Task CheckAtStartAsync()
    {
        await Browse.LoadAsync();
        await Browse.CheckAtStartAsync();
    }

    public Task RefreshAsync() => Loading = LoadAsync();

    private async Task LoadAsync()
    {
        int mine = ++loadGeneration;
        bool android = AndroidMode;
        string? folder = android ? null : InstallFolder;
        Apply.IsVisible = !android;
        if (folder is null && !android)
        {
            ShowProblem(ModsWording.NoInstallLine, null, null);
            return;
        }
        var list = ListAction;
        var args = new ModListArguments(folder, Platform: android ? ModPlatform.Android : ModPlatform.Windows);
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => list(args), ModsWording.StoppedSentence));
        if (mine == loadGeneration && android == AndroidMode)
        {
            Show(folder, result);
        }
    }

    private void Show(string? folder, ActionResult result)
    {
        if (!result.Ok || result.Data?.GetValueOrDefault(ModListActions.ModsKey) is not IReadOnlyList<ModEntry> entries)
        {
            ShowProblem(result.Error?.Message ?? ModsWording.NoResult, folder, result.Error?.Code);
            return;
        }
        int enabled = entries.Count(entry => entry.Enabled && entry.Installed);
        Installed.Show(entries);
        Browse.ShowAvailable();
        if (folder is not null)
        {
            Apply.Show(folder, result, enabled);
            deployed = (result.Data.GetValueOrDefault(ModListActions.DeployedKey) as DeployedRecord)?.Files.Count > 0;
        }
        ModsChanged?.Invoke(this, enabled);
    }

    private void ShowProblem(string message, string? folder, ErrorCode? code)
    {
        Installed.ShowNothing(folder is null ? ModsWording.NothingTitle : ModsWording.UnreadTitle, message);
        Browse.ShowAvailable();
        Apply.ShowProblem(message, folder, code);
        if (!AndroidMode) deployed = code == ErrorCode.ModRecordInvalid;
        ModsChanged?.Invoke(this, 0);
    }

    private ModEntry? Find(string id) => Installed.Entries.FirstOrDefault(entry => entry.Id == id);

    // Remove on a row: the sheet (rust "Remove", Cancel focused), then mod-uninstall; the result is a toast, a refusal the load order's status line.
    public async Task UninstallAsync(ModEntry entry)
    {
        if (Installed.IsLocked || !await confirm(ModsWording.UninstallTitle(entry.Name), ModsWording.UninstallBody, ModsWording.RemoveLabel, true))
        {
            return;
        }
        var uninstall = UninstallAction;
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => uninstall(new ModIdentityArguments(entry.Id)), ModsWording.StoppedSentence));
        if (result.Ok)
        {
            toast(ModsWording.RemovedToast(entry.Name));
        }
        else
        {
            Installed.Announce(result.Error?.Message ?? ModsWording.NoResult);
        }
        await AfterProfileChangeAsync();
    }

    private async Task AfterProfileChangeAsync()
    {
        await RefreshAsync();
        ProfileChanged?.Invoke(this, EventArgs.Empty);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: the stage, launcher/App/MainWindow.axaml.cs with launcher/App/MainWindowWiring.cs, hosts this screen, hands it the install, the sheet and the toasts, and refreshes it on start-up, after a profile switch and after a game session)
}
