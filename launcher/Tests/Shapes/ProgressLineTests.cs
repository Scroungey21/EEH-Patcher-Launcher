// FILE: launcher/Tests/Shapes/ProgressLineTests.cs
// WHAT: Tests that ProgressLine serializes to exactly the progress line of BUILD_PROMPT 7.1, with default serializer options.
// ROLE: Tests
// TALKS TO: launcher/Core/Shapes/ProgressLine.cs

using System.Text.Json;
using EEH.Core.Shapes;
using Xunit;

namespace EEH.Tests;

public class ProgressLineTests
{
    [Fact]
    public void ProgressWritesTypeStepDoneAndTotalInOrder()
    {
        string json = JsonSerializer.Serialize(new ProgressLine("hashing", 12, 156));

        Assert.Equal("{\"type\":\"progress\",\"step\":\"hashing\",\"done\":12,\"total\":156}", json);
    }
}
