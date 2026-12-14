// FILE: launcher/Core/Rules/ProfileRules.cs
// WHAT: Pure decisions about profiles (BUILD_PROMPT 5.3, 7.3; launcher/ARCHITECTURE.md section 7, Phase 3 profile store): new profile ids, the adopted and default names, the name check, the names of a duplicate and of a restored deleted profile, a new profile's defaults (Phase 5: every switch written off), the adopted Main's (every switch on), the migration of a profile from before Phase 5, the once-only seed of the bundled Faithful profile, which profile is active, and the refusals of delete and switch in their order.
// ROLE: Rules
// TALKS TO: launcher/Core/Shapes/ActiveProfileRecord.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/FlagCatalogue.cs, launcher/Core/Shapes/Profile.cs, launcher/Core/Shapes/ProfileDisplay.cs, launcher/Core/Rules/FlagFileRules.cs
// EDIT HERE: the name limits and the default display are the constants in SETUP; the sentences of the refusals are there too.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using System.Text.RegularExpressions;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class ProfileRules
{
    public const string AdoptedName = "Main";
    public const string FaithfulName = "Faithful";
    public const int MaximumNameLength = 40;
    private const string IdPrefix = "profile-";
    private const string StampFormat = "yyyyMMdd-HHmmss";
    private const string DefaultNameFormat = "Profile {0}";
    private const int DefaultWidth = 1920;
    private const int DefaultHeight = 1080;
    private const string EmptyNameMessage = "A profile name needs at least one character that is not a space. Nothing was changed.";
    private const string LongNameMessage = "A profile name can be at most 40 characters long. Nothing was changed.";
    private const string ControlNameMessage = "A profile name cannot hold control characters such as tabs or line breaks, invisible format characters, or broken characters. Nothing was changed.";
    private const string TakenNameMessage = "Another profile is already called \"{0}\". Nothing was changed.";
    private const string ActiveDeleteMessage = "\"{0}\" is the active profile; switch to another profile before deleting it. Nothing was changed.";
    private const string LastDeleteMessage = "\"{0}\" is the only profile, so it cannot be deleted. Nothing was changed.";
    private const string AlreadyActiveMessage = "\"{0}\" is already the active profile. Nothing was changed.";
    private static readonly Regex IdPattern = new(@"^profile-\d{8}-\d{6}(-[1-9]\d{0,3})?$");

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // "profile-yyyyMMdd-HHmmss" of the local time passed in, with "-2", "-3" ... when that id (or a folder of it) is taken.
    public static string NewId(IEnumerable<string> existingIds, DateTime localNow)
    {
        var taken = new HashSet<string>(existingIds, StringComparer.OrdinalIgnoreCase);
        string stamp = IdPrefix + localNow.ToString(StampFormat, CultureInfo.InvariantCulture);
        if (!taken.Contains(stamp))
        {
            return stamp;
        }
        int number = 2;
        while (taken.Contains($"{stamp}-{number}"))
        {
            number++;
        }
        return $"{stamp}-{number}";
    }

    // A profile id is never a path: only "profile-" + 8 digits + "-" + 6 digits, optionally "-n".
    public static bool IsId(string? id) => id is not null && IdPattern.IsMatch(id);

    // The trimmed name, or the refusal: empty, longer than 40 (UTF-16 units), a control character, an invisible format character (Unicode category Cf,
    // such as a zero-width joiner or a direction mark: emoji sequences that need one are refused too, launcher/DECISIONS.md) or a lone surrogate, or taken
    // by another live profile (case ignored; renamingId may keep its own name in another case).
    public static (string? Name, ErrorCode? Code, string? Message) CheckName(string? requested, IEnumerable<(string Id, string Name)> live, string? renamingId)
    {
        string name = (requested ?? string.Empty).Trim();
        string? problem = name.Length == 0 ? EmptyNameMessage
            : name.Length > MaximumNameLength ? LongNameMessage
            : HasHiddenCharacter(name) ? ControlNameMessage
            : null;
        if (problem is not null)
        {
            return (null, ErrorCode.ProfileNameInvalid, problem);
        }
        bool taken = live.Any(profile => profile.Id != renamingId && string.Equals(profile.Name, name, StringComparison.OrdinalIgnoreCase));
        return taken ? (null, ErrorCode.ProfileNameTaken, string.Format(TakenNameMessage, name)) : (name, null, null);
    }

    // A control character, a format character (category Cf) or a surrogate that is not half of a pair.
    private static bool HasHiddenCharacter(string name)
    {
        for (int index = 0; index < name.Length; index++)
        {
            char character = name[index];
            bool paired = char.IsHighSurrogate(character) ? index + 1 < name.Length && char.IsLowSurrogate(name[index + 1])
                : !char.IsLowSurrogate(character) || (index > 0 && char.IsHighSurrogate(name[index - 1]));
            if (!paired || char.IsControl(character) || CharUnicodeInfo.GetUnicodeCategory(name, index) == UnicodeCategory.Format)
            {
                return true;
            }
        }
        return false;
    }

    // "Profile N", N the number of profiles plus one, raised until no profile has that name.
    public static string DefaultName(IReadOnlyList<string> names)
    {
        int number = names.Count + 1;
        while (IsTaken(string.Format(DefaultNameFormat, number), names))
        {
            number++;
        }
        return string.Format(DefaultNameFormat, number);
    }

    // "<name> (2)", then (3) ...; the name is shortened when the result would pass 40 characters.
    public static string DuplicateName(string name, IReadOnlyList<string> names)
    {
        return FirstFree(name, names, number => $" ({number + 1})");
    }

    // The old name when it is free, else "<name> (restored)", "<name> (restored 2)" ...
    public static string RestoredName(string name, IReadOnlyList<string> names)
    {
        return IsTaken(name, names) ? FirstFree(name, names, number => number == 1 ? " (restored)" : $" (restored {number})") : name;
    }

    private static string FirstFree(string name, IReadOnlyList<string> names, Func<int, string> suffixOf)
    {
        for (int number = 1; ; number++)
        {
            string suffix = suffixOf(number);
            string stem = name.Length + suffix.Length > MaximumNameLength ? Cut(name, MaximumNameLength - suffix.Length).TrimEnd() : name;
            if (!IsTaken(stem + suffix, names))
            {
                return stem + suffix;
            }
        }
    }

    // The longest start of name of at most limit UTF-16 units that ends between two whole characters (text elements: a surrogate pair or a letter with
    // its combining marks is never split).
    private static string Cut(string name, int limit)
    {
        int length = 0;
        TextElementEnumerator elements = StringInfo.GetTextElementEnumerator(name);
        while (elements.MoveNext() && length + elements.GetTextElement().Length <= limit)
        {
            length += elements.GetTextElement().Length;
        }
        return name[..length];
    }

    private static bool IsTaken(string name, IReadOnlyList<string> names)
    {
        return names.Any(other => string.Equals(other, name, StringComparison.OrdinalIgnoreCase));
    }

    // A new profile's defaults (launcher/DECISIONS.md, Phase 3 design, Phase 5 new profiles and the optional ReShade of 2026-12-13): no mods, 1920 x 1080
    // fullscreen, no ReShade wish (null: Play leaves the folder's ReShade as found; it is an optional add-on; the bundled Faithful profile is made here too), and every
    // switch of the catalogue written explicitly off (the game as shipped). Without a catalogue the map stays empty, which reads as a profile from before
    // Phase 5 (every switch on): only adoption builds on that; profile-create refuses without a catalogue (FlagFileRules.NewProfileRefusal).
    public static Profile NewProfile(string id, string name, DateTimeOffset created, FlagCatalogue? catalogue = null)
    {
        IReadOnlyDictionary<string, bool> flags = catalogue is null ? new Dictionary<string, bool>() : FlagFileRules.Uniform(catalogue, _ => false);
        return new Profile(id, name, created, [], flags, new ProfileDisplay(DefaultWidth, DefaultHeight, false), null);
    }

    // The adopted "Main" (Phase 5): the live save was played with every change built in, so every switch is written on. Its ReShade wish stays on
    // (2026-12-13): the live game played with whatever ReShade the folder had, so Play keeps a user's ReShade as it was, and on is no change where none
    // is installed (Play never refuses or installs).
    public static Profile AdoptedProfile(string id, DateTimeOffset created, FlagCatalogue? catalogue)
    {
        Profile profile = NewProfile(id, AdoptedName, created) with { Reshade = true };
        return catalogue is null ? profile : profile with { Flags = FlagFileRules.Uniform(catalogue, _ => true) };
    }

    // A profile from before Phase 5 (an empty flags map) with every switch written on, which is what it played with; null when it needs no
    // migration (flags already written, or no catalogue to write).
    public static Profile? Migrated(Profile profile, FlagCatalogue? catalogue)
    {
        return profile.Flags.Count == 0 && catalogue is not null ? profile with { Flags = FlagFileRules.Uniform(catalogue, _ => true) } : null;
    }

    // The bundled Faithful profile (Phase 5) is decided once, only on a store that adopted the live save (an active profile exists): Decided says to
    // write seeded.json now, Create to write the Faithful profile first (not when a profile is already called "Faithful", case ignored).
    public static (bool Decided, bool Create) FaithfulSeed(bool seededBefore, IReadOnlyList<Profile> profiles, string? activeId)
    {
        if (seededBefore || activeId is null || profiles.All(profile => profile.Id != activeId))
        {
            return (false, false);
        }
        return (true, !IsTaken(FaithfulName, profiles.Select(profile => profile.Name).ToList()));
    }

    // The active profile: the one active.json names when it exists; else (active.json missing or naming no profile) the oldest profile without a stored
    // slot (the active profile's save is the live one, so it has none); else the oldest profile (a broken store: the live save still gets an owner, and
    // that profile's old slot moves into its backups on the next switch away); null only without profiles.
    // slotIds: the ids of the profiles that have a stored slot (read by the caller).
    public static string? ActiveOf(ActiveProfileRecord? record, IReadOnlyList<Profile> profiles, IReadOnlySet<string> slotIds)
    {
        if (record is not null && profiles.Any(profile => profile.Id == record.ProfileId))
        {
            return record.ProfileId;
        }
        IReadOnlyList<Profile> oldestFirst = OldestFirst(profiles);
        return (oldestFirst.FirstOrDefault(profile => !slotIds.Contains(profile.Id)) ?? oldestFirst.FirstOrDefault())?.Id;
    }

    // The profiles oldest first (by created time, then by id), the order profile-list shows.
    public static IReadOnlyList<Profile> OldestFirst(IEnumerable<Profile> profiles)
    {
        return profiles.OrderBy(profile => profile.Created).ThenBy(profile => profile.Id, StringComparer.Ordinal).ToList();
    }

    // The id a restored deleted profile gets: its old id when the kept backup's folder names the same one and no profile or folder holds it, else newId.
    public static string RestoredId(Profile kept, string folderProfileId, IEnumerable<string> takenIds, string newId)
    {
        bool free = kept.Id == folderProfileId && !takenIds.Contains(kept.Id, StringComparer.OrdinalIgnoreCase);
        return free ? kept.Id : newId;
    }

    // Delete refusals in order (after INVALID_ARGUMENT, SAVE_LOCATION_INVALID and PROFILE_NOT_FOUND): PROFILE_ACTIVE, PROFILE_LAST. GAME_RUNNING follows,
    // from the shared guard (launcher/Core/Actions/SaveWriteActions.cs), with the one sentence of every save write.
    public static (ErrorCode Code, string Message)? DeleteRefusal(Profile profile, string? activeId, int profileCount)
    {
        if (profile.Id == activeId)
        {
            return (ErrorCode.ProfileActive, string.Format(ActiveDeleteMessage, profile.Name));
        }
        return profileCount <= 1 ? (ErrorCode.ProfileLast, string.Format(LastDeleteMessage, profile.Name)) : null;
    }

    // Switch refusal after PROFILE_NOT_FOUND: the target is already active.
    public static (ErrorCode Code, string Message)? SwitchRefusal(Profile target, string? activeId)
    {
        return target.Id == activeId ? (ErrorCode.ProfileActive, string.Format(AlreadyActiveMessage, target.Name)) : null;
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by launcher/Core/Actions/ProfilesActions.cs, launcher/Core/Actions/ProfileStoreActions.cs and launcher/Tests/Rules/ProfileRulesTests.cs)
}
