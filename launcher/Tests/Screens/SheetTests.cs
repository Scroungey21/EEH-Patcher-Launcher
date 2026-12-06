// FILE: launcher/Tests/Screens/SheetTests.cs
// WHAT: Headless tests of the confirmation sheet design control: it opens on the confirm button, or on Cancel for a destructive question (Enter then changes nothing), Tab and Shift+Tab stay on its two buttons, Escape and Cancel answer false, the confirm button answers true, focus goes back to the control that opened it, a destructive question gets the rust button, the card is named for UI Automation and exposed as a window, and a second question while one is open answers false.
// ROLE: Tests
// TALKS TO: launcher/App/Design/Sheet.axaml, launcher/App/Design/Sheet.axaml.cs, launcher/App/Design/Spring.cs
// EDIT HERE: motion is reduced (every spring jumps), so the sheet is fully shown or hidden as soon as the jobs run.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using EEH.Launcher.Design;
using Xunit;

namespace EEH.Tests;

public sealed class SheetTests
{
    private const string Title = "Remove the offline patch?";
    private const string Body = "The original game DLL is put back and the helper removed.";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    private static (Window Window, Sheet Sheet, Button Opener) Open()
    {
        var sheet = new Sheet();
        var opener = new Button { Content = "Remove patch" };
        var window = new Window { Width = 1000, Height = 700, Content = new Panel { Children = { new StackPanel { Children = { opener } }, sheet } } };
        Spring.SetReducedMotion(window, true);
        window.Show();
        opener.Focus(NavigationMethod.Tab);
        Dispatcher.UIThread.RunJobs();
        return (window, sheet, opener);
    }

    private static object? Focused(Window window) => window.FocusManager?.GetFocusedElement();

    private static void Press(Window window, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    // ===== 3. RUN: what executes when this file is used =====
    [AvaloniaFact]
    public void AQuestionThatIsNotDestructiveOpensOnTheConfirmButtonAndKeepsTabInside()
    {
        var (window, sheet, _) = Open();
        Task<bool> asked = sheet.AskAsync("Repair the offline patch?", Body, "Repair", destructive: false);
        Dispatcher.UIThread.RunJobs();
        Assert.True(sheet.IsVisible);
        Assert.True(sheet.IsOpen);
        Assert.Same(sheet.Confirm, Focused(window));
        Assert.Equal(("Repair the offline patch?", Body, "Repair"), (sheet.Title, sheet.Body, sheet.Confirm.Content as string));
        Press(window, PhysicalKey.Tab);
        Assert.Same(sheet.Cancel, Focused(window));
        Press(window, PhysicalKey.Tab);
        Assert.Same(sheet.Confirm, Focused(window));
        Press(window, PhysicalKey.Tab, RawInputModifiers.Shift);
        Assert.Same(sheet.Cancel, Focused(window));
        Assert.False(asked.IsCompleted);
    }

    // A destructive question (Remove patch, Roll back) opens on Cancel: Enter pressed by habit answers false and changes nothing.
    [AvaloniaFact]
    public void ADestructiveQuestionOpensOnCancelSoEnterChangesNothing()
    {
        var (window, sheet, opener) = Open();
        Task<bool> asked = sheet.AskAsync(Title, Body, "Remove patch", destructive: true);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(sheet.Cancel, Focused(window));
        Press(window, PhysicalKey.Tab);
        Assert.Same(sheet.Confirm, Focused(window));
        Press(window, PhysicalKey.Tab);
        Assert.Same(sheet.Cancel, Focused(window));
        Press(window, PhysicalKey.Enter);
        Assert.True(asked.IsCompleted);
        Assert.False(asked.Result);
        Assert.Same(opener, Focused(window));
    }

    [AvaloniaFact]
    public void EscapeAnswersFalseAndGivesFocusBack()
    {
        var (window, sheet, opener) = Open();
        Task<bool> asked = sheet.AskAsync(Title, Body, "Remove patch", destructive: true);
        Dispatcher.UIThread.RunJobs();
        Press(window, PhysicalKey.Escape);
        Assert.True(asked.IsCompleted);
        Assert.False(asked.Result);
        Assert.False(sheet.IsOpen);
        Assert.False(sheet.IsVisible);
        Assert.Same(opener, Focused(window));
    }

    [AvaloniaFact]
    public void CancelAnswersFalseAndConfirmAnswersTrue()
    {
        var (_, sheet, _) = Open();
        Task<bool> cancelled = sheet.AskAsync(Title, Body, "Remove patch", destructive: true);
        sheet.Cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.False(cancelled.Result);
        Task<bool> confirmed = sheet.AskAsync(Title, Body, "Remove patch", destructive: true);
        sheet.Confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.True(confirmed.Result);
    }

    [AvaloniaFact]
    public void ADestructiveQuestionGetsTheRustButtonAndTheCardIsNamed()
    {
        var (_, sheet, _) = Open();
        _ = sheet.AskAsync(Title, Body, "Remove patch", destructive: true);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("btn-destructive", sheet.Confirm.Classes);
        Assert.DoesNotContain("btn-primary", sheet.Confirm.Classes);
        Border card = sheet.FindControl<Border>("Card")!;
        Assert.Equal(Title, AutomationProperties.GetName(card));
        Assert.Equal(Body, AutomationProperties.GetHelpText(card));
        Assert.Equal(Avalonia.Automation.Peers.AutomationControlType.Window, AutomationProperties.GetControlTypeOverride(card));
        Assert.True(AutomationProperties.GetIsControlElementOverride(card));
        sheet.Dismiss();
        _ = sheet.AskAsync("Repair?", "Again.", "Repair", destructive: false);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("btn-primary", sheet.Confirm.Classes);
        Assert.DoesNotContain("btn-destructive", sheet.Confirm.Classes);
    }

    [AvaloniaFact]
    public void ASecondQuestionWhileOneIsOpenAnswersFalse()
    {
        var (_, sheet, _) = Open();
        Task<bool> first = sheet.AskAsync(Title, Body, "Remove patch", destructive: true);
        Task<bool> second = sheet.AskAsync("Roll back the game files?", "Other.", "Roll back", destructive: true);
        Assert.True(second.IsCompleted);
        Assert.False(second.Result);
        Assert.Equal(Title, sheet.Title);
        Assert.False(first.IsCompleted);
    }
}
