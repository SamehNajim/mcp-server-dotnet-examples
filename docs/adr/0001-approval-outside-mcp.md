# 1. Refunds are approved outside MCP

Status: accepted

## Context

An agent should be able to help with refunds, but a refund cannot be undone. The agent acts with the identity of the person using it, and may have read text written by an attacker.

## Options

1. **A confirmation argument.** Simple, but the model fills it in.
2. **MCP elicitation**, where the server asks the user through the client. It gives a good experience, but the answer comes back through the client, and the person asked is the one the agent already works for.
3. **A separate approval** by a second person, through an endpoint that is not an MCP tool.

## Decision

Option 3. The rules are in `RefundService`, so they hold for any caller.

## Consequences

- No sequence of tool calls can pay a refund.
- Refunds are slower, and somebody has to be available to approve them.
- For actions that can be undone, this is too much. Option 2 suits those better.
