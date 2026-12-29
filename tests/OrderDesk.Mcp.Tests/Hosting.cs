using System.Collections.Concurrent;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace OrderDesk.Mcp.Tests;

/// <summary>Reads "user|tenant|role,role" from a header, in place of real tokens.</summary>
public sealed class TestAuth(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string Header = "X-Test-User";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (Request.Headers[Header].ToString().Split('|') is not [var user, var tenant, var roles])
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        Claim[] claims = [new(ClaimTypes.Name, user), new("tenant", tenant), .. roles.Split(',').Select(r => new Claim(ClaimTypes.Role, r))];
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
    }

    public static void Use(IServiceCollection services) =>
        services.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, TestAuth>("Test", null);
}

/// <summary>The real application, with test authentication and captured audit lines.</summary>
public sealed class OrderDeskApp : WebApplicationFactory<Program>
{
    public ConcurrentQueue<string> Audit { get; } = [];

    protected override void ConfigureWebHost(IWebHostBuilder builder) => builder
        .ConfigureLogging(l => l.AddProvider(new AuditCapture(Audit)))
        .ConfigureTestServices(TestAuth.Use);

    public HttpClient Http(string user) => TestClients.As(CreateClient(), user);

    public Task<McpClient> Mcp(string user) => TestClients.ConnectAsync(Http(user));

    private sealed class AuditCapture(ConcurrentQueue<string> lines) : ILoggerProvider, ILogger
    {
        private bool _audit;

        public ILogger CreateLogger(string categoryName) => new AuditCapture(lines) { _audit = categoryName == "ToolAudit" };

        public bool IsEnabled(LogLevel logLevel) => _audit;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (_audit)
            {
                lines.Enqueue(formatter(state, exception));
            }
        }

        public void Dispose()
        {
        }
    }
}

/// <summary>A small server for the unsafe variants, so that they never sit next to the real ones.</summary>
public sealed class UnsafeServer(WebApplication app) : IAsyncDisposable
{
    public static async Task<UnsafeServer> StartAsync(Action<IMcpServerBuilder> configure)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        TestAuth.Use(builder.Services);
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton<OrderStore>();
        configure(builder.Services.AddMcpServer().WithHttpTransport(o => o.SessionMode = HttpServerSessionMode.Stateless));
        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapMcp("/mcp").RequireAuthorization();
        await app.StartAsync();
        return new UnsafeServer(app);
    }

    public Task<McpClient> Mcp(string user) => TestClients.ConnectAsync(TestClients.As(app.GetTestClient(), user));

    public ValueTask DisposeAsync() => app.DisposeAsync();
}

public static class TestClients
{
    public const string Agent = "amal|north|support,refunds";
    public const string ReadOnlyAgent = "ziad|north|support";
    public const string Approver = "huda|north|approver";

    public static HttpClient As(HttpClient http, string user)
    {
        http.DefaultRequestHeaders.Add(TestAuth.Header, user);
        return http;
    }

    public static Task<McpClient> ConnectAsync(HttpClient http) => McpClient.CreateAsync(new HttpClientTransport(
        new HttpClientTransportOptions { Endpoint = new Uri("http://localhost/mcp"), TransportMode = HttpTransportMode.StreamableHttp },
        http,
        ownsHttpClient: true));

    public static async Task<CallToolResult> Call(this McpClient client, string tool, params (string Name, object? Value)[] arguments) =>
        await client.CallToolAsync(tool, arguments.ToDictionary(a => a.Name, a => a.Value));

    public static string Text(this CallToolResult result) =>
        string.Concat(result.Content.OfType<TextContentBlock>().Select(b => b.Text));
}
