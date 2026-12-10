namespace Ithaca.Application.Auth;

/// <summary>
/// Who is calling: a signed-in <c>User</c>, an anonymous user (a <c>User</c> with no email or password, ADR-0039) or a
/// room-scoped <c>Guest</c> (glossary, ADR-0012).
/// </summary>
public enum PrincipalKind
{
    User,
    Guest,
    Anonymous,
}
