// FILE: launcher/Tests/Actions/AndroidCollection.cs
// WHAT: The xUnit collection of every test that writes the test data folder's android\ (imports, builds, the import lock, apk.json) or settings.json adbPath: its tests run one at a time, after the parallel ones, because they share the one test data folder.
// ROLE: Tests
// TALKS TO: nothing

using Xunit;

namespace EEH.Tests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class AndroidCollection
{
    public const string Name = "android";
}
