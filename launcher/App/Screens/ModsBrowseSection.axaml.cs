// FILE: launcher/App/Screens/ModsBrowseSection.axaml.cs
// WHAT: The Mods screen's Browse view (BUILD_PROMPT 5.4, plan D.8): reads the added repositories and their cached lists (repo-list, nothing contacted); opening the view refreshes every added repository once (none added: nothing is contacted); each row refreshes or removes its repository (after a sheet); the field adds an index URL (Enter or Add); the mods the lists offer show with Install, "Update to" or the Installed badge, and Install asks the screen to show the download sheet. Every action runs off the UI thread; a refusal goes to the status line, a success to a toast.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/ModsBrowseSection.axaml, launcher/App/Screens/ModsBrowseWording.cs, launcher/App/Screens/ModsWording.cs, launcher/App/Design/PanelItem.cs, launcher/Core/Actions/RepositoryActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/RepositoryListing.cs, launcher/Core/Shapes/RepositoryMod.cs, launcher/Core/Shapes/RepositoryArguments.cs, launcher/Core/Shapes/ModEntry.cs, launcher/App/Design/Toast.cs
// EDIT HERE: every action is a settable Func so the headless tests never contact anything; the sentences are in launcher/App/Screens/ModsBrowseWording.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;

namespace EEH.Launcher.Screens;

public partial class ModsBrowseSection : UserControl
{
    private IReadOnlyList<RepositoryListing> listings = [];
    private int loadGeneration;
    private bool running;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public ModsBrowseSection()
    {
        InitializeComponent();
        OfflineText.Text = ModsBrowseWording.OfflineNote;
        AddButton.Click += (_, _) => LastOperation = AddAsync();
        AddressBox.KeyDown += (_, key) =>
        {
            if (key.Key == Key.Enter)
            {
                key.Handled = true;
                LastOperation = AddAsync();
            }
        };
        Show([]);
    }

    // Install or Update on an available mod (the screen shows the download sheet); replace is true for an update.
    public event EventHandler<(RepositoryListing Listing, RepositoryMod Mod, bool Replace)>? InstallRequested;

    // The actions; the headless tests replace each one. They run on a worker thread.
    public Func<ActionResult> ListAction { get; set; } = RepositoryActions.List;

    public Func<RepositoryArguments, ActionResult> AddAction { get; set; } = RepositoryActions.Add;

    public Func<RepositoryArguments, ActionResult> RemoveAction { get; set; } = RepositoryActions.Remove;

    public Func<RepositoryArguments, ActionResult> RefreshAction { get; set; } = arguments => RepositoryActions.Refresh(arguments);

    // The unprompted start-up check (null: the setting is off, nothing contacted); only the stage's desktop start calls it.
    public Func<ActionResult?> CheckAtStartAction { get; set; } = () => RepositoryActions.CheckAtStart();

    // The installed row of an id (the load order), the stage's sheet and toast (handed down by the screen).
    public Func<string, ModEntry?> FindInstalled { get; set; } = _ => null;

    public Func<string, string, string, bool, Task<bool>> ConfirmAction { get; set; } = (_, _, _, _) => Task.FromResult(false);

    public Action<string> ToastAction { get; set; } = _ => { };

    public Task Loading { get; private set; } = Task.CompletedTask;

    public Task LastOperation { get; private set; } = Task.CompletedTask;

    public IReadOnlyList<RepositoryListing> Listings => listings;

    public StackPanel RepositoryRows => RepositoryList;

    public StackPanel AvailableRows => AvailableList;

    public TextBox Address => AddressBox;

    public string StatusLine => BrowseStatus.IsVisible ? BrowseStatus.Text ?? string.Empty : string.Empty;

    // The cached lists only (the stage at start-up; after an install the Installed badges follow).
    public Task LoadAsync() => Loading = RunLoadAsync();

    private async Task RunLoadAsync()
    {
        int mine = ++loadGeneration;
        var list = ListAction;
        ActionResult result = await Task.Run(() => ActionResult.Guarded(list, ModsWording.StoppedSentence));
        if (mine == loadGeneration)
        {
            Show(result.Ok ? result.Data?.GetValueOrDefault(RepositoryActions.RepositoriesKey) as IReadOnlyList<RepositoryListing> ?? [] : []);
            if (!result.Ok)
            {
                Announce(result.Error?.Message ?? ModsWording.NoResult);
            }
        }
    }

    // Opening the view (plan D.8): the cached lists, then one refresh of every added repository; with none added nothing is contacted.
    public Task OpenAsync() => LastOperation = RunOpenAsync();

    private async Task RunOpenAsync()
    {
        await LoadAsync();
        if (listings.Count > 0)
        {
            await RunAsync(ModsBrowseWording.RefreshingLine, () => RefreshAction(new RepositoryArguments()), _ => (string.Empty, null));
        }
    }

    // Start-up with "Check mod repositories automatically" on: one refresh of every added repository, no download; then the lists are read again.
    public async Task CheckAtStartAsync()
    {
        var check = CheckAtStartAction;
        ActionResult? result = await Task.Run(() => check());
        if (result is not null)
        {
            await LoadAsync();
        }
    }

    private void Show(IReadOnlyList<RepositoryListing> shown)
    {
        listings = shown;
        RepositoryList.Children.Clear();
        foreach (RepositoryListing listing in shown)
        {
            Button refresh = PanelItem.Action(ModsBrowseWording.RefreshLabel, ModsBrowseWording.RefreshName(listing), danger: false);
            Button remove = PanelItem.Action(ModsBrowseWording.RemoveConfirm, ModsBrowseWording.RemoveName(listing), danger: true);
            refresh.Click += (_, _) => LastOperation = RunAsync(ModsBrowseWording.RefreshingLine, () => RefreshAction(new RepositoryArguments(listing.Address)), _ => (string.Empty, null));
            remove.Click += (_, _) => LastOperation = RemoveAsync(listing);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            buttons.Children.AddRange([refresh, remove]);
            RepositoryList.Children.Add(RepositoryRow(PanelItem.Icon(this, "IconDocument", listing.Error is null ? null : "warn"), listing, buttons));
        }
        if (shown.Count == 0)
        {
            RepositoryList.Children.Add(PanelItem.Build(null, ModsBrowseWording.NoRepositoriesTitle, ModsBrowseWording.NoRepositoriesLine, null));
        }
        ShowAvailable();
        SetEnabled();
    }

    // A repository row as the concept draws it (review finding 17): the title, the address on its own line in the mono face, then the status line.
    private static Border RepositoryRow(Control lead, RepositoryListing listing, Control buttons)
    {
        Border row = PanelItem.Build(lead, ModsBrowseWording.TitleOf(listing), listing.Address, buttons);
        StackPanel words = ((Grid)row.Child!).Children.OfType<StackPanel>().First(panel => panel.Children.OfType<TextBlock>().Any(text => text.Classes.Contains("item-sub")));
        words.Children.OfType<TextBlock>().Last().Classes.Add("mono");
        var status = new TextBlock { Text = ModsBrowseWording.StatusOf(listing) };
        status.Classes.Add("item-sub");
        words.Children.Add(status);
        return row;
    }

    // Every mod of every list: Install, "Update to" another version, or the Installed badge for the same version. The screen calls it again after
    // every mod-list read, so the badges follow an install, a download or an uninstall at once (review finding 13), not only the next opening.
    public void ShowAvailable()
    {
        AvailableList.Children.Clear();
        foreach (RepositoryListing listing in listings)
        {
            foreach (RepositoryMod mod in listing.Mods)
            {
                AvailableList.Children.Add(PanelItem.Build(PanelItem.Icon(this, "IconPuzzle", null), mod.Name, ModsBrowseWording.ModLine(mod, listing), RightOf(listing, mod)));
            }
        }
        if (AvailableList.Children.Count == 0)
        {
            AvailableList.Children.Add(PanelItem.Build(null, ModsBrowseWording.NoModsTitle, ModsBrowseWording.NoModsLine, null));
        }
    }

    private Control RightOf(RepositoryListing listing, RepositoryMod mod)
    {
        ModEntry? installed = FindInstalled(mod.Id);
        if (installed is { Installed: true } && installed.Version == mod.Version)
        {
            return PanelItem.Badge(ModsBrowseWording.InstalledBadge, "accent");
        }
        bool update = installed is { Installed: true };
        Button install = PanelItem.Action(update ? ModsBrowseWording.UpdateLabel(mod.Version) : ModsBrowseWording.InstallLabel, ModsBrowseWording.InstallName(mod), danger: false);
        install.Click += (_, _) => InstallRequested?.Invoke(this, (listing, mod, update));
        return install;
    }

    // Add: the address goes to repo-add (checked by the core: https, or plain http for this computer only); then that repository is read once.
    public async Task AddAsync()
    {
        string address = AddressBox.Text?.Trim() ?? string.Empty;
        if (address.Length == 0 || running)
        {
            return;
        }
        bool added = false;
        await RunAsync(string.Empty, () => AddAction(new RepositoryArguments(address)), _ =>
        {
            added = true;
            return (string.Empty, ModsBrowseWording.AddedToast);
        });
        if (added)
        {
            AddressBox.Text = string.Empty;
            await RunAsync(ModsBrowseWording.RefreshingLine, () => RefreshAction(new RepositoryArguments(address)), _ => (string.Empty, null));
        }
    }

    public async Task RemoveAsync(RepositoryListing listing)
    {
        if (running || !await ConfirmAction(ModsBrowseWording.RemoveTitle, ModsBrowseWording.RemoveBody, ModsBrowseWording.RemoveConfirm, true))
        {
            return;
        }
        await RunAsync(string.Empty, () => RemoveAction(new RepositoryArguments(listing.Address)), _ => (string.Empty, ModsBrowseWording.RemovedToast));
    }

    // One action at a time off the UI thread; a refusal (or a failed read of any repository) goes to the status line; then the lists are read again.
    private async Task RunAsync(string busyLine, Func<ActionResult> work, Func<ActionResult, (string Line, string? Toast)> outcome)
    {
        if (running)
        {
            return;
        }
        running = true;
        SetEnabled();
        Announce(busyLine);
        ActionResult result = await Task.Run(() => ActionResult.Guarded(work, ModsWording.StoppedSentence));
        running = false;
        (string line, string? toast) = result.Ok ? outcome(result) : (result.Error?.Message ?? ModsWording.NoResult, null);
        Announce(line);
        if (toast is not null)
        {
            ToastAction(toast);
        }
        await LoadAsync();
    }

    private void SetEnabled()
    {
        AddButton.IsEnabled = !running;
        foreach (Button button in RepositoryList.Children.OfType<Border>().SelectMany(row => row.GetLogicalDescendants().OfType<Button>()))
        {
            button.IsEnabled = !running;
        }
    }

    // A polite live region, hidden while empty (the screen puts the download sheet's refusal here).
    public void Announce(string sentence)
    {
        BrowseStatus.IsVisible = sentence.Length > 0;
        BrowseStatus.Text = sentence;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/App/Screens/ModsScreen.axaml.cs hosts this view, calls OpenAsync when it is shown and runs the download sheet on InstallRequested)
}
