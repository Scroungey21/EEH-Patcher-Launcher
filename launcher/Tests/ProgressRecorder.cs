// FILE: launcher/Tests/ProgressRecorder.cs
// WHAT: A synchronous progress sink for action tests: it keeps every line in order and can react to each one (for example cancel at a step). Progress<T> posts to the thread pool, so its order and counts would not be reliable. Shared by the Android action tests and the patch lifecycle tests since the Phase 9a fix stage (three copies were merged).
// ROLE: Tests
// TALKS TO: launcher/Core/Shapes/ProgressLine.cs

using EEH.Core.Shapes;

namespace EEH.Tests;

public sealed class ProgressRecorder(Action<ProgressLine>? react = null) : IProgress<ProgressLine>
{
    public List<ProgressLine> All { get; } = [];

    public void Report(ProgressLine value)
    {
        All.Add(value);
        react?.Invoke(value);
    }
}
