// FILE: launcher/Core/Rules/RepositoryRules.cs
// WHAT: A mod repository's index.json (BUILD_PROMPT 7.3): at most 1 MiB (a UTF-8 byte order mark is skipped), one object with a "mods" list of at most 1000 entries; unknown keys are ignored (indexes may grow); an entry with a bad field is left out and named in the problems; plus the cache file name of a repository and the repository list in settings; Phase 6 build 3: a repository's listing, the cached mod a repo-install names, the download it previews (address checked again), whether the confirmed SHA-256 is still cached, a finished download against the index (size and SHA-256), and the file name store.json records.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/RepositoryIndex.cs, launcher/Core/Shapes/RepositoryMod.cs, launcher/Core/Shapes/RepositorySetting.cs, launcher/Core/Shapes/ModPlatform.cs, launcher/Core/Shapes/ModProblem.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Rules/RepositoryAddressRules.cs, launcher/Core/Rules/ModManifestRules.cs, launcher/Core/Rules/SemanticVersionRules.cs, launcher/Core/Shapes/RepositoryCache.cs, launcher/Core/Shapes/RepositoryListing.cs, launcher/Core/Shapes/RepositoryDownload.cs, launcher/Core/Rules/ModRules.cs
// EDIT HERE: the limits and sentences are in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class RepositoryRules
{
    public const int MaximumIndexBytes = 1024 * 1024;
    public const int MaximumMods = 1000;
    public const int MaximumRepositories = 32;
    // A listed download is 1 byte to 4 GiB (review finding 18): an empty or absurd size is refused when the index is read, not after a download.
    public const long MaximumDownloadBytes = 4L * 1024 * 1024 * 1024;
    public const int CacheNameLength = 32;
    private static readonly Regex HashPattern = new(@"^[0-9A-Fa-f]{64}\z");
    private static readonly JsonDocumentOptions DocumentOptions = new() { MaxDepth = 16 };
    private const string TooBigMessage = "The index of {0} is larger than 1 MiB.";
    private const string NotJsonMessage = "The index of {0} is not valid JSON.";
    private const string NoModsMessage = "The index of {0} is not an object with a \"mods\" list.";
    private const string TooManyMessage = "The index of {0} lists more than 1000 mods; the first 1000 are shown.";
    private const string EntryMessage = "mods[{0}] was left out: {1}";
    private const string FieldMessage = "\"{0}\" is missing or not valid";
    private const string KnownMessage = "{0} is already in the list.";
    private const string FullMessage = "The list already has 32 repositories.";
    private const string MissingMessage = "{0} is not in the list.";
    private const string NeverReadMessage = "{0} has not been read yet; refresh it first. Nothing was downloaded.";
    private const string NotListedMessage = "The last index read from {0} does not list {1} {2}; refresh it first. Nothing was downloaded.";
    private const string ChangedMessage = "The index of {0} changed since you confirmed {1} {2}: its SHA-256 is no longer the one shown. Nothing was downloaded.";
    private const string LargerMessage = "The download from {0} is larger than the {1} bytes the repository lists. It was deleted; nothing was installed.";
    private const string SizeMessage = "The download from {0} is {1} bytes, but the repository lists {2}. It was deleted; nothing was installed.";
    private const string HashMismatchMessage = "The download from {0} does not match the repository's SHA-256. It was deleted; nothing was installed.";
    private static readonly Regex PlainZipName = new(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,99}\.zip\z", RegexOptions.IgnoreCase);

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The index, or REPOSITORY_INVALID when the bytes are not a usable index at all. indexAddress resolves relative download addresses.
    public static (RepositoryIndex? Index, ModProblem? Problem) ParseIndex(byte[] bytes, Uri indexAddress)
    {
        string where = indexAddress.OriginalString;
        if (bytes.Length > MaximumIndexBytes)
        {
            return (null, Invalid(TooBigMessage, where));
        }
        try
        {
            int skip = ModManifestRules.ByteOrderMarkLength(bytes);
            using JsonDocument document = JsonDocument.Parse(bytes.AsMemory(skip), DocumentOptions);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("mods", out JsonElement mods) || mods.ValueKind != JsonValueKind.Array)
            {
                return (null, Invalid(NoModsMessage, where));
            }
            string? name = root.TryGetProperty("name", out JsonElement named) && named.ValueKind == JsonValueKind.String ? named.GetString() : null;
            (IReadOnlyList<RepositoryMod> entries, IReadOnlyList<string> problems) = EntriesOf(mods, indexAddress);
            return (new RepositoryIndex(name, entries, problems), null);
        }
        catch (JsonException)
        {
            return (null, Invalid(NotJsonMessage, where));
        }
    }

    private static (IReadOnlyList<RepositoryMod> Mods, IReadOnlyList<string> Problems) EntriesOf(JsonElement mods, Uri indexAddress)
    {
        var entries = new List<RepositoryMod>();
        var problems = new List<string>();
        int index = 0;
        foreach (JsonElement item in mods.EnumerateArray().Take(MaximumMods))
        {
            (RepositoryMod? mod, string? problem) = EntryOf(item, indexAddress);
            if (mod is not null)
            {
                entries.Add(mod);
            }
            problems.AddRange(problem is null ? [] : [Format(EntryMessage, index, problem)]);
            index++;
        }
        problems.AddRange(mods.GetArrayLength() > MaximumMods ? [Format(TooManyMessage, indexAddress.OriginalString)] : []);
        return (entries, problems);
    }

    // One entry: id, version, name, platforms, url (resolved and checked), sha256 and size; the first bad field names the reason.
    private static (RepositoryMod? Mod, string? Problem) EntryOf(JsonElement item, Uri indexAddress)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            return (null, Format(FieldMessage, "mods"));
        }
        string? id = Text(item, "id"), version = Text(item, "version"), name = Text(item, "name"), written = Text(item, "url"), hash = Text(item, "sha256");
        IReadOnlyList<ModPlatform>? platforms = item.TryGetProperty("platforms", out JsonElement listed) ? ModManifestRules.PlatformsOf(listed).Platforms : null;
        long? size = item.TryGetProperty("size", out JsonElement sized) && sized.ValueKind == JsonValueKind.Number && sized.TryGetInt64(out long value) && value is > 0 and <= MaximumDownloadBytes ? value : null;
        string? bad = id is null || ModManifestRules.IdProblem(id) is not null ? "id"
            : version is null || SemanticVersionRules.Parse(version).Problem is not null ? "version"
            : name is null || ModManifestRules.NameProblem(name) is not null ? "name"
            : platforms is null ? "platforms"
            : hash is null || !HashPattern.IsMatch(hash) ? "sha256"
            : size is null ? "size"
            : written is null ? "url"
            : null;
        if (bad is not null)
        {
            return (null, Format(FieldMessage, bad));
        }
        (Uri? address, string? addressProblem) = RepositoryAddressRules.ResolveDownload(indexAddress, written!);
        return address is null ? (null, addressProblem)
            : (new RepositoryMod(id!, version!, name!.Trim(), platforms!, address.AbsoluteUri, hash!.ToUpperInvariant(), size!.Value), null);
    }

    private static string? Text(JsonElement item, string key)
    {
        return item.TryGetProperty(key, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    // The cache file stem of a repository: the first 32 hex characters of SHA-256 over the upper-cased address (the same repository, one file).
    public static string CacheNameOf(string address)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(address.Trim().ToUpperInvariant()));
        return Convert.ToHexString(hash)[..CacheNameLength];
    }

    // The settings list with one repository added (already listed, case ignored: refused; at most 32).
    public static (IReadOnlyList<RepositorySetting>? List, string? Problem) WithRepository(IReadOnlyList<RepositorySetting>? list, Uri address, string? name)
    {
        IReadOnlyList<RepositorySetting> current = list ?? [];
        if (current.Any(setting => SameAddress(setting.Address, address.AbsoluteUri)))
        {
            return (null, Format(KnownMessage, address.AbsoluteUri));
        }
        return current.Count >= MaximumRepositories ? (null, FullMessage) : ([.. current, new RepositorySetting(address.AbsoluteUri, name)], null);
    }

    // The settings list without one repository (not listed: the sentence).
    public static (IReadOnlyList<RepositorySetting>? List, string? Problem) WithoutRepository(IReadOnlyList<RepositorySetting>? list, string address)
    {
        IReadOnlyList<RepositorySetting> current = list ?? [];
        return current.Any(setting => SameAddress(setting.Address, address))
            ? (current.Where(setting => !SameAddress(setting.Address, address)).ToList(), null)
            : (null, Format(MissingMessage, address));
    }

    public static bool SameAddress(string first, string second) => string.Equals(first.Trim(), second.Trim(), StringComparison.OrdinalIgnoreCase);

    // The settings entry of an address, or null when the user never added it.
    public static RepositorySetting? SettingOf(IReadOnlyList<RepositorySetting>? list, string address) =>
        (list ?? []).FirstOrDefault(setting => SameAddress(setting.Address, address));

    // The settings list with the name an index gave stored for its repository (unchanged when the name is the same).
    public static IReadOnlyList<RepositorySetting> WithName(IReadOnlyList<RepositorySetting> list, string address, string? name) =>
        list.Select(setting => SameAddress(setting.Address, address) ? setting with { Name = name } : setting).ToList();

    // One repository as repo-list shows it: the settings entry with its cached index (never read: no mods), and the refresh failure if any.
    public static RepositoryListing ListingOf(RepositorySetting setting, RepositoryCache? cache, ModProblem? error = null)
    {
        RepositoryCache? usable = cache is not null && SameAddress(cache.Address, setting.Address) ? cache : null;
        return new RepositoryListing(setting.Address, usable?.Index.Name ?? setting.Name, usable?.FetchedUtc, usable?.Index.Mods ?? [], usable?.Index.Problems ?? [], error);
    }

    // The mod of a cached index with this id and version (version folders compare with case ignored), or the REPOSITORY_NOT_FOUND sentence.
    public static (RepositoryMod? Mod, ModProblem? Problem) FindMod(RepositoryCache? cache, string address, string id, string version)
    {
        RepositoryMod? mod = cache?.Index.Mods.FirstOrDefault(entry => entry.Id == id && ModRules.SameVersionFolder(entry.Version, version));
        return mod is not null ? (mod, null)
            : (null, new ModProblem(ErrorCode.RepositoryNotFound, Format(cache is null ? NeverReadMessage : NotListedMessage, address, id, version)));
    }

    // The download as the confirmation shows it, from the cached entry only; the address is checked again against the index address (a cache edited by
    // hand, or a rule that grew since the refresh), else the REPOSITORY_INVALID sentence.
    public static (RepositoryDownload? Download, ModProblem? Problem) DownloadOf(Uri indexAddress, RepositoryMod mod)
    {
        (Uri? address, string? problem) = RepositoryAddressRules.ResolveDownload(indexAddress, mod.Address);
        return address is null ? (null, new ModProblem(ErrorCode.RepositoryInvalid, problem!))
            : (new RepositoryDownload(indexAddress.AbsoluteUri, mod.Id, mod.Version, mod.Name, address.AbsoluteUri, RepositoryAddressRules.HostOf(address), mod.Size, mod.Sha256), null);
    }

    // Whether the SHA-256 the user confirmed is still the cached one (none given: nothing to compare); the REPOSITORY_NOT_FOUND sentence otherwise.
    public static ModProblem? ConfirmedProblem(RepositoryDownload download, string? confirmedSha256) =>
        confirmedSha256 is null || string.Equals(confirmedSha256.Trim(), download.Sha256, StringComparison.OrdinalIgnoreCase) ? null
            : new ModProblem(ErrorCode.RepositoryNotFound, Format(ChangedMessage, download.Repository, download.Id, download.Version));

    // A finished download against the index: the same size and SHA-256, else the REPOSITORY_DOWNLOAD_MISMATCH sentence. The reader stops one byte past the
    // listed size, so a larger file reads as larger, never as the whole file.
    public static ModProblem? DownloadProblem(RepositoryDownload download, long size, string? sha256)
    {
        string? sentence = size > download.Size ? Format(LargerMessage, download.Address, download.Size)
            : size != download.Size ? Format(SizeMessage, download.Address, size, download.Size)
            : !string.Equals(sha256, download.Sha256, StringComparison.OrdinalIgnoreCase) ? Format(HashMismatchMessage, download.Address)
            : null;
        return sentence is null ? null : new ModProblem(ErrorCode.RepositoryDownloadMismatch, sentence);
    }

    // The bare file name store.json records for a download: the address's last segment when it is a plain .zip name, else "<id>-<version>.zip".
    public static string DownloadFileName(RepositoryDownload download)
    {
        string last = Uri.TryCreate(download.Address, UriKind.Absolute, out Uri? address) ? Uri.UnescapeDataString(address.Segments[^1]) : string.Empty;
        return PlainZipName.IsMatch(last) ? last : $"{download.Id}-{download.Version}.zip";
    }

    private static ModProblem Invalid(string pattern, string where) => new(ErrorCode.RepositoryInvalid, Format(pattern, where));

    private static string Format(string pattern, params object[] values) => string.Format(CultureInfo.InvariantCulture, pattern, values);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by the repository actions and launcher/Tests/Rules/RepositoryRulesTests.cs)
}
