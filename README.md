# MCP server examples for .NET

A Model Context Protocol server for an order desk, built with ASP.NET Core and the official C# SDK. It is about one question: **what stops a tool from doing harm when the model is wrong, or has been talked into something?**

The official SDK has [samples](https://github.com/modelcontextprotocol/csharp-sdk/tree/main/samples) for each protocol feature. This repository covers the part that is left to you. Each mistake below has a test that shows it going wrong, and a test that shows the fix.

| Mistake | What the test shows | Fix |
| --- | --- | --- |
| The tenant is a tool argument | A user of one tenant reads another tenant's order | Take the tenant from the token |
| A tool is hidden from the list | It can still be called by name | Authorization filters, which hide it and reject the call |
| A `userConfirmed` argument | The model sets it to `true` and nobody was asked | Approval outside MCP, by a second person |
| A file path from the model | A prefix check lets a neighbouring folder through | Pick from a listing, never build a path |
| A list without a limit | All 120 rows go into the context window | A limit on the server, and a cursor |
| Exception text in the result | A connection detail reaches the model | Let unexpected exceptions stay generic |

[Tool security for .NET engineers](docs/tool-security.md) explains each one, and what its fix does not cover.

## Run it

You need the .NET 10 SDK. No Docker, no model and no account.

```bash
dotnet test
```

To see one refund go through the real server with signed tokens (in Bash, or Git Bash on Windows):

```bash
./demo.sh
```

The script creates a development signing key in your .NET user secrets with `dotnet user-jwts`. Remove it afterwards with `dotnet user-jwts clear --project src/OrderDesk.Mcp`.

## How a refund works

```mermaid
sequenceDiagram
    participant A as Agent
    participant M as MCP server
    participant R as RefundService
    participant P as Second person
    A->>M: request_refund (token of amal)
    M->>R: Request(tenant and user from the token)
    R-->>A: PendingApproval
    Note over A,M: No MCP tool can approve
    P->>R: POST /refunds/{id}/approve (token of huda)
    R-->>P: Paid
```

| Where | What |
| --- | --- |
| [`OrderTools.cs`](src/OrderDesk.Mcp/OrderTools.cs) | The five tools |
| [`Refunds.cs`](src/OrderDesk.Mcp/Refunds.cs) | The rules, which hold whoever calls them |
| [`ToolAudit.cs`](src/OrderDesk.Mcp/ToolAudit.cs) | One log line per call, including rejected ones |
| [`tests`](tests/OrderDesk.Mcp.Tests) | `Broken_` and `Fixed_by_` pairs |

## Limits

- This is a teaching example. The data is synthetic and lives in memory, so it is gone after a restart.
- `dotnet user-jwts` is for development. A public MCP server needs an OAuth authorization server; see the SDK's [`ProtectedMcpServer`](https://github.com/modelcontextprotocol/csharp-sdk/tree/main/samples/ProtectedMcpServer) sample.
- No test uses a real model. The tests assume the model does the worst thing its tools allow.
- There is no rate limiting.

## Roadmap

- Idempotency keys for `request_refund`, so that a retry cannot create a second request.
- The same approval flow with PostgreSQL and two server instances.

Suggestions and corrections are welcome: see [CONTRIBUTING.md](CONTRIBUTING.md). Licensed under [MIT](LICENSE).
