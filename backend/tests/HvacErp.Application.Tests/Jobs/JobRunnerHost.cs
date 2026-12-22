using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using HvacErp.Application.Common;
using HvacErp.Application.Jobs;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Infrastructure.Jobs;
using HvacErp.Infrastructure.Persistence;
using HvacErp.Infrastructure.Telemetry;

namespace HvacErp.Application.Tests.Jobs;

/// <summary>One "API instance": a <see cref="JobRunner"/> with its own services over a given database.</summary>
internal sealed class JobRunnerHost : IAsyncDisposable
{
    private readonly ServiceProvider _services;

    public JobRunnerHost(Action<DbContextOptionsBuilder> database, TimeProvider clock, params IBackgroundJob[] jobs)
    {
        var services = new ServiceCollection()
            .AddMetrics()
            .AddSingleton<AppMetrics>()
            .AddSingleton<ITenantContext>(FixedTenantContext.None)
            .AddDbContext<AppDbContext>(database);
        foreach (var job in jobs)
        {
            services.AddScoped<IBackgroundJob>(_ => job);
        }
        _services = services.BuildServiceProvider();
        Runner = new JobRunner(
            _services.GetRequiredService<IServiceScopeFactory>(), _services.GetRequiredService<AppMetrics>(), clock, Log);
    }

    public RecordingLogger<JobRunner> Log { get; } = new();
    public JobRunner Runner { get; }

    /// <summary>The job's row as stored, or null while the runner has not met it.</summary>
    public async Task<JobState?> StateAsync(string name)
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Jobs.AsNoTracking().SingleOrDefaultAsync(j => j.Name == name);
    }

    public async ValueTask DisposeAsync()
    {
        Runner.Dispose();
        await _services.DisposeAsync();
    }
}

/// <summary>A job due every hour that does what the test says and counts its runs.</summary>
internal sealed class FakeJob(string name, Func<CancellationToken, Task<bool>>? run = null) : IBackgroundJob
{
    private readonly ConcurrentQueue<int> _runs = new();

    public int Runs => _runs.Count;
    public TimeSpan Every { get; init; } = TimeSpan.FromHours(1);
    public string Name => name;
    public DateTime NextRunAt(DateTime finishedAt) => finishedAt + Every;

    public Task<bool> RunAsync(CancellationToken cancellationToken)
    {
        _runs.Enqueue(0);
        return run?.Invoke(cancellationToken) ?? Task.FromResult(true);
    }
}
