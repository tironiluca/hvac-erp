using System.Collections;
using System.Diagnostics;
using HvacErp.Api.Observability;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Trace;

namespace HvacErp.Api.Tests;

/// <summary>
/// The spans the in-memory exporter collects. The exporter adds them from the server's threads while
/// a test reads them, so every access takes the same lock and enumerating walks a copy.
/// </summary>
public sealed class SpanLog : ICollection<Activity>
{
    private readonly List<Activity> items = [];
    private readonly Lock gate = new();

    public int Count { get { lock (gate) { return items.Count; } } }
    public bool IsReadOnly => false;

    public void Add(Activity item) { lock (gate) { items.Add(item); } }
    public void Clear() { lock (gate) { items.Clear(); } }
    public bool Contains(Activity item) { lock (gate) { return items.Contains(item); } }
    public void CopyTo(Activity[] array, int arrayIndex) { lock (gate) { items.CopyTo(array, arrayIndex); } }
    public bool Remove(Activity item) { lock (gate) { return items.Remove(item); } }

    public IEnumerator<Activity> GetEnumerator()
    {
        Activity[] copy;
        lock (gate) { copy = [.. items]; }
        return ((IEnumerable<Activity>)copy).GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>Telemetry switched on with an in-memory exporter in place of the OTLP collector.</summary>
public sealed class TelemetryApiFactory : ApiFactory
{
    public SpanLog Spans { get; } = new();

    protected override IEnumerable<(string Key, string Value)> ExtraSettings => [("Telemetry:Enabled", "true")];

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureServices(services =>
            services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddInMemoryExporter(Spans)));
    }

    /// <summary>
    /// Sends a GET and returns its answer with the server span it left, once that has ended (spans end
    /// after the response); no span after a second. The request carries a trace id of its own to be told
    /// by: ASP.NET's activities are process-wide, so the exporter also collects what other test
    /// classes ask of their own servers at the same time.
    /// </summary>
    public async Task<(HttpResponseMessage Response, Activity? Span)> GetTracedAsync(string url)
    {
        var trace = ActivityTraceId.CreateRandom();
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("traceparent", $"00-{trace}-{ActivitySpanId.CreateRandom()}-01");
        var response = await CreateClient().SendAsync(request);

        for (var i = 0; i < 50; i++)
        {
            if (Spans.FirstOrDefault(s => s.Kind == ActivityKind.Server && s.TraceId == trace) is { } span)
            {
                return (response, span);
            }
            await Task.Delay(20);
        }
        return (response, null);
    }
}

public class TelemetryTests(TelemetryApiFactory factory) : IClassFixture<TelemetryApiFactory>
{
    [Fact]
    public async Task A_request_is_traced()
    {
        var (response, span) = await factory.GetTracedAsync("/api/branding");

        using var _ = response;
        Assert.NotNull(span);
        Assert.Equal("/api/branding", span.GetTagItem("url.path"));
        Assert.Equal((int)response.StatusCode, span.GetTagItem("http.response.status_code"));
    }

    [Fact]
    public async Task A_token_in_the_query_string_never_reaches_a_span()
    {
        var (response, span) = await factory.GetTracedAsync("/api/branding?access_token=secret-token-value");

        using var _ = response;
        Assert.NotNull(span);
        Assert.DoesNotContain(factory.Spans.SelectMany(s => s.TagObjects), t => t.Value?.ToString()?.Contains("secret-token-value") == true);
    }

    [Fact]
    public async Task The_key_of_a_calendar_feed_reaches_no_span_and_no_error_report()
    {
        var (response, span) = await factory.GetTracedAsync("/api/calendar-feeds/secret-feed-key.ics");

        using var _ = response;
        Assert.Null(span);
        Assert.DoesNotContain(factory.Spans.SelectMany(s => s.TagObjects), t => t.Value?.ToString()?.Contains("secret-feed-key") == true);

        var report = new Sentry.SentryEvent { Request = { Url = "https://api.example.com/api/calendar-feeds/secret-feed-key.ics" } };
        Assert.Equal("https://api.example.com/api/calendar-feeds", ErrorReports.WithoutKeys(report).Request.Url);
        var other = new Sentry.SentryEvent { Request = { Url = "https://api.example.com/api/quotes/5" } };
        Assert.Equal("https://api.example.com/api/quotes/5", ErrorReports.WithoutKeys(other).Request.Url);
        Assert.Null(ErrorReports.WithoutKeys(new Sentry.SentryEvent()).Request.Url);
    }

    [Fact]
    public async Task Health_probes_are_not_traced()
    {
        var (response, span) = await factory.GetTracedAsync("/health/live");

        using var _ = response;
        Assert.Null(span);
        Assert.DoesNotContain(factory.Spans, s => (s.GetTagItem("url.path") as string)?.StartsWith("/health") == true);
    }
}

public class TelemetryOffTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public void Without_an_endpoint_no_telemetry_is_registered() =>
        Assert.Null(factory.Services.GetService<TracerProvider>());
}
