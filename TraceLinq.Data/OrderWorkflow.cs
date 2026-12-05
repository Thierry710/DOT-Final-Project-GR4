using TraceLinq.Data.Models;

namespace TraceLinq.Data;

// Rules for an order's status. Kept here so they can be unit tested without a database.
public static class OrderWorkflow
{
    // An order only accepts new batches while it is still being fulfilled.
    public static bool AcceptsBatches(OrderStatus status) =>
        status == OrderStatus.Open || status == OrderStatus.Fulfilling;

    // A client can only cancel an order nothing has been harvested for yet.
    public static bool CanCancel(OrderStatus status) => status == OrderStatus.Open;

    // The status an order should have, given its current status and the status of each batch.
    //   - Cancelled and Completed are final.
    //   - No batches yet: Open.
    //   - At least one batch delivered, and every batch that has not failed is delivered: Completed.
    //     (A failed batch can never be delivered, so it does not hold the order back.)
    //   - Otherwise: Fulfilling.
    public static OrderStatus NextStatus(OrderStatus current, IReadOnlyCollection<BatchStatus> batches)
    {
        if (current == OrderStatus.Cancelled || current == OrderStatus.Completed)
            return current;

        if (batches.Count == 0)
            return OrderStatus.Open;

        var live = batches.Where(s => s != BatchStatus.Failed).ToList();
        if (live.Count > 0 && live.All(s => s == BatchStatus.Delivered))
            return OrderStatus.Completed;

        return OrderStatus.Fulfilling;
    }
}
