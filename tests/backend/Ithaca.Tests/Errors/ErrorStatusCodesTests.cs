using System.Reflection;
using Ithaca.Api.Errors;
using Ithaca.Domain.Errors;
using Microsoft.AspNetCore.Http;

namespace Ithaca.Tests.Errors;

public sealed class ErrorStatusCodesTests
{
    [Fact]
    public void EveryErrorCode_HasAnHttpStatus()
    {
        var codes = typeof(ErrorCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!);

        codes.ShouldBe(ErrorStatusCodes.MappedCodes, ignoreOrder: true);
    }

    /// <summary>Only the contract-stub code answers 501 (api-contract.md §10.4); it goes again once nothing is stubbed (BE-28, BE-14c).</summary>
    [Fact]
    public void OnlyTheStubCode_MapsToNotImplemented()
    {
        ErrorStatusCodes.MappedCodes.Where(code => ErrorStatusCodes.For(code) == StatusCodes.Status501NotImplemented)
            .ShouldBe([ErrorCodes.ServerNotImplemented]);
    }

    [Fact]
    public void FrontendProblemMessages_CoverEveryErrorCode()
    {
        var problemTs = File.ReadAllText(Harness.RepoPaths.File("src", "frontend", "src", "shared", "api", "problem.ts"));
        var codes = typeof(ErrorCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!);

        // Keys are either quoted ('film.not_found':) or bare identifiers (validation:).
        codes.ShouldAllBe(
            code => problemTs.Contains($"'{code}':", StringComparison.Ordinal) || problemTs.Contains($"\n  {code}:", StringComparison.Ordinal),
            "Add a user message to src/frontend/src/shared/api/problem.ts for every code.");
    }
}
