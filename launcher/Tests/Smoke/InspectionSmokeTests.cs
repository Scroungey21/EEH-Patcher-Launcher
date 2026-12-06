// FILE: launcher/Tests/Smoke/InspectionSmokeTests.cs
// WHAT: The Phase 1 smoke: runs check-files, patch-state and extract-art on the real install named by EEH_REAL_INSTALL and checks today's known result (read only on the game; the art goes into a temporary folder); skipped when the variable is not set.
// ROLE: Tests
// TALKS TO: launcher/Core/Actions/InstallActions.cs, launcher/Core/Actions/PatchActions.cs, launcher/Core/Actions/ToolsActions.cs, launcher/Core/Shapes/ActionResult.cs, launcher/Core/Shapes/FileCheckResult.cs, launcher/Core/Shapes/PatchState.cs, launcher/Core/Shapes/PatchStatus.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/ExtractArtArguments.cs, launcher/Core/Shapes/ArtExtraction.cs, launcher/Core/Shapes/ArtSource.cs
// EDIT HERE: run it with  $env:EEH_REAL_INSTALL='H:\Projects\Elements Epic Heroes - Steam Copy'; dotnet test "launcher/Launcher.slnx"  (the ledger test id is launcher.smoke.inspect).

using System.Buffers.Binary;
using System.Security.Cryptography;
using EEH.Core.Actions;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class InspectionSmokeTests
{
    private const string Variable = "EEH_REAL_INSTALL";

    private static string RealInstall()
    {
        string? folder = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipUnless(folder is not null, $"Set {Variable} to the real game folder to run the Phase 1 smoke (read only).");
        return folder!;
    }

    [Fact]
    public void CheckFilesOnTheRealInstallFindsOnlyThePatchFilesChanged()
    {
        ActionResult result = InstallActions.CheckFiles(RealInstall(), null, TestContext.Current.CancellationToken);

        Assert.True(result.Ok, result.Error?.Message);
        var files = (FileCheckResult)result.Data![InstallActions.FilesKey]!;
        Assert.Equal(156, files.Checked);
        Assert.Empty(files.Unexpected);
        Assert.Equal(["epic_Data/Managed/Assembly-CSharp.dll", "epic_Data/Managed/EEHOffline.dll"], files.Expected.Select(difference => difference.Path));
    }

    [Fact]
    public void PatchStateOnTheRealInstallIsPatchedVerified()
    {
        ActionResult result = PatchActions.GetPatchState(RealInstall());

        Assert.True(result.Ok, result.Error?.Message);
        var status = (PatchStatus)result.Data![PatchActions.PatchKey]!;
        Assert.Equal(PatchState.PatchedVerified, status.State);
    }

    // The sizes the concept's art has (BUILD_PROMPT 4.4): key art, its blurred copy, and the sprites at 2x.
    private static readonly Dictionary<string, (int Width, int Height)> ArtSizes = new()
    {
        ["key-art.jpg"] = (2880, 1440), ["key-art-blur.jpg"] = (960, 480), ["play-button.png"] = (756, 226), ["close-button.png"] = (116, 118),
        ["hero-warrior.png"] = (110, 96), ["hero-knight.png"] = (136, 96), ["hero-ranger.png"] = (114, 96),
    };

    // extract-art reads epic_Data only; the art goes into a temporary folder this test deletes, never the real data folder.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExtractArtFromTheRealInstallWritesEveryFileAtItsSize(bool forceOriginal)
    {
        string root = Path.Combine(Path.GetTempPath(), $"eeh-smoke-art-{Guid.NewGuid():N}");
        string artFolder = Path.Combine(root, "art");
        try
        {
            string? upscaled = forceOriginal ? Path.Combine(root, "no-upscaled-folder") : null;
            ActionResult result = ToolsActions.ExtractArt(new ExtractArtArguments(RealInstall(), upscaled, artFolder), null);

            Assert.SkipWhen(result.Error?.Code is ErrorCode.PythonMissing or ErrorCode.UnityPyMissing, "No Python with UnityPy on this machine.");
            Assert.True(result.Ok, result.Error?.Message);
            var art = (ArtExtraction)result.Data![ToolsActions.ArtKey]!;
            Assert.Equal(forceOriginal ? ArtSource.Original : ArtSource.Upscaled, art.Source);
            Assert.Null(art.PreviousFolder);
            foreach ((string name, (int width, int height)) in ArtSizes)
            {
                Assert.Equal((width, height), ImageSize(File.ReadAllBytes(Path.Combine(artFolder, name))));
            }
            byte[] font = File.ReadAllBytes(Path.Combine(artFolder, "lithos.ttf"));
            Assert.StartsWith("120C65CCDF40290B", Convert.ToHexString(SHA256.HashData(font)));
            Assert.Equal(["art"], Directory.GetDirectories(root).Select(Path.GetFileName));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    // Width and height from a PNG's IHDR or a JPEG's first SOF marker.
    private static (int Width, int Height) ImageSize(byte[] bytes)
    {
        if (bytes[0] == 0x89 && bytes[1] == (byte)'P')
        {
            return (BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20)));
        }
        int offset = 2;
        while (offset + 9 < bytes.Length)
        {
            byte marker = bytes[offset + 1];
            int length = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(offset + 2));
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
            {
                return (BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(offset + 7)), BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(offset + 5)));
            }
            offset += 2 + length;
        }
        return (0, 0);
    }
}
