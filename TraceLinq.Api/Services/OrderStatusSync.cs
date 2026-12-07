using Microsoft.EntityFrameworkCore;
using TraceLinq.Data;

namespace TraceLinq.Api.Services;

/// <summary>Keeps an order's status in step with its batches.</summary>
internal static class OrderStatusSync
{
    /// <summary>Recalculates the order's status from its batches and saves it if it changed.</summary>
    public static async Task RefreshAsync(AppDbContext db, int orderId, CancellationToken ct)
    {
        var order = await db.Orders.FirstOrDefaultAsync(o => o.OrderId == orderId, ct);
        if (order is null)
            return;

        var batches = await db.Batches.Where(b => b.OrderId == orderId)
            .Select(b => new OrderWorkflow.BatchProgress(b.Status, b.Quantity))
            .ToListAsync(ct);
        var next = OrderWorkflow.NextStatus(order.Status, order.Quantity, batches);
        if (next != order.Status)
        {
            order.Status = next;
            await db.SaveChangesAsync(ct);
        }
    }
}
