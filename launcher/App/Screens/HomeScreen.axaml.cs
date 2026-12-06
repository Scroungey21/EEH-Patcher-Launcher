// FILE: launcher/App/Screens/HomeScreen.axaml.cs
// WHAT: Home's behaviour: fits the title to the window, shows the Play sprite or its fallback, switches between the Windows and Android clusters, and shows the real status sentence and offline patch chip from patch-state (never claiming that Play works).
// ROLE: Screens
// TALKS TO: launcher/App/Screens/HomeScreen.axaml, launcher/App/Screens/GameFilesScreen.axaml, launcher/App/Screens/GameFilesScreen.axaml.cs, launcher/App/Design/DataFolderFonts.cs, launcher/App/Design/IconGlyph.cs, launcher/Core/Actions/PatchActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/PatchStatus.cs
// EDIT HERE: the status sentences are the constants and the switch in SETUP and StatusSentence; the chip's state words come from GameFilesScreen.TitleOf, so Home and Game files always agree.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;

namespace EEH.Launcher.Screens;

public partial class HomeScreen : UserControl
{
    public const string CheckingLine = "Checking the game files.";
    public const string NotFoundLine = "The game was not found. Open Game files to choose its folder.";
    private const string AndroidLine = "Waiting for the Android build. Choose its APK so it can be inspected, patched and tested. Windows keeps working meanwhile.";
    private const string ChipName = "Offline patch";
    private const string OkClass = "ok";
    private const string WarnClass = "warn";
    private const double TitleViewportShare = 0.054;
    private const double TitleMinimum = 40;
    private const double TitleMaximum = 73.6;
    private const double TitleLineHeight = 0.92;

    private string windowsLine = CheckingLine;
    private bool android;
    private bool hasPatch;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public HomeScreen()
    {
        InitializeComponent();
        HomeLine.Text = windowsLine;
        LaunchOptionsButton.Click += (_, _) => LaunchOptionsChosen?.Invoke(this, EventArgs.Empty);
        PatchChip.Click += (_, _) => PatchChipChosen?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? LaunchOptionsChosen;

    public event EventHandler? PatchChipChosen;

    public string StatusLine => HomeLine.Text ?? string.Empty;

    public string PatchChipText => PatchChipState.Text ?? string.Empty;

    // What a screen reader hears for the chip: "Offline patch: Applied and verified" (the concept's chip has no aria-label, so its name is its whole text).
    public string PatchChipName => AutomationProperties.GetName(PatchChip) ?? string.Empty;

    public bool PatchChipVisible => Chips.IsVisible;

    // One sentence per patch state (plan 5.5); the detect failure and the loading state have their own.
    public static string StatusSentence(PatchState state) => state switch
    {
        PatchState.PatchedVerified => "The offline patch is applied and verified. Play is connected in a later phase.",
        PatchState.PatchedOutdated => "The offline patch is applied but not verified. Open Game files for details.",
        PatchState.Original => "The offline patch is not applied. Open Game files for details.",
        PatchState.Modified => "The game's main file was changed outside the launcher. Open Game files for details.",
        _ => NotFoundLine,
    };

    // null while patch-state runs; otherwise the result of PatchActions.GetPatchState (a failure is a detect failure).
    public void ShowStatus(ActionResult? inspection)
    {
        var patch = inspection?.Ok == true ? inspection.Data?.GetValueOrDefault(PatchActions.PatchKey) as PatchStatus : null;
        windowsLine = inspection is null ? CheckingLine : patch is null ? NotFoundLine : StatusSentence(patch.State);
        bool verified = patch?.State == PatchState.PatchedVerified;
        PatchChipState.Text = patch is null ? string.Empty : GameFilesScreen.TitleOf(patch.State);
        AutomationProperties.SetName(PatchChip, patch is null ? ChipName : $"{ChipName}: {PatchChipState.Text}");
        PatchChipIcon.Data = this.FindResource(verified ? "IconShield" : "IconAlert") as Geometry;
        PatchChipIcon.Classes.Set(OkClass, verified);
        PatchChipIcon.Classes.Set(WarnClass, !verified);
        hasPatch = patch is not null;
        ShowCluster();
    }

    // The concept's Play sprite, or the vector teal button when the art has none.
    public void ShowSprites(IImage? playButton)
    {
        PlaySprite.Source = playButton;
        PlaySprite.IsVisible = playButton is not null;
        PlayFallback.IsVisible = playButton is null;
    }

    public void SetPlatform(bool isAndroid)
    {
        android = isAndroid;
        ShowCluster();
    }

    // Title size clamp(2.5rem, 5.4vw, 4.6rem) with the top line at half size; the tight line height suits Lithos only (the system font's glyphs would be cut).
    public void FitTitle(double stageWidth)
    {
        double title = Math.Clamp(stageWidth * TitleViewportShare, TitleMinimum, TitleMaximum);
        TitleMain.FontSize = title;
        TitleMain.LineHeight = DataFolderFonts.IsInUse(TitleMain.FontFamily) ? title * TitleLineHeight : double.NaN;
        TitleTop.FontSize = title / 2;
        TitleTop.Margin = new Thickness(0, 0, 0, title / 2 * 0.12);
    }

    private void ShowCluster()
    {
        HomeLine.Text = android ? AndroidLine : windowsLine;
        PlayRow.IsVisible = !android;
        Chips.IsVisible = !android && hasPatch;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: the stage, launcher/App/MainWindow.axaml.cs, calls ShowStatus, ShowSprites, SetPlatform and FitTitle)
}
