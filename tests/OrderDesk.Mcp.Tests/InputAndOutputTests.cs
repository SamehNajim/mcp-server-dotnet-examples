using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using static OrderDesk.Mcp.Tests.TestClients;

namespace OrderDesk.Mcp.Tests;

/// <summary>docs/tool-security.md, sections 5 to 7.</summary>
public sealed class InputAndOutputTests(OrderDeskApp app) : IClassFixture<OrderDeskApp>, IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("orderdesk");

    [Fact]
    public void Broken_a_prefix_check_accepts_a_neighbouring_folder()
    {
        var root = _temp.CreateSubdirectory("docs").FullName;
        File.WriteAllText(Path.Combine(_temp.CreateSubdirectory("docs-private").FullName, "salaries.md"), "secret");

        Assert.Equal("secret", Read("../docs-private/salaries.md"));

        string Read(string name)
        {
            var path = Path.GetFullPath(Path.Combine(root, name));
            return path.StartsWith(root, StringComparison.Ordinal) ? File.ReadAllText(path) : "denied";
        }
    }

    [Theory]
    [InlineData("../docs-private/salaries")]
    [InlineData("..\\docs-private\\salaries")]
    [InlineData("../appsettings.json")]
    [InlineData("/etc/passwd")]
    [InlineData("*")]
    [InlineData("")]
    public async Task Fixed_by_choosing_from_a_listing_and_never_building_a_path(string name)
    {
        await using var client = await app.Mcp(Agent);

        var result = await client.Call("read_document", ("name", name));

        Assert.True(result.IsError);
        Assert.Contains("refund-policy, shipping", result.Text()); // The error tells the model what does exist.
        Assert.StartsWith("# Refund policy", (await client.Call("read_document", ("name", "refund-policy"))).Text());
    }

    [McpServerToolType]
    public sealed class ReturnsEverything(OrderStore orders)
    {
        [McpServerTool]
        public IReadOnlyList<Order> ListOrders() => orders.List("north", null, int.MaxValue);
    }

    [Fact]
    public async Task Broken_an_unbounded_list_fills_the_context_window()
    {
        await using var server = await UnsafeServer.StartAsync(b => b.WithTools<ReturnsEverything>());
        await using var client = await server.Mcp(Agent);

        Assert.Equal(120, (await client.Call("list_orders")).Text().Split("\"customer\"").Length - 1);
    }

    [Fact]
    public async Task Fixed_by_a_server_side_limit_and_a_cursor()
    {
        await using var client = await app.Mcp(Agent);
        var seen = new List<string>();
        string? after = null;
        do
        {
            var page = (await client.Call("list_orders", ("pageSize", 100_000), ("afterId", after))).StructuredContent!.Value;
            var ids = page.GetProperty("orders").EnumerateArray().Select(o => o.GetProperty("id").GetString()!).ToList();
            Assert.InRange(ids.Count, 1, OrderTools.MaxPageSize);
            seen.AddRange(ids);
            after = page.GetProperty("nextAfterId").GetString();
        }
        while (after is not null);

        Assert.Equal(120, seen.Distinct().Count());
        Assert.Equal(120, seen.Count);
    }

    [McpServerToolType]
    public sealed class Leaky
    {
        [McpServerTool]
        public static string Wrapped()
        {
            try
            {
                throw new InvalidOperationException("Cannot open Server=db01;User=svc_orders");
            }
            catch (Exception e)
            {
                throw new McpException(e.Message);
            }
        }

        [McpServerTool]
        public static string Unwrapped() => throw new InvalidOperationException("Cannot open Server=db01;User=svc_orders");
    }

    [Fact]
    public async Task Broken_wrapping_any_exception_in_McpException_sends_its_text_to_the_model()
    {
        await using var server = await UnsafeServer.StartAsync(b => b.WithTools<Leaky>());
        await using var client = await server.Mcp(Agent);

        Assert.Contains("svc_orders", (await client.Call("wrapped")).Text());
    }

    [Fact]
    public async Task Fixed_by_letting_unexpected_exceptions_stay_generic()
    {
        await using var server = await UnsafeServer.StartAsync(b => b.WithTools<Leaky>());
        await using var client = await server.Mcp(Agent);

        var result = await client.Call("unwrapped");

        Assert.True(result.IsError);
        Assert.DoesNotContain("svc_orders", result.Text());
    }

    public void Dispose() => _temp.Delete(recursive: true);
}
