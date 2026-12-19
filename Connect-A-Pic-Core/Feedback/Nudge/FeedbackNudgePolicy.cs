namespace CAP_Core.Feedback.Nudge;

/// <summary>Which cue the Feedback button shows.</summary>
public enum FeedbackNudgeCue
{
    /// <summary>No cue.</summary>
    None,
    /// <summary>The once-per-session reminder after enough active use.</summary>
    ActiveUse,
    /// <summary>A brief cue after an error was logged.</summary>
    AfterError,
}

/// <summary>
/// When the Feedback button may draw attention to itself. Never modal, never more than a dot:
/// <list type="bullet">
/// <item>the ordinary cue appears at most once per session, after <see cref="ActiveUseBeforeCue"/>
/// of active use (gaps between inputs longer than <see cref="IdleGap"/> do not count), and stays
/// until the button is clicked;</item>
/// <item>an error cue lasts <see cref="ErrorCueDuration"/>, at most <see cref="MaxErrorCuesPerSession"/>
/// times per session and at least <see cref="MinErrorCueSpacing"/> apart, so a burst of errors
/// cannot keep the button blinking;</item>
/// <item>a click clears every cue and uses up the ordinary one; turned off, nothing shows.</item>
/// </list>
/// </summary>
public sealed class FeedbackNudgePolicy
{
    /// <summary>Active use before the ordinary cue.</summary>
    public static readonly TimeSpan ActiveUseBeforeCue = TimeSpan.FromMinutes(30);
    /// <summary>A longer pause between two inputs counts as idle.</summary>
    public static readonly TimeSpan IdleGap = TimeSpan.FromMinutes(2);
    /// <summary>How long an error cue stays.</summary>
    public static readonly TimeSpan ErrorCueDuration = TimeSpan.FromSeconds(90);
    /// <summary>Shortest time between two error cues.</summary>
    public static readonly TimeSpan MinErrorCueSpacing = TimeSpan.FromMinutes(10);
    /// <summary>Error cues per session.</summary>
    public const int MaxErrorCuesPerSession = 2;

    private readonly TimeProvider _clock;
    private DateTimeOffset? _lastActivity;
    private DateTimeOffset? _lastErrorCue;
    private DateTimeOffset _errorCueUntil = DateTimeOffset.MinValue;
    private int _errorCues;
    private bool _activeUseCueUsed;
    private bool _activeUseCueShowing;

    /// <summary>Creates the policy on <paramref name="clock"/> (the system clock when null).</summary>
    public FeedbackNudgePolicy(TimeProvider? clock = null) => _clock = clock ?? TimeProvider.System;

    /// <summary>Whether cues may show at all (the Settings switch).</summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>Active use counted so far this session.</summary>
    public TimeSpan ActiveUse { get; private set; }

    /// <summary>The cue to show now.</summary>
    public FeedbackNudgeCue Current
    {
        get
        {
            if (!IsEnabled)
                return FeedbackNudgeCue.None;
            if (_clock.GetUtcNow() < _errorCueUntil)
                return FeedbackNudgeCue.AfterError;
            return _activeUseCueShowing ? FeedbackNudgeCue.ActiveUse : FeedbackNudgeCue.None;
        }
    }

    /// <summary>Counts user input (pointer, keyboard) towards active use.</summary>
    public void RecordActivity()
    {
        var now = _clock.GetUtcNow();
        if (_lastActivity is { } last && now - last <= IdleGap && now > last)
            ActiveUse += now - last;
        _lastActivity = now;
        if (IsEnabled && !_activeUseCueUsed && ActiveUse >= ActiveUseBeforeCue)
        {
            _activeUseCueUsed = true;
            _activeUseCueShowing = true;
        }
    }

    /// <summary>An error was logged: shows a brief cue unless the session's budget is spent.</summary>
    public void RecordError()
    {
        var now = _clock.GetUtcNow();
        if (!IsEnabled || _errorCues >= MaxErrorCuesPerSession)
            return;
        if (_lastErrorCue is { } previous && now - previous < MinErrorCueSpacing)
            return;
        _errorCues++;
        _lastErrorCue = now;
        _errorCueUntil = now + ErrorCueDuration;
    }

    /// <summary>The user clicked Feedback: clears every cue and uses up the ordinary one.</summary>
    public void Acknowledge()
    {
        _activeUseCueUsed = true;
        _activeUseCueShowing = false;
        _errorCueUntil = DateTimeOffset.MinValue;
    }
}
