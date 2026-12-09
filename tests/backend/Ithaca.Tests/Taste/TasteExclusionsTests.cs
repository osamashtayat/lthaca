using Ithaca.Application.Taste;

namespace Ithaca.Tests.Taste;

/// <summary>BE-28a: parsing the <c>exclude</c> of <c>GET /api/taste/recommendations</c> (api-contract.md §12, ADR-0036).</summary>
public sealed class TasteExclusionsTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void NothingGiven_IsNoExclusions(string? exclude) =>
        TasteExclusions.Parse(exclude).Value.ShouldBeEmpty();

    [Fact]
    public void Ids_AreParsed_AndRepeatsCountOnce() =>
        TasteExclusions.Parse("550, 680,550").Value.ShouldBe([550, 680], ignoreOrder: true);

    [Fact]
    public void ExactlyTheMax_IsAllowed() =>
        TasteExclusions.Parse(string.Join(',', Enumerable.Range(1, TasteExclusions.Max))).Value.Count.ShouldBe(TasteExclusions.Max);

    [Fact]
    public void OverTheMax_IsTooManyExcluded() =>
        TasteExclusions.Parse(string.Join(',', Enumerable.Range(1, TasteExclusions.Max + 1))).Error.ShouldBe(TasteErrors.TooManyExcluded);

    [Theory]
    [InlineData("abc")]
    [InlineData("550,")]
    [InlineData("0")]
    [InlineData("+5")]
    [InlineData("1.5")]
    public void AnythingButPositiveIds_IsAValidationErrorOnExclude(string exclude)
    {
        var error = TasteExclusions.Parse(exclude).Error!;

        error.Code.ShouldBe("validation");
        error.Field.ShouldBe("exclude");
    }
}
