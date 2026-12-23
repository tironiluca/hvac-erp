using System.Net.Http.Headers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using HvacErp.Application.Common;
using HvacErp.Application.Erp;
using HvacErp.Application.Interfaces;
using HvacErp.Application.Jobs;
using HvacErp.Application.Modules;
using HvacErp.Infrastructure.Auth;
using HvacErp.Infrastructure.Erp;
using HvacErp.Infrastructure.Jobs;
using HvacErp.Infrastructure.Health;
using HvacErp.Infrastructure.Modules;
using HvacErp.Infrastructure.Persistence;
using HvacErp.Infrastructure.Security;
using HvacErp.Infrastructure.Services.Pdf;
using HvacErp.Infrastructure.Services.Storage;
using HvacErp.Infrastructure.Telemetry;
using HvacErp.Infrastructure.Tenancy;

namespace HvacErp.Infrastructure;

/// <summary>Composition-root helpers for the Infrastructure layer.</summary>
public static class DependencyInjection
{
    /// <summary>
    /// Sign-in resolution answers are reused for a few seconds (<c>Auth:AccessCacheSeconds</c>, 0 = off);
    /// <see cref="AccessChangeInterceptor"/> must be on every <see cref="AppDbContext"/> registration so
    /// access changes clear them at once.
    /// </summary>
    public static IServiceCollection AddAccessCache(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AccessCacheOptions>()
            .Bind(configuration.GetSection(AccessCacheOptions.Section))
            .Validate(
                o => o.AccessCacheSeconds is >= 0 and <= AccessCacheOptions.MaxSeconds,
                $"Auth:AccessCacheSeconds must be between 0 and {AccessCacheOptions.MaxSeconds}.")
            .ValidateOnStart();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<AccessCache>();
        services.TryAddSingleton<AccessChangeInterceptor>();
        return services;
    }

    /// <summary>Registers EF Core (Npgsql, snake_case), Supabase Storage, the QuestPDF generators and the Supabase claims transformation.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("Missing 'ConnectionStrings:Postgres' configuration value.");

        AddAccessCache(services, configuration);
        services.AddDbContext<AppDbContext>((sp, options) =>
            options.UseNpgsql(connectionString)
                .UseSnakeCaseNamingConvention()
                .AddInterceptors(sp.GetRequiredService<AccessChangeInterceptor>()));

        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<TenantAccessResolver>();
        services.AddScoped<IMfaFactorLookup, SupabaseMfaFactorLookup>();
        services.AddOptions<MfaOptions>().Bind(configuration.GetSection(MfaOptions.Section));
        services.AddScoped<IPlatformTenantService, PlatformTenantService>();
        services.AddScoped<ICalendarFeedService, CalendarFeedService>();
        services.AddTransient<IClaimsTransformation, SupabaseUserClaimsTransformation>();

        services.AddHttpClient<IFileStorageService, SupabaseStorageService>(ConfigureSupabaseClient);
        services.AddScoped<BrandingAssetMover>();
        services.AddHttpClient<IIdentityInviter, SupabaseIdentityInviter>(ConfigureSupabaseClient);
        services.AddHttpClient<SupabaseStorageHealthCheck>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(5);
        }).ConfigureHttpClient(ConfigureSupabaseClient);

        // Readiness: the database and Storage are both required to serve the app. Exposed at /health.
        services.AddHealthChecks()
            .AddDbContextCheck<AppDbContext>("database", tags: [ReadinessTag])
            .AddCheck<SupabaseStorageHealthCheck>("storage", tags: [ReadinessTag]);

        services.AddSingleton<IQuoteDocumentGenerator, QuestPdfQuoteDocumentGenerator>();
        services.AddSingleton<IRepairDocumentGenerator, QuestPdfRepairDocumentGenerator>();
        services.AddSingleton<IInstallationDocumentGenerator, QuestPdfInstallationDocumentGenerator>();

        // Modules a deployment does not use (Modules:Disabled); an unknown name stops the start.
        services.AddOptions<ModuleOptions>()
            .Bind(configuration.GetSection(ModuleOptions.Section))
            .Validate(
                o => o.DisabledNames.All(name => AppModules.Find(name) is not null),
                $"Modules:Disabled names an unknown module; known: {string.Join(", ", AppModules.All)}.")
            .ValidateOnStart();
        services.AddSingleton<IModuleSwitches, ConfiguredModuleSwitches>();

        // Secrets stored in the database (a company's ERP API key) are encrypted with the server's key.
        services.AddOptions<SecretsOptions>()
            .Bind(configuration.GetSection(SecretsOptions.Section))
            .Validate(
                o => string.IsNullOrWhiteSpace(o.EncryptionKey) || o.EncryptionKey.Trim().Length >= SecretsOptions.MinimumKeyLength,
                $"Secrets:EncryptionKey must be at least {SecretsOptions.MinimumKeyLength} characters.")
            .ValidateOnStart();
        services.AddSingleton<ISecretProtector, AesGcmSecretProtector>();

        // Main-ERP integration: each company's connection names its connector and its ERP; the job
        // drains the outbox. The ERP address comes from a company Admin, so the client calls public
        // addresses only (checked on every connection), follows no redirects and caps the answer.
        services.Configure<ErpOptions>(configuration.GetSection(ErpOptions.Section));
        services.Configure<MockErpOptions>(configuration.GetSection(MockErpOptions.Section));
        services.AddSingleton<ErpNetworkGuard>();
        services.AddSingleton<IErpAddressPolicy>(sp => sp.GetRequiredService<ErpNetworkGuard>());
        services.AddHttpClient<HttpJsonErpConnector>(client => client.MaxResponseContentBufferSize = 1_000_000)
            .ConfigurePrimaryHttpMessageHandler(sp => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseProxy = false,
                ConnectCallback = sp.GetRequiredService<ErpNetworkGuard>().ConnectAsync,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            });
        services.AddTransient<IErpConnector>(sp => sp.GetRequiredService<HttpJsonErpConnector>());
        services.AddScoped<IErpConnectorResolver, ErpConnectorResolver>();
        services.AddScoped<IErpExportClaims, ErpExportClaims>();
        services.AddScoped<IBackgroundJob, ErpExportJob>();

        // Background jobs, one runner for all: a job is registered as IBackgroundJob next to its feature.
        services.AddHostedService<JobRunner>();
        // The jobs' and the outbox's metrics; exported only when the API configures telemetry.
        services.AddMetrics();
        services.TryAddSingleton<AppMetrics>();
        services.AddHostedService<ErpOutboxMonitor>();
        services.AddScoped<MockErpService>();

        return services;
    }

    /// <summary>Health-check tag for dependencies that must be up before the API can serve requests.</summary>
    public const string ReadinessTag = "ready";

    private static void ConfigureSupabaseClient(IServiceProvider sp, HttpClient client)
    {
        var config = sp.GetRequiredService<IConfiguration>();
        var supabaseUrl = config["Supabase:Url"]
            ?? throw new InvalidOperationException("Missing 'Supabase:Url' configuration value.");
        var serviceRoleKey = config["Supabase:ServiceRoleKey"]
            ?? throw new InvalidOperationException("Missing 'Supabase:ServiceRoleKey' configuration value.");

        client.BaseAddress = new Uri(supabaseUrl.TrimEnd('/') + "/");
        client.DefaultRequestHeaders.Add("apikey", serviceRoleKey);
        // A legacy service_role key is a JWT, which Storage and Auth also read as the bearer token. A
        // secret key (sb_secret_…) is not one: Supabase takes it in the apikey header only.
        if (!serviceRoleKey.StartsWith("sb_", StringComparison.Ordinal))
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", serviceRoleKey);
        }
    }
}
