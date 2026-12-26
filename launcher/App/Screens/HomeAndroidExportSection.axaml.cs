// FILE: launcher/App/Screens/HomeAndroidExportSection.axaml.cs
// WHAT: Runs the optional preflight, reads the Android export fields, and clears passphrases when signing starts or the sheet closes.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/HomeAndroidExportSection.axaml, launcher/App/Screens/HomeAndroidWording.cs, launcher/Core/Actions/ProfilesActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/AndroidExportArguments.cs, launcher/Core/Shapes/ProfileEntry.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using EEH.Core.Actions;
using EEH.Core.Shapes;

namespace EEH.Launcher.Screens;

public partial class HomeAndroidExportSection : UserControl
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    private sealed record ProfileChoice(string? Id, string Name)
    {
        public override string ToString() => Name;
    }

    public HomeAndroidExportSection()
    {
        InitializeComponent();
        foreach (var input in new[] { DestinationBox, BuildToolsBox, JavaBox, KeyStoreBox, AliasBox, StorePasswordBox })
            input.TextChanged += (_, _) => InputsChanged?.Invoke(this, EventArgs.Empty);
        ChooseWorkspace.Click += async (_, _) => await ChooseWorkspaceAsync();
        CompatibilityButton.Click += (_, _) => LastCompatibility = CheckCompatibilityAsync();
        ProfileBox.ItemsSource = new[] { new ProfileChoice(null, "No mods") };
        ProfileBox.SelectedIndex = 0;
    }

    public event EventHandler? InputsChanged;
    public Func<Task<string>>? ReadCompatibility { get; init; }
    public Task LastCompatibility { get; private set; } = Task.CompletedTask;
    public Control FirstStop => DestinationBox;
    public bool Ready => !string.IsNullOrWhiteSpace(DestinationBox.Text) && !string.IsNullOrWhiteSpace(BuildToolsBox.Text) &&
        !string.IsNullOrWhiteSpace(JavaBox.Text) && !string.IsNullOrWhiteSpace(KeyStoreBox.Text) &&
        !string.IsNullOrWhiteSpace(AliasBox.Text) && !string.IsNullOrEmpty(StorePasswordBox.Text);

    public AndroidExportArguments Arguments(int version) =>
        new(version, DestinationBox.Text?.Trim(), BuildToolsBox.Text?.Trim(), JavaBox.Text?.Trim(),
            KeyStoreBox.Text?.Trim(), AliasBox.Text?.Trim(), EmbedExpansionBox.IsChecked == true, WorkspaceBox.Text?.Trim(),
            (ProfileBox.SelectedItem as ProfileChoice)?.Id);

    private async Task CheckCompatibilityAsync()
    {
        if (ReadCompatibility is not { } read || !CompatibilityButton.IsEnabled)
        {
            return;
        }
        CompatibilityButton.IsEnabled = false;
        CompatibilityReport.Text = HomeAndroidWording.CompatibilityRunning;
        CompatibilityReport.IsVisible = true;
        try
        {
            CompatibilityReport.Text = await read();
        }
        finally
        {
            CompatibilityButton.IsEnabled = true;
        }
    }

    public async Task LoadProfilesAsync(Func<ActionResult> listProfiles)
    {
        var result = await Task.Run(() => ActionResult.Guarded(listProfiles, _ => "Could not read mod profiles."));
        if (result.Data?.GetValueOrDefault(ProfilesActions.ProfilesKey) is not IReadOnlyList<ProfileEntry> profiles)
        {
            ProfileNote.Text = result.Error?.Message ?? "Could not read mod profiles.";
            return;
        }
        ProfileBox.ItemsSource = new[] { new ProfileChoice(null, "No mods") }
            .Concat(profiles.Select(profile => new ProfileChoice(profile.Id, profile.Name))).ToArray();
        ProfileBox.SelectedIndex = 0;
    }

    private async Task ChooseWorkspaceAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanPickFolder: true } storage)
        {
            return;
        }
        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose the edited Android Unity workspace" });
        if (folders.FirstOrDefault()?.TryGetLocalPath() is string folder)
        {
            WorkspaceBox.Text = folder;
        }
    }

    public (string Store, string Key) ReadPassphrases() => (StorePasswordBox.Text ?? "", KeyPasswordBox.Text ?? "");

    public void ClearPassphrases()
    {
        StorePasswordBox.Text = string.Empty;
        KeyPasswordBox.Text = string.Empty;
    }

    public void ShowStatus(string status, bool editable, bool showFields = true)
    {
        Fields.IsVisible = showFields;
        Fields.IsEnabled = editable;
        ExportStatus.Text = status;
        ExportStatus.IsVisible = true;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // The Android home cluster presents this form inside its sheet.
}
