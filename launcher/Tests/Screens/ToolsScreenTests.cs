// FILE: launcher/Tests/Screens/ToolsScreenTests.cs
// WHAT: Headless tests of the Tools screen's adb row with stubbed actions (no adb runs, settings.json is never written, no page opens): found on PATH with its path and version, chosen in Tools, not found with what it is needed for; "Choose adb.exe…" remembering a file and reading the status again, a refused file's sentence, a cancelled picker changing nothing; "Set up" saying the page opened.
// ROLE: Tests
// TALKS TO: launcher/App/Screens/ToolsScreen.axaml, launcher/App/Screens/ToolsScreen.axaml.cs, launcher/App/Design/Spring.cs, launcher/Tests/Screens/GameFilesScreenTests.cs, launcher/Core/Actions/ToolsActions.cs, launcher/Core/Actions/AndroidActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/SdkTool.cs, launcher/Core/Shapes/SdkToolOrigin.cs
// EDIT HERE: StubActions answers "adb not found" and fails the test on any other action; Status builds an sdk-status answer.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;
using EEH.Launcher.Screens;
using Xunit;

namespace EEH.Tests;

public sealed class ToolsScreenTests
{
    private const string AdbPath = "C:\\fake\\platform-tools\\adb.exe";
    private const string AdbVersion = "Android Debug Bridge version 1.0.41";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static void StubActions(ToolsScreen screen)
    {
        screen.SdkStatusAction = () => Status(new SdkTool("android-platform-tools", "Android platform-tools (adb)", false));
        screen.RememberAdbAction = _ => throw new Xunit.Sdk.XunitException("remembering adb was not stubbed");
        screen.OpenSetupPageAction = () => throw new Xunit.Sdk.XunitException("the Set up page was not stubbed");
        screen.PickAdbAction = _ => throw new Xunit.Sdk.XunitException("the adb picker was not stubbed");
    }

    private static ActionResult Status(SdkTool adb) =>
        ActionResult.Success(new Dictionary<string, object?> { [ToolsActions.SdksKey] = new List<SdkTool> { adb } });

    private static SdkTool Found(SdkToolOrigin origin) => new("android-platform-tools", "Android platform-tools (adb)", true, AdbPath, AdbVersion, origin);

    private static ToolsScreen Open(Func<ActionResult> status)
    {
        var screen = new ToolsScreen();
        StubActions(screen);
        screen.SdkStatusAction = status;
        var window = new Window { Width = 1280, Height = 800, Content = screen };
        Spring.SetReducedMotion(window, true);
        window.Show();
        GameFilesScreenTests.Wait(screen.RefreshAsync());
        return screen;
    }

    private static void Click(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    // ===== 3. RUN: what executes when this file is used =====
    [AvaloniaFact]
    public void AdbOnPathShowsItsPathAndVersion()
    {
        ToolsScreen screen = Open(() => Status(Found(SdkToolOrigin.Path)));
        Assert.Equal($"Found on PATH: {AdbPath}. {AdbVersion}", screen.AdbText);
        Assert.True(screen.AdbFound);
        Assert.Equal(string.Empty, screen.StatusLine);
    }

    [AvaloniaFact]
    public void MissingAdbSaysWhatItIsNeededFor()
    {
        var screen = new ToolsScreen();
        StubActions(screen);
        var window = new Window { Content = screen };
        window.Show();
        Assert.Equal(ToolsScreen.CheckingLine, screen.AdbText);
        GameFilesScreenTests.Wait(screen.RefreshAsync());
        Assert.Equal(ToolsScreen.MissingLine, screen.AdbText);
        Assert.False(screen.AdbFound);
        Assert.Contains("download page", AutomationProperties.GetName(screen.SetUp));
    }

    [AvaloniaFact]
    public void ChoosingAdbRemembersItAndReadsTheStatusAgain()
    {
        var remembered = new List<string>();
        SdkTool current = new("android-platform-tools", "Android platform-tools (adb)", false);
        ToolsScreen screen = Open(() => Status(current));
        screen.PickAdbAction = _ => Task.FromResult<string?>(AdbPath);
        screen.RememberAdbAction = path =>
        {
            remembered.Add(path);
            current = Found(SdkToolOrigin.Settings);
            return ActionResult.Success(new Dictionary<string, object?> { [AndroidActions.AdbKey] = current });
        };
        Click(screen.Choose);
        GameFilesScreenTests.Wait(screen.LastChoice);
        Assert.Equal([AdbPath], remembered);
        Assert.Equal(ToolsScreen.RememberedLine, screen.StatusLine);
        Assert.Equal($"Chosen in Tools: {AdbPath}. {AdbVersion}", screen.AdbText);
        Assert.True(screen.AdbFound);
    }

    [AvaloniaFact]
    public void ARefusedFileIsSaidAndACancelledPickerChangesNothing()
    {
        ToolsScreen screen = Open(() => Status(new SdkTool("android-platform-tools", "Android platform-tools (adb)", false)));
        screen.PickAdbAction = _ => Task.FromResult<string?>(null);
        Click(screen.Choose);
        GameFilesScreenTests.Wait(screen.LastChoice);
        Assert.Equal(string.Empty, screen.StatusLine);
        screen.PickAdbAction = _ => Task.FromResult<string?>("C:\\fake\\notepad.exe");
        screen.RememberAdbAction = _ => ActionResult.Failure(ErrorCode.AdbNotFound, "C:\\fake\\notepad.exe did not answer as adb. Nothing was remembered.");
        Click(screen.Choose);
        GameFilesScreenTests.Wait(screen.LastChoice);
        Assert.Equal("C:\\fake\\notepad.exe did not answer as adb. Nothing was remembered.", screen.StatusLine);
        Assert.Equal(ToolsScreen.MissingLine, screen.AdbText);
        Assert.True(screen.Choose.IsEnabled);
    }

    [AvaloniaFact]
    public void SetUpSaysThePageOpenedOrWhyNot()
    {
        ToolsScreen screen = Open(() => Status(new SdkTool("android-platform-tools", "Android platform-tools (adb)", false)));
        int opened = 0;
        screen.OpenSetupPageAction = () =>
        {
            opened++;
            return ActionResult.Success(new Dictionary<string, object?>());
        };
        Click(screen.SetUp);
        GameFilesScreenTests.Wait(screen.LastSetUp);
        Assert.Equal(1, opened);
        Assert.Equal(ToolsScreen.PageLine, screen.StatusLine);
        screen.OpenSetupPageAction = () => throw new InvalidOperationException("no browser");
        Click(screen.SetUp);
        GameFilesScreenTests.Wait(screen.LastSetUp);
        Assert.Equal("Tools stopped: no browser", screen.StatusLine);
    }
}
