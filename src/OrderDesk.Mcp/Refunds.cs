namespace OrderDesk.Mcp;

public enum RefundStatus
{
    PendingApproval,
    Paid,
}

public sealed record Refund(string Id, string Tenant, string OrderId, decimal Amount, string RequestedBy, RefundStatus Status, string? ApprovedBy = null);

public sealed class RefundException(string message) : Exception(message);

/// <summary>
/// Requesting and paying are separate operations. The MCP server exposes only the first one, so nothing
/// a model says can move money.
/// </summary>
public sealed class RefundService(OrderStore orders)
{
    private readonly Lock _lock = new();
    private readonly Dictionary<string, Refund> _refunds = [];

    public Refund Request(string tenant, string user, string orderId, decimal amount)
    {
        var order = orders.Find(tenant, orderId) ?? throw new RefundException("The order was not found.");
        lock (_lock)
        {
            // Pending requests count too. Otherwise several could each fit and together exceed the total.
            var reserved = _refunds.Values.Where(r => r.Tenant == tenant && r.OrderId == orderId).Sum(r => r.Amount);
            if (amount <= 0 || amount > order.Total - reserved)
            {
                throw new RefundException($"The amount must be between 0.01 and {order.Total - reserved:0.00}.");
            }

            var refund = new Refund(Guid.NewGuid().ToString("N"), tenant, orderId, amount, user, RefundStatus.PendingApproval);
            _refunds.Add(refund.Id, refund);
            return refund;
        }
    }

    public Refund? Find(string tenant, string id)
    {
        lock (_lock)
        {
            return _refunds.TryGetValue(id, out var refund) && refund.Tenant == tenant ? refund : null;
        }
    }

    public Refund Approve(string tenant, string approver, string id)
    {
        lock (_lock)
        {
            if (!_refunds.TryGetValue(id, out var refund) || refund.Tenant != tenant)
            {
                throw new RefundException("The refund was not found.");
            }

            if (refund.Status is not RefundStatus.PendingApproval)
            {
                throw new RefundException("The refund was already paid.");
            }

            // The agent works with the requester's identity, so the requester's own approval proves nothing.
            if (refund.RequestedBy == approver)
            {
                throw new RefundException("A second person has to approve the refund.");
            }

            return _refunds[id] = refund with { Status = RefundStatus.Paid, ApprovedBy = approver };
        }
    }
}
