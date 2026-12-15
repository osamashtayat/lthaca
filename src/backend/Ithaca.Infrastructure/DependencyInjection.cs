using Anthropic;
using Ithaca.Application.Ai;
using Ithaca.Application.Catalog;
using Ithaca.Application.Common;
using Ithaca.Application.Email;
using Ithaca.Application.Imports;
using Ithaca.Application.Owner;
using Ithaca.Application.Rooms;
using Ithaca.Application.Seo;
using Ithaca.Application.Taste;
using Ithaca.Application.Tmdb;
using Ithaca.Application.Wikidata;
using Ithaca.Infrastructure.Ai;
using Ithaca.Infrastructure.Configuration;
using Ithaca.Infrastructure.Email;
using Ithaca.Infrastructure.Identity;
using Ithaca.Infrastructure.Jobs;
using Ithaca.Infrastructure.Persistence;
using Ithaca.Infrastructure.Tmdb;
using Ithaca.Infrastructure.Wikidata;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Ithaca.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers persistence, external clients (chosen by config) and background jobs. The connection string comes from
    /// <c>ConnectionStrings__Ithaca</c> (env var or user-secrets), never from committed appsettings. It is read when a
    /// context is first created, so the app starts (and /api/health answers) without one.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<AppDbContext>(options =>
        {
            var connectionString = configuration.GetConnectionString(PersistenceOptions.ConnectionStringName);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    "Connection string 'Ithaca' is not configured. Set ConnectionStrings__Ithaca or use dotnet user-secrets.");
            }

            PersistenceOptions.Configure(options, connectionString);
        });
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddIthacaIdentity();

        services.AddExternalClients(configuration);

        // CatalogSyncOptions lives with its consumer (Application) but is bound here: AddApplication takes no configuration.
        services.AddValidatedOptions<CatalogSyncOptions>(configuration);
        services.AddHostedService<CatalogSyncJob>();
        services.AddValidatedOptions<ImportOptions>(configuration);
        services.AddHostedService<ImportJobRunner>();
        services.AddHostedService<AnonymousPurgeJob>();
        services.AddValidatedOptions<RoomPresenceOptions>(configuration);
        services.AddHostedService<RoomPresenceJob>();
        services.AddValidatedOptions<TasteOptions>(configuration);
        services.AddValidatedOptions<SeoOptions>(configuration);
        services.AddValidatedOptions<OwnerOptions>(configuration);
        return services;
    }

    /// <summary>
    /// TMDB, Wikidata, LLM, embedding and email clients, each picked by config (docs/ai.md). Built: Fake everywhere, Anthropic
    /// (LLM), Voyage (embeddings), Http (TMDB, Wikidata), Resend (email, L4).
    /// A real provider without its key, or a provider that isn't built, fails at startup with a clear message.
    /// </summary>
    private static void AddExternalClients(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<AiOptions>(configuration)
            .Validate(o => o.LlmProvider is LlmProvider.Fake or LlmProvider.Anthropic, "Ai:LlmProvider: only 'Fake' and 'Anthropic' are implemented.")
            .Validate(o => o.LlmProvider != LlmProvider.Anthropic || !string.IsNullOrWhiteSpace(o.ApiKey), "Ai:ApiKey is required when Ai:LlmProvider is 'Anthropic' (user-secrets or Ai__ApiKey).")
            .Validate(o => o.LlmProvider != LlmProvider.Anthropic || o.Prices.Count > 0, "Ai:Prices is required when Ai:LlmProvider is 'Anthropic': the daily AI budget prices each reply by its tokens.")
            .Validate(o => o.Prices.Values.All(p => p is not null && p.IsValid), "Ai:Prices: every price per million tokens must be between 0 and 1000.")
            .Validate(o => o.EmbeddingProvider is EmbeddingProvider.Fake or EmbeddingProvider.Voyage, "Ai:EmbeddingProvider: only 'Fake' and 'Voyage' are implemented.")
            .Validate(o => o.EmbeddingProvider != EmbeddingProvider.Voyage || !string.IsNullOrWhiteSpace(o.EmbeddingApiKey), "Ai:EmbeddingApiKey is required when Ai:EmbeddingProvider is 'Voyage' (user-secrets or Ai__EmbeddingApiKey).");
        services.AddValidatedOptions<TmdbOptions>(configuration)
            .Validate(o => o.Client != TmdbClientKind.Http || !string.IsNullOrWhiteSpace(o.ApiKey), "Tmdb:ApiKey is required when Tmdb:Client is 'Http' (user-secrets or Tmdb__ApiKey).");

        services.AddSingleton<IPromptLibrary, FilePromptLibrary>();

        // The SDK client is created only when it's used, so Fake setups need no key.
        services.AddSingleton(sp => new AnthropicClient { ApiKey = sp.GetRequiredService<IOptions<AiOptions>>().Value.ApiKey });
        services.AddSingleton<AnthropicLlmClient>();
        services.AddSingleton<ILlmClient>(sp => sp.GetRequiredService<IOptions<AiOptions>>().Value.LlmProvider switch
        {
            LlmProvider.Fake => new FakeLlmClient(),
            LlmProvider.Anthropic => sp.GetRequiredService<AnthropicLlmClient>(),
            var other => throw NotImplemented("LLM", other),
        });

        services.AddHttpClient<VoyageEmbeddingClient>(http =>
        {
            http.BaseAddress = new Uri("https://api.voyageai.com/v1/");
            http.Timeout = TimeSpan.FromSeconds(60);
        });
        services.AddTransient<IEmbeddingClient>(sp => sp.GetRequiredService<IOptions<AiOptions>>().Value.EmbeddingProvider switch
        {
            EmbeddingProvider.Fake => new FakeEmbeddingClient(),
            EmbeddingProvider.Voyage => sp.GetRequiredService<VoyageEmbeddingClient>(),
            var other => throw NotImplemented("embedding", other),
        });

        services.AddHttpClient<TmdbHttpClient>((sp, http) =>
        {
            http.BaseAddress = new Uri(sp.GetRequiredService<IOptions<TmdbOptions>>().Value.BaseUrl);
            http.Timeout = TimeSpan.FromSeconds(20);
        });
        services.AddTransient<ITmdbClient>(sp => sp.GetRequiredService<IOptions<TmdbOptions>>().Value.Client switch
        {
            TmdbClientKind.Fake => new FakeTmdbClient(),
            TmdbClientKind.Http => sp.GetRequiredService<TmdbHttpClient>(),
            var other => throw NotImplemented("TMDB", other),
        });

        // Wikidata needs no key; the User-Agent (validated non-empty) is required by Wikimedia's policy.
        services.AddValidatedOptions<WikidataOptions>(configuration);
        services.AddHttpClient<WikidataHttpClient>((sp, http) =>
        {
            var wikidata = sp.GetRequiredService<IOptions<WikidataOptions>>().Value;
            http.BaseAddress = new Uri(wikidata.Endpoint);
            http.DefaultRequestHeaders.UserAgent.ParseAdd(wikidata.UserAgent);
            http.Timeout = TimeSpan.FromSeconds(70);
        });
        services.AddTransient<IWikidataClient>(sp => sp.GetRequiredService<IOptions<WikidataOptions>>().Value.Client switch
        {
            WikidataClientKind.Fake => new FakeWikidataClient(),
            WikidataClientKind.Http => sp.GetRequiredService<WikidataHttpClient>(),
            var other => throw NotImplemented("Wikidata", other),
        });

        // Email (password reset, BE-18). EmailOptions lives with its consumer (Application) but is bound here.
        services.AddValidatedOptions<EmailOptions>(configuration)
            .Validate(o => o.Provider is EmailProvider.Fake or EmailProvider.Resend, "Email:Provider: only 'Fake' and 'Resend' are implemented.")
            .Validate(o => o.Provider != EmailProvider.Resend || !string.IsNullOrWhiteSpace(o.ApiKey), "Email:ApiKey is required when Email:Provider is 'Resend' (user-secrets or Email__ApiKey).");
        services.AddSingleton<FakeEmailSender>(); // one instance, so tests can read what was "sent"
        services.AddHttpClient<ResendEmailSender>(http =>
        {
            http.BaseAddress = new Uri("https://api.resend.com/");
            http.Timeout = TimeSpan.FromSeconds(15);
        });
        services.AddTransient<IEmailSender>(sp => sp.GetRequiredService<IOptions<EmailOptions>>().Value.Provider switch
        {
            EmailProvider.Fake => sp.GetRequiredService<FakeEmailSender>(),
            EmailProvider.Resend => sp.GetRequiredService<ResendEmailSender>(),
            var other => throw NotImplemented("email", other),
        });
    }

    private static NotSupportedException NotImplemented(string kind, Enum provider) =>
        new($"The {kind} client '{provider}' is not implemented yet.");
}
