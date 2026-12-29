using System.Security.Claims;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace OrderDesk.Mcp;

/// <summary>
/// Records who called which tool and how it ended. Arguments are left out because they can hold personal data.
/// </summary>
/// <remarks>
/// Two filters are needed. A call-tool filter runs after authorization, so on its own it never sees a denied
/// call. The message filter is outermost and sees every call, but not the tool's result.
/// </remarks>
public static partial class ToolAudit
{
    private const string Outcome = "audit.outcome";

    public static IMcpServerBuilder WithToolAudit(this IMcpServerBuilder builder) => builder
        .WithMessageFilters(f => f.AddIncomingFilter(next => async (context, cancellationToken) =>
        {
            if (context.JsonRpcMessage is not JsonRpcRequest { Method: RequestMethods.ToolsCall } request)
            {
                await next(context, cancellationToken);
                return;
            }

            try
            {
                await next(context, cancellationToken);
            }
            finally
            {
                Called(
                    context.Services!.GetRequiredService<ILoggerFactory>().CreateLogger("ToolAudit"),
                    (request.Params as JsonObject)?["name"]?.ToString() ?? "unknown",
                    context.User?.Identity?.Name ?? "anonymous",
                    context.User?.FindFirstValue("tenant") ?? "none",
                    context.Items.TryGetValue(Outcome, out var outcome) ? (string)outcome! : "rejected");
            }
        }))
        .WithRequestFilters(f => f.AddCallToolFilter(next => async (context, cancellationToken) =>
        {
            // The SDK turns exceptions into error results outside this filter, so a failing tool throws here.
            context.Items[Outcome] = "failed";
            var result = await next(context, cancellationToken);
            context.Items[Outcome] = result.IsError is true ? "failed" : "ok";
            return result;
        }));

    [LoggerMessage(Level = LogLevel.Information, Message = "Tool {Tool} called by {User} of {Tenant}: {Outcome}")]
    private static partial void Called(ILogger logger, string tool, string user, string tenant, string outcome);
}
