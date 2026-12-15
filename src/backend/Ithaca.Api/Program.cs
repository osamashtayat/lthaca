using Ithaca.Api;
using Ithaca.Api.Auth;
using Ithaca.Api.Errors;
using Ithaca.Api.Hubs;
using Ithaca.Api.Monitoring;
using Ithaca.Api.OpenApi;
using Ithaca.Api.RateLimiting;
using Ithaca.Application;
using Ithaca.Application.Realtime;
using Ithaca.Infrastructure;
using Ithaca.Infrastructure.Jobs;
using Ithaca.Infrastructure.Seeding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using Microsoft.AspNetCore.SignalR;

// `--probe-ready`: the Docker healthcheck asks the running API whether it is ready, then exits (ADR-0028).
if (args.Contains(ReadinessProbe.Flag, StringComparer.Ordinal))
{
    Environment.ExitCode = await ReadinessProbe.RunAsync();
    return;
}

// `--sync-catalog`: run one TMDB catalog sync and exit (a switch, not configuration; removed before config reads args).
const string SyncCatalogFlag = "--sync-catalog";
var syncCatalog = args.Contains(SyncCatalogFlag, StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(args.Where(a => a != SyncCatalogFlag).ToArray());

// Structured logs: the built-in JSON console formatter (no Serilog).
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options =>
{
    options.IncludeScopes = true;
    options.UseUtcTimestamp = true;
    options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
});

// Errors, Warning-and-above logs and traces to Sentry; off without Sentry:Dsn (ADR-0028).
builder.AddIthacaErrorTracking();

// Validation errors use JSON (camelCase) field paths; query-bound records bind camelCase names.
builder.Services
    .AddControllers(options =>
    {
        options.ModelMetadataDetailsProviders.Add(new SystemTextJsonValidationMetadataProvider());
        options.ModelMetadataDetailsProviders.Add(new CamelCaseBindingMetadataProvider());
        options.Filters.Add<ValidateAntiforgeryFilter>();
        options.Conventions.Add(new AntiforgeryResponseConvention());
    })
    .AddJsonOptions(options => JsonSetup.Configure(options.JsonSerializerOptions));
builder.Services.ConfigureHttpJsonOptions(options => JsonSetup.Configure(options.SerializerOptions));
builder.Services.AddIthacaProblemDetails();
builder.Services.AddIthacaOpenApi();
builder.Services.AddIthacaAuth(builder.Environment);
builder.Services.AddIthacaRateLimits(builder.Configuration);

// Layer registrations: one extension method per layer (docs/backend-conventions.md).
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

// Real-time: the hub and its publisher live in the Api (ADR-0007).
builder.Services.AddSignalR(options =>
    {
        options.EnableDetailedErrors = false;
        options.AddFilter<HubCallerPrincipalFilter>();
        options.AddFilter<HubErrorLoggingFilter>();
    })
    .AddJsonProtocol(options => JsonSetup.Configure(options.PayloadSerializerOptions));
builder.Services.AddSingleton<RoomConnectionRegistry>();
builder.Services.AddSingleton<IRoomPresence>(sp => sp.GetRequiredService<RoomConnectionRegistry>()); // ADR-0042
builder.Services.AddSingleton<IRoomEventPublisher, SignalRRoomEventPublisher>();

var app = builder.Build();

if (syncCatalog)
{
    Environment.ExitCode = await CatalogSyncCommand.RunAsync(app.Services, CancellationToken.None);
    return;
}

if (app.Environment.IsDevelopment())
{
    await DevDataSeeder.RunAsync(app.Services, CancellationToken.None);
    app.MapOpenApi();
}

app.UseEdgeClientAddress(); // behind Cloudflare: the client IP our Worker vouches for (BE-24)
app.UseForwardedHeaders(); // client IP from a trusted proxy, for per-IP rate limits
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseMiddleware<AnonymousActivityMiddleware>(); // anonymous users: last seen, for the purge (ADR-0039)
app.UseIthacaErrorTracking();
app.UseRateLimiter(); // after authentication: limits count per person when there's a session
app.UseAuthorization();

app.MapControllers();
app.MapHub<RoomHub>(RoomEvents.HubPath);

await app.RunAsync();

/// <summary>Visible to WebApplicationFactory in Ithaca.Tests.</summary>
public partial class Program;
