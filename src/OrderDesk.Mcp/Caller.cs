using System.Security.Claims;
using ModelContextProtocol;

namespace OrderDesk.Mcp;

/// <summary>Who is calling, taken from the validated token and never from tool arguments.</summary>
public sealed record Caller(string User, string Tenant)
{
    public static Caller From(ClaimsPrincipal? principal) =>
        principal?.Identity is { IsAuthenticated: true, Name: { Length: > 0 } user }
        && principal.FindFirstValue("tenant") is { Length: > 0 } tenant
            ? new Caller(user, tenant)
            : throw new McpException("The token needs a user name and a tenant.");
}
