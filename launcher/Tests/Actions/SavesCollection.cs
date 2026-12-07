// FILE: launcher/Tests/Actions/SavesCollection.cs
// WHAT: The xUnit collection of every test that writes a scratch save key or the data folder's profiles\, backups\saves\, backups\deleted-profiles\, session files or work\: its tests run one at a time, after the parallel ones, because they share the one test data folder (its profile store, session lock and sentinel).
// ROLE: Tests
// TALKS TO: nothing

using Xunit;

namespace EEH.Tests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SavesCollection
{
    public const string Name = "saves";
}
