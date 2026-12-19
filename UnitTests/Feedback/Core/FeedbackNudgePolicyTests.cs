using CAP_Core.Feedback.Nudge;
using Shouldly;
using Xunit;

namespace UnitTests.Feedback.Core;

/// <summary>The reminder cue: once per session after active use, briefly after errors, never when off.</summary>
public class FeedbackNudgePolicyTests
{
    private readonly ManualClock _clock = new();

    private void Work(FeedbackNudgePolicy policy, TimeSpan duration, TimeSpan step)
    {
        policy.RecordActivity();
        for (var elapsed = TimeSpan.Zero; elapsed < duration; elapsed += step)
        {
            _clock.Advance(step);
            policy.RecordActivity();
        }
    }

    [Fact]
    public void CueAppears_AfterThirtyMinutesOfActiveUse_NotBefore()
    {
        var policy = new FeedbackNudgePolicy(_clock);

        Work(policy, TimeSpan.FromMinutes(29), TimeSpan.FromMinutes(1));
        policy.Current.ShouldBe(FeedbackNudgeCue.None);

        Work(policy, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
        policy.Current.ShouldBe(FeedbackNudgeCue.ActiveUse);
    }

    [Fact]
    public void IdleTime_DoesNotCount()
    {
        var policy = new FeedbackNudgePolicy(_clock);

        for (var index = 0; index < 20; index++)
        {
            policy.RecordActivity();
            _clock.Advance(TimeSpan.FromMinutes(10));
        }

        policy.ActiveUse.ShouldBe(TimeSpan.Zero);
        policy.Current.ShouldBe(FeedbackNudgeCue.None);
    }

    [Fact]
    public void ActiveUseCue_ShowsOncePerSession()
    {
        var policy = new FeedbackNudgePolicy(_clock);
        Work(policy, TimeSpan.FromMinutes(31), TimeSpan.FromSeconds(30));
        policy.Current.ShouldBe(FeedbackNudgeCue.ActiveUse);

        policy.Acknowledge();
        Work(policy, TimeSpan.FromHours(3), TimeSpan.FromSeconds(30));

        policy.Current.ShouldBe(FeedbackNudgeCue.None);
    }

    [Fact]
    public void ErrorCue_IsBrief_SpacedOut_AndCapped()
    {
        var policy = new FeedbackNudgePolicy(_clock);

        policy.RecordError();
        policy.Current.ShouldBe(FeedbackNudgeCue.AfterError);
        _clock.Advance(FeedbackNudgePolicy.ErrorCueDuration + TimeSpan.FromSeconds(1));
        policy.Current.ShouldBe(FeedbackNudgeCue.None);

        policy.RecordError();
        policy.Current.ShouldBe(FeedbackNudgeCue.None, "too soon after the previous error cue");

        for (var index = 0; index < 5; index++)
        {
            _clock.Advance(FeedbackNudgePolicy.MinErrorCueSpacing);
            policy.RecordError();
        }
        _clock.Advance(FeedbackNudgePolicy.MinErrorCueSpacing);
        policy.RecordError();
        policy.Current.ShouldBe(FeedbackNudgeCue.None, $"at most {FeedbackNudgePolicy.MaxErrorCuesPerSession} error cues per session");
    }

    [Fact]
    public void Acknowledge_ClearsTheErrorCue()
    {
        var policy = new FeedbackNudgePolicy(_clock);
        policy.RecordError();

        policy.Acknowledge();

        policy.Current.ShouldBe(FeedbackNudgeCue.None);
    }

    [Fact]
    public void Disabled_NeverShowsAnyCue()
    {
        var policy = new FeedbackNudgePolicy(_clock) { IsEnabled = false };

        Work(policy, TimeSpan.FromHours(1), TimeSpan.FromMinutes(1));
        policy.RecordError();

        policy.Current.ShouldBe(FeedbackNudgeCue.None);
    }

    [Fact]
    public void ClockGoingBackwards_IsIgnored()
    {
        var policy = new FeedbackNudgePolicy(_clock);
        policy.RecordActivity();
        _clock.Advance(TimeSpan.FromMinutes(-5));
        policy.RecordActivity();

        policy.ActiveUse.ShouldBe(TimeSpan.Zero);
    }
}
