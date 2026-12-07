// FILE: launcher/Tests/Screens/HomeAndroidSectionTests.cs
// WHAT: Headless tests of Home's Android cluster and its import sheet with stubbed actions (no file is read, no build is written, no adb runs, no dialog opens): the waiting line (with its reason) and the teal button with nothing imported; an imported build's line with the patch sentence and no Play; a missing main OBB with "Add the OBB file", which lists every stored APK under Separate files; the five sources with their field names and Import off until the input is complete; progress with the step words, the amounts and the source's body, and Stop cancelling the token; the result with files and warnings; the rust replace question (Cancel first) and the repeat with replace; Remove asking first; the phone rows (the first ready phone chosen, adb missing said plainly); Browse adding files to the list; a refusal and an exception shown under the sources; Tab kept inside the sheet and Escape closing it. The import section's own keyboard, phone and result details are in launcher/Tests/Screens/HomeAndroidImportSectionTests.cs, which uses the helpers here.
// ROLE: Tests
// TALKS TO: launcher/App/Screens/HomeAndroidSection.axaml, launcher/App/Screens/HomeAndroidSection.axaml.cs, launcher/App/Screens/HomeAndroidWording.cs, launcher/App/Design/Sheet.axaml, launcher/App/Design/Sheet.axaml.cs, launcher/App/Design/Spring.cs, launcher/Tests/Screens/GameFilesScreenTests.cs, launcher/Tests/Screens/HomeSessionTests.cs, launcher/Core/Actions/AndroidActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/AndroidBuild.cs, launcher/Core/Shapes/AndroidBuildEntry.cs, launcher/Core/Shapes/AndroidBuildFile.cs, launcher/Core/Shapes/AndroidImportResult.cs, launcher/Core/Shapes/AndroidImportArguments.cs, launcher/Core/Shapes/AndroidDevice.cs, launcher/Core/Shapes/AndroidDeviceState.cs, launcher/Core/Shapes/AndroidFileRole.cs, launcher/Core/Shapes/AndroidImportOutcome.cs, launcher/Core/Shapes/AndroidSource.cs, launcher/Core/Shapes/AndroidSourceKind.cs, launcher/Core/Shapes/AndroidWarning.cs, launcher/Core/Shapes/AndroidWarningKind.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/Core/Shapes/SdkTool.cs, launcher/Core/Shapes/SdkToolOrigin.cs
// EDIT HERE: StubActions answers "none imported" and fails the test on any other action; Open gives a window with the cluster and a sheet (motion reduced, so every spring jumps).

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;
using EEH.Launcher.Screens;
using Xunit;

namespace EEH.Tests;

public sealed class HomeAndroidSectionTests
{
    internal const string Folder = "C:\\eeh-no-such-data\\android\\914";
    internal const string MissingObb = "There is no main OBB (main.914.com.gamevil.elements.obb): the game cannot load its data without it.";
    private static readonly DateTimeOffset When = new(2026, 12, 7, 9, 30, 0, TimeSpan.Zero);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static void StubActions(HomeAndroidSection section)
    {
        section.ListAction = () => Listed();
        section.ImportAction = (_, _, _) => throw new Xunit.Sdk.XunitException("the Android import was not stubbed");
        section.RemoveAction = _ => throw new Xunit.Sdk.XunitException("the Android removal was not stubbed");
        section.ImportSection.DevicesAction = _ => throw new Xunit.Sdk.XunitException("the phone list was not stubbed");
        section.ImportSection.PickFilesAction = (_, _) => throw new Xunit.Sdk.XunitException("the file picker was not stubbed");
        section.ImportSection.PickFolderAction = _ => throw new Xunit.Sdk.XunitException("the folder picker was not stubbed");
    }

    internal static AndroidBuild Build(bool withObb, params AndroidWarning[] warnings)
    {
        var files = new List<AndroidBuildFile>
        {
            new(AndroidFileRole.Base, "base.apk", 25_397_896, new string('A', 64)),
            new(AndroidFileRole.Split, "split_config.arm64_v8a.apk", 1_200_000, new string('B', 64)),
        };
        if (withObb)
        {
            files.Add(new(AndroidFileRole.MainObb, "main.914.com.gamevil.elements.obb", 161_201_705, new string('C', 64)));
        }
        return new AndroidBuild("com.gamevil.elements", "1.6.7", 914, files, warnings, new AndroidSource(AndroidSourceKind.Xapk, "Elements.xapk"), When);
    }

    internal static AndroidWarning ObbWarning => new(AndroidWarningKind.MainObbMissing, MissingObb);

    internal static ActionResult Listed(params AndroidBuild[] builds) => ActionResult.Success(new Dictionary<string, object?>
    {
        [AndroidActions.BuildsKey] = builds.Select(build => new AndroidBuildEntry(Folder, build)).ToList(),
        [AndroidActions.UnreadableKey] = new List<string>(),
    });

    internal static ActionResult Imported(AndroidImportOutcome outcome, AndroidBuild build) =>
        ActionResult.Success(new Dictionary<string, object?> { [AndroidActions.ImportKey] = new AndroidImportResult(outcome, Folder, build) });

    internal static (Window Window, HomeAndroidSection Section, Sheet Sheet) Open(params AndroidBuild[] stored)
    {
        var section = new HomeAndroidSection();
        StubActions(section);
        section.ListAction = () => Listed(stored);
        var sheet = new Sheet();
        section.ImportSheet = sheet;
        var window = new Window { Width = 1280, Height = 800, Content = new Panel { Children = { section, sheet } } };
        Spring.SetReducedMotion(window, true);
        window.Show();
        GameFilesScreenTests.Wait(section.LoadAsync());
        return (window, section, sheet);
    }

    internal static void Click(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    internal static void OpenSheet(HomeAndroidSection section, Sheet sheet)
    {
        Click(section.Add);
        Dispatcher.UIThread.RunJobs();
        Assert.True(sheet.IsPresenting);
    }

    // TextBox raises TextChanged after the change is posted, so the sheet's Import follows once the jobs ran.
    internal static void Type(TextBox field, string text)
    {
        field.Text = text;
        Dispatcher.UIThread.RunJobs();
    }

    internal static object? Focused(Window window) => window.FocusManager?.GetFocusedElement();

    internal static void Press(Window window, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    // ===== 3. RUN: what executes when this file is used =====
    [AvaloniaFact]
    public void NothingImportedShowsTheWaitingLineAndTheTealButton()
    {
        var (_, section, _) = Open();
        Assert.Equal(HomeAndroidWording.WaitingLine, section.Line);
        Assert.Contains("so it can be inspected, patched and tested", section.Line);
        Assert.Equal(HomeAndroidWording.PatchLine, section.Detail);
        Assert.False(section.AddObb.IsVisible);
        Assert.Contains("btn-primary", section.Add.Classes);
        Assert.Equal(HomeAndroidWording.AddName, AutomationProperties.GetName(section.Add));
    }

    [AvaloniaFact]
    public void AnImportedBuildShowsItsLineAndSaysPlayingNeedsThePatch()
    {
        var (_, section, _) = Open(Build(withObb: true));
        Assert.Equal("Android build 1.6.7 (version code 914) is imported.", section.Line);
        Assert.Equal(HomeAndroidWording.PatchLine, section.Detail);
        Assert.Equal(string.Empty, section.Warning);
        Assert.False(section.AddObb.IsVisible);
        Assert.DoesNotContain("btn-primary", section.Add.Classes);
        Assert.DoesNotContain(section.GetVisualDescendants().OfType<Button>(), button => AutomationProperties.GetName(button) == "Play");
    }

    // The main OBB is missing: the warning shows, and "Add the OBB file" opens Separate files with every stored APK (base and split) already listed.
    [AvaloniaFact]
    public void AMissingMainObbOffersAddTheObbFileWithTheStoredApksListed()
    {
        var (_, section, sheet) = Open(Build(withObb: false, ObbWarning));
        Assert.Equal(MissingObb, section.Warning);
        Assert.True(section.AddObb.IsVisible);
        Click(section.AddObb);
        Assert.True(sheet.IsPresenting);
        Assert.Equal(AndroidSourceKind.Files, section.ImportSection.Source);
        Assert.Equal($"{Folder}\\base.apk; {Folder}\\split_config.arm64_v8a.apk; ", section.ImportSection.PathField.Text);
        Assert.Equal(HomeAndroidWording.ObbHint, section.ImportSection.StatusLine);
        Assert.Equal([$"{Folder}\\base.apk", $"{Folder}\\split_config.arm64_v8a.apk"], section.ImportSection.Arguments!.Files);
    }

    [AvaloniaFact]
    public void TheSheetOffersFiveSourcesAndImportWaitsForTheInput()
    {
        var (window, section, sheet) = Open();
        OpenSheet(section, sheet);
        var importer = section.ImportSection;
        Assert.Equal(HomeAndroidWording.AddName, sheet.Title);
        string[] names = Enum.GetValues<AndroidSourceKind>().Select(kind => AutomationProperties.GetName(importer.SourceRow(kind))!).ToArray();
        Assert.Equal(["APK file", "XAPK file", "Separate files", "Folder", "Phone over USB"], names);
        Assert.Same(importer.SourceRow(AndroidSourceKind.Xapk), Focused(window));
        Assert.False(sheet.Confirm.IsEnabled);
        importer.SourceRow(AndroidSourceKind.Apk).IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("APK file path", AutomationProperties.GetName(importer.PathField));
        Type(importer.PathField, "D:\\x\\com.gamevil.elements.apk");
        Assert.True(sheet.Confirm.IsEnabled);
        Assert.Equal(new AndroidImportArguments(AndroidSourceKind.Apk, Path: "D:\\x\\com.gamevil.elements.apk"), importer.Arguments);
        importer.SourceRow(AndroidSourceKind.Folder).IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(string.Empty, importer.PathField.Text);
        Assert.False(sheet.Confirm.IsEnabled);
        importer.SourceRow(AndroidSourceKind.Apk).IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("D:\\x\\com.gamevil.elements.apk", importer.PathField.Text);
    }

    // Import: the step line and bar while it runs, Stop in Cancel's place, the confirm off; then the result with its files and the warning, and
    // "Add the OBB file" as the confirm button because the main OBB is missing.
    [AvaloniaFact]
    public void ImportShowsProgressThenTheResultWithItsWarning()
    {
        var (_, section, sheet) = Open();
        var release = new ManualResetEventSlim();
        var given = new List<AndroidImportArguments>();
        AndroidBuild stored = Build(withObb: false, ObbWarning);
        section.ImportAction = (arguments, progress, _) =>
        {
            given.Add(arguments);
            progress.Report(new ProgressLine(AndroidActions.CopyingStep, 1000, 2000));
            release.Wait(TimeSpan.FromSeconds(10));
            return Imported(AndroidImportOutcome.Imported, stored);
        };
        section.ListAction = () => Listed(stored);
        OpenSheet(section, sheet);
        section.ImportSection.PathField.Text = "D:\\x\\Elements.xapk";
        Click(sheet.Confirm);
        HomeSessionTests.Until(() => section.ImportSection.StepLine == "Copying the files");
        Assert.Equal("1 of 2 MB", section.ImportSection.AmountLine);
        Assert.Equal(HomeAndroidWording.ImportingBody(AndroidSourceKind.Xapk), sheet.Body);
        Assert.Equal(0.5, section.ImportSection.ProgressShare);
        Assert.Equal((HomeAndroidWording.ImportingTitle, HomeAndroidWording.StopWord, false), (sheet.Title, sheet.Cancel.Content as string, sheet.Confirm.IsEnabled));
        release.Set();
        GameFilesScreenTests.Wait(section.LastImport);
        Assert.Equal([new AndroidImportArguments(AndroidSourceKind.Xapk, Path: "D:\\x\\Elements.xapk")], given);
        Assert.Equal("Android build imported", sheet.Title);
        Assert.Contains("1.6.7 (version code 914)", sheet.Body);
        Assert.Contains(section.ImportSection.ResultLines, line => line == "base.apk 25 MB");
        Assert.Contains(MissingObb, section.ImportSection.ResultLines);
        Assert.Equal((HomeAndroidWording.AddObbName, HomeAndroidWording.DoneWord), (sheet.Confirm.Content as string, sheet.Cancel.Content as string));
        Assert.Equal(MissingObb, section.Warning);
        Click(sheet.Confirm);
        Assert.Equal(AndroidSourceKind.Files, section.ImportSection.Source);
        Assert.StartsWith($"{Folder}\\base.apk; ", section.ImportSection.PathField.Text);
    }

    // Stop (and Escape) cancels the token; the core's CANCELLED sentence shows under the sources and the sheet stays.
    [AvaloniaFact]
    public void StopCancelsTheImport()
    {
        var (window, section, sheet) = Open();
        var started = new ManualResetEventSlim();
        var release = new ManualResetEventSlim();
        section.ImportAction = (_, _, cancellation) =>
        {
            started.Set();
            cancellation.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));
            release.Wait(TimeSpan.FromSeconds(10));
            return cancellation.IsCancellationRequested ? ActionResult.Failure(ErrorCode.Cancelled, "The import was stopped; nothing was stored.")
                : throw new Xunit.Sdk.XunitException("Stop did not cancel the token");
        };
        OpenSheet(section, sheet);
        section.ImportSection.PathField.Text = "D:\\x\\Elements.xapk";
        Click(sheet.Confirm);
        HomeSessionTests.Until(() => started.IsSet);
        Press(window, PhysicalKey.Escape);
        Assert.Equal(HomeAndroidWording.StoppingWord, sheet.Cancel.Content as string);
        Press(window, PhysicalKey.Escape);
        Assert.True(sheet.IsPresenting);
        release.Set();
        GameFilesScreenTests.Wait(section.LastImport);
        Assert.True(sheet.IsPresenting);
        Assert.Equal(HomeAndroidWording.AddName, sheet.Title);
        Assert.Equal("The import was stopped; nothing was stored.", section.ImportSection.StatusLine);
    }

    // ANDROID_VERSION_EXISTS: the rust Replace with Cancel focused; Cancel goes back to the sources, Replace repeats the import with replace true.
    [AvaloniaFact]
    public void ADifferentBuildOfTheSameVersionAsksBeforeReplacing()
    {
        var (window, section, sheet) = Open(Build(withObb: true));
        const string Exists = "Version 1.6.7 (version code 914) is already imported with other files (base.apk differs). Replace it? Your source files are not touched.";
        var given = new List<AndroidImportArguments>();
        section.ImportAction = (arguments, _, _) =>
        {
            given.Add(arguments);
            return arguments.Replace ? Imported(AndroidImportOutcome.Replaced, Build(withObb: true)) : ActionResult.Failure(ErrorCode.AndroidVersionExists, Exists);
        };
        OpenSheet(section, sheet);
        section.ImportSection.PathField.Text = "D:\\x\\Other.xapk";
        Click(sheet.Confirm);
        GameFilesScreenTests.Wait(section.LastImport);
        Assert.Equal((HomeAndroidWording.ReplaceTitle, Exists), (sheet.Title, sheet.Body));
        Assert.Contains("btn-destructive", sheet.Confirm.Classes);
        Assert.Same(sheet.Cancel, Focused(window));
        Click(sheet.Cancel);
        Assert.Equal(HomeAndroidWording.AddName, sheet.Title);
        Assert.Single(given);
        Click(sheet.Confirm);
        GameFilesScreenTests.Wait(section.LastImport);
        Click(sheet.Confirm);
        GameFilesScreenTests.Wait(section.LastImport);
        Assert.Equal([false, false, true], given.Select(arguments => arguments.Replace));
        Assert.Equal("Android build replaced", sheet.Title);
        Click(sheet.Confirm);
        Assert.False(sheet.IsOpen);
    }

    [AvaloniaFact]
    public void RemoveAsksFirstAndRemovesOnlyOnConfirm()
    {
        var (window, section, sheet) = Open(Build(withObb: true));
        var removed = new List<int?>();
        section.RemoveAction = arguments =>
        {
            removed.Add(arguments.VersionCode);
            section.ListAction = () => Listed();
            return ActionResult.Success(new Dictionary<string, object?> { [AndroidActions.RemovedKey] = 914 });
        };
        OpenSheet(section, sheet);
        Button remove = section.ImportSection.BuildRows.Single().GetLogicalDescendants().OfType<Button>().Single();
        Assert.Equal("Remove Android build 1.6.7", AutomationProperties.GetName(remove));
        Click(remove);
        Assert.Equal("Remove Android build 1.6.7?", sheet.Title);
        Assert.Contains("(188 MB)", sheet.Body);
        Assert.Contains("btn-destructive", sheet.Confirm.Classes);
        Assert.Same(sheet.Cancel, Focused(window));
        Click(sheet.Cancel);
        Assert.Empty(removed);
        Click(section.ImportSection.BuildRows.Single().GetLogicalDescendants().OfType<Button>().Single());
        Click(sheet.Confirm);
        GameFilesScreenTests.Wait(section.LastRemove);
        Assert.Equal(new int?[] { 914 }, removed);
        Assert.Equal("Removed Android build 1.6.7.", section.ImportSection.StatusLine);
        Assert.Empty(section.ImportSection.BuildRows);
        Assert.Equal(HomeAndroidWording.WaitingLine, section.Line);
    }

    // Phone: the adb line, one row per phone, a phone that is not ready shown but off, the first ready one chosen; without adb the core's sentence.
    [AvaloniaFact]
    public void ThePhoneSourceListsPhonesAndChoosesTheFirstReadyOne()
    {
        var (_, section, sheet) = Open();
        var adb = new SdkTool("android-platform-tools", "Android platform-tools (adb)", true, "C:\\fake\\adb.exe", "Android Debug Bridge version 1.0.41", SdkToolOrigin.Settings);
        section.ImportSection.DevicesAction = _ => ActionResult.Success(new Dictionary<string, object?>
        {
            [AndroidActions.AdbKey] = adb,
            [AndroidActions.DevicesKey] = new List<AndroidDevice>
            {
                new("emulator-5554", AndroidDeviceState.Unauthorized, "unauthorized"),
                new("R58M12ABCDE", AndroidDeviceState.Ready, "device", "SM_G973F", "beyond1ltexx", "beyond1"),
            },
        });
        OpenSheet(section, sheet);
        section.ImportSection.SourceRow(AndroidSourceKind.Adb).IsChecked = true;
        GameFilesScreenTests.Wait(section.ImportSection.LastDevices);
        Assert.Equal("adb: C:\\fake\\adb.exe (Android Debug Bridge version 1.0.41)", section.ImportSection.AdbLine);
        IReadOnlyList<RadioButton> phones = section.ImportSection.PhoneRows;
        Assert.Equal(["emulator-5554", "SM G973F (R58M12ABCDE)"], phones.Select(row => AutomationProperties.GetName(row)));
        Assert.False(phones[0].IsEnabled);
        Assert.True(phones[1].IsChecked);
        Assert.Equal(new AndroidImportArguments(AndroidSourceKind.Adb, Serial: "R58M12ABCDE"), section.ImportSection.Arguments);
        Assert.True(sheet.Confirm.IsEnabled);
        section.ImportSection.DevicesAction = _ => ActionResult.Failure(ErrorCode.AdbNotFound, "adb.exe (Android platform-tools) was not found.");
        Click(section.ImportSection.Refresh);
        GameFilesScreenTests.Wait(section.ImportSection.LastDevices);
        Assert.Equal("adb.exe (Android platform-tools) was not found.", section.ImportSection.AdbLine);
        Assert.Empty(section.ImportSection.PhoneRows);
        Assert.Null(section.ImportSection.Arguments);
        Assert.False(sheet.Confirm.IsEnabled);
    }

    [AvaloniaFact]
    public void BrowseAddsPickedFilesToSeparateFilesAndACancelledPickerChangesNothing()
    {
        var (_, section, sheet) = Open();
        OpenSheet(section, sheet);
        var importer = section.ImportSection;
        importer.SourceRow(AndroidSourceKind.Files).IsChecked = true;
        importer.PathField.Text = "D:\\x\\base.apk";
        importer.PickFilesAction = (_, kind) => Task.FromResult<IReadOnlyList<string>>(kind == AndroidSourceKind.Files ? ["D:\\x\\BASE.apk", "D:\\x\\main.914.com.gamevil.elements.obb"] : []);
        Click(importer.Browse);
        GameFilesScreenTests.Wait(importer.LastBrowse);
        Assert.Equal("D:\\x\\base.apk; D:\\x\\main.914.com.gamevil.elements.obb", importer.PathField.Text);
        importer.SourceRow(AndroidSourceKind.Folder).IsChecked = true;
        importer.PickFolderAction = _ => Task.FromResult<string?>(null);
        Click(importer.Browse);
        GameFilesScreenTests.Wait(importer.LastBrowse);
        Assert.Equal(string.Empty, importer.PathField.Text);
    }

    // A refusal (here: another package) and an exception are shown under the sources; the sheet stays so another source can be tried.
    [AvaloniaFact]
    public void ARefusalAndAnExceptionShowUnderTheSources()
    {
        var (_, section, sheet) = Open();
        section.ImportAction = (_, _, _) => ActionResult.Failure(ErrorCode.AndroidPackageMismatch, "x.apk is the Android package com.other, not Elements: Epic Heroes (com.gamevil.elements). Nothing was imported.");
        OpenSheet(section, sheet);
        section.ImportSection.PathField.Text = "D:\\x\\x.xapk";
        Click(sheet.Confirm);
        GameFilesScreenTests.Wait(section.LastImport);
        Assert.Contains("com.other", section.ImportSection.StatusLine);
        Assert.Equal(HomeAndroidWording.AddName, sheet.Title);
        section.ImportAction = (_, _, _) => throw new InvalidOperationException("disk gone");
        Click(sheet.Confirm);
        GameFilesScreenTests.Wait(section.LastImport);
        Assert.Equal("The Android import stopped: disk gone", section.ImportSection.StatusLine);
    }

    // Keyboard only: the sheet opens on the chosen source, Tab and Shift+Tab never leave the card, Escape closes it and focus goes back to the button.
    [AvaloniaFact]
    public void TabStaysInsideTheSheetAndEscapeClosesIt()
    {
        var (window, section, sheet) = Open();
        section.Add.Focus(NavigationMethod.Tab);
        OpenSheet(section, sheet);
        Type(section.ImportSection.PathField, "D:\\x\\Elements.xapk");
        Assert.True(sheet.Confirm.IsEnabled);
        var seen = new HashSet<object?>();
        for (int press = 0; press < 14; press++)
        {
            Press(window, PhysicalKey.Tab, press >= 11 ? RawInputModifiers.Shift : RawInputModifiers.None);
            object? focused = Focused(window);
            Assert.True(focused is Visual visual && sheet.IsVisualAncestorOf(visual), $"Tab left the sheet: {focused}");
            seen.Add(focused);
        }
        Assert.Contains(section.ImportSection.PathField, seen);
        Assert.Contains(sheet.Confirm, seen);
        Press(window, PhysicalKey.Escape);
        Assert.False(sheet.IsOpen);
        Assert.Same(section.Add, Focused(window));
    }
}
