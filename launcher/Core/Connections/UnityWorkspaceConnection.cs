// FILE: launcher/Core/Connections/UnityWorkspaceConnection.cs
// WHAT: Write the embedded Unity project template, provenance and stable asset GUIDs into a private staging folder, then move it into place.
// ROLE: Connections
// TALKS TO: launcher/Core/Connections/ExtractOutputConnection.cs, launcher/Core/Connections/FileSystemConnection.cs, launcher/Core/Shapes/ExtractManifest.cs, launcher/Core/Connections/DataFolderConnection.cs, launcher/Core/Shapes/ExtractedItem.cs

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using EEH.Core.Shapes;

namespace EEH.Core.Connections;

internal static class UnityWorkspaceConnection
{
    public const string EditorVersion = "6000.5.8f1";
    private const string TemplatePrefix = "UnityWorkspace/";
    private const string SourceFolder = "Assets/Extracted";
    private const string IndexName = "eeh-asset-index.json";
    private const string StagePrefix = ".eeh-unity-";

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public static string? Destination(string? output, string? name)
    {
        string? full = ExtractOutputConnection.FullFolder(output ?? "");
        if (full is null || name is null)
        {
            return full;
        }
        return name.IndexOfAny(['/', '\\']) < 0 ? ExtractOutputConnection.SafeTarget(full, name) : null;
    }

    public static bool Exists(string path) => File.Exists(path) || Directory.Exists(path) || FileSystemConnection.IsLink(path);

    public static string? CreateStaging(string destination)
    {
        string parent = Path.GetDirectoryName(destination)!;
        string staging = Path.Combine(parent, StagePrefix + Guid.NewGuid().ToString("N"));
        return !Exists(staging) && ExtractOutputConnection.CreateFolder(staging) ? staging : null;
    }

    public static string SourceAssets(string staging) => Path.Combine(staging, "Assets", "Extracted");

    public static string IndexPath(string destination) => Path.Combine(destination, IndexName);

    public static string? WriteTemplate(string staging)
    {
        Assembly assembly = typeof(UnityWorkspaceConnection).Assembly;
        string[] resources = assembly.GetManifestResourceNames().Where(name => name.StartsWith(TemplatePrefix, StringComparison.Ordinal)).ToArray();
        if (resources.Length == 0)
        {
            return "The launcher is missing its Unity workspace template.";
        }
        foreach (string resource in resources)
        {
            string path = resource[TemplatePrefix.Length..^4].Replace('\\', '/');
            using Stream source = assembly.GetManifestResourceStream(resource)!;
            using var content = new MemoryStream();
            source.CopyTo(content);
            if (ExtractOutputConnection.WriteFile(staging, path, content.ToArray(), replace: false) is string problem)
            {
                return problem;
            }
        }
        return File.Exists(Path.Combine(staging, "Assets", "Scripts", "ModPreview.cs")) &&
               File.Exists(Path.Combine(staging, "Assets", "Scenes", "ModPreview.unity"))
            ? null
            : "The launcher is missing the Unity preview scene or its script.";
    }

    public static string? WriteAssetIndex(string staging, string assets, ExtractManifest index, string oldName, CancellationToken cancellation)
    {
        var items = new List<ExtractedItem>(index.Items.Count);
        foreach (ExtractedItem item in index.Items)
        {
            if (cancellation.IsCancellationRequested)
            {
                return null;
            }
            string relative = $"{SourceFolder}/{item.RelativePath}";
            string? problem = WriteMetadata(staging, relative, item);
            if (problem is not null)
            {
                return problem;
            }
            items.Add(item with { RelativePath = relative });
        }
        ExtractManifest relocated = index with { GameFolder = "", Items = items };
        return ExtractOutputConnection.WriteManifest(staging, IndexName, relocated, expectedHash: null)
            ?? RemoveSourceIndex(Path.Combine(assets, oldName));
    }

    private static string? WriteMetadata(string staging, string relative, ExtractedItem item)
    {
        string identity = string.Create(CultureInfo.InvariantCulture, $"eeh-workspace/1/{item.Source.ToLowerInvariant()}/{item.PathId}");
        string guid = ExtractOutputConnection.Hash(Encoding.UTF8.GetBytes(identity))[..32];
        byte[] meta = Encoding.UTF8.GetBytes($"fileFormatVersion: 2\nguid: {guid}\n");
        return ExtractOutputConnection.WriteFile(staging, relative + ".meta", meta, replace: false);
    }

    private static string? RemoveSourceIndex(string path)
    {
        try
        {
            File.Delete(path);
            return null;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return $"Could not remove the staging asset index: {problem.Message}";
        }
    }

    public static string? Publish(string staging, string destination)
    {
        try
        {
            Directory.Move(staging, destination);
            return null;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return $"The workspace could not be placed in the destination: {problem.Message}";
        }
    }

    public static void RemoveStaging(string staging)
    {
        try
        {
            if (Directory.Exists(staging) && !FileSystemConnection.IsLink(staging))
            {
                Directory.Delete(staging, recursive: true);
            }
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            DataFolderConnection.AppendLogLine($"Unity workspace staging cleanup could not remove {staging}: {problem.Message}");
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // Called by UnityWorkspaceActions.
}
