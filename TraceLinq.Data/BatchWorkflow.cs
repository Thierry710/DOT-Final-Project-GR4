using TraceLinq.Data.Models;

namespace TraceLinq.Data;

// Rules for which batch status can change to which.
public static class BatchWorkflow
{
    // Returns true if a batch is allowed to move from one status to another.
    // Straight chain Harvested -> Processed -> InTransit -> Received -> Sorting,
    // then branch to Passed -> Packed -> Stored -> Exported -> Delivered, or terminal Failed.
    public static bool CanMove(BatchStatus from, BatchStatus to)
    {
        if (from == BatchStatus.Harvested)
            return to == BatchStatus.Processed;

        if (from == BatchStatus.Processed)
            return to == BatchStatus.InTransit;

        if (from == BatchStatus.InTransit)
            return to == BatchStatus.Received;

        if (from == BatchStatus.Received)
            return to == BatchStatus.Sorting;

        if (from == BatchStatus.Sorting)
            return to == BatchStatus.Passed || to == BatchStatus.Failed;

        if (from == BatchStatus.Passed)
            return to == BatchStatus.Packed;

        if (from == BatchStatus.Packed)
            return to == BatchStatus.Stored;

        if (from == BatchStatus.Stored)
            return to == BatchStatus.Exported;

        if (from == BatchStatus.Exported)
            return to == BatchStatus.Delivered;

        // Failed and Delivered are terminal.
        return false;
    }

    // Only batches that have been packed can go into warehouse storage.
    public static bool CanStore(BatchStatus status)
    {
        return status == BatchStatus.Packed;
    }
}
