using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using HvacErp.Application.Common;
using HvacErp.Infrastructure;

namespace HvacErp.Application.Tests.Infrastructure;

/// <summary>
/// How the API presents its Supabase key: Supabase refuses a secret key as a bearer token, and a legacy
/// <c>service_role</c> key (a JWT, retired at the end of 2026) has to be one.
/// </summary>
public class SupabaseKeyHeadersTests
{
    [Theory]
    [InlineData("sb_secret_example", null)]
    [InlineData("header.payload.signature", "Bearer header.payload.signature")]
    public async Task The_key_goes_where_Supabase_reads_it(string key, string? authorization)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = "Host=unused",
                ["Supabase:Url"] = "https://test.supabase.co",
                ["Supabase:ServiceRoleKey"] = key,
                ["Supabase:StorageBucket"] = "documents",
                ["Supabase:PublicBucket"] = "public-assets",
            })
            .Build();
        var supabase = new RecordingHandler();
        var services = new ServiceCollection().AddLogging().AddSingleton<IConfiguration>(configuration).AddInfrastructure(configuration);
        services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => supabase));
        await using var provider = services.BuildServiceProvider();

        await provider.GetRequiredService<IFileStorageService>().TryDeleteAsync("quotes/1.pdf");

        var request = Assert.Single(supabase.Requests);
        Assert.Equal(key, Assert.Single(request.Headers.GetValues("apikey")));
        Assert.Equal(authorization, request.Headers.Authorization?.ToString());
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
