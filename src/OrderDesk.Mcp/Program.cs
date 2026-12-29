using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using ModelContextProtocol.AspNetCore;
using OrderDesk.Mcp;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddAuthorizationBuilder()
    .AddPolicy("approver", p => p.RequireRole("approver"));

builder.Services.AddSingleton<OrderStore>();
builder.Services.AddSingleton<RefundService>();
builder.Services.AddSingleton(new DocumentLibrary(Path.Combine(AppContext.BaseDirectory, "Documents")));

builder.Services.AddMcpServer()
    .WithHttpTransport(o => o.SessionMode = HttpServerSessionMode.Stateless)
    .AddAuthorizationFilters()
    .WithToolAudit()
    .WithTools<OrderTools>();

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

app.MapMcp("/mcp").RequireAuthorization();

// For people, not for agents. It is an ordinary endpoint, so no MCP client can discover or call it as a tool.
app.MapPost("/refunds/{id}/approve", (string id, ClaimsPrincipal principal, RefundService refunds) =>
{
    if (principal.Identity?.Name is not { } user || principal.FindFirstValue("tenant") is not { } tenant)
    {
        return Results.Forbid();
    }

    try
    {
        return Results.Ok(refunds.Approve(tenant, user, id));
    }
    catch (RefundException e)
    {
        return Results.Problem(e.Message, statusCode: StatusCodes.Status409Conflict);
    }
}).RequireAuthorization("approver");

app.Run();

public partial class Program;
