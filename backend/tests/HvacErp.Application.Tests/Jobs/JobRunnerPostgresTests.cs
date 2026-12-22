using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using HvacErp.Domain.Entities;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Jobs;

/// <summary>
/// The job runner on several API instances, on a real Postgres (row locks do not exist in the
/// in-memory provider). Runs only when <c>POSTGRES_TEST_CONNECTION</c> is set.
/// </summary>
public class JobRunnerPostgresTests : IAsyncLifetime
{
    private static readonly string? Server = Environment.GetEnvironmentVariable("POSTGRES_TEST_CONNECTION");
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);
    private readonly string _database = $"hvac_erp_jobs_{Guid.NewGuid():N}";

    private void Configure(DbContextOptionsBuilder options) =>
        options.UseNpgsql($"{Server};Database={_database};Pooling=false").UseSnakeCaseNamingConvention();

    private AppDbContext Open()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>();
        Configure(options);
        return new AppDbContext(options.Options);
    }

    private JobRunnerHost Instance(FakeJob job) => new(Configure, TimeProvider.System, job);

    public async Task InitializeAsync()
    {
        if (Server is null) return;
        await using var db = Open();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (Server is null) return;
        await using var db = Open();
        await db.Database.EnsureDeletedAsync();
    }

    [Fact]
    public async Task A_job_running_on_one_instance_is_skipped_by_the_other()
    {
        if (Server is null) return;

        var started = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var job = new FakeJob("nightly", async _ =>
        {
            started.TrySetResult();
            await release.Task;
            return true;
        });
        await using var first = Instance(job);
        await using var second = Instance(job);

        var running = first.Runner.RunIfDueAsync("nightly", default);
        await started.Task.WaitAsync(Patience);
        // Answers at once, without waiting for the lock: the job is still due as far as it can see.
        var seen = await second.Runner.RunIfDueAsync("nightly", default).WaitAsync(Patience);
        Assert.True(seen <= DateTime.UtcNow);
        Assert.Equal(1, job.Runs);

        release.SetResult();
        var next = await running.WaitAsync(Patience);
        Assert.True(await second.Runner.RunIfDueAsync("nightly", default) > DateTime.UtcNow);
        Assert.Equal(1, job.Runs);

        var state = (await second.StateAsync("nightly"))!;
        Assert.Equal(JobOutcomes.Succeeded, state.LastOutcome);
        Assert.Equal(next, state.NextRunAt, TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task A_run_cut_short_leaves_the_job_due_for_another_instance()
    {
        if (Server is null) return;

        using var stopping = new CancellationTokenSource();
        var started = new TaskCompletionSource();
        await using var dying = Instance(new FakeJob("nightly", async token =>
        {
            started.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return true;
        }));
        var cut = dying.Runner.RunIfDueAsync("nightly", stopping.Token);
        await started.Task.WaitAsync(Patience);
        await stopping.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cut);

        var job = new FakeJob("nightly");
        await using var other = Instance(job);
        Assert.Null((await other.StateAsync("nightly"))!.LastOutcome);
        await other.Runner.RunIfDueAsync("nightly", default);

        Assert.Equal(1, job.Runs);
    }

    [Fact]
    public async Task Instances_that_meet_a_new_job_together_add_it_and_run_it_once()
    {
        if (Server is null) return;

        var job = new FakeJob("nightly");
        await using var first = Instance(job);
        await using var second = Instance(job);
        await using var third = Instance(job);

        await Task.WhenAll(new[] { first, second, third }.Select(i => Task.Run(() => i.Runner.RunIfDueAsync("nightly", default))));

        Assert.Equal(1, job.Runs);
        Assert.DoesNotContain(new[] { first, second, third }.SelectMany(i => i.Log.Entries), e => e.Level >= LogLevel.Warning);
    }
}
