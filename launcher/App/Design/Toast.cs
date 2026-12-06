// FILE: launcher/App/Design/Toast.cs
// WHAT: The toast stack (the concept's .toasts and toast()): Show adds a glass-strong pill with a check icon and the text, springs it in from 16 px below with its opacity, and after 2.6 s springs it out and removes it; the stack is a polite live region and never takes the pointer.
// ROLE: Design
// TALKS TO: launcher/App/Design/GlassSurface.cs, launcher/App/Design/IconGlyph.cs, launcher/App/Design/Spring.cs
// EDIT HERE: the time on screen and the rise are the constants in SETUP; the pill's look is the toast styles in launcher/App/Design/PanelStyles.axaml; the stage places the stack at the bottom of the open panel.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace EEH.Launcher.Design;

public sealed class Toast : StackPanel
{
    private static readonly TimeSpan ShownFor = TimeSpan.FromSeconds(2.6);
    private const double Rise = 16;
    private const string CheckKey = "IconCheck";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public Toast()
    {
        Spacing = 8;
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Bottom;
        IsHitTestVisible = false;
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
        AutomationProperties.SetName(this, "Notifications");
    }

    // The texts shown now, oldest first (for the headless tests).
    public IReadOnlyList<string> Texts => Children.OfType<GlassSurface>()
        .Select(pill => ((pill.Child as StackPanel)?.Children.OfType<TextBlock>().FirstOrDefault()?.Text) ?? string.Empty)
        .ToList();

    // One toast: in on a spring, out after 2.6 s, then removed. Under reduced motion both moves jump.
    public void Show(string text)
    {
        GlassSurface pill = Pill(text);
        var shift = new TranslateTransform(0, Rise);
        pill.RenderTransform = shift;
        pill.Opacity = 0;
        Children.Add(pill);
        bool leaving = false;
        var motion = new Spring(pill, 0, progress =>
        {
            pill.Opacity = progress;
            shift.Y = (1 - progress) * Rise;
            if (leaving && progress <= 0)
            {
                Children.Remove(pill);
            }
        });
        motion.To(1);
        DispatcherTimer.RunOnce(() =>
        {
            leaving = true;
            motion.To(0);
        }, ShownFor);
    }

    private GlassSurface Pill(string text)
    {
        var icon = new IconGlyph { Data = this.FindResource(CheckKey) as Geometry };
        icon.Classes.Add("toast-icon");
        var words = new TextBlock { Text = text };
        words.Classes.Add("toast-text");
        AutomationProperties.SetLiveSetting(words, AutomationLiveSetting.Polite);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(16, 8), Children = { icon, words } };
        return new GlassSurface { IsStrong = true, HorizontalAlignment = HorizontalAlignment.Center, Child = row };
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: the stage, launcher/App/MainWindow.axaml.cs, hosts the one stack and screens call Show through it)
}
