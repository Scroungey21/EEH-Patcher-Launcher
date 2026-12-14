// FILE: launcher/App/Screens/HomeAndroidExportSection.axaml.cs
// WHAT: Reads the Android export sheet fields and clears its passphrases when a signing run starts or the sheet closes.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/HomeAndroidExportSection.axaml, launcher/Core/Shapes/AndroidExportArguments.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Controls;
using EEH.Core.Shapes;

namespace EEH.Launcher.Screens;

public partial class HomeAndroidExportSection : UserControl
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public HomeAndroidExportSection()
    {
        InitializeComponent();
        foreach (var input in new[] { DestinationBox, BuildToolsBox, JavaBox, KeyStoreBox, AliasBox, StorePasswordBox })
            input.TextChanged += (_, _) => InputsChanged?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? InputsChanged;
    public Control FirstStop => DestinationBox;
    public bool Ready => !string.IsNullOrWhiteSpace(DestinationBox.Text) && !string.IsNullOrWhiteSpace(BuildToolsBox.Text) &&
        !string.IsNullOrWhiteSpace(JavaBox.Text) && !string.IsNullOrWhiteSpace(KeyStoreBox.Text) &&
        !string.IsNullOrWhiteSpace(AliasBox.Text) && !string.IsNullOrEmpty(StorePasswordBox.Text);

    public AndroidExportArguments Arguments(int version) =>
        new(version, DestinationBox.Text?.Trim(), BuildToolsBox.Text?.Trim(), JavaBox.Text?.Trim(),
            KeyStoreBox.Text?.Trim(), AliasBox.Text?.Trim(), EmbedExpansionBox.IsChecked == true);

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
