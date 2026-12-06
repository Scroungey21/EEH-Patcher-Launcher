// FILE: launcher/Tests/Actions/PatchLifecycleCollection.cs
// WHAT: The xUnit collection of every test that runs verify, repair, remove-patch or rollback, or writes the data folder's backups\game and patch\ folders: its tests run one at a time, after the parallel ones, because they share the one test data folder (its operation lock, journal, verify records and backups).
// ROLE: Tests
// TALKS TO: nothing

using Xunit;

namespace EEH.Tests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PatchLifecycleCollection
{
    public const string Name = "patch lifecycle";
}
