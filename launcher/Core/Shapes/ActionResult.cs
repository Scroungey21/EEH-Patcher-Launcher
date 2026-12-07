// FILE: launcher/Core/Shapes/ActionResult.cs
// WHAT: The one final result of an action; serializes to the exact {"type":"result","ok":..} line of BUILD_PROMPT 7.1.
// ROLE: Shapes
// TALKS TO: launcher/Core/Shapes/ActionError.cs, launcher/Core/Shapes/ErrorCode.cs
// EDIT HERE: the two factory members Success and Failure are the only way actions should build a result; Guarded is the screens' one exception guard.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Text.Json.Serialization;

namespace EEH.Core.Shapes;

public sealed record ActionResult(
    [property: JsonPropertyName("ok"), JsonPropertyOrder(1)] bool Ok,
    [property: JsonPropertyName("data"), JsonPropertyOrder(2), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyDictionary<string, object?>? Data,
    [property: JsonPropertyName("error"), JsonPropertyOrder(3), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    ActionError? Error)
{
    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    [JsonPropertyName("type"), JsonPropertyOrder(0)]
    public string Type => "result";

    public static ActionResult Success(IReadOnlyDictionary<string, object?> data)
    {
        return new ActionResult(true, data, null);
    }

    public static ActionResult Failure(ErrorCode code, string message)
    {
        return new ActionResult(false, null, new ActionError(code, message));
    }

    // The screens' one guard around an action they run off the UI thread: its result, or INTERNAL with the screen's own sentence for the exception's
    // message (an action is not expected to throw; this keeps a screen from crashing when one does).
    public static ActionResult Guarded(Func<ActionResult> run, Func<string, string> sentence)
    {
        try
        {
            return run();
        }
        catch (Exception problem)
        {
            return Failure(ErrorCode.Internal, sentence(problem.Message));
        }
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: nothing executes here)
}
