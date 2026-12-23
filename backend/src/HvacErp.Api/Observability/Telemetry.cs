using System.Reflection;
using Npgsql;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using HvacErp.Api.Controllers;
using HvacErp.Infrastructure.Telemetry;

namespace HvacErp.Api.Observability;

/// <summary>
/// OpenTelemetry traces and metrics, sent to any OTLP endpoint. Configured with the standard
/// variables (<c>OTEL_EXPORTER_OTLP_ENDPOINT</c>, <c>OTEL_EXPORTER_OTLP_HEADERS</c>,
/// <c>OTEL_EXPORTER_OTLP_PROTOCOL</c>, <c>OTEL_SERVICE_NAME</c>); off, and free, while no endpoint is set.
/// </summary>
public static class Telemetry
{
    /// <summary>Standard variable naming the collector; telemetry is on when it is set.</summary>
    public const string EndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";

    /// <summary>Turns telemetry on without an OTLP endpoint (tests attach their own exporter).</summary>
    public const string EnabledKey = "Telemetry:Enabled";

    /// <summary>Share of traces kept (0–1, default 1), unless the caller's trace says otherwise.</summary>
    public const string SampleRatioKey = "Telemetry:TraceSampleRatio";

    /// <summary>
    /// Registers tracing (incoming requests except <c>/health</c>, outgoing HTTP, SQL) and metrics
    /// (requests, outgoing HTTP, runtime, <see cref="AppMetrics"/>). Query strings are redacted by
    /// the instrumentation, so tokens passed there (SignalR's <c>access_token</c>) never leave.
    /// Returns whether telemetry is on.
    /// </summary>
    public static bool AddAppTelemetry(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var endpoint = configuration[EndpointKey];
        var exportOtlp = !string.IsNullOrWhiteSpace(endpoint);
        if (!exportOtlp && !configuration.GetValue<bool>(EnabledKey))
        {
            return false;
        }

        var ratio = Math.Clamp(configuration.GetValue<double?>(SampleRatioKey) ?? 1d, 0d, 1d);
        var version = typeof(Telemetry).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

        var builder = services.AddOpenTelemetry()
            .ConfigureResource(resource => resource
                .AddService(serviceName: configuration["OTEL_SERVICE_NAME"] ?? "hvac-erp-api", serviceVersion: version)
                .AddAttributes([new("deployment.environment.name", environment.EnvironmentName)]))
            .WithTracing(tracing => tracing
                .SetSampler(new ParentBasedSampler(new TraceIdRatioBasedSampler(ratio)))
                .AddAspNetCoreInstrumentation(options =>
                    // A calendar feed's path holds its key.
                    options.Filter = context => !context.Request.Path.StartsWithSegments("/health")
                        && !context.Request.Path.StartsWithSegments(CalendarFeedsController.Path))
                .AddHttpClientInstrumentation()
                .AddNpgsql())
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddMeter(AppMetrics.MeterName));

        if (exportOtlp)
        {
            builder.UseOtlpExporter();
        }

        return true;
    }
}
