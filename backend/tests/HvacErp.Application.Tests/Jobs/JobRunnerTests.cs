using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using HvacErp.Domain.Entities;

namespace HvacErp.Application.Tests.Jobs;

/// <summary>When the runner starts a job, how it records the outcome and when it tries again.</summary>
public class JobRunnerTests
{
    private readonly string _database = $"jobs-{Guid.NewGuid():N}";
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 12, 22, 9, 0, 0, TimeSpan.Zero));

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    private JobRunnerHost Host(params FakeJob[] jobs) => new(o => o.UseInMemoryDatabase(_database), _clock, jobs);

    [Fact]
    public async Task A_new_job_runs_at_once_and_then_when_it_says()
    {
        var job = new FakeJob("nightly");
        await using var host = Host(job);

        var next = await host.Runner.RunIfDueAsync("nightly", default);
        await host.Runner.RunIfDueAsync("nightly", default);

        Assert.Equal((1, Now.AddHours(1)), (job.Runs, next));
        var state = (await host.StateAsync("nightly"))!;
        Assert.Equal((JobOutcomes.Succeeded, null, 0), (state.LastOutcome, state.LastError, state.Failures));
        Assert.Equal((Now, Now, Now.AddHours(1)), (state.LastStartedAt, state.LastFinishedAt, state.NextRunAt));

        _clock.Advance(TimeSpan.FromHours(1));
        await host.Runner.RunIfDueAsync("nightly", default);
        Assert.Equal(2, job.Runs);
    }

    [Fact]
    public async Task Runs_missed_while_nothing_was_up_are_made_up_for_once()
    {
        var job = new FakeJob("nightly");
        await using (var host = Host(job))
        {
            await host.Runner.RunIfDueAsync("nightly", default);
        }

        _clock.Advance(TimeSpan.FromHours(10));
        await using var restarted = Host(job);
        await restarted.Runner.RunIfDueAsync("nightly", default);
        await restarted.Runner.RunIfDueAsync("nightly", default);

        Assert.Equal(2, job.Runs);
    }

    [Fact]
    public async Task A_job_with_nothing_to_look_after_is_idle()
    {
        await using var host = Host(new FakeJob("unused", _ => Task.FromResult(false)));

        await host.Runner.RunIfDueAsync("unused", default);

        Assert.Equal(JobOutcomes.Idle, (await host.StateAsync("unused"))!.LastOutcome);
    }

    [Fact]
    public async Task A_failure_is_recorded_and_retried_sooner_each_time_later_until_one_succeeds()
    {
        var fail = true;
        var job = new FakeJob("nightly", _ => fail
            ? throw new InvalidOperationException("outer", new TimeoutException("The mail server is away"))
            : Task.FromResult(true)) { Every = TimeSpan.FromDays(1) };
        await using var host = Host(job);

        foreach (var minutes in new[] { 1, 2, 4, 8, 16, 32, 60, 60 })
        {
            var next = await host.Runner.RunIfDueAsync("nightly", default);
            Assert.Equal(Now.AddMinutes(minutes), next);
            _clock.Advance(TimeSpan.FromMinutes(minutes));
        }

        var failed = (await host.StateAsync("nightly"))!;
        Assert.Equal((JobOutcomes.Failed, "The mail server is away", 8), (failed.LastOutcome, failed.LastError, failed.Failures));
        Assert.Equal(8, host.Log.Entries.Count(e => e.Level == LogLevel.Warning));

        fail = false;
        await host.Runner.RunIfDueAsync("nightly", default);
        var recovered = (await host.StateAsync("nightly"))!;
        Assert.Equal((JobOutcomes.Succeeded, null, 0), (recovered.LastOutcome, recovered.LastError, recovered.Failures));
        Assert.Equal(Now.AddDays(1), recovered.NextRunAt);
    }

    [Fact]
    public async Task A_frequent_job_that_fails_keeps_its_pace_and_a_long_error_is_cut()
    {
        var job = new FakeJob("often", _ => throw new InvalidOperationException(new string('x', 5000))) { Every = TimeSpan.FromSeconds(30) };
        await using var host = Host(job);

        Assert.Equal(Now.AddSeconds(30), await host.Runner.RunIfDueAsync("often", default));
        Assert.Equal(2000, (await host.StateAsync("often"))!.LastError!.Length);
    }

    [Fact]
    public async Task A_run_cut_short_by_a_shutdown_is_neither_failed_nor_done()
    {
        using var stopping = new CancellationTokenSource();
        var job = new FakeJob("nightly", async token =>
        {
            await stopping.CancelAsync();
            token.ThrowIfCancellationRequested();
            return true;
        });
        await using var host = Host(job);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.Runner.RunIfDueAsync("nightly", stopping.Token));

        var state = (await host.StateAsync("nightly"))!;
        Assert.Equal((null, 0, Now), (state.LastOutcome, state.Failures, state.NextRunAt));
    }

    [Fact]
    public async Task The_service_runs_every_job_and_a_stuck_one_holds_up_no_other()
    {
        var ran = new TaskCompletionSource();
        var stuck = new FakeJob("stuck", async token =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return true;
        });
        var other = new FakeJob("other", _ =>
        {
            ran.TrySetResult();
            return Task.FromResult(true);
        });
        await using var host = new JobRunnerHost(o => o.UseInMemoryDatabase(_database), TimeProvider.System, stuck, other);

        await host.Runner.StartAsync(default);
        await ran.Task.WaitAsync(TimeSpan.FromSeconds(15));
        await host.Runner.StopAsync(default).WaitAsync(TimeSpan.FromSeconds(15));

        Assert.Equal(1, stuck.Runs);
        Assert.DoesNotContain(host.Log.Entries, e => e.Level >= LogLevel.Warning);
    }

    private sealed class ManualClock(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }
}
