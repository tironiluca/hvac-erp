using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using HvacErp.Application.Jobs;
using HvacErp.Domain.Entities;
using HvacErp.Infrastructure.Jobs;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Api.Tests;

/// <summary>The background jobs a platform administrator sees. The runner itself is off, so the rows are the test's.</summary>
public class PlatformJobsApiTests(PlatformJobsApiTests.QuietFactory factory) : IClassFixture<PlatformJobsApiTests.QuietFactory>
{
    /// <summary>The API without its job runner.</summary>
    public sealed class QuietFactory : ApiFactory
    {
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
                services.Remove(services.Single(s => s.ServiceType == typeof(IHostedService) && s.ImplementationType == typeof(JobRunner))));
        }
    }

    [Fact]
    public async Task Every_job_of_the_release_is_listed_with_its_last_run()
    {
        var admin = factory.ClientAs("Sales", platformAdmin: true);

        var before = (await admin.GetFromJsonAsync<List<JobStatusDto>>("/api/platform/jobs"))!;
        Assert.Equal(new JobStatusDto("erp-export", null, null, null, null, 0, null), Assert.Single(before));

        var at = new DateTime(2026, 12, 22, 9, 0, 0, DateTimeKind.Utc);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Jobs.AddRange(
                new JobState
                {
                    Name = "erp-export", LastStartedAt = at, LastFinishedAt = at.AddSeconds(2), LastOutcome = JobOutcomes.Failed,
                    LastError = "The database is away", Failures = 3, NextRunAt = at.AddSeconds(32),
                },
                new JobState { Name = "gone-since", NextRunAt = at });
            await db.SaveChangesAsync();
        }

        var after = (await admin.GetFromJsonAsync<List<JobStatusDto>>("/api/platform/jobs"))!;
        Assert.Equal(
            new JobStatusDto("erp-export", at, at.AddSeconds(2), "Failed", "The database is away", 3, at.AddSeconds(32)),
            Assert.Single(after));
    }

    [Fact]
    public void Job_names_are_unique()
    {
        using var scope = factory.Services.CreateScope();
        var names = scope.ServiceProvider.GetServices<IBackgroundJob>().Select(j => j.Name).ToList();

        Assert.Equal(names.Distinct(), names);
        Assert.All(names, name => Assert.InRange(name.Length, 1, 50));
    }
}
