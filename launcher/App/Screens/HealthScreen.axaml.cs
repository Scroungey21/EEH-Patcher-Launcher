// FILE: launcher/App/Screens/HealthScreen.axaml.cs
// WHAT: Loads and renders diagnostic evidence without blocking the desktop or manufacturing a score.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/HealthScreen.axaml, launcher/Core/Actions/HealthActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/HealthBenchmark.cs, launcher/Core/Shapes/HealthEvidenceState.cs, launcher/Core/Shapes/HealthReport.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using EEH.Core.Actions;
using EEH.Core.Shapes;

namespace EEH.Launcher.Screens;

public partial class HealthScreen : UserControl
{
    private int generation;

    public Func<string?, ActionResult> ReadAction { get; set; } = HealthActions.Read;
    public string? InstallFolder { get; set; }
    public Task Loading { get; private set; } = Task.CompletedTask;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public HealthScreen()
    {
        InitializeComponent();
        RefreshButton.Click += (_, _) => _ = RefreshAsync();
    }

    public Task RefreshAsync() => Loading = Load();

    private async Task Load()
    {
        int request = ++generation;
        string? folder = InstallFolder;
        var read = ReadAction;
        RefreshStatus.Text = "Reading restoration evidence…";
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => read(folder), _ => "The restoration report could not be loaded."));
        if (request != generation)
        {
            return;
        }
        var report = result.Data?.GetValueOrDefault(HealthActions.ReportKey) as HealthReport;
        ShowReport(report, result.Error?.Message);
    }

    private void ShowReport(HealthReport? report, string? problem)
    {
        ShowBenchmark(report?.Benchmark, report?.BenchmarkState, report?.LedgerNewerThanBenchmark == true);
        ShowIssues(report);
        RefreshStatus.Text = report?.IssuesState == HealthEvidenceState.Available
            ? $"Health report refreshed. {report.OpenIssues.Count} open {(report.OpenIssues.Count == 1 ? "issue" : "issues")}."
            : report is not null ? "Health report refreshed." : problem ?? "The restoration report is unavailable.";
    }

    private void ShowBenchmark(HealthBenchmark? snapshot, HealthEvidenceState? state, bool newerLedger)
    {
        BenchmarkGroup.IsVisible = snapshot is not null;
        BenchmarkNotice.IsVisible = snapshot is null && state is not null;
        if (snapshot is null)
        {
            CategoryRows.ItemsSource = null;
            BenchmarkNotice.Text = state == HealthEvidenceState.Invalid
                ? "The saved benchmark is unreadable. Health can show a score when a valid snapshot is available."
                : "This installation has no restoration benchmark snapshot.";
            return;
        }
        OverallScore.Text = snapshot.Overall.ToString("0.##", CultureInfo.CurrentCulture);
        AutomationProperties.SetName(OverallScore, $"Restoration score {OverallScore.Text} out of 100");
        string time = snapshot.Time.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
        BenchmarkDetails.Text = $"Coverage {snapshot.WeightedCoverage:0.##}%. Known failures {snapshot.Failures}. Snapshot from {time}.";
        StaleNotice.IsVisible = newerLedger;
        CategoryRows.ItemsSource = snapshot.Categories;
    }

    private void ShowIssues(HealthReport? report)
    {
        IssueSection.IsVisible = report is not null;
        IssueRows.ItemsSource = report?.OpenIssues;
        IssueGroup.IsVisible = report?.OpenIssues.Count > 0;
        IssueNotice.IsVisible = report is not null && !IssueGroup.IsVisible;
        IssueNotice.Text = report?.IssuesState switch
        {
            HealthEvidenceState.Available => "The issue list contains no open issues.",
            HealthEvidenceState.Invalid => "The saved issue list is unreadable.",
            _ => "This installation has no restoration issue list.",
        };
        IssueHeading.Text = IssueGroup.IsVisible ? $"Open issues ({report!.OpenIssues.Count})" : "Open issues";
    }

    // ===== 3. RUN: what executes when this file is used =====
    // The main window calls RefreshAsync when Health opens.
}
