using TraceLinq.Data.Models;

namespace TraceLinq.Data;

// Rules for an order's status. Kept here so they can be unit tested without a database.
public static class OrderWorkflow
{
    // An order only accepts new batches while it is still being fulfilled.
    public static bool AcceptsBatches(OrderStatus status) =>
        status == OrderStatus.Open || status == OrderStatus.Fulfilling;

    // A client can cancel an order nothing has been harvested for yet, or one that can
    // never be fulfilled because every batch registered against it has failed.
    public static bool CanCancel(OrderStatus status, bool allBatchesFailed = false) =>
        status == OrderStatus.Open || (status == OrderStatus.Fulfilling && allBatchesFailed);

    public readonly record struct BatchProgress(BatchStatus Status, decimal Quantity);

    // The status an order should have, given its current status, how much was ordered, and
    // the status/quantity of each of its batches.
    //   - Cancelled and Completed are final.
    //   - No batches yet: Open.
    //   - The total quantity of Delivered batches meets or exceeds what was ordered, AND no
    //     batch is still in progress (not yet Delivered or Failed): Completed.
    //   - Otherwise: Fulfilling (a failed batch does not hold the order back by itself, but
    //     does not count toward the delivered total either).
    public static OrderStatus NextStatus(
        OrderStatus current, decimal orderQuantity, IReadOnlyCollection<BatchProgress> batches)
    {
        if (current == OrderStatus.Cancelled || current == OrderStatus.Completed)
            return current;

        if (batches.Count == 0)
            return OrderStatus.Open;

        var delivered = batches.Where(b => b.Status == BatchStatus.Delivered).Sum(b => b.Quantity);
        var anyInProgress = batches.Any(b => b.Status != BatchStatus.Delivered && b.Status != BatchStatus.Failed);
        return delivered >= orderQuantity && !anyInProgress ? OrderStatus.Completed : OrderStatus.Fulfilling;
    }
}
