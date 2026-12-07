// FILE: launcher/Tests/Screens/HomeAndroidImportSectionTests.cs
// WHAT: Headless tests of the Android import sheet's own details (Phase 9a fix stage) with stubbed actions: Refresh keeps the focus in the sheet and ignores a press while a list runs; a Tab from focus that left the card comes back into it; the confirm button turned off while focused hands the focus to the card; the sources are one Tab stop moved by the arrow keys; the path field comes before Browse; Enter in the path field imports while Import is on; the progress step words change only with the step (polite) while the amounts are not live and the bar is a named ProgressBar; the result states its checks; a refusal shows in the warn note; a build row's icon is drawn when the builds were read before the sheet showed; Choose adb.exe when adb is missing; the reason no phone is ready; Home's OBB button named apart from the sheet's.
// ROLE: Tests
// TALKS TO: launcher/App/Screens/HomeAndroidImportSection.axaml, launcher/App/Screens/HomeAndroidImportSection.axaml.cs, launcher/App/Screens/HomeAndroidWording.cs, launcher/App/Design/Sheet.axaml, launcher/App/Design/Sheet.axaml.cs, launcher/App/Design/IconGlyph.cs, launcher/Tests/Screens/HomeAndroidSectionTests.cs, launcher/Tests/Screens/GameFilesScreenTests.cs, launcher/Tests/Screens/HomeSessionTests.cs, launcher/Core/Actions/AndroidActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/AndroidImportArguments.cs, launcher/Core/Shapes/AndroidImportOutcome.cs, launcher/Core/Shapes/AndroidImportResult.cs, launcher/Core/Shapes/AndroidDevice.cs, launcher/Core/Shapes/AndroidDeviceState.cs, launcher/Core/Shapes/AndroidSourceKind.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/SdkTool.cs, launcher/Core/Shapes/SdkToolOrigin.cs
// EDIT HERE: the window, the stubs and the key presses are HomeAndroidSectionTests' helpers.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;
using EEH.Launcher.Screens;
using Xunit;

namespace EEH.Tests;

public sealed class HomeAndroidImportSectionTests
{
    private static readonly SdkTool Adb = new("android-platform-tools", "Android platform-tools (adb)", true, "C:\\fake\\adb.exe", "Android Debug Bridge version 1.0.41", SdkToolOrigin.Settings);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    private static ActionResult Phones(params AndroidDevice[] phones) => ActionResult.Success(new Dictionary<string, object?>
    {
        [AndroidActions.AdbKey] = Adb,
        [AndroidActions.DevicesKey] = phones.ToList(),
    });

    private static void AssertInside(Window window, Sheet sheet)
    {
        object? focused = HomeAndroidSectionTests.Focused(window);
        Assert.True(focused is Visual visual && sheet.IsVisualAncestorOf(visual), $"the focus left the sheet: {focused}");
    }

    // ===== 3. RUN: what executes when this file is used =====
    // Finding 15: Refresh pressed from the keyboard stays focused and on while the phones are listed; a second press then is ignored.
    [AvaloniaFact]
    public void RefreshKeepsTheFocusInsideTheSheet()
    {
        var (window, section, sheet) = HomeAndroidSectionTests.Open();
        var release = new ManualResetEventSlim();
        int calls = 0;
        section.ImportSection.DevicesAction = _ =>
        {
            Interlocked.Increment(ref calls);
            release.Wait(TimeSpan.FromSeconds(10));
            return Phones();
        };
        HomeAndroidSectionTests.OpenSheet(section, sheet);
        section.ImportSection.SourceRow(AndroidSourceKind.Adb).IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        HomeSessionTests.Until(() => Volatile.Read(ref calls) == 1);
        Button refresh = section.ImportSection.Refresh;
        refresh.Focus(NavigationMethod.Tab);
        HomeAndroidSectionTests.Press(window, PhysicalKey.Enter);
        Assert.True(refresh.IsEnabled);
        Assert.Same(refresh, HomeAndroidSectionTests.Focused(window));
        Assert.Equal(1, Volatile.Read(ref calls));
        release.Set();
        GameFilesScreenTests.Wait(section.ImportSection.LastDevices);
        Assert.Same(refresh, HomeAndroidSectionTests.Focused(window));
        HomeAndroidSectionTests.Press(window, PhysicalKey.Tab);
        AssertInside(window, sheet);
    }

    // The sheet catches Tab at the window while it is open, so focus that fell out of the card (to the window itself, as when a focused control is turned
    // off, or to a control behind the scrim) comes back into it, forwards and backwards.
    [AvaloniaFact]
    public void TabFromOutsideTheCardComesBackIntoIt()
    {
        var (window, section, sheet) = HomeAndroidSectionTests.Open();
        HomeAndroidSectionTests.OpenSheet(section, sheet);
        Button browse = section.ImportSection.Browse;
        browse.Focus(NavigationMethod.Tab);
        browse.IsEnabled = false;
        Dispatcher.UIThread.RunJobs();
        Assert.NotSame(browse, HomeAndroidSectionTests.Focused(window));
        Assert.False(HomeAndroidSectionTests.Focused(window) is Visual inside && sheet.IsVisualAncestorOf(inside), $"the focus stayed in the card: {HomeAndroidSectionTests.Focused(window)}");
        HomeAndroidSectionTests.Press(window, PhysicalKey.Tab);
        AssertInside(window, sheet);
        section.Add.Focus(NavigationMethod.Pointer);
        Assert.Same(section.Add, HomeAndroidSectionTests.Focused(window));
        HomeAndroidSectionTests.Press(window, PhysicalKey.Tab, RawInputModifiers.Shift);
        AssertInside(window, sheet);
    }

    // The confirm button turned off while it has the focus hands the focus to another stop of the card first.
    [AvaloniaFact]
    public void TurningTheFocusedConfirmOffKeepsTheFocusInTheCard()
    {
        var (window, section, sheet) = HomeAndroidSectionTests.Open();
        HomeAndroidSectionTests.OpenSheet(section, sheet);
        HomeAndroidSectionTests.Type(section.ImportSection.PathField, "D:\\x\\Elements.xapk");
        sheet.Confirm.Focus(NavigationMethod.Tab);
        Assert.Same(sheet.Confirm, HomeAndroidSectionTests.Focused(window));
        HomeAndroidSectionTests.Type(section.ImportSection.PathField, string.Empty);
        Assert.False(sheet.Confirm.IsEnabled);
        AssertInside(window, sheet);
        Assert.NotSame(sheet.Confirm, HomeAndroidSectionTests.Focused(window));
    }

    // Finding 18: the sources are one Tab stop (the chosen row); Down and Up move and choose; Tab goes from the path field to Browse.
    [AvaloniaFact]
    public void TheSourcesAreOneTabStopMovedByTheArrows()
    {
        var (window, section, sheet) = HomeAndroidSectionTests.Open();
        HomeAndroidSectionTests.OpenSheet(section, sheet);
        var importer = section.ImportSection;
        Assert.Equal([false, true, false, false, false], Enum.GetValues<AndroidSourceKind>().Select(kind => KeyboardNavigation.GetIsTabStop(importer.SourceRow(kind))));
        Assert.Same(importer.SourceRow(AndroidSourceKind.Xapk), HomeAndroidSectionTests.Focused(window));
        HomeAndroidSectionTests.Press(window, PhysicalKey.ArrowDown);
        Assert.Equal(AndroidSourceKind.Files, importer.Source);
        Assert.Same(importer.SourceRow(AndroidSourceKind.Files), HomeAndroidSectionTests.Focused(window));
        Assert.True(KeyboardNavigation.GetIsTabStop(importer.SourceRow(AndroidSourceKind.Files)));
        Assert.False(KeyboardNavigation.GetIsTabStop(importer.SourceRow(AndroidSourceKind.Xapk)));
        HomeAndroidSectionTests.Press(window, PhysicalKey.ArrowUp);
        HomeAndroidSectionTests.Press(window, PhysicalKey.ArrowUp);
        Assert.Equal(AndroidSourceKind.Apk, importer.Source);
        HomeAndroidSectionTests.Press(window, PhysicalKey.Tab);
        Assert.Same(importer.PathField, HomeAndroidSectionTests.Focused(window));
        HomeAndroidSectionTests.Press(window, PhysicalKey.Tab);
        Assert.Same(importer.Browse, HomeAndroidSectionTests.Focused(window));
    }

    // Finding 18: Enter in the path field answers Import while it is on, and does nothing while it is off.
    [AvaloniaFact]
    public void EnterInThePathFieldImports()
    {
        var (window, section, sheet) = HomeAndroidSectionTests.Open();
        var given = new List<AndroidImportArguments>();
        section.ImportAction = (arguments, _, _) =>
        {
            given.Add(arguments);
            return ActionResult.Failure(ErrorCode.AndroidSourceInvalid, "x.xapk: the archive is damaged or cut short. Nothing was imported.");
        };
        HomeAndroidSectionTests.OpenSheet(section, sheet);
        TextBox field = section.ImportSection.PathField;
        field.Focus(NavigationMethod.Tab);
        HomeAndroidSectionTests.Press(window, PhysicalKey.Enter);
        Assert.Empty(given);
        HomeAndroidSectionTests.Type(field, "D:\\x\\x.xapk");
        field.Focus(NavigationMethod.Tab);
        HomeAndroidSectionTests.Press(window, PhysicalKey.Enter);
        GameFilesScreenTests.Wait(section.LastImport);
        Assert.Equal([new AndroidImportArguments(AndroidSourceKind.Xapk, Path: "D:\\x\\x.xapk")], given);
        // Finding 23: a refusal shows in the warn note, not the plain status line.
        Assert.True(section.ImportSection.StatusIsWarning);
        Assert.Equal("x.xapk: the archive is damaged or cut short. Nothing was imported.", section.ImportSection.StatusLine);
    }

    // Finding 16: the polite step line changes once per step, the amounts are not live, and the bar is a ProgressBar named by its amounts.
    [AvaloniaFact]
    public void ProgressSpeaksEachStepOnceAndTheBarIsAProgressBar()
    {
        var importer = new HomeAndroidImportSection();
        var window = new Window { Content = importer };
        window.Show();
        TextBlock step = importer.FindControl<TextBlock>("StepText")!;
        TextBlock amount = importer.FindControl<TextBlock>("AmountText")!;
        Assert.Equal((AutomationLiveSetting.Polite, AutomationLiveSetting.Off), (AutomationProperties.GetLiveSetting(step), AutomationProperties.GetLiveSetting(amount)));
        importer.StartProgress();
        var said = new List<string?>();
        using IDisposable watch = step.GetObservable(TextBlock.TextProperty).Subscribe(new Watcher(said));
        for (int done = 0; done <= 2000; done += 200)
        {
            importer.ShowProgress(new ProgressLine(AndroidActions.CopyingStep, done, 2000));
        }
        importer.ShowProgress(new ProgressLine(AndroidActions.CheckingStep, 1, 3));
        Assert.Equal(["Reading the source", "Copying the files", "Checking the build"], said);
        AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(importer.ProgressBar);
        Assert.Equal(AutomationControlType.ProgressBar, peer.GetAutomationControlType());
        importer.ShowProgress(new ProgressLine(AndroidActions.CopyingStep, 1000, 2000));
        Assert.Equal("1 of 2 MB", importer.AmountLine);
        Assert.Equal("Copying the files: 1 of 2 MB", peer.GetName());
        Assert.StartsWith("Pulling the files from the phone", HomeAndroidWording.ImportingBody(AndroidSourceKind.Adb));
        Assert.StartsWith("Copying the files", HomeAndroidWording.ImportingBody(AndroidSourceKind.Folder));
    }

    // Finding 19: the result states the checks the import passed; an OBB warning replaces the OBB line.
    [AvaloniaFact]
    public void TheResultStatesItsChecks()
    {
        var importer = new HomeAndroidImportSection();
        importer.ShowResult(new AndroidImportResult(AndroidImportOutcome.Imported, HomeAndroidSectionTests.Folder, HomeAndroidSectionTests.Build(withObb: true)));
        Assert.Equal(["Package com.gamevil.elements, version code 914, read from the APK", "OBB matches version code 914", "1 split APK kept with the base", "Every file's SHA-256 recorded"], importer.CheckLines);
        importer.ShowResult(new AndroidImportResult(AndroidImportOutcome.Imported, HomeAndroidSectionTests.Folder, HomeAndroidSectionTests.Build(withObb: false, HomeAndroidSectionTests.ObbWarning)));
        Assert.DoesNotContain(importer.CheckLines, line => line.StartsWith("OBB", StringComparison.Ordinal));
        Assert.Contains(HomeAndroidSectionTests.MissingObb, importer.ResultLines);
        Assert.Equal(("Android build repaired", true), (HomeAndroidWording.Outcome(AndroidImportOutcome.Repaired, HomeAndroidSectionTests.Build(true)).Title, HomeAndroidWording.Outcome(AndroidImportOutcome.Repaired, HomeAndroidSectionTests.Build(true)).Line.Contains("missing or damaged")));
    }

    // Finding 17: builds read before the sheet ever showed still draw their phone icon once it shows.
    [AvaloniaFact]
    public void ABuildRowReadBeforeTheSheetHasItsIcon()
    {
        var (_, section, sheet) = HomeAndroidSectionTests.Open(HomeAndroidSectionTests.Build(withObb: true));
        HomeAndroidSectionTests.OpenSheet(section, sheet);
        IconGlyph glyph = section.ImportSection.BuildRows.Single().GetLogicalDescendants().OfType<IconGlyph>().Single();
        Assert.NotNull(glyph.Data);
    }

    // Finding 21: adb missing offers Choose adb.exe (the Tools picker and RememberAdb), then lists the phones; with no ready phone the adb line says why.
    [AvaloniaFact]
    public void AMissingAdbCanBeChosenAndANotReadyPhoneIsExplained()
    {
        var (_, section, sheet) = HomeAndroidSectionTests.Open();
        var importer = section.ImportSection;
        importer.DevicesAction = _ => ActionResult.Failure(ErrorCode.AdbNotFound, "adb.exe (Android platform-tools) was not found.");
        var remembered = new List<string>();
        importer.PickAdbAction = _ => Task.FromResult<string?>("C:\\fake\\adb.exe");
        importer.RememberAdbAction = path =>
        {
            remembered.Add(path);
            importer.DevicesAction = _ => Phones(new AndroidDevice("emulator-5554", AndroidDeviceState.Unauthorized, "unauthorized"));
            return ActionResult.Success(new Dictionary<string, object?> { [AndroidActions.AdbKey] = Adb });
        };
        HomeAndroidSectionTests.OpenSheet(section, sheet);
        importer.SourceRow(AndroidSourceKind.Adb).IsChecked = true;
        GameFilesScreenTests.Wait(importer.LastDevices);
        Assert.True(importer.ChooseAdb.IsVisible);
        HomeAndroidSectionTests.Click(importer.ChooseAdb);
        GameFilesScreenTests.Wait(importer.LastDevices);
        Assert.Equal(["C:\\fake\\adb.exe"], remembered);
        Assert.False(importer.ChooseAdb.IsVisible);
        Assert.Equal("adb: C:\\fake\\adb.exe (Android Debug Bridge version 1.0.41). No phone is ready: emulator-5554 is waiting for you: unlock the phone and accept \"Allow USB debugging?\".", importer.AdbLine);
        Assert.Null(importer.Arguments);
    }

    // Finding 22: Home's "Add the OBB file" is named for its build, apart from the sheet's confirm button of the same word.
    [AvaloniaFact]
    public void HomesObbButtonIsNamedApartFromTheSheets()
    {
        var (_, section, _) = HomeAndroidSectionTests.Open(HomeAndroidSectionTests.Build(withObb: false, HomeAndroidSectionTests.ObbWarning));
        Assert.Equal("Add the OBB file for Android build 1.6.7", AutomationProperties.GetName(section.AddObb));
        Assert.NotEqual(HomeAndroidWording.AddObbName, AutomationProperties.GetName(section.AddObb));
        Assert.Equal(HomeAndroidWording.PatchLine, section.Detail);
    }

    // Collects the values an observable gives (Avalonia's observables take an IObserver).
    private sealed class Watcher(List<string?> seen) : IObserver<string?>
    {
        public void OnNext(string? value) => seen.Add(value);

        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }
    }
}
