// FILE: launcher/App/Screens/LogsScreen.axaml.cs
// WHAT: The Logs screen's behaviour: reads the chosen log off the UI thread when the screen opens or the source changes, paints its lines by kind with the filter's matches highlighted, copies the shown lines, and shows the log file in its folder. No polling.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/LogsScreen.axaml, launcher/App/Design/SegmentedControl.cs, launcher/App/Design/LogTextBlock.cs, launcher/Core/Actions/LogsActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/LogContent.cs, launcher/Core/Shapes/LogLine.cs, launcher/Core/Shapes/LogLineKind.cs, launcher/Core/Shapes/LogSource.cs
// EDIT HERE: the colour of each line kind is KindBrushes; the sentences are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using EEH.Core.Actions;
using EEH.Core.Shapes;

namespace EEH.Launcher.Screens;

public partial class LogsScreen : UserControl
{
    public const string NoMatches = "No matching lines";
    public const string NoLog = "This log does not exist yet.";
    private const string HighlightKey = "AccentSoftBrush";
    private const double LineStep = 19.2 * 3;
    private static readonly Dictionary<LogLineKind, string> KindBrushes = new()
    {
        [LogLineKind.Warn] = "WarnBrush",
        [LogLineKind.Ok] = "OkBrush",
        [LogLineKind.Dim] = "Text3Brush",
    };
    private static readonly Dictionary<string, LogSource> Sources = new()
    {
        ["game"] = LogSource.Game,
        ["launcher"] = LogSource.Launcher,
        ["patcher"] = LogSource.Patcher,
    };

    private LogSource source = LogSource.Game;
    private string? installFolder;
    private LogContent? content;
    private IReadOnlyList<(LogLine Line, IReadOnlyList<(int Start, int Length)> Matches)> shown = [];
    private int generation;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public LogsScreen()
    {
        InitializeComponent();
        SourceSwitch.AddSegment("game", "Game", null);
        SourceSwitch.AddSegment("launcher", "Launcher", null);
        SourceSwitch.AddSegment("patcher", "Patcher", null);
        SourceSwitch.SelectionChanged += async (_, key) => await ChooseSourceAsync(Sources[key]);
        FilterBox.TextChanged += (_, _) => Render();
        CopyButton.Click += OnCopyClick;
        OpenFolderButton.Click += OnOpenFolderClick;
        LogText.GotFocus += (_, focus) => LogFocusRing.IsVisible = focus.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional;
        LogText.LostFocus += (_, _) => LogFocusRing.IsVisible = false;
        LogScroll.AddHandler(KeyDownEvent, OnLogKeyDown, RoutingStrategies.Tunnel);
        ActualThemeVariantChanged += (_, _) => Render();   // the line colours are theme brushes, read when painted
    }

    // Reads a log; a test replaces it with a stub. Runs on a worker thread.
    public Func<LogSource, string?, ActionResult> ReadLogAction { get; set; } = LogsActions.ReadLog;

    public LogSource Source => source;

    public IReadOnlyList<LogLine> ShownLines => shown.Select(pair => pair.Line).ToList();

    // The install the Game and Patcher logs belong to (null when none is known); the stage calls this after every patch-state.
    public void Show(string? folder)
    {
        installFolder = folder;
    }

    public async Task ChooseSourceAsync(LogSource chosen)
    {
        source = chosen;
        await RefreshAsync();
    }

    // Reads the current source once (the screen opened or the source changed); a slower earlier read that finishes later is dropped.
    public async Task RefreshAsync()
    {
        int mine = ++generation;
        (LogSource reading, string? folder) = (source, installFolder);
        Func<LogSource, string?, ActionResult> read = ReadLogAction;
        LogStatus.Text = "Reading the log";
        ActionResult result = await Task.Run(() => read(reading, folder));
        if (mine != generation)
        {
            return;
        }
        content = result.Data?.GetValueOrDefault(LogsActions.LogKey) as LogContent;
        LogScroll.Offset = default;
        Render();
    }

    // Paints the lines that pass the filter: one Run per piece, matches on the accent-soft background, each line in its kind's colour.
    private void Render()
    {
        string filter = (FilterBox.Text ?? string.Empty).Trim();
        shown = content is null ? [] : LogsActions.FilterLines(content.Lines, filter);
        LogText.Inlines = new InlineCollection();
        if (content is null || !content.Exists || shown.Count == 0)
        {
            LogText.Inlines.Add(DimRun(content is not null && content.Exists ? NoMatches : NoLog));
        }
        foreach (var (line, matches) in shown)
        {
            if (LogText.Inlines.Count > 0)
            {
                LogText.Inlines.Add(new LineBreak());
            }
            AddLine(line, matches);
        }
        LogStatus.Text = StatusText(filter);
    }

    private void AddLine(LogLine line, IReadOnlyList<(int Start, int Length)> matches)
    {
        IBrush? colour = KindBrushes.TryGetValue(line.Kind, out string? key) ? ThemeBrush(key) : null;
        int at = 0;
        foreach ((int start, int length) in matches)
        {
            AddPiece(line.Text[at..start], colour, null);
            AddPiece(line.Text.Substring(start, length), colour, ThemeBrush(HighlightKey));
            at = start + length;
        }
        AddPiece(line.Text[at..], colour, null);
    }

    private void AddPiece(string text, IBrush? colour, IBrush? highlight)
    {
        if (text.Length == 0)
        {
            return;
        }
        var run = new Run(text) { Background = highlight };
        if (colour is not null)
        {
            run.Foreground = colour;
        }
        LogText.Inlines!.Add(run);
    }

    private Run DimRun(string text) => new(text) { Foreground = ThemeBrush(KindBrushes[LogLineKind.Dim]) };

    // The token brushes live in theme dictionaries, so they are looked up for the theme this screen shows.
    private IBrush? ThemeBrush(string key) => this.TryFindResource(key, ActualThemeVariant, out object? found) ? found as IBrush : null;

    // "74 lines from <path>", "12 of 74 lines match", with a note when only the last lines were kept.
    private string StatusText(string filter)
    {
        if (content is null || !content.Exists)
        {
            return content?.Path is string path ? $"Expected at {path}" : string.Empty;
        }
        string kept = content.Truncated ? $"The last {content.Lines.Count} lines" : $"{content.Lines.Count} lines";
        return filter.Length == 0 ? $"{kept} from {content.Path}" : $"{shown.Count} of {content.Lines.Count} lines match";
    }

    public int HighlightCount => LogText.Inlines?.OfType<Run>().Count(run => run.Background is not null) ?? 0;

    private async void OnCopyClick(object? sender, RoutedEventArgs arguments)
    {
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null || shown.Count == 0)
        {
            LogStatus.Text = shown.Count == 0 ? "Nothing to copy." : "The clipboard is not available.";
            return;
        }
        await clipboard.SetTextAsync(string.Join(Environment.NewLine, shown.Select(pair => pair.Line.Text)));
        LogStatus.Text = shown.Count == 1 ? "Copied 1 line" : $"Copied {shown.Count} lines";
    }

    private async void OnOpenFolderClick(object? sender, RoutedEventArgs arguments)
    {
        (LogSource opening, string? folder) = (source, installFolder);
        ActionResult opened = await Task.Run(() => LogsActions.OpenLogFolder(opening, folder));
        LogStatus.Text = opened.Ok ? "Opened in Explorer" : opened.Error!.Message;
    }

    // The log area scrolls with the keyboard like the concept's focusable .log: arrows, Page Up and Down, Home and End.
    private void OnLogKeyDown(object? sender, KeyEventArgs arguments)
    {
        double page = LogScroll.Viewport.Height;
        double? target = arguments.Key switch
        {
            Key.Down => LogScroll.Offset.Y + LineStep,
            Key.Up => LogScroll.Offset.Y - LineStep,
            Key.PageDown => LogScroll.Offset.Y + page,
            Key.PageUp => LogScroll.Offset.Y - page,
            Key.Home => 0,
            Key.End => LogScroll.Extent.Height,
            _ => null,
        };
        if (target is double y)
        {
            LogScroll.Offset = LogScroll.Offset.WithY(Math.Clamp(y, 0, Math.Max(0, LogScroll.Extent.Height - page)));
            arguments.Handled = true;
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: the stage, launcher/App/MainWindow.axaml.cs, hosts this screen, calls Show and RefreshAsync when it opens)
}
