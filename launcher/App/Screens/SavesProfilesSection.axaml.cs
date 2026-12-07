// FILE: launcher/App/Screens/SavesProfilesSection.axaml.cs
// WHAT: The Saves screen's profiles section: draws the profile rows handed in by the screen (portrait by list position, the active badge, Switch, Rename, Duplicate, and Delete off for the active and the last profile with the reason as its tooltip and name), New profile, and the Deleted profiles list with Restore and Remove for good; it raises one event per button and runs nothing itself.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/SavesProfilesSection.axaml, launcher/App/Design/PanelItem.cs, launcher/App/Screens/SavesProfilesWording.cs, launcher/Core/Shapes/ProfileEntry.cs, launcher/Core/Shapes/DeletedProfileEntry.cs, launcher/App/Screens/SavesWording.cs
// EDIT HERE: which button is on when is UpdateButtons (every button is off while any Saves operation runs); the sentences are in launcher/App/Screens/SavesProfilesWording.cs; the operations themselves are in launcher/App/Screens/SavesScreen.axaml.cs, which handles these events.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using EEH.Core.Shapes;
using EEH.Launcher.Design;

namespace EEH.Launcher.Screens;

public partial class SavesProfilesSection : UserControl
{
    private const int PortraitCount = 3;

    private readonly List<(Button Button, bool Allowed, bool Waits, string? Help)> buttons = [];
    private IReadOnlyList<ProfileEntry> profiles = [];
    private IReadOnlyList<DeletedProfileEntry> deleted = [];
    private IReadOnlyList<IImage?> portraits = [null, null, null];
    private string? problem;
    private bool idle = true;
    private bool recoveryPending;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public SavesProfilesSection()
    {
        InitializeComponent();
        NewProfileButton.Click += (_, _) => CreateChosen?.Invoke(NewProfileButton, EventArgs.Empty);
        Render();
    }

    // Each event's sender is the button that was pressed (the screen marks it Busy and gives the focus back to its row afterwards).
    public event EventHandler? CreateChosen;

    public event EventHandler<ProfileEntry>? SwitchChosen;

    public event EventHandler<ProfileEntry>? RenameChosen;

    public event EventHandler<ProfileEntry>? DuplicateChosen;

    public event EventHandler<ProfileEntry>? DeleteChosen;

    public event EventHandler<DeletedProfileEntry>? RestoreChosen;

    public event EventHandler<DeletedProfileEntry>? PurgeChosen;

    // The status line of the last profile operation (the screen writes it).
    public TextBlock StatusLine => ProfileStatus;

    public Button NewProfile => NewProfileButton;

    // Off while any Saves operation runs.
    public bool IsIdle
    {
        get => idle;
        set
        {
            idle = value;
            UpdateButtons();
        }
    }

    // While the recovery note waits for an answer every profile write is off with "Answer the note above first" (the core would refuse it with
    // RECOVERY_PENDING); Remove for good stays on (it never touches a save).
    public bool IsRecoveryPending
    {
        get => recoveryPending;
        set
        {
            recoveryPending = value;
            UpdateButtons();
        }
    }

    // The concept's heroOf: a profile's portrait is its position in the list (oldest first) modulo the three heroes (warrior, knight, ranger).
    public static int PortraitIndex(IReadOnlyList<ProfileEntry> all, string id) => Math.Max(0, all.ToList().FindIndex(profile => profile.Id == id)) % PortraitCount;

    // The profiles (oldest first) and the deleted profiles' kept backups (newest first) from profile-list; listProblem when it failed.
    public void Show(IReadOnlyList<ProfileEntry> shown, IReadOnlyList<DeletedProfileEntry> gone, string? listProblem)
    {
        profiles = shown;
        deleted = gone;
        problem = listProblem;
        Render();
    }

    // The three hero portraits from the art (null entries draw the plain disc).
    public void SetPortraits(IReadOnlyList<IImage?> pictures)
    {
        portraits = pictures.Count == PortraitCount ? pictures : [null, null, null];
        Render();
    }

    // 8 at the top of the screen, 24 under the recovery note (the concept's .note + .section-head.first).
    public void SetHeadGap(double top) => ProfilesHead.Margin = new Thickness(4, top, 4, 8);

    private void Render()
    {
        buttons.Clear();
        ProfileList.Children.Clear();
        if (problem is not null)
        {
            ProfileList.Children.Add(PanelItem.Build(null, "The profiles could not be listed", problem, null));
        }
        foreach (ProfileEntry profile in profiles)
        {
            ProfileList.Children.Add(ProfileRow(profile));
        }
        DeletedList.Children.Clear();
        foreach (DeletedProfileEntry entry in deleted)
        {
            DeletedList.Children.Add(DeletedRow(entry));
        }
        DeletedSection.IsVisible = deleted.Count > 0;
        UpdateButtons();
    }

    // The concept's row: portrait, name, "Active" or "Mods and settings of its own", then the badge or Switch, Rename, Duplicate and the rust Delete.
    private Border ProfileRow(ProfileEntry profile)
    {
        var actions = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
        if (profile.Active)
        {
            actions.Children.Add(PanelItem.Badge(SavesProfilesWording.ActiveBadge, "accent"));
        }
        else
        {
            actions.Children.Add(Track(PanelItem.Action("Switch", SavesProfilesWording.SwitchName(profile.Name), false), true, pressed => SwitchChosen?.Invoke(pressed, profile)));
        }
        actions.Children.Add(Track(PanelItem.Action("Rename", SavesProfilesWording.RenameName(profile.Name), false), true, pressed => RenameChosen?.Invoke(pressed, profile)));
        actions.Children.Add(Track(PanelItem.Action("Duplicate", SavesProfilesWording.DuplicateName(profile.Name), false), true, pressed => DuplicateChosen?.Invoke(pressed, profile)));
        actions.Children.Add(DeleteButton(profile));
        Control portrait = PanelItem.Portrait(portraits[PortraitIndex(profiles, profile.Id)], 36);
        return PanelItem.Build(portrait, profile.Name, SavesProfilesWording.RowLine(profile), actions);
    }

    // Delete is off for the active profile ("Switch to another profile first", as its tooltip even while off, and in its name) and for the last one.
    private Button DeleteButton(ProfileEntry profile)
    {
        string? why = profile.Active ? SavesProfilesWording.SwitchFirstHelp : profiles.Count < 2 ? SavesProfilesWording.LastProfileHelp : null;
        string name = profile.Active ? SavesProfilesWording.DeleteActiveName(profile.Name) : SavesProfilesWording.DeleteName(profile.Name);
        return Track(PanelItem.Action("Delete", name, true), why is null, pressed => DeleteChosen?.Invoke(pressed, profile), help: why);
    }

    // The concept's deleted row: the undo icon, the name, "Deleted <when>. Final backup kept.", Restore (off for a damaged backup) and Remove for good.
    private Border DeletedRow(DeletedProfileEntry entry)
    {
        string name = SavesProfilesWording.DeletedName(entry);
        Button restore = Track(PanelItem.Action("Restore", SavesProfilesWording.RestoreDeletedName(name), false), entry.Intact, pressed => RestoreChosen?.Invoke(pressed, entry),
            help: entry.Intact ? null : SavesProfilesWording.DamagedHelp);
        Button purge = Track(PanelItem.Action("Remove for good", SavesProfilesWording.PurgeName(name), true), true, pressed => PurgeChosen?.Invoke(pressed, entry), waits: false);
        var actions = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8, Children = { restore, purge } };
        return PanelItem.Build(PanelItem.Icon(this, "IconUndo", null), name, SavesProfilesWording.DeletedLine(entry), actions);
    }

    // Remembers the button (on only when allowed and idle, and, when it waits for the note, not while a recovery is pending) with its own help (the
    // reason it is off, shown as its tooltip even while off) and raises its event with the button as the sender.
    private Button Track(Button button, bool allowed, Action<Button> raise, string? help = null, bool waits = true)
    {
        buttons.Add((button, allowed, waits, help));
        button.Click += (_, _) => raise(button);
        return button;
    }

    private void UpdateButtons()
    {
        NewProfileButton.IsEnabled = idle && !recoveryPending;
        ShowHelp(NewProfileButton, recoveryPending ? SavesWording.WaitForNoteHelp : null);
        foreach (var tracked in buttons)
        {
            bool waiting = recoveryPending && tracked.Waits;
            tracked.Button.IsEnabled = idle && tracked.Allowed && !waiting;
            ShowHelp(tracked.Button, waiting ? SavesWording.WaitForNoteHelp : tracked.Help);
        }
    }

    // The tooltip (shown even while off) and the accessible help of a button; null clears both.
    internal static void ShowHelp(Button button, string? help)
    {
        ToolTip.SetTip(button, help);
        ToolTip.SetShowOnDisabled(button, help is not null);
        AutomationProperties.SetHelpText(button, help);
    }
    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/App/Screens/SavesScreen.axaml.cs hosts this section, calls Show and handles its events)
}
