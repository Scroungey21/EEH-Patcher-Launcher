// FILE: launcher/App/Screens/SavesBackupsSection.axaml.cs
// WHAT: The Saves screen's save section: Back up now and Reset save of the active profile, and its Backups list handed in by the screen (newest first, the time as title, the reason as line, Restore off for a damaged backup with the reason why), with the concept's "<n> kept for this profile"; it raises one event per button and runs nothing itself.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/SavesBackupsSection.axaml, launcher/App/Design/PanelItem.cs, launcher/App/Screens/SavesBackupsWording.cs, launcher/Core/Shapes/SaveBackupEntry.cs, launcher/App/Screens/SavesProfilesSection.axaml, launcher/App/Screens/SavesProfilesSection.axaml.cs, launcher/App/Screens/SavesWording.cs
// EDIT HERE: the sentences are in launcher/App/Screens/SavesBackupsWording.cs; the operations themselves are in launcher/App/Screens/SavesScreen.axaml.cs, which handles these events.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Automation;
using Avalonia.Controls;
using EEH.Core.Shapes;
using EEH.Launcher.Design;

namespace EEH.Launcher.Screens;

public partial class SavesBackupsSection : UserControl
{
    private readonly List<(Button Button, bool Allowed, string? Help)> buttons = [];
    private IReadOnlyList<SaveBackupEntry> backups = [];
    private string? problem;
    private bool idle = true;
    private bool recoveryPending;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public SavesBackupsSection()
    {
        InitializeComponent();
        BackUpButton.Click += (_, _) => BackUpChosen?.Invoke(BackUpButton, EventArgs.Empty);
        ResetButton.Click += (_, _) => ResetChosen?.Invoke(ResetButton, EventArgs.Empty);
        Render();
    }

    // Each event's sender is the button that was pressed.
    public event EventHandler? BackUpChosen;

    public event EventHandler? ResetChosen;

    public event EventHandler<SaveBackupEntry>? RestoreChosen;

    // The status line of the last save operation (the screen writes it).
    public TextBlock StatusLine => SaveStatus;

    public Button BackUp => BackUpButton;

    public IReadOnlyList<SaveBackupEntry> Backups => backups;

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

    // While the recovery note waits for an answer Reset save and every Restore are off with "Answer the note above first" (the core would refuse
    // them with RECOVERY_PENDING); Back up now stays on (it writes no save).
    public bool IsRecoveryPending
    {
        get => recoveryPending;
        set
        {
            recoveryPending = value;
            UpdateButtons();
        }
    }

    // The active profile's backups from save-list, newest first; listProblem when it failed.
    public void Show(IReadOnlyList<SaveBackupEntry> shown, string? listProblem)
    {
        backups = shown;
        problem = listProblem;
        Render();
    }

    private void Render()
    {
        buttons.Clear();
        BackupList.Children.Clear();
        BackupCount.Text = problem is null ? SavesBackupsWording.KeptCount(backups.Count) : string.Empty;
        if (backups.Count == 0)
        {
            BackupList.Children.Add(PanelItem.Build(null, problem is null ? SavesBackupsWording.NoBackupsTitle : SavesBackupsWording.NoListTitle,
                problem ?? SavesBackupsWording.NoBackupsLine, null));
        }
        foreach (SaveBackupEntry entry in backups)
        {
            BackupList.Children.Add(BackupRow(entry));
        }
        UpdateButtons();
    }

    // The concept's row: the save icon, the time, the reason, and Restore (off for a damaged backup, which says why).
    private Border BackupRow(SaveBackupEntry entry)
    {
        Button restore = PanelItem.Action("Restore", SavesBackupsWording.RestoreName(entry), false);
        restore.Click += (_, _) => RestoreChosen?.Invoke(restore, entry);
        buttons.Add((restore, entry.Intact, entry.Intact ? null : SavesBackupsWording.DamagedHelp));
        Control icon = PanelItem.Icon(this, "IconSave", entry.Intact ? null : "bad");
        return PanelItem.Build(icon, SavesBackupsWording.BackupTitle(entry), SavesBackupsWording.BackupLine(entry), restore);
    }

    private void UpdateButtons()
    {
        BackUpButton.IsEnabled = idle;
        ResetButton.IsEnabled = idle && !recoveryPending;
        SavesProfilesSection.ShowHelp(ResetButton, recoveryPending ? SavesWording.WaitForNoteHelp : null);
        foreach ((Button button, bool allowed, string? help) in buttons)
        {
            button.IsEnabled = idle && allowed && !recoveryPending;
            SavesProfilesSection.ShowHelp(button, recoveryPending ? SavesWording.WaitForNoteHelp : help);
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/App/Screens/SavesScreen.axaml.cs hosts this section, calls Show and handles its events)
}
