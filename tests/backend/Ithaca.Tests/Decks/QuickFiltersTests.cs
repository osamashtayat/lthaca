using Ithaca.Application.Decks;
using Ithaca.Domain.Decks;
using Ithaca.Domain.Errors;
using Ithaca.Domain.Moods;

namespace Ithaca.Tests.Decks;

/// <summary>BE-34: quick filters as a value and as the deck's limits.</summary>
public sealed class QuickFiltersTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_Normalises_AndNothingSetIsNull()
    {
        var filters = QuickFilters.Create(RuntimeLimit.UpTo2h, 1990, " KO ", " Comedy ", Now)!;

        filters.Language.ShouldBe("ko");
        filters.Genre.ShouldBe("Comedy");
        filters.MinReleaseYear.ShouldBe(1990);
        filters.MaxReleaseYear.ShouldBe(1999);
        QuickFilters.Create(RuntimeLimit.Any, null, " ", "", Now).ShouldBeNull();
    }

    [Theory]
    [InlineData(1995)]
    [InlineData(1890)]
    [InlineData(2030)]
    public void Create_RejectsADecadeThatIsntOne(int decade) =>
        Should.Throw<DomainException>(() => QuickFilters.Create(RuntimeLimit.Any, decade, null, null, Now)).Field.ShouldBe("filters");

    [Fact]
    public void Create_TheCurrentDecadeIsFine() =>
        QuickFilters.Create(RuntimeLimit.Any, 2020, null, null, Now)!.Decade.ShouldBe(2020);

    [Fact]
    public void DeckFilter_FromQuickFilters_MapsEveryLimit()
    {
        var limits = DeckFilter.FromQuickFilters(QuickFilters.Create(RuntimeLimit.Under90, 1980, "fr", "Drama", Now));

        limits.IncludeGenres.ShouldBe(["Drama"]);
        limits.ExcludeGenres.ShouldBeEmpty();
        limits.MaxRuntimeMinutes.ShouldBe(89);
        limits.MinReleaseYear.ShouldBe(1980);
        limits.MaxReleaseYear.ShouldBe(1989);
        limits.Language.ShouldBe("fr");
        DeckFilter.FromQuickFilters(null).ShouldBe(DeckFilter.None);
    }

    [Fact]
    public void Deck_OnlyAJustSwipeDeckHasFilters()
    {
        var filters = QuickFilters.Create(RuntimeLimit.UpTo2h, null, null, null, Now);

        var deck = Deck.Create(Guid.NewGuid(), DeckSource.JustSwipe, null, Now, filters);
        QuickFilters.FromStored(deck.FilterMaxRuntime, deck.FilterDecade, deck.FilterLanguage, deck.FilterGenre).ShouldBe(filters);
        Should.Throw<DomainException>(() => Deck.Create(Guid.NewGuid(), DeckSource.Taste, null, Now, filters));
    }
}
