namespace ClipTyper.Models;

public enum TypingEngineMode
{
    Unicode = 0,
    ScanCode = 1
}

public enum AnchorMode
{
    CurrentFocus = 0,
    PinnedAnchor = 1
}

public enum TypingPhase
{
    Idle,
    CountingDown,
    FocusingAnchor,
    Typing
}

public enum TypingOutcomeStatus
{
    Success,
    CancelledByUser,
    AbortedFocusChanged,
    AbortedAnchorMissing,
    AbortedClipboardEmpty,
    AbortedTooLong,
    Failed
}

public sealed record TypingOutcome(
    TypingOutcomeStatus Status,
    string Message,
    int TypedCount = 0,
    int TotalCount = 0);
