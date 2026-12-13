// FILE: launcher/App/Screens/ModsDownloadSection.axaml.cs
// WHAT: The download sheet of a repository mod (BUILD_PROMPT 5.4, plan D.8): first repo-install without confirm (the cached index only, nothing contacted) gives what the sheet shows, the size and host, the address and the SHA-256; Download runs repo-install with confirm off the UI thread with its progress (Stop, then Stopping, cancels it); the result is "Installed, switched off until you enable it" or the refusal (a SHA-256 mismatch says nothing was installed), with Done.
// ROLE: Screens
// TALKS TO: launcher/App/Screens/ModsDownloadSection.axaml, launcher/App/Screens/ModsBrowseWording.cs, launcher/App/Screens/ModsWording.cs, launcher/App/Design/Sheet.axaml.cs, launcher/Core/Actions/RepositoryActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/RepositoryListing.cs, launcher/Core/Shapes/RepositoryMod.cs, launcher/Core/Shapes/RepositoryDownload.cs, launcher/Core/Shapes/RepositoryInstallArguments.cs, launcher/Core/Shapes/ProgressLine.cs, launcher/App/Design/Sheet.axaml, launcher/Core/Shapes/Install.cs
// EDIT HERE: the install action is a settable Func so the headless tests never contact anything; the sentences are in launcher/App/Screens/ModsBrowseWording.cs.

// ===== 1. SETUP: imports, settings, connections, tools =====
using Avalonia.Controls;
using Avalonia.Media;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using EEH.Launcher.Design;

namespace EEH.Launcher.Screens;

public partial class ModsDownloadSection : UserControl
{
    private readonly ScaleTransform progressScale;
    private Action<bool>? answer;
    private CancellationTokenSource? stopping;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public ModsDownloadSection()
    {
        InitializeComponent();
        progressScale = (ScaleTransform)ProgressFill.RenderTransform!;
    }

    // Raised after an install from a repository (the screen reads mod-list again), and when the sheet could not open (the reason for the Browse status line).
    public event EventHandler? Changed;

    public event EventHandler<string>? Refused;

    // The stage's one sheet (handed in by the screen); without it Install does nothing.
    public Sheet? DownloadSheet { get; set; }

    // repo-install; the headless tests replace it. It runs on a worker thread.
    public Func<RepositoryInstallArguments, IProgress<ProgressLine>?, CancellationToken, ActionResult> InstallAction { get; set; } =
        (arguments, progress, cancellation) => RepositoryActions.Install(arguments, progress, cancellation);

    public Action<string> ToastAction { get; set; } = _ => { };

    public Task LastOpen { get; private set; } = Task.CompletedTask;

    public Task LastDownload { get; private set; } = Task.CompletedTask;

    public string AddressLine => AddressText.Text ?? string.Empty;

    public string HashLine => HashText.Text ?? string.Empty;

    public Task OpenAsync(RepositoryListing listing, RepositoryMod mod, bool replace) => LastOpen = RunOpenAsync(listing, mod, replace);

    // The preview (confirm false: from the cache, nothing contacted), then the sheet with the size and source before anything is downloaded.
    private async Task RunOpenAsync(RepositoryListing listing, RepositoryMod mod, bool replace)
    {
        if (DownloadSheet is not { IsOpen: false } sheet || stopping is not null)
        {
            return;
        }
        var asked = new RepositoryInstallArguments(listing.Address, mod.Id, mod.Version, replace, Confirm: false);
        if (await PreviewAsync(asked) is not RepositoryDownload download)
        {
            return;
        }
        AddressText.Text = download.Address;
        HashText.Text = ModsBrowseWording.HashLine(download.Sha256);
        ProgressView.IsVisible = false;
        answer = yes =>
        {
            if (yes)
            {
                LastDownload = RunDownloadAsync(download, asked with { Confirm = true, Sha256 = download.Sha256 });
            }
            else
            {
                Finish();
            }
        };
        await sheet.PresentAsync(ModsBrowseWording.DownloadTitle(download), ModsBrowseWording.DownloadBody(download), this, ModsBrowseWording.DownloadConfirm(download), sheet.Confirm,
            yes => answer?.Invoke(yes));
        answer = null;
    }

    // repo-install without confirm: what the cached index says about the download; a refusal goes to Browse's status line (null).
    private async Task<RepositoryDownload?> PreviewAsync(RepositoryInstallArguments asked)
    {
        var install = InstallAction;
        ActionResult preview = await Task.Run(() => ActionResult.Guarded(() => install(asked, null, CancellationToken.None), ModsWording.StoppedSentence));
        if (preview.Ok && preview.Data?.GetValueOrDefault(RepositoryActions.DownloadKey) is RepositoryDownload download)
        {
            return download;
        }
        Refused?.Invoke(this, preview.Error?.Message ?? ModsWording.NoResult);
        return null;
    }

    // The download and install with its progress; Stop (Cancel's place, and Escape) cancels once.
    private async Task RunDownloadAsync(RepositoryDownload download, RepositoryInstallArguments arguments)
    {
        if (DownloadSheet is not { } sheet || stopping is not null)
        {
            return;
        }
        using var stop = new CancellationTokenSource();
        stopping = stop;
        sheet.SetConfirmEnabled(false);
        sheet.Change(ModsBrowseWording.DownloadTitle(download), ModsBrowseWording.DownloadBody(download), ModsBrowseWording.DownloadConfirm(download), false, ModsBrowseWording.StopWord, sheet.Cancel);
        answer = Stop;
        (ProgressView.IsVisible, progressScale.ScaleX, StepText.Text) = (true, 0, ModsBrowseWording.DownloadingLine);
        var progress = new Progress<ProgressLine>(line => ShowProgress(stop, line));
        var install = InstallAction;
        ActionResult result = await Task.Run(() => ActionResult.Guarded(() => install(arguments, progress, stop.Token), ModsWording.StoppedSentence));
        stopping = null;
        ShowOutcome(download, result);
    }

    private void ShowProgress(CancellationTokenSource running, ProgressLine line)
    {
        if (ReferenceEquals(stopping, running))
        {
            progressScale.ScaleX = line.Total <= 0 ? progressScale.ScaleX : Math.Clamp((double)line.Done / line.Total, 0, 1);
            StepText.Text = ModsBrowseWording.StepSentence(line);
        }
    }

    private void Stop(bool yes)
    {
        if (yes || stopping is not { IsCancellationRequested: false } running)
        {
            return;
        }
        running.Cancel();
        DownloadSheet?.Change(DownloadSheet.Title, DownloadSheet.Body, DownloadSheet.Confirm.Content as string ?? string.Empty, false, ModsBrowseWording.StoppingWord, null);
    }

    // Installed (switched off) or the refusal, with Done; a SHA-256 mismatch says nothing was installed.
    private void ShowOutcome(RepositoryDownload download, ActionResult result)
    {
        ProgressView.IsVisible = false;
        string title = result.Ok ? ModsBrowseWording.InstalledTitle : ModsBrowseWording.FailedTitle;
        string body = result.Ok ? $"{download.Name} {download.Version}"
            : result.Error?.Code == ErrorCode.RepositoryDownloadMismatch ? ModsBrowseWording.MismatchLine : result.Error?.Message ?? ModsWording.NoResult;
        DownloadSheet?.SetConfirmEnabled(true);
        DownloadSheet?.Change(title, body, ModsBrowseWording.DoneWord, false, null, DownloadSheet.Confirm);
        answer = _ => Finish();
        if (result.Ok)
        {
            ToastAction(ModsWording.InstalledToast(download.Name));
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Finish()
    {
        answer = null;
        DownloadSheet?.Finish();
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: launcher/App/Screens/ModsScreen.axaml.cs hosts this content, hands it the stage's sheet and calls OpenAsync on Browse's InstallRequested)
}
