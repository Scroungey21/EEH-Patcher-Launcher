// FILE: launcher/App/Design/LogTextBlock.cs
// WHAT: The selectable text of the Logs screen, named for UI Automation by its AutomationProperties.Name ("Log lines", the concept's aria-label) instead of by its whole text, so a screen reader does not read up to 2,000 lines as the element's name.
// ROLE: Design
// TALKS TO: nothing
// EDIT HERE: the name itself is set in launcher/App/Screens/LogsScreen.axaml; the look is SelectableTextBlock's (StyleKeyOverride).

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;

namespace EEH.Launcher.Design;

public sealed class LogTextBlock : SelectableTextBlock
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    protected override Type StyleKeyOverride => typeof(SelectableTextBlock);

    protected override AutomationPeer OnCreateAutomationPeer() => new NamedTextPeer(this);

    // The text block's own peer names it by its text; this one prefers the AutomationProperties.Name set on the control.
    private sealed class NamedTextPeer(LogTextBlock owner) : TextBlockAutomationPeer(owner)
    {
        protected override string? GetNameCore() => AutomationProperties.GetName(Owner) is { Length: > 0 } name ? name : base.GetNameCore();
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: placed by launcher/App/Screens/LogsScreen.axaml)
}
