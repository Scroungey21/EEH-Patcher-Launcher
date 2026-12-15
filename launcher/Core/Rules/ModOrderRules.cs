// FILE: launcher/Core/Rules/ModOrderRules.cs
// WHAT: A profile's mods list against the store (BUILD_PROMPT 5.4, 7.2, 7.3): the rows in load order with their badges (overrides, needs, conflicts, not installed, Android only, restoration build), the problems of an enabled set, the mod-set refusal (only what the change adds), Play's and Apply's MOD_BLOCKED, the enabled mods a reconcile deploys, and "Faithful means none" for gameplay-changing mods.
// ROLE: Rules
// TALKS TO: launcher/Core/Rules/AndroidModRules.cs, launcher/Core/Rules/ModRules.cs, launcher/Core/Rules/SemanticVersionRules.cs, launcher/Core/Shapes/ErrorCode.cs, launcher/Core/Shapes/InstalledMod.cs, launcher/Core/Shapes/ModBadge.cs, launcher/Core/Shapes/ModBadgeKind.cs, launcher/Core/Shapes/ModClass.cs, launcher/Core/Shapes/ModEntry.cs, launcher/Core/Shapes/ModPlatform.cs, launcher/Core/Shapes/ModProblem.cs, launcher/Core/Shapes/ProfileMod.cs, launcher/Core/Shapes/SemanticVersion.cs, launcher/Core/Shapes/VersionRange.cs
// EDIT HERE: the sentences and badge words are in SETUP. Later wins per path; a dependency need not load earlier (cycles mean "on together").

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Globalization;
using EEH.Core.Shapes;

namespace EEH.Core.Rules;

public static class ModOrderRules
{
    private const string TwiceMessage = "The list names {0} twice. Nothing was changed.";
    private const string NotInstalledMessage = "{0} is not installed, so it cannot be switched on. Nothing was changed.";
    private const string UnsupportedMessage = "{0} has no supported payload. Android texture mods need an asset index and edited PNGs.";
    private const string GameMessage = "{0} is made for restoration build {1}; this is {2}.";
    private const string MissingNeedMessage = "{0} needs {1} {2}, which is not installed.";
    private const string RangeNeedMessage = "{0} needs {1} {2}, but {3} is installed.";
    private const string OffNeedMessage = "{0} needs {1}, which is switched off.";
    private const string PlatformNeedMessage = "{0} needs {1} on {2}, where that mod has no supported payload.";
    private const string ConflictMessage = "{0} conflicts with {1}; they cannot both be on.";
    private const string BlockedMessage = "The mods switched on in this profile cannot be applied: {0} Switch one off in Mods. Nothing was changed.";
    private const string OverridesBadge = "Overrides {0}";
    private const string OverridesMoreBadge = "Overrides {0} and {1} more";
    private const string NeedsBadge = "Needs {0}";
    private const string NeedsRangeBadge = "Needs {0} {1}";
    private const string ConflictsBadge = "Conflicts with {0}";
    private const string NotInstalledBadge = "Not installed";
    private const string AndroidBadge = "Android only";
    private const string GameBadge = "Made for restoration build {0}";
    private static readonly ModPlatform[] Platforms = [ModPlatform.Windows, ModPlatform.Android];

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    // The display list: the stored entries in order (an id written twice counts once), then installed mods the list does not name, off, oldest first.
    // Reading never rewrites the profile.
    public static IReadOnlyList<ProfileMod> DisplayedOf(IReadOnlyList<ProfileMod> stored, IReadOnlyList<InstalledMod> installed)
    {
        var rows = new List<ProfileMod>();
        foreach (ProfileMod mod in stored.Where(mod => rows.All(row => row.Id != mod.Id)))
        {
            rows.Add(mod);
        }
        IEnumerable<InstalledMod> unlisted = installed.Where(mod => rows.All(row => row.Id != mod.Manifest.Id))
            .OrderBy(mod => mod.Store.InstalledUtc).ThenBy(mod => mod.Manifest.Id, StringComparer.Ordinal);
        rows.AddRange(unlisted.Select(mod => new ProfileMod(mod.Manifest.Id, false)));
        return rows;
    }

    // The Mods rows of a list, with badges and the refusal a switch-on would get.
    public static IReadOnlyList<ModEntry> EntriesOf(IReadOnlyList<ProfileMod> stored, IReadOnlyList<InstalledMod> installed, SemanticVersion build)
    {
        IReadOnlyList<ProfileMod> rows = DisplayedOf(stored, installed);
        return rows.Select((row, index) => EntryOf(rows, index, installed, build)).ToList();
    }

    private static ModEntry EntryOf(IReadOnlyList<ProfileMod> rows, int index, IReadOnlyList<InstalledMod> installed, SemanticVersion build)
    {
        ProfileMod row = rows[index];
        InstalledMod? mod = Find(installed, row.Id);
        ModProblem? enableProblem = row.Enabled ? null
            : SelectionProblem(rows, rows.Select((other, at) => at == index ? other with { Enabled = true } : other).ToList(), installed, build);
        return new ModEntry(row.Id, NameOf(installed, row.Id), mod?.Manifest.Version, mod?.Manifest.Kind, mod?.Manifest.Class,
            mod?.Manifest.Platforms ?? [], row.Enabled, mod is not null, index + 1, BadgesOf(rows, index, installed, build), enableProblem);
    }

    private static IReadOnlyList<ModBadge> BadgesOf(IReadOnlyList<ProfileMod> rows, int index, IReadOnlyList<InstalledMod> installed, SemanticVersion build)
    {
        var badges = new List<ModBadge>();
        InstalledMod? mod = Find(installed, rows[index].Id);
        if (mod is null)
        {
            return [new ModBadge(ModBadgeKind.NotInstalled, NotInstalledBadge)];
        }
        if (OverridesBadgeOf(rows, index, installed) is { } overrides)
        {
            badges.Add(overrides);
        }
        badges.AddRange(rows[index].Enabled ? NeedsBadgesOf(rows, mod, installed) : []);
        badges.AddRange(rows[index].Enabled ? ConflictBadgesOf(rows, index, mod, installed) : []);
        if (!AndroidModRules.RunsOn(mod.Manifest, ModPlatform.Windows))
        {
            badges.Add(new ModBadge(ModBadgeKind.AndroidOnly, AndroidBadge));
        }
        if (!GameFits(mod, build))
        {
            badges.Add(new ModBadge(ModBadgeKind.GameVersion, Format(GameBadge, mod.Manifest.Game)));
        }
        return badges;
    }

    // "Overrides X": an enabled, deployable mod that shares a path with an earlier one; X is the nearest earlier such mod.
    private static ModBadge? OverridesBadgeOf(IReadOnlyList<ProfileMod> rows, int index, IReadOnlyList<InstalledMod> installed)
    {
        InstalledMod? mod = Find(installed, rows[index].Id);
        if (!rows[index].Enabled || mod is null || !AndroidModRules.RunsOn(mod.Manifest, ModPlatform.Windows))
        {
            return null;
        }
        var paths = new HashSet<string>(mod.Manifest.Files.Select(file => file.Path).Where(path => !AndroidModRules.IsPayload(path)), ModRules.PathComparer);
        List<InstalledMod> earlier = rows.Take(index).Where(row => row.Enabled).Select(row => Find(installed, row.Id))
            .OfType<InstalledMod>().Where(other => AndroidModRules.RunsOn(other.Manifest, ModPlatform.Windows)
                && other.Manifest.Files.Any(file => paths.Contains(file.Path))).ToList();
        if (earlier.Count == 0)
        {
            return null;
        }
        string nearest = earlier[^1].Manifest.Name;
        string text = earlier.Count == 1 ? Format(OverridesBadge, nearest) : Format(OverridesMoreBadge, nearest, earlier.Count - 1);
        return new ModBadge(ModBadgeKind.Overrides, text, earlier[^1].Manifest.Id);
    }

    private static IEnumerable<ModBadge> NeedsBadgesOf(IReadOnlyList<ProfileMod> rows, InstalledMod mod, IReadOnlyList<InstalledMod> installed)
    {
        foreach ((string id, string range) in mod.Manifest.Depends)
        {
            InstalledMod? needed = Find(installed, id);
            bool fits = needed is not null && SemanticVersionRules.Satisfies(range, needed.Manifest.Version);
            if (!fits || !rows.Any(row => row.Id == id && row.Enabled) || MissingPlatform(mod, needed!, Platforms) is not null)
            {
                string text = needed is not null && !fits ? Format(NeedsRangeBadge, NameOf(installed, id), range) : Format(NeedsBadge, NameOf(installed, id));
                yield return new ModBadge(ModBadgeKind.Needs, text, id);
            }
        }
    }

    // "Conflicts with X" on the later of two enabled mods when either declares the other.
    private static IEnumerable<ModBadge> ConflictBadgesOf(IReadOnlyList<ProfileMod> rows, int index, InstalledMod mod, IReadOnlyList<InstalledMod> installed)
    {
        foreach (ProfileMod earlier in rows.Take(index).Where(row => row.Enabled))
        {
            if (Find(installed, earlier.Id) is { } other && SharesPlatform(mod, other, Platforms) && Declared(mod, other, earlier.Id))
            {
                yield return new ModBadge(ModBadgeKind.Conflicts, Format(ConflictsBadge, NameOf(installed, earlier.Id)), earlier.Id);
            }
        }
    }

    // Profile editing checks both platforms. Deployment checks only the platform that will use the profile.
    public static IReadOnlyList<ModProblem> ProblemsOf(IReadOnlyList<ProfileMod> list, IReadOnlyList<InstalledMod> installed, SemanticVersion build,
        ModPlatform? target = null)
    {
        ModPlatform[] platforms = target is ModPlatform selected ? [selected] : Platforms;
        var problems = new List<ModProblem>();
        InstalledMod[] enabled = list.Where(row => row.Enabled).Select(row => Find(installed, row.Id)).OfType<InstalledMod>().ToArray();
        for (int index = 0; index < enabled.Length; index++)
        {
            InstalledMod mod = enabled[index];
            if (platforms.Any(platform => AndroidModRules.RunsOn(mod.Manifest, platform)))
            {
                problems.AddRange(OwnProblems(mod, list, installed, build, platforms));
                problems.AddRange(enabled.Take(index).Where(earlier => SharesPlatform(mod, earlier, platforms) && Declared(mod, earlier, earlier.Manifest.Id))
                    .Select(earlier => ConflictProblem(mod.Manifest.Name, earlier.Manifest.Name)));
            }
            else if (target is null || (mod.Manifest.Platforms.Contains(target.Value) && !Platforms.Any(platform => AndroidModRules.RunsOn(mod.Manifest, platform))))
            {
                problems.Add(new ModProblem(ErrorCode.ModUnsupported, Format(UnsupportedMessage, mod.Manifest.Name)));
            }
        }
        return problems;
    }

    // The two names in ordinal order, so moving either mod does not make the same conflict look new to SelectionProblem.
    private static ModProblem ConflictProblem(string first, string second)
    {
        (string low, string high) = string.CompareOrdinal(first, second) <= 0 ? (first, second) : (second, first);
        return new ModProblem(ErrorCode.ModConflict, Format(ConflictMessage, low, high));
    }

    private static IEnumerable<ModProblem> OwnProblems(InstalledMod mod, IReadOnlyList<ProfileMod> list, IReadOnlyList<InstalledMod> installed,
        SemanticVersion build, IReadOnlyList<ModPlatform> platforms)
    {
        string name = mod.Manifest.Name;
        if (!GameFits(mod, build))
        {
            yield return new ModProblem(ErrorCode.ModGameVersion, Format(GameMessage, name, mod.Manifest.Game, SemanticVersionRules.TextOf(build)));
        }
        foreach ((string id, string range) in mod.Manifest.Depends)
        {
            InstalledMod? needed = Find(installed, id);
            string? message = needed is null ? Format(MissingNeedMessage, name, id, range)
                : !SemanticVersionRules.Satisfies(range, needed.Manifest.Version) ? Format(RangeNeedMessage, name, needed.Manifest.Name, range, needed.Manifest.Version)
                : !list.Any(row => row.Id == id && row.Enabled) ? Format(OffNeedMessage, name, needed.Manifest.Name)
                : MissingPlatform(mod, needed, platforms) is ModPlatform missing ? Format(PlatformNeedMessage, name, needed.Manifest.Name, missing)
                : null;
            if (message is not null)
            {
                yield return new ModProblem(ErrorCode.ModDependency, message);
            }
        }
    }

    // mod-set's refusal of a requested list: an id twice (INVALID_ARGUMENT), a newly enabled id that is not installed (MOD_NOT_FOUND), then the first
    // problem of the requested list that the stored list did not already have, so a restored or upgraded profile can still be reordered and fixed.
    public static ModProblem? SelectionProblem(IReadOnlyList<ProfileMod> stored, IReadOnlyList<ProfileMod> requested, IReadOnlyList<InstalledMod> installed, SemanticVersion build)
    {
        string? twice = requested.GroupBy(row => row.Id, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1)?.Key;
        if (twice is not null)
        {
            return new ModProblem(ErrorCode.InvalidArgument, Format(TwiceMessage, twice));
        }
        ProfileMod? missing = requested.FirstOrDefault(row => row.Enabled && Find(installed, row.Id) is null && !stored.Any(before => before.Id == row.Id && before.Enabled));
        if (missing is not null)
        {
            return new ModProblem(ErrorCode.ModNotFound, Format(NotInstalledMessage, missing.Id));
        }
        var existing = new HashSet<ModProblem>(ProblemsOf(stored, installed, build));
        ModProblem? added = ProblemsOf(requested, installed, build).FirstOrDefault(problem => !existing.Contains(problem));
        return added is null ? null : added with { Message = added.Message + " Nothing was changed." };
    }

    // Play's and Apply now's refusal of a stored list that breaks a rule (reached without mod-set): MOD_BLOCKED listing every problem; null when none.
    public static ModProblem? BlockedProblem(IReadOnlyList<ProfileMod> list, IReadOnlyList<InstalledMod> installed, SemanticVersion build, ModPlatform? target = null)
    {
        IReadOnlyList<ModProblem> problems = ProblemsOf(list, installed, build, target);
        return problems.Count == 0 ? null : new ModProblem(ErrorCode.ModBlocked, Format(BlockedMessage, string.Join(" ", problems.Select(problem => problem.Message))));
    }

    // The mods a reconcile deploys, in load order: enabled, installed and able to run on Windows.
    public static IReadOnlyList<InstalledMod> EnabledOf(IReadOnlyList<ProfileMod> list, IReadOnlyList<InstalledMod> installed, ModPlatform target = ModPlatform.Windows)
    {
        return DisplayedOf(list, installed).Where(row => row.Enabled).Select(row => Find(installed, row.Id)).OfType<InstalledMod>()
            .Where(mod => AndroidModRules.RunsOn(mod.Manifest, target)).ToList();
    }

    // "Faithful means none" (the user, 2026-12-12): any enabled installed mod of class gameplay_modification makes the profile Custom.
    public static bool HasGameplayModification(IReadOnlyList<ProfileMod> list, IReadOnlyList<InstalledMod> installed)
    {
        return list.Any(row => row.Enabled && Find(installed, row.Id)?.Manifest.Class == ModClass.GameplayModification);
    }

    // The names of the enabled installed gameplay_modification mods, in load order (Gameplay names them before Faithful switches them off).
    public static IReadOnlyList<string> GameplayModificationNames(IReadOnlyList<ProfileMod> list, IReadOnlyList<InstalledMod> installed)
    {
        return list.Where(row => row.Enabled).Select(row => Find(installed, row.Id)).OfType<InstalledMod>()
            .Where(mod => mod.Manifest.Class == ModClass.GameplayModification).Select(mod => mod.Manifest.Name).ToList();
    }

    // Choosing Faithful: the same list with every gameplay_modification mod switched off (order kept; other classes untouched).
    public static IReadOnlyList<ProfileMod> WithoutGameplayModifications(IReadOnlyList<ProfileMod> list, IReadOnlyList<InstalledMod> installed)
    {
        return list.Select(row => row.Enabled && Find(installed, row.Id)?.Manifest.Class == ModClass.GameplayModification ? row with { Enabled = false } : row).ToList();
    }

    private static bool Declared(InstalledMod mod, InstalledMod? other, string otherId)
    {
        return mod.Manifest.Conflicts.Contains(otherId) || (other is not null && other.Manifest.Conflicts.Contains(mod.Manifest.Id));
    }

    private static ModPlatform? MissingPlatform(InstalledMod mod, InstalledMod dependency, IReadOnlyList<ModPlatform> platforms) =>
        platforms.Where(platform => AndroidModRules.RunsOn(mod.Manifest, platform) && !AndroidModRules.RunsOn(dependency.Manifest, platform))
            .Select(platform => (ModPlatform?)platform).FirstOrDefault();

    private static bool SharesPlatform(InstalledMod mod, InstalledMod other, IReadOnlyList<ModPlatform> platforms) =>
        platforms.Any(platform => AndroidModRules.RunsOn(mod.Manifest, platform) && AndroidModRules.RunsOn(other.Manifest, platform));

    private static bool GameFits(InstalledMod mod, SemanticVersion build)
    {
        VersionRange? range = SemanticVersionRules.ParseRange(mod.Manifest.Game).Range;
        return range is not null && SemanticVersionRules.Satisfies(range, build);
    }

    private static InstalledMod? Find(IReadOnlyList<InstalledMod> installed, string id) => installed.FirstOrDefault(mod => mod.Manifest.Id == id);

    private static string NameOf(IReadOnlyList<InstalledMod> installed, string id) => Find(installed, id)?.Manifest.Name ?? id;

    private static string Format(string pattern, params object[] values) => string.Format(CultureInfo.InvariantCulture, pattern, values);

    // ===== 3. RUN: what executes when this file is used =====
    // (none: called by the mod actions and launcher/Tests/Rules/ModOrderRulesTests.cs)
}
