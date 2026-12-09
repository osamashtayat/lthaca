using Microsoft.AspNetCore.Mvc;

namespace Ithaca.Api.OpenApi;

/// <summary>
/// Marks an action whose service is still a contract stub (api-contract.md §10.4): documents its 501
/// <c>server.not_implemented</c> answer. Remove it from the action when its backlog task lands.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class ContractStubAttribute() : ProducesResponseTypeAttribute(typeof(ProblemDetails), StatusCodes.Status501NotImplemented);
