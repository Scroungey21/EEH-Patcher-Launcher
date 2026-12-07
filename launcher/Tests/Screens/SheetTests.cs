// FILE: launcher/Tests/Screens/SheetTests.cs
// WHAT: Headless tests of the confirmation sheet design control: it opens on the confirm button, or on Cancel for a destructive question (Enter then changes nothing), Tab and Shift+Tab stay on its two buttons, Escape and Cancel answer false, the confirm button answers true, focus goes back to the control that opened it, a destructive question gets the rust button, the card is named for UI Automation and exposed as a window, and a second question while one is open answers false; the name question (Rename, Duplicate) opens on its field, keeps its button off while the name is empty and answers the trimmed name; a presented sheet (the Android import) hands Escape, Cancel and the confirm button to its section without closing, is reworded by Change (Cancel hidden when asked), keeps Tab on its content's stops and the confirm button only while on, and ends at Finish with focus back on the opener.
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

    // The name question (Rename, Duplicate): it opens on the field with the name selected, Tab walks field, Cancel and the button,
    // an empty name keeps the button off and Enter does nothing, Enter answers the trimmed name, Escape answers null.
    [AvaloniaFact]
    public void TheNameQuestionOpensOnTheFieldAndAnswersTheTrimmedName()
    {
        var (window, sheet, opener) = Open();
        Task<string?> asked = sheet.AskNameAsync("Duplicate Main", "Body", "Duplicate", "Profile name", "Main (2)", 40);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(sheet.NameField, Focused(window));
        Assert.Equal(("Main (2)", 40, "Profile name"), (sheet.NameField.Text, sheet.NameField.MaxLength, AutomationProperties.GetName(sheet.NameField)));
        Press(window, PhysicalKey.Tab);
        Assert.Same(sheet.Cancel, Focused(window));
        Press(window, PhysicalKey.Tab);
        Assert.Same(sheet.Confirm, Focused(window));
        Press(window, PhysicalKey.Tab);
        Assert.Same(sheet.NameField, Focused(window));
        sheet.NameField.Text = "   ";
        Dispatcher.UIThread.RunJobs();
        Assert.False(sheet.Confirm.IsEnabled);
        Press(window, PhysicalKey.Enter);
        Assert.False(asked.IsCompleted);
        sheet.NameField.Text = "  Speedrun  ";
        Dispatcher.UIThread.RunJobs();
        Assert.True(sheet.Confirm.IsEnabled);
        Press(window, PhysicalKey.Enter);
        Assert.True(asked.IsCompleted);
        Assert.Equal("Speedrun", asked.Result);
        Assert.Same(opener, Focused(window));
        Task<string?> cancelled = sheet.AskNameAsync("Rename Main", "Body", "Rename", "Profile name", "Main", 40);
        Dispatcher.UIThread.RunJobs();
        sheet.Dismiss();
        Dispatcher.UIThread.RunJobs();
        Assert.True(cancelled.IsCompleted);
        Assert.Null(cancelled.Result);
    }

    // A yes/no question after a name question shows no field.
    [AvaloniaFact]
    public void AYesNoQuestionHidesTheNameField()
    {
        var (_, sheet, _) = Open();
        Task<string?> named = sheet.AskNameAsync("Rename Main", "Body", "Rename", "Profile name", "Main", 40);
        Dispatcher.UIThread.RunJobs();
        sheet.Dismiss();
        Dispatcher.UIThread.RunJobs();
        Task<bool> asked = sheet.AskAsync("Delete Main?", "Body", "Delete profile", destructive: true);
        Dispatcher.UIThread.RunJobs();
        Assert.False(sheet.NameField.IsEffectivelyVisible);
        Assert.True(sheet.Confirm.IsEnabled);
        sheet.Dismiss();
        Dispatcher.UIThread.RunJobs();
        Assert.Null(named.Result);
        Assert.False(asked.Result);
    }

    // A presented sheet (the Android import) hands every answer to its section and stays open; Change rewords it and can hide Cancel; Finish ends it
    // and focus goes back to the opener; a plain question afterwards shows no content.
    [AvaloniaFact]
    public void APresentedSheetHandsItsAnswersToTheSectionUntilFinish()
    {
        var (window, sheet, opener) = Open();
        var field = new TextBox();
        var answers = new List<bool>();
        Task<bool> presented = sheet.PresentAsync("Add the Android build", "Body", new StackPanel { Children = { field } }, "Import", field, answers.Add);
        Dispatcher.UIThread.RunJobs();
        Assert.True(sheet.IsPresenting);
        Assert.Same(field, Focused(window));
        Press(window, PhysicalKey.Escape);
        sheet.Confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        sheet.Cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal([false, true, false], answers);
        Assert.True(sheet.IsOpen);
        sheet.Change("Android build imported", "Done body", "Done", false, null, sheet.Confirm);
        Dispatcher.UIThread.RunJobs();
        Assert.False(sheet.Cancel.IsVisible);
        Assert.Same(sheet.Confirm, Focused(window));
        sheet.Finish();
        Dispatcher.UIThread.RunJobs();
        Assert.True(presented.IsCompleted);
        Assert.False(sheet.IsOpen);
        Assert.Same(opener, Focused(window));
        Task<bool> asked = sheet.AskAsync(Title, Body, "Remove patch", destructive: true);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(TopLevel.GetTopLevel(field));
        Assert.True(sheet.Cancel.IsVisible);
        sheet.Dismiss();
        Dispatcher.UIThread.RunJobs();
        Assert.False(asked.Result);
    }

    // Tab goes through the content's own stops, then Cancel; the confirm button joins only while it is on.
    [AvaloniaFact]
    public void TabInAPresentedSheetVisitsTheContentAndSkipsAnOffConfirm()
    {
        var (window, sheet, _) = Open();
        var first = new TextBox();
        var second = new Button { Content = "Browse" };
        _ = sheet.PresentAsync("Add the Android build", "Body", new StackPanel { Children = { first, second } }, "Import", first, _ => { });
        sheet.SetConfirmEnabled(false);
        Dispatcher.UIThread.RunJobs();
        Press(window, PhysicalKey.Tab);
        Assert.Same(second, Focused(window));
        Press(window, PhysicalKey.Tab);
        Assert.Same(sheet.Cancel, Focused(window));
        Press(window, PhysicalKey.Tab);
        Assert.Same(first, Focused(window));
        sheet.SetConfirmEnabled(true);
        Press(window, PhysicalKey.Tab, RawInputModifiers.Shift);
        Assert.Same(sheet.Confirm, Focused(window));
        sheet.Finish();
        Dispatcher.UIThread.RunJobs();
    }
}