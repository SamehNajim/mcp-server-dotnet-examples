using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using static OrderDesk.Mcp.Tests.TestClients;

namespace OrderDesk.Mcp.Tests;

/// <summary>docs/tool-security.md, sections 1 and 2.</summary>
public sealed class AuthorizationTests(OrderDeskApp app) : IClassFixture<OrderDeskApp>
{
    [McpServerToolType]
    public sealed class TenantAsArgument(OrderStore orders)
    {
        [McpServerTool]
        public string GetOrder(string tenant, string orderId) => orders.Find(tenant, orderId)?.Customer ?? "none";
    }

    [Fact]
    public async Task Broken_a_tenant_argument_lets_the_model_choose_whose_data_it_reads()
    {
        await using var server = await UnsafeServer.StartAsync(b => b.WithTools<TenantAsArgument>());
        await using var client = await server.Mcp(Agent); // Signed in to "north".

        var result = await client.Call("get_order", ("tenant", "south"), ("orderId", "south-001"));

        Assert.Equal("Customer 1", result.Text());
    }

    [Fact]
    public async Task Fixed_by_taking_the_tenant_from_the_token()
    {
        await using var client = await app.Mcp(Agent);

        var tools = await client.ListToolsAsync();
        var schema = tools.Single(t => t.Name == "get_order").JsonSchema.GetProperty("properties");
        Assert.Equal(["orderId"], schema.EnumerateObject().Select(p => p.Name)); // The principal is not in the schema.

        Assert.True((await client.Call("get_order", ("orderId", "south-001"))).IsError);
        Assert.NotEqual(true, (await client.Call("get_order", ("orderId", "north-001"))).IsError);
    }

    [McpServerToolType]
    public sealed class AdminTool
    {
        [McpServerTool]
        public static string DeleteOrders() => "deleted";
    }

    [Fact]
    public async Task Broken_hiding_a_tool_from_the_list_does_not_stop_a_call()
    {
        await using var server = await UnsafeServer.StartAsync(b => b
            .WithRequestFilters(f => f.AddListToolsFilter(next => async (context, cancellationToken) =>
            {
                var result = await next(context, cancellationToken);
                result.Tools = [.. result.Tools.Where(t => t.Name != "delete_orders")];
                return result;
            }))
            .WithTools<AdminTool>());
        await using var client = await server.Mcp(ReadOnlyAgent);

        Assert.Empty(await client.ListToolsAsync());
        Assert.Equal("deleted", (await client.Call("delete_orders")).Text());
    }

    [Fact]
    public async Task Fixed_by_authorization_filters_which_hide_the_tool_and_reject_the_call()
    {
        await using var client = await app.Mcp(ReadOnlyAgent);

        Assert.DoesNotContain(await client.ListToolsAsync(), t => t.Name == "request_refund");
        await Assert.ThrowsAsync<McpProtocolException>(() =>
            client.Call("request_refund", ("orderId", "north-001"), ("amount", 1)));
    }

    [Fact]
    public async Task A_request_without_a_user_never_reaches_the_server()
    {
        var response = await app.CreateClient().PostAsync("/mcp", null);

        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task The_audit_log_includes_rejected_calls_and_leaves_out_arguments()
    {
        await using var own = new OrderDeskApp();
        await using var client = await own.Mcp(ReadOnlyAgent);

        await client.Call("get_order", ("orderId", "north-001"));
        await client.Call("get_order", ("orderId", "missing"));
        await Assert.ThrowsAsync<McpProtocolException>(() => client.Call("request_refund", ("orderId", "north-001"), ("amount", 1)));

        Assert.Equal(
            [
                "Tool get_order called by ziad of north: ok",
                "Tool get_order called by ziad of north: failed",
                "Tool request_refund called by ziad of north: rejected",
            ],
            own.Audit);
    }
}
