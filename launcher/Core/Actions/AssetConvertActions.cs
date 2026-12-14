// FILE: launcher/Core/Actions/AssetConvertActions.cs
// WHAT: Internal (no CLI command): turns one planned game object into its output file's bytes: a texture decoded and encoded as PNG, a clip's audio bytes as stored, a mesh as OBJ text, a TextAsset's bytes as stored, a font's data as stored. An object that cannot be read or converted gives a sentence; an empty one (a 0 by 0 texture, a clip without data, a font without data, a mesh without vertices) is marked empty.
// ROLE: Actions
// TALKS TO: launcher/Core/Actions/AssetReadActions.cs, launcher/Core/Connections/ImageConnection.cs, launcher/Core/Rules/TextureObjectRules.cs, launcher/Core/Rules/TextureDecodeRules.cs, launcher/Core/Rules/AudioObjectRules.cs, launcher/Core/Rules/MeshObjectRules.cs, launcher/Core/Rules/MeshGeometryRules.cs, launcher/Core/Rules/WavefrontObjectRules.cs, launcher/Core/Rules/TextObjectRules.cs, launcher/Core/Rules/FontObjectRules.cs, launcher/Core/Shapes/ConvertedAsset.cs, launcher/Core/Shapes/ExtractWorkItem.cs, launcher/Core/Shapes/AssetKind.cs, launcher/Core/Shapes/TextureObject.cs, launcher/Core/Shapes/AudioObject.cs, launcher/Core/Shapes/MeshObject.cs, launcher/Core/Shapes/MeshGeometry.cs, launcher/Core/Shapes/TextObject.cs, launcher/Core/Shapes/FontObject.cs, launcher/Core/Shapes/RgbaImage.cs
// EDIT HERE: the sentences are the constants in SETUP; how each kind is converted is its *Bytes function.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text;
using EEH.Core.Connections;
using EEH.Core.Rules;
using EEH.Core.Shapes;

namespace EEH.Core.Actions;

internal static class AssetConvertActions
{
    private const string EmptyTexture = "The texture is empty (0 by 0 pixels); there is nothing to write.";
    private const string EmptyClip = "The clip is empty; there is nothing to write.";
    private const string EmptyFont = "The font has no font data; there is nothing to write.";
    private const string NotEncoded = "The texture could not be encoded as PNG.";
    private const string NotRead = "The object could not be read: {0}";
    private const string TextureProblem = "The texture {0}";
    private const string MeshProblem = "The mesh {0}";
    private static readonly UTF8Encoding Utf8WithoutMark = new(encoderShouldEmitUTF8Identifier: false);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static ConvertedAsset Convert(string dataFolder, ExtractWorkItem item)
    {
        (byte[]? body, string? problem) = AssetReadActions.ReadBody(dataFolder, item.Source, item.Entry);
        if (body is null)
        {
            return Failed(problem!);
        }
        try
        {
            return item.Kind switch
            {
                AssetKind.Textures => TextureBytes(TextureObjectRules.Read(body)),
                AssetKind.Audio => AudioBytes(AudioObjectRules.Read(body)),
                AssetKind.Models => MeshBytes(MeshObjectRules.Read(body)),
                AssetKind.Text => TextBytes(TextObjectRules.Read(body)),
                _ => FontBytes(FontObjectRules.Read(body)),
            };
        }
        catch (FormatException unreadable)
        {
            return Failed(string.Format(NotRead, unreadable.Message));
        }
    }

    private static ConvertedAsset Failed(string problem) => new(null, string.Empty, null, null, null, problem, Empty: false);

    private static ConvertedAsset Skipped(string problem) => new(null, string.Empty, null, null, null, problem, Empty: true);

    private static ConvertedAsset TextureBytes(TextureObject texture)
    {
        if (TextureDecodeRules.IsEmpty(texture))
        {
            return Skipped(EmptyTexture);
        }
        string? problem = TextureDecodeRules.Problem(texture);
        if (problem is not null)
        {
            return Failed(string.Format(TextureProblem, problem));
        }
        RgbaImage image = TextureDecodeRules.Decode(texture);
        byte[]? png = ImageConnection.EncodePng(image);
        return png is null
            ? Failed(NotEncoded)
            : new ConvertedAsset(png, ".png", TextureDecodeRules.FormatName(texture.Format), texture.Width, texture.Height, null, Empty: false);
    }

    private static ConvertedAsset AudioBytes(AudioObject clip)
    {
        if (clip.Data.Length == 0)
        {
            return Skipped(EmptyClip);
        }
        string extension = AudioObjectRules.Extension(clip.SoundType, clip.Data);
        return new ConvertedAsset(clip.Data, extension, extension.TrimStart('.'), null, null, null, Empty: false);
    }

    private static ConvertedAsset MeshBytes(MeshObject mesh)
    {
        (MeshGeometry? geometry, string? problem) = MeshGeometryRules.Decode(mesh);
        if (geometry is null)
        {
            return problem == MeshGeometryRules.NoVertices ? Skipped(string.Format(MeshProblem, problem)) : Failed(string.Format(MeshProblem, problem));
        }
        (string? text, string? tooLong) = WavefrontObjectRules.Text(mesh.Name, geometry);
        return text is null
            ? Failed(string.Format(MeshProblem, tooLong))
            : new ConvertedAsset(Utf8WithoutMark.GetBytes(text), WavefrontObjectRules.Extension, null, null, null, null,
                Empty: false, Vertices: geometry.Positions!.Length / 3);
    }

    private static ConvertedAsset TextBytes(TextObject text) =>
        new(text.Script, TextObjectRules.Extension(text.Script), null, null, null, null, Empty: false);

    private static ConvertedAsset FontBytes(FontObject font) =>
        font.Data.Length == 0 ? Skipped(EmptyFont) : new(font.Data, FontObjectRules.Extension(font.Data), null, null, null, null, Empty: false);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/AssetExtractActions.cs)
}
