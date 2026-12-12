// FILE: launcher/Tests/Actions/LaunchOptionsActionsTests.cs
// WHAT: Tests launch-options and graphics-set on scratch fake installs and a scratch save (never the real game folder): the options of the active profile (lists from a patch_classes.json in the fake restoration folder, mode, ReShade state, display and arguments), DISPLAY_INVALID, RESHADE_NOT_INSTALLED, RESHADE_CONFLICT and GAME_RUNNING leaving the folder as it was, the save guards' OPERATION_IN_PROGRESS and a failed rename leaving the folder and the profile's wish as they were, a ReShade off/on round trip with its kept copy, and the display and window mode stored in the profile.
// ROLE: Tests
// TALKS TO: launcher/Core/Actions/LaunchOptionsActions.cs, launcher/Core/Connections/ReshadeConnection.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/GameplayMode.cs, launcher/Core/Shapes/GraphicsArguments.cs, launcher/Core/Shapes/LaunchOptions.cs, launcher/Core/Shapes/ProfileDisplay.cs, launcher/Core/Shapes/ReshadeState.cs, launcher/Tests/Actions/GameFolderFixture.cs, launcher/Tests/Actions/SavesCollection.cs, launcher/Tests/Actions/ScratchSaveFixture.cs, launcher/Core/Connections/SessionConnection.cs, launcher/Tests/Rules/GameplayRulesTests.cs

using System.Security.Cryptography;
using EEH.Core.Actions;
using EEH.Core.Connections;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

[Collection(SavesCollection.Name)]
public class LaunchOptionsActionsTests
{
    private static readonly Func<string, bool> NotRunning = _ => false;

    private static LaunchOptions Options(ActionResult result)
    {
        Assert.True(result.Ok, result.Error?.Code + ": " + result.Error?.Message);
        return (LaunchOptions)result.Data![LaunchOptionsActions.OptionsKey]!;
    }

    [Fact]
    public void TheOptionsOfTheActiveProfile()
    {
        using var save = new ScratchSaveFixture("options-read");
        using var game = new GameFolderFixture();
        game.WriteGameFile("restoration/data/patch_classes.json",
            "{\"_comment\": \"x\", \"G\": {\"class\": \"gameplay_modification\", \"toggle\": false}, \"Q\": {\"class\": \"qol\", \"toggle\": true}}"u8.ToArray());
        LaunchOptions options = Options(LaunchOptionsActions.Read(game.Folder));
        // Phase 5: the rows are the shipped catalogue's; a patch this launcher did not verify cannot switch, so every row is locked on with the reason.
        Assert.Equal((GameplayMode.Custom, false, ReshadeState.NotInstalled, true), (options.Mode, options.ModeChoosable, options.Reshade, options.ProfileReshade));
        Assert.Equal(GameplayRulesTests.PhaseFiveCatalogue.Gameplay, options.Gameplay.Select(entry => entry.Patch));
        Assert.Equal(4, options.Comfort.Count);
        Assert.All(options.Gameplay.Concat(options.Comfort), entry => Assert.True(entry.Locked && entry.On));
        Assert.False(options.FlagsSupported);
        Assert.StartsWith("Repair to use the gameplay switches", options.FlagsReason);
        Assert.Equal(new ProfileDisplay(1920, 1080, false), options.Display);
        Assert.Contains(options.Resolutions, size => size.Width == 1920 && size.Height == 1080);
        Assert.Equal(["-screen-fullscreen", "1", "-screen-width", "1920", "-screen-height", "1080"], options.Arguments);
        using var plain = new GameFolderFixture(withRestoration: false);
        Assert.Equal(6, Options(LaunchOptionsActions.Read(plain.Folder)).Gameplay.Count);
    }

    [Fact]
    public void RefusalsLeaveTheFolderAsItWas()
    {
        using var save = new ScratchSaveFixture("options-refused");
        using var game = new GameFolderFixture(withRestoration: false);
        Assert.Equal(ErrorCode.DisplayInvalid, LaunchOptionsActions.SetGraphics(new GraphicsArguments(game.Folder, Width: 100, Height: 100), save.Location, NotRunning).Error!.Code);
        Assert.Equal(ErrorCode.DisplayInvalid, LaunchOptionsActions.SetGraphics(new GraphicsArguments(game.Folder, Width: 1280), save.Location, NotRunning).Error!.Code);
        Assert.Equal(ErrorCode.ReshadeNotInstalled, LaunchOptionsActions.SetGraphics(new GraphicsArguments(game.Folder, Reshade: false), save.Location, NotRunning).Error!.Code);
        game.WriteGameFile("d3d9.dll", "one"u8.ToArray());
        Assert.Equal(ErrorCode.GameRunning, LaunchOptionsActions.SetGraphics(new GraphicsArguments(game.Folder, Reshade: false), save.Location, _ => true).Error!.Code);
        Assert.Equal((true, false), ReshadeConnection.Files(game.Folder));
        game.WriteGameFile("d3d9.dll.eeh-disabled", "two"u8.ToArray());
        IReadOnlyDictionary<string, string> before = game.Snapshot();
        Assert.Equal(ErrorCode.ReshadeConflict, LaunchOptionsActions.SetGraphics(new GraphicsArguments(game.Folder, Reshade: true), save.Location, NotRunning).Error!.Code);
        Assert.Equal(before, game.Snapshot());
    }

    // Review finding 19: the save guards come first, so a refusal there (here session.lock held, as during a Play) renames nothing and stores nothing;
    // a rename that fails puts the profile's wish back.
    [Fact]
    public void AGuardRefusalOrAFailedRenameChangesNothing()
    {
        using var save = new ScratchSaveFixture("options-guarded");
        using var game = new GameFolderFixture(withRestoration: false);
        game.WriteGameFile("d3d9.dll", "stand-in ReShade d3d9.dll"u8.ToArray());
        Assert.True(Options(LaunchOptionsActions.Read(game.Folder)).ProfileReshade);
        IReadOnlyDictionary<string, string> before = game.Snapshot();
        using (IDisposable? held = SessionConnection.LockSession())
        {
            Assert.NotNull(held);
            Assert.Equal(ErrorCode.OperationInProgress, LaunchOptionsActions.SetGraphics(new GraphicsArguments(game.Folder, Reshade: false), save.Location, NotRunning).Error!.Code);
        }
        Assert.Equal(before, game.Snapshot());
        Assert.True(Options(LaunchOptionsActions.Read(game.Folder)).ProfileReshade);
        ActionResult running = LaunchOptionsActions.SetGraphics(new GraphicsArguments(game.Folder, Reshade: false), save.Location, _ => true);
        Assert.Equal(ErrorCode.GameRunning, running.Error!.Code);
        Assert.StartsWith("Close the game first: epic.exe is running from ", running.Error.Message);
        using (var open = new FileStream(Path.Combine(game.Folder, "d3d9.dll"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            ActionResult failed = LaunchOptionsActions.SetGraphics(new GraphicsArguments(game.Folder, Reshade: false), save.Location, NotRunning);
            Assert.Equal(ErrorCode.ReshadeConflict, failed.Error!.Code);
            Assert.Contains("put back", failed.Error.Message);
        }
        Assert.Equal(before, game.Snapshot());
        Assert.True(Options(LaunchOptionsActions.Read(game.Folder)).ProfileReshade);
    }

    [Fact]
    public void ReshadeRoundTripAndDisplayStored()
    {
        using var save = new ScratchSaveFixture("options-set");
        using var game = new GameFolderFixture(withRestoration: false);
        byte[] dll = "stand-in ReShade d3d9.dll"u8.ToArray();
        game.WriteGameFile("d3d9.dll", dll);
        LaunchOptions off = Options(LaunchOptionsActions.SetGraphics(new GraphicsArguments(game.Folder, Reshade: false), save.Location, NotRunning));
        Assert.Equal((ReshadeState.Off, false), (off.Reshade, off.ProfileReshade));
        Assert.Equal((false, true), ReshadeConnection.Files(game.Folder));
        Assert.True(File.Exists(Path.Combine(ReshadeConnection.BackupFolder, Convert.ToHexString(SHA256.HashData(dll)) + ".dll")));
        LaunchOptions on = Options(LaunchOptionsActions.SetGraphics(new GraphicsArguments(game.Folder, Reshade: true, Width: 1280, Height: 720, Windowed: true), save.Location, NotRunning));
        Assert.Equal((ReshadeState.On, true), (on.Reshade, on.ProfileReshade));
        Assert.Equal(dll, File.ReadAllBytes(Path.Combine(game.Folder, "d3d9.dll")));
        Assert.Equal(new ProfileDisplay(1280, 720, true), on.Display);
        Assert.Equal(["-screen-fullscreen", "0", "-screen-width", "1280", "-screen-height", "720"], on.Arguments);
        Assert.Equal(new ProfileDisplay(1280, 720, true), Options(LaunchOptionsActions.Read(game.Folder)).Display);
    }
}
