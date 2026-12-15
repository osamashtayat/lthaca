using Ithaca.Application.Ai;
using Ithaca.Application.Auth;
using Ithaca.Application.Catalog;
using Ithaca.Application.Decks;
using Ithaca.Application.Films;
using Ithaca.Application.Health;
using Ithaca.Application.Imports;
using Ithaca.Application.Library;
using Ithaca.Application.Moods;
using Ithaca.Application.Owner;
using Ithaca.Application.Rooms;
using Ithaca.Application.Seo;
using Ithaca.Application.Taste;
using Ithaca.Application.Users;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ithaca.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Registers Application services. Use-case services are concrete sealed classes, registered directly here
    /// (one line per service). Interfaces exist only for boundaries Infrastructure implements.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        // All time comes from TimeProvider so tests can substitute a fake clock.
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<FilmQueryService>();
        services.AddScoped<ReadinessService>();
        services.AddScoped<CatalogSyncService>();
        services.AddScoped<CatalogFilmWriter>(); // collaborator of CatalogSyncService and ImportFilmMatcher, not a use-case service
        services.AddScoped<WikidataEnricher>(); // collaborator of CatalogSyncService only, not a use-case service
        services.AddScoped<FilmEmbedder>(); // collaborator of CatalogSyncService only, not a use-case service
        services.AddScoped<FilmTrailerService>();
        services.AddScoped<SitemapService>();
        services.AddScoped<OwnerMetricsService>();
        services.AddScoped<AuthService>();
        services.AddScoped<AnonymousService>();
        services.AddSingleton<AiBudget>(); // the daily AI spend cap and the one caller of ILlmClient; singleton: it holds the day's count
        services.AddScoped<MoodInterpreter>(); // collaborator of DeckService and RoomDeckService, not a use-case service
        services.AddScoped<DeckDealer>(); // collaborator of DeckService and RoomDeckService, not a use-case service
        services.AddScoped<DeckItemReader>(); // collaborator of DeckService, RoomDeckService and MoodPickService, not a use-case service
        services.AddScoped<PickTasteReader>(); // collaborator of DeckService and MoodPickService, not a use-case service
        services.AddScoped<PickAdvisor>(); // collaborator of DeckService, MoodPickService and RoomPickExplainer, not a use-case service
        services.AddScoped<DeckService>();
        services.AddScoped<MoodCandidateFinder>(); // collaborator of MoodPickService, not a use-case service
        services.AddScoped<MoodPickService>();
        services.AddScoped<RoomAccess>(); // collaborator of RoomService, RoomDeckService and RoomMembershipService, not a use-case service
        services.AddScoped<RoomReader>(); // collaborator of RoomService, RoomDeckService and RoomReferee, not a use-case service
        services.AddScoped<RoomRejections>(); // collaborator of RoomResultService and RoomService (ADR-0036), not a use-case service
        services.AddScoped<RoomDealer>(); // collaborator of RoomDeckService and RoomReferee, not a use-case service
        services.AddScoped<RoomReferee>(); // collaborator of RoomDeckService, RoomService, RoomDeparture and RoomResultService, not a use-case service
        services.AddScoped<RoomDeparture>(); // collaborator of RoomService and RoomPresenceService (ADR-0042), not a use-case service
        services.AddScoped<GuestUpgrade>(); // collaborator of SignInCompletion and AnonymousUpgrade, not a use-case service
        services.AddScoped<AnonymousUpgrade>(); // collaborator of SignInCompletion and AnonymousService, not a use-case service
        services.AddScoped<SignInCompletion>(); // collaborator of AuthService and PasswordResetService, not a use-case service
        services.AddScoped<RoomService>();
        services.AddScoped<RoomDeckService>();
        services.AddScoped<RoomPickExplainer>(); // collaborator of RoomResultService only, not a use-case service
        services.AddScoped<RoomResultService>();
        services.AddScoped<RoomMembershipService>();
        services.AddScoped<RoomPresenceService>();
        services.AddScoped<LibraryService>();
        services.AddScoped<TasteProfileReader>(); // collaborator of TasteService, DeckService, RoomService and RoomDealer, not a use-case service
        services.AddScoped<TasteFinder>(); // collaborator of TasteService and RoomDealer, not a use-case service
        services.AddScoped<TastePickApplier>(); // collaborator of TasteService, RoomService and GuestUpgrade, not a use-case service
        services.AddScoped<TasteService>();
        services.AddScoped<ProfileService>();
        services.AddScoped<PasswordResetService>();
        services.AddScoped<EmailVerificationService>();
        services.AddScoped<LetterboxdExportReader>(); // collaborator of ImportService only, not a use-case service
        services.AddScoped<ImportFilmMatcher>(); // collaborator of ImportService only, not a use-case service
        services.AddScoped<ImportService>();
        return services;
    }
}
