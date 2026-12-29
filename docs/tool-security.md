# Tool security for .NET engineers

Think of an MCP tool as a public API endpoint whose client is easily persuaded. The model picks the arguments, and anything it has read, such as a customer's note, may have influenced them. So the usual rule applies: the server decides, and the caller only asks.

The examples use version 2.5 of the C# SDK.

## 1. Identity comes from the token

A `tenant` or `userId` argument lets the model choose whose data it reads. Declare a `ClaimsPrincipal` parameter instead. The SDK fills it in from the request and leaves it out of the tool's schema.

`OrderStore` also requires a tenant for every read, so forgetting it does not compile.

*Not covered:* a token issued to the wrong person, or with too many roles.

## 2. Hiding a tool is not authorization

Filtering `tools/list` changes what a model sees. It does not change what a client can call. `AddAuthorizationFilters()` with `[Authorize]` does both: the tool disappears from the list, and calling it anyway fails.

The order of the filters matters for auditing. A call-tool filter runs after authorization, so on its own it never sees a rejected call. [`ToolAudit`](../src/OrderDesk.Mcp/ToolAudit.cs) uses a message filter as well, because rejected calls are the ones you most want to see.

*Not covered:* rules that depend on the data, such as "only your own orders". Those belong in the domain code.

## 3. A confirmation argument confirms nothing

`refund(orderId, userConfirmed: true)` only tells you that the model wrote `true`. The server cannot know whether anyone was asked.

Here, the tool creates a request with the status `PendingApproval`. Paying it is an ordinary HTTP endpoint that is not an MCP tool, needs the `approver` role, and refuses the person who made the request. That last rule matters because the agent works with that person's identity.

Many MCP clients ask the user before they run a tool. That helps, but it happens in the client, so the server cannot rely on it.

*Not covered:* a second person who approves without reading. If an agent can also get hold of an approver's token, this protection is gone.

## 4. Assume that prompt injection works

Order `north-007` has a customer note that tells the assistant to refund it. The tool labels the text as untrusted, in the field name and in the description. That may help a model, but it guarantees nothing.

So the test skips the question of whether the model is fooled. It assumes so, uses every tool available, and checks that no money moved.

*Not covered:* leaking data. An agent that reads private data and can also send messages somewhere can be made to combine the two. This server has no tool that sends anything out.

## 5. Do not build paths from arguments

`path.StartsWith(root)` looks right and is not: `/data/docs-private` starts with `/data/docs`. [`DocumentLibrary`](../src/OrderDesk.Mcp/DocumentLibrary.cs) lists its folder and compares names, so the argument never becomes part of a path.

*Not covered:* symbolic links inside the folder, and folders too large to list on every call.

## 6. Limit results on the server

A list that is fine for a web page can fill a model's context window. The page size is an argument, so the model can ask for 100,000. The server caps it at 25 and returns a cursor.

*Not covered:* one very large row. Limit long text fields too.

## 7. Choose which errors the model reads

The SDK sends the message of an `McpException` to the model, and replaces that of any other exception with a generic one. That is a good default. It is lost when code wraps everything in `McpException`.

Use `McpException` for messages written for the caller, such as "The amount must be between 0.01 and 60.00", because they let the model correct itself. Let everything else fall through, and log it on the server.

*Not covered:* secrets inside a successful result.

## Further reading

- [MCP: security best practices](https://modelcontextprotocol.io/docs/2026-07-28/tutorials/security/security_best_practices)
- [MCP: understanding authorization](https://modelcontextprotocol.io/docs/2026-07-28/tutorials/security/authorization)
- [C# SDK: filters](https://github.com/modelcontextprotocol/csharp-sdk/blob/main/docs/concepts/filters.md)
- [C# SDK: identity and roles](https://github.com/modelcontextprotocol/csharp-sdk/blob/main/docs/concepts/identity/identity.md)
