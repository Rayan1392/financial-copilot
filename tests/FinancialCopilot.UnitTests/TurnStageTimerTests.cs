using FinancialCopilot.Application.AI.Orchestration.Timing;

namespace FinancialCopilot.UnitTests;

/// <summary>Change «first-answer-speed»: stage timings of one chat turn for the admin log.</summary>
public sealed class TurnStageTimerTests
{
    [Fact]
    public void Stages_keep_their_first_order_add_up_and_end_with_total()
    {
        var timer = new TurnStageTimer();
        timer.Record("gate", TimeSpan.FromMilliseconds(300));
        timer.Record("execute", TimeSpan.FromMilliseconds(2_000));
        timer.Record("gate", TimeSpan.FromMilliseconds(10.6));

        var timings = timer.Snapshot();

        Assert.Equal(["gate", "execute", "total"], timings.Select(timing => timing.Stage));
        Assert.Equal(311, timings[0].Milliseconds);
        Assert.Equal(2_000, timings[1].Milliseconds);
        Assert.True(timings[2].Milliseconds >= 0);
        Assert.StartsWith("gate=311 execute=2000 total=", TurnStageTimer.Describe(timings));
    }

    [Fact]
    public void Measure_records_on_dispose_and_bad_input_is_ignored()
    {
        var timer = new TurnStageTimer();
        using (timer.Measure("persist"))
        {
        }

        timer.Record(" ", TimeSpan.FromMilliseconds(5));
        timer.Record("negative", TimeSpan.FromMilliseconds(-1));

        Assert.Equal(["persist", "total"], timer.Snapshot().Select(timing => timing.Stage));
    }

    [Fact]
    public void At_most_the_stage_limit_is_kept()
    {
        var timer = new TurnStageTimer();
        for (var index = 0; index < TurnStageTimer.MaxStages + 5; index++)
            timer.Record($"stage-{index}", TimeSpan.FromMilliseconds(1));

        Assert.Equal(TurnStageTimer.MaxStages + 1, timer.Snapshot().Count);
    }
}
