using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using HvacErp.Api;
using HvacErp.Api.Authorization;
using HvacErp.Api.Edge;
using HvacErp.Api.Hubs;
using HvacErp.Api.Hubs.Presence;
using HvacErp.Api.Modules;
using HvacErp.Api.Observability;
using HvacErp.Api.OpenApi;
using HvacErp.Application;
using HvacErp.Application.Common;
using HvacErp.Infrastructure;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;
using HvacErp.Infrastructure.Persistence.Import;
using HvacErp.Infrastructure.Persistence.Seed;
using HvacErp.Infrastructure.Services.Storage;

var builder = WebApplication.CreateBuilder(args);

// Structured logs: one JSON object per line outside Development (Render's log stream / any log
// drain can filter on fields), with scopes so every line carries the request's CorrelationId.
if (!builder.Environment.IsDevelopment())
{
    builder.Logging.ClearProviders().AddJsonConsole(options =>
    {
        options.IncludeScopes = true;
        options.UseUtcTimestamp = true;
        options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ ";
    });
}

// The import command's report is its output: keep EF's per-query logs from burying it.
if (args.Length > 0 && string.Equals(args[0], "import", StringComparison.OrdinalIgnoreCase))
{
    builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning);
}

// `openapi` starts nothing but the endpoint descriptions, so it runs on a fresh clone without secrets.
if (args is ["openapi", ..])
{
    builder.Configuration.AddInMemoryCollection(ApiDocument.PlaceholderSettings);
}

// Error reporting: Sentry is wired only when a DSN is configured (Sentry__Dsn on Render), so local
// runs and tests stay offline. No PII is sent — client data never leaves via error reports.
var sentryDsn = builder.Configuration["Sentry:Dsn"];
if (!string.IsNullOrWhiteSpace(sentryDsn))
{
    builder.WebHost.UseSentry(options =>
    {
        options.Dsn = sentryDsn;
        options.Environment = builder.Environment.EnvironmentName;
        options.SendDefaultPii = false;
        options.MaxRequestBodySize = Sentry.Extensibility.RequestSize.None;
        options.TracesSampleRate = 0;
        options.SetBeforeSend(ErrorReports.WithoutKeys);
    });
}

// Traces and metrics to an OTLP collector when OTEL_EXPORTER_OTLP_ENDPOINT is set (docs/deployment.md, Observability).
builder.Services.AddAppTelemetry(builder.Configuration, builder.Environment);

builder.Services.AddControllers(options => options.Filters.Add<ModuleSwitchFilter>())
    // Enums as strings ("Standard22", "ExternalUnit") over the wire instead of raw ints —
    // self-documenting in Swagger and avoids the frontend needing to hardcode magic numbers.
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddApiDocument();

// SignalR powers the shared real-time installation calendar (server → client fan-out of
// ScheduledInstallation changes). Enum values go over the hub as strings too, to match the REST wire.
builder.Services.AddSignalR()
    .AddJsonProtocol(options => options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
    // Redis backplane + shared presence roster when Redis:ConnectionString is set; in-process otherwise.
    .AddCalendarScaleOut(builder.Configuration);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

// Exposes the current request's authenticated principal to Application services (audit stamping).
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
// Which tenant and stores the request works in; read by the database context on every query and save.
builder.Services.AddScoped<ITenantContext, RequestTenantContext>();

// SignalR-backed implementation of the Application-layer calendar broadcast port.
builder.Services.AddScoped<ICalendarNotifier, CalendarNotifier>();

builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddProblemDetails();

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            // Lets the SPA read the id to quote in a support request.
            .WithExposedHeaders(RequestCorrelationMiddleware.HeaderName)
            // Required for the SignalR browser client (credentialed WebSocket / SSE handshake).
            .AllowCredentials());
});

var supabaseUrl = builder.Configuration["Supabase:Url"];
var supabaseAuthority = $"{supabaseUrl}/auth/v1";

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        // Supabase signs tokens with an asymmetric key (ECC/RSA); keys are fetched and
        // cached from the project's OIDC discovery document rather than a shared secret,
        // which also lets Supabase rotate signing keys without an app redeploy.
        options.Authority = supabaseAuthority;
        // A local Supabase (its CLI's, or the end-to-end suite's stand-in) answers on http.
        options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();

        // Keep JWT claim names as-issued (e.g. "sub", "role") instead of ASP.NET Core's
        // legacy remapping to long ClaimTypes.* URIs. Without this, Supabase's own "role"
        // claim (a Postgres role, always "authenticated") gets remapped to ClaimTypes.Role
        // and SupabaseUserClaimsTransformation's `HasClaim(ClaimTypes.Role)` guard would
        // see it as already present, so our AppUser.Role claim would never get added.
        options.MapInboundClaims = false;

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = !string.IsNullOrEmpty(supabaseUrl),
            ValidIssuer = supabaseAuthority,
            ValidateAudience = true,
            ValidAudience = "authenticated",
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true
        };

        // The browser WebSocket client can't send an Authorization header, so the SignalR JS
        // client passes the Supabase access token as `?access_token=` on the hub URL instead.
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = ctx =>
            {
                var accessToken = ctx.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(accessToken) && ctx.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                {
                    ctx.Token = accessToken;
                }
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorizationBuilder().AddAppPolicies();

// Forwarded headers from the hosting proxy, HSTS and rate limiting (Edge:* settings, docs/configuration.md).
var edge = builder.Services.AddEdgeProtection(builder.Configuration);

var app = builder.Build();

// `openapi <file>` writes the API's OpenAPI document and exits: backend/openapi.json, which the SPA's
// types are generated from. See docs/development.md, *API types*.
if (args is ["openapi", var openApiFile])
{
    await File.WriteAllTextAsync(openApiFile, await ApiDocument.RenderAsync(app.Services));
    Console.WriteLine($"Wrote {Path.GetFullPath(openApiFile)}");
    return;
}

// One-off deployment step of the move to a private documents bucket: copies the branding assets
// (logo, favicon, login background) to the public bucket. See docs/deployment.md.
if (args.Contains("move-branding-assets", StringComparer.OrdinalIgnoreCase))
{
    using var scope = app.Services.CreateScope();
    var moves = await scope.ServiceProvider.GetRequiredService<BrandingAssetMover>().MoveAsync();
    foreach (var move in moves)
    {
        Console.WriteLine($"{(move.Moved ? "moved  " : "skipped")} {move.Kind}: {move.Detail}");
    }
    Console.WriteLine(moves.Count == 0 ? "No branding assets are set." : $"{moves.Count(m => m.Moved)} of {moves.Count} moved.");
    return;
}

// `migrate` applies this release's pending EF migrations and exits — the host's pre-deploy step
// (Render: `dotnet HvacErp.Api.dll migrate`), so a failing migration stops the deploy. `--list`
// only shows what is applied and pending.
if (args.Contains("migrate", StringComparer.OrdinalIgnoreCase))
{
    using var scope = app.Services.CreateScope();
    await DatabaseMigrator.RunAsync(
        scope.ServiceProvider.GetRequiredService<AppDbContext>(),
        Console.Out,
        listOnly: args.Contains("--list", StringComparer.OrdinalIgnoreCase));
    return;
}

// `import <kind> <file.csv> [<kind> <file.csv>…] [--apply] [--tenant <id>] [--store <id>]` loads
// clients, the catalogue and open quotes and repairs from a previous system's CSV exports. A dry run
// unless --apply; nothing is written while any row is rejected. See LegacyImporter and docs/import.md.
if (args.Length > 0 && string.Equals(args[0], "import", StringComparison.OrdinalIgnoreCase))
{
    var files = new List<ImportFile>();
    int? importTenantId = null;
    int? importStoreId = null;
    for (var i = 1; i < args.Length; i++)
    {
        if (string.Equals(args[i], "--apply", StringComparison.OrdinalIgnoreCase))
        {
            continue;
        }
        if (string.Equals(args[i], "--tenant", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length && int.TryParse(args[i + 1], out var tenant))
        {
            importTenantId = tenant;
            i++;
            continue;
        }
        if (string.Equals(args[i], "--store", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length && int.TryParse(args[i + 1], out var store))
        {
            importStoreId = store;
            i++;
            continue;
        }
        ImportKind? kind = args[i].ToLowerInvariant() switch
        {
            "clients" => ImportKind.Clients,
            "price-lists" => ImportKind.PriceLists,
            "products" => ImportKind.Products,
            "statuses" => ImportKind.Statuses,
            "quotes" => ImportKind.Quotes,
            "quote-lines" => ImportKind.QuoteLines,
            "repairs" => ImportKind.Repairs,
            "repair-lines" => ImportKind.RepairLines,
            _ => null,
        };
        if (kind is null || i + 1 >= args.Length || !File.Exists(args[i + 1]))
        {
            Console.Error.WriteLine(kind is null
                ? $"import: unknown kind '{args[i]}' (clients, price-lists, products, statuses, quotes, quote-lines, repairs, repair-lines)."
                : $"import: no file '{(i + 1 < args.Length ? args[i + 1] : "")}' for {args[i]}.");
            Environment.ExitCode = 2;
            return;
        }
        files.Add(new ImportFile(kind.Value, Path.GetFileName(args[i + 1]), await File.ReadAllTextAsync(args[i + 1])));
        i++;
    }
    if (files.Count == 0)
    {
        Console.Error.WriteLine("import: name at least one <kind> <file.csv> pair, e.g. import price-lists lists.csv products units.csv");
        Environment.ExitCode = 2;
        return;
    }

    var apply = args.Contains("--apply", StringComparer.OrdinalIgnoreCase);
    using var scope = app.Services.CreateScope();
    AppDbContext importContext;
    try
    {
        importContext = await SeedContext.CreateAsync(scope.ServiceProvider, importTenantId, importStoreId);
    }
    catch (InvalidOperationException e)
    {
        // A tenant or store that is not there: a typing mistake, not a crash.
        Console.Error.WriteLine($"import: {e.Message}");
        Environment.ExitCode = 2;
        return;
    }

    await using var context = importContext;
    var importReport = await new LegacyImporter(context).RunAsync(files, apply);
    importReport.Write(Console.Out, apply);
    Environment.ExitCode = importReport.HasRejections ? 1 : 0;
    return;
}

// Seed commands write through a context fixed on one tenant and its first store: the first tenant
// (the one the migration creates) unless `--tenant <id>` names another.
// `seed-demo` layers a large, interlinked demo/test dataset (clients, quotes, repairs,
// installations, F-Gas records) on top of the lookup seed. Idempotent — see DemoDataSeeder.
// `seed-demo --scale 10` multiplies it (1–20) for the performance budget's load test.
var seedDemo = args.Contains("seed-demo", StringComparer.OrdinalIgnoreCase);
if (seedDemo || args.Contains("seed", StringComparer.OrdinalIgnoreCase))
{
    var tenantArg = Array.FindIndex(args, a => string.Equals(a, "--tenant", StringComparison.OrdinalIgnoreCase));
    int? seedTenantId = tenantArg >= 0 && tenantArg + 1 < args.Length && int.TryParse(args[tenantArg + 1], out var parsed) ? parsed : null;

    using var scope = app.Services.CreateScope();
    await using var context = await SeedContext.CreateAsync(scope.ServiceProvider, seedTenantId);
    if (seedDemo)
    {
        var scaleArg = Array.FindIndex(args, a => string.Equals(a, "--scale", StringComparison.OrdinalIgnoreCase));
        var scale = scaleArg >= 0 && scaleArg + 1 < args.Length && int.TryParse(args[scaleArg + 1], out var parsedScale) ? parsedScale : 1;
        await DemoDataSeeder.SeedAsync(context, scale);
    }
    else
    {
        await DevDataSeeder.SeedAsync(context);
    }

    return;
}

app.UseEdgeForwarding(edge);
app.UseMiddleware<RequestCorrelationMiddleware>();
app.UseExceptionHandler();
app.UseEdgeHsts(edge);

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseCors("Frontend");

app.UseAuthentication();
// A password-only session of someone who owes a second factor gets a 403 naming it, nothing else.
app.UseMfaGate();
// After authentication, so a signed-in caller is limited as a user rather than as an address.
app.UseRateLimiter();
app.UseAuthorization();

app.MapControllers();
app.MapAppHealthChecks();
app.MapHub<CalendarHub>("/hubs/calendar");
// Where tabs opened before the hub was renamed still connect; goes with the next release.
app.MapHub<CalendarHub>("/hubs/installations");

app.Run();
