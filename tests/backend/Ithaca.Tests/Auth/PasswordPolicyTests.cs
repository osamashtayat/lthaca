using Ithaca.Application.Auth;

namespace Ithaca.Tests.Auth;

public sealed class PasswordPolicyTests
{
    [Theory]
    [InlineData("CorrectHorse1!")]
    [InlineData("Aa1!aaaa")]
    [InlineData("P@ssw0rd")]
    [InlineData("My Pass 1")]
    public void GetViolations_ValidPassword_ReturnsEmpty(string password) =>
        PasswordPolicy.GetViolations(password).ShouldBeEmpty();

    [Fact]
    public void GetViolations_ShortAndMissingEverything_ListsAllUnmetRules()
    {
        var violations = PasswordPolicy.GetViolations("abc");

        violations.ShouldBe([
            PasswordPolicy.LengthMessage,
            PasswordPolicy.UppercaseMessage,
            PasswordPolicy.DigitMessage,
            PasswordPolicy.SpecialMessage,
        ]);
    }

    [Theory]
    [InlineData("lowercase1!", PasswordPolicy.UppercaseMessage)]
    [InlineData("UPPERCASE1!", PasswordPolicy.LowercaseMessage)]
    [InlineData("NoDigitsHere!", PasswordPolicy.DigitMessage)]
    [InlineData("NoSpecialChar1", PasswordPolicy.SpecialMessage)]
    [InlineData("Aa1!567", PasswordPolicy.LengthMessage)]
    public void GetViolations_SingleMissingRule_ReportsOnlyThatRule(string password, string expectedMessage)
    {
        var violations = PasswordPolicy.GetViolations(password);

        violations.ShouldBe([expectedMessage]);
    }

    [Fact]
    public void GetViolations_OverMaxLength_ReportsLengthViolation()
    {
        var tooLong = "Aa1!" + new string('x', PasswordPolicy.MaxLength - 3);

        PasswordPolicy.GetViolations(tooLong).ShouldBe([PasswordPolicy.LengthMessage]);
    }
}
