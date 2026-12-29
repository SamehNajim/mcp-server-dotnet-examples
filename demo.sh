#!/usr/bin/env bash
# Starts the server, walks through one refund with real signed tokens, and stops the server.
set -euo pipefail
cd "$(dirname "$0")/src/OrderDesk.Mcp"
url=http://localhost:5210

token() { dotnet user-jwts create --output token "$@" | tr -d '\r\n'; }

mcp() { # token, JSON-RPC body
  curl -sS "$url/mcp" -H "Authorization: Bearer $1" -H 'Content-Type: application/json' \
    -H 'Accept: application/json, text/event-stream' -d "$2" | sed -n 's/^data: //p'
}

approve() { curl -sS -o /dev/null -w '%{http_code}' -X POST -H "Authorization: Bearer $1" "$url/refunds/$2/approve"; }

# Tokens come first: the tool creates the signing key that the server reads when it starts.
agent=$(token --name amal --claim tenant=north --role refunds)
approver=$(token --name huda --claim tenant=north --role approver)

dotnet build --nologo -v quiet
ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=$url dotnet bin/Debug/net10.0/OrderDesk.Mcp.dll &
trap 'kill $!' EXIT
for _ in $(seq 60); do curl -s -o /dev/null "$url" && break; sleep 0.5; done

echo "Tools the agent sees:"
mcp "$agent" '{"jsonrpc":"2.0","id":1,"method":"tools/list"}' | grep -oE '"name":"[a-z]+_[a-z]+"'

echo "The agent requests a refund:"
response=$(mcp "$agent" '{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"request_refund","arguments":{"orderId":"north-010","amount":40}}}')
echo "$response"
id=$(sed -E 's/.*"structuredContent":\{"id":"([0-9a-f]{32})".*/\1/' <<<"$response")

echo "The agent's token tries to approve it (expect 403): $(approve "$agent" "$id")"
echo "A second person approves it (expect 200): $(approve "$approver" "$id")"
