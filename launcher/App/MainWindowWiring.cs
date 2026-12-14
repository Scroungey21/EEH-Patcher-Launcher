// FILE: launcher/App/MainWindowWiring.cs
// WHAT: The stage's wiring between its screens, split out of launcher/App/MainWindow.axaml.cs so that file does not grow (critique L8): which screen opens which (the chips, Open Mods from Home and Gameplay), the stage's one sheet and toast stack handed to every screen, the saves read again after a game session, the patch state read again after a patch operation, Home's mode chip and profile, the optional ReShade add-on's sheet and toast (2026-12-13), and Phase 6's Mods: the rail's count badge, the Mods list read again after a profile switch, a mode change and a game session, its writes held while a session runs, Gameplay read again after the mods list changed (decision H1), and Remove patch's "Also revert all mods first" while mods own game files; and (2026-12-13) the launcher's own update group's sheet and Home's "Launcher <version> is available" button.
// ROLE: Screens
// TALKS TO: launcher/App/MainWindow.axaml.cs, launcher/App/Design/NavRail.axaml.cs, launcher/App/Screens/HomeScreen.axaml.cs, launcher/App/Screens/SavesScreen.axaml.cs, launcher/App/Screens/GameFilesPatchSection.axaml.cs, launcher/App/Screens/GameplayWording.cs, launcher/App/Screens/GameplayReshadeSection.axaml.cs, launcher/App/Screens/ModsScreen.axaml.cs, launcher/App/Design/NavRail.axaml, launcher/App/MainWindow.axaml, launcher/App/Screens/GameFilesPatchSection.axaml, launcher/App/Screens/HomeScreen.axaml, launcher/App/Screens/ModsScreen.axaml, launcher/App/Screens/SavesScreen.axaml, launcher/App/Screens/GameplayReshadeSection.axaml, launcher/App/Screens/SettingsUpdateSection.axaml, launcher/App/Screens/SettingsUpdateSection.axaml.cs, launcher/App/Screens/SettingsUpdateWording.cs
// EDIT HERE: one function per screen; the stage's own controls (rail, panel close, platform switch, window frame, scroll fade) stay in launcher/App/MainWindow.axaml.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using EEH.Launcher.Design;
using EEH.Launcher.Screens;

namespace EEH.Launcher;

public static class MainWindowWiring
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    private static void WireHome(MainWindow stage)
    {
        HomeScreen home = stage.HomeView;
        home.LaunchOptionsChosen += (_, _) => stage.ShowScreen(MainWindow.TuningKey);
        home.PatchChipChosen += (_, _) => stage.ShowScreen(MainWindow.FilesKey);
        home.ProfileChipChosen += (_, _) => stage.ShowScreen(MainWindow.SavesKey);
        home.SessionEnded += async (_, _) => await stage.SavesView.RefreshAsync();
        home.PatchRepaired += async (_, folder) => await stage.RefreshInspectionAsync(folder, afterOperation: true);
        (home.ConfirmAction, home.DismissAction, home.ToastAction) = (stage.ConfirmationSheet.AskAsync, stage.ConfirmationSheet.Dismiss, stage.ToastStack.Show);
        home.AndroidSection.ImportSheet = stage.ConfirmationSheet;
    }

    private static void WireScreens(MainWindow stage)
    {
        SavesScreen saves = stage.SavesView;
        stage.GameplayView.OptionsChanged += (_, options) => stage.HomeView.ShowMode(options is null ? null : GameplayWording.ModeWords(options.Mode));
        saves.SavesChanged += (_, _) => stage.HomeView.ShowSaves(saves.ActiveProfile?.Name, saves.ActivePortrait, saves.IsRecoveryPending, saves.IsGameStillRunning);
        (saves.ConfirmAction, saves.AskNameAction, saves.ToastAction) = (stage.ConfirmationSheet.AskAsync, stage.ConfirmationSheet.AskNameAsync, stage.ToastStack.Show);
        stage.GameFilesView.InstallChanged += async (_, install) => await stage.RefreshInspectionAsync(install.Folder);
        stage.GameFilesView.PatchChanged += async (_, folder) => await stage.RefreshInspectionAsync(folder, afterOperation: true);
        GameFilesPatchSection patch = stage.GameFilesView.PatchSection;
        (patch.ConfirmAction, patch.ConfirmWithOptionAction, patch.ToastAction) = (stage.ConfirmationSheet.AskAsync, stage.ConfirmationSheet.AskWithOptionAsync, stage.ToastStack.Show);
        stage.GameplayView.ConfirmAction = stage.ConfirmationSheet.AskAsync;
        GameplayReshadeSection reshade = stage.GameplayView.ReshadeSection;
        (reshade.ConfirmAction, reshade.ToastAction) = (stage.ConfirmationSheet.AskAsync, stage.ToastStack.Show);
        stage.SettingsView.ThemeChosen += (_, key) => stage.SetTheme(key);
    }

    // Phase 6: Mods and everything that follows it.
    private static void WireMods(MainWindow stage)
    {
        ModsScreen mods = stage.ModsView;
        (mods.ConfirmAction, mods.ToastAction, mods.DownloadSheet) = (stage.ConfirmationSheet.AskAsync, stage.ToastStack.Show, stage.ConfirmationSheet);
        mods.ModsChanged += (_, enabled) =>
        {
            stage.NavigationRail.SetCount(NavRail.ModsKey, enabled);
            stage.GameFilesView.PatchSection.ModsApplied = mods.HasDeployedFiles;
        };
        mods.ProfileChanged += async (_, _) => await stage.GameplayView.RefreshAsync();
        stage.HomeView.ModsChosen += (_, _) => stage.ShowScreen(NavRail.ModsKey);
        stage.GameplayView.ModsChosen += (_, _) => stage.ShowScreen(NavRail.ModsKey);
        stage.GameplayView.ModeSaved += async (_, _) => await mods.RefreshAsync();
        stage.SavesView.SavesChanged += async (_, _) => await mods.RefreshAsync();
        stage.HomeView.SessionStarted += (_, _) => mods.IsLocked = true;
        stage.HomeView.SessionEnded += async (_, _) =>
        {
            mods.IsLocked = false;
            await mods.RefreshAsync();
        };
    }

    // 2026-12-13, the launcher's own updates: the sheet for Download and restart and Go back, and Home's "Launcher <version> is available" button,
    // shown while Settings knows of a newer release and opening Settings.
    private static void WireUpdates(MainWindow stage)
    {
        SettingsUpdateSection updates = stage.SettingsView.UpdateSection;
        updates.ConfirmAction = stage.ConfirmationSheet.AskAsync;
        updates.StatusChanged += (_, status) =>
        {
            stage.HomeView.LauncherUpdate.IsVisible = status is { UpdateAvailable: true };
            stage.HomeView.LauncherUpdate.Content = status?.Latest is { } latest ? SettingsUpdateWording.AvailableOf(latest.Version) : null;
        };
        stage.HomeView.LauncherUpdate.Click += (_, _) => stage.ShowScreen(MainWindow.SettingsKey);
    }
    // ===== 3. RUN: what executes when this file is used =====
    // Called once by the stage's constructor, after its controls exist.
    public static void Wire(MainWindow stage)
    {
        WireHome(stage);
        WireScreens(stage);
        WireMods(stage);
        WireUpdates(stage);
    }
}
