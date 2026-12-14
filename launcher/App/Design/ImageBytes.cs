// FILE: launcher/App/Design/ImageBytes.cs
// WHAT: Decodes a full-size or width-limited Avalonia bitmap from bytes.
// ROLE: Design
// TALKS TO: nothing

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.IO;
using Avalonia.Media.Imaging;

namespace EEH.Launcher.Design;

internal static class ImageBytes
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static Bitmap? Decode(byte[]? bytes, int? width = null, Action<string>? failed = null)
    {
        if (bytes is null)
        {
            return null;
        }
        try
        {
            using var stream = new MemoryStream(bytes);
            return width is int pixels ? Bitmap.DecodeToWidth(stream, pixels) : new Bitmap(stream);
        }
        catch (Exception problem)
        {
            failed?.Invoke(problem.Message);
            return null;
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // Called by the backdrop and texture viewer.
}
