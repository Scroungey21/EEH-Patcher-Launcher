// FILE: launcher/Tests/Connections/LauncherInstanceConnectionTests.cs
// WHAT: Tests the single-instance connection with made-up data folder roots (never the user's): a second claim of one root is refused while the first holds it and allowed after it is released, two roots claim apart, a signal runs the first claim's callback, and a signal with no first launcher answers false.
// ROLE: Tests
// TALKS TO: launcher/Core/Connections/LauncherInstanceConnection.cs

using EEH.Core.Connections;
using Xunit;

namespace EEH.Tests;

public class LauncherInstanceConnectionTests
{
    private static string Root() => Path.Combine(Path.GetTempPath(), $"eeh-instance-{Guid.NewGuid():N}");

    [Fact]
    public void OneClaimPerDataFolder()
    {
        string root = Root();
        IDisposable? first = LauncherInstanceConnection.Claim(root, () => { });
        Assert.NotNull(first);
        Assert.Null(LauncherInstanceConnection.Claim(root, () => { }));
        Assert.Null(LauncherInstanceConnection.Claim(root.ToLowerInvariant() + "\\", () => { }));
        using (IDisposable? other = LauncherInstanceConnection.Claim(Root(), () => { }))
        {
            Assert.NotNull(other);
        }
        first!.Dispose();
        using IDisposable? again = LauncherInstanceConnection.Claim(root, () => { });
        Assert.NotNull(again);
    }

    [Fact]
    public void ASignalRunsTheFirstClaimsCallback()
    {
        string root = Root();
        using var shown = new SemaphoreSlim(0);
        using IDisposable? first = LauncherInstanceConnection.Claim(root, () => shown.Release());
        Assert.True(LauncherInstanceConnection.SignalFirst(root));
        Assert.True(shown.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.True(LauncherInstanceConnection.SignalFirst(root));
        Assert.True(shown.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.False(LauncherInstanceConnection.SignalFirst(Root()));
        Assert.Equal(16, LauncherInstanceConnection.SuffixOf(root).Length);
    }
}
