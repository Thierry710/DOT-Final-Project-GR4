using TraceLinq.Data;
using TraceLinq.Data.Models;

namespace TraceLinq.Tests;

public class BatchWorkflowTests
{
    // Every allowed arrow in the state machine. Anything not listed here must be refused.
    private static readonly HashSet<(BatchStatus From, BatchStatus To)> Allowed = new()
    {
        (BatchStatus.Harvested, BatchStatus.Processed),
        (BatchStatus.Processed, BatchStatus.InTransit),
        (BatchStatus.InTransit, BatchStatus.Received),
        (BatchStatus.Received, BatchStatus.Sorting),
        (BatchStatus.Sorting, BatchStatus.Passed),
        (BatchStatus.Sorting, BatchStatus.Failed),
        (BatchStatus.Passed, BatchStatus.Packed),
        (BatchStatus.Packed, BatchStatus.Stored),
        (BatchStatus.Stored, BatchStatus.Exported),
        (BatchStatus.Exported, BatchStatus.Delivered),
    };

    public static IEnumerable<object[]> AllPairs() =>
        from f in Enum.GetValues<BatchStatus>()
        from t in Enum.GetValues<BatchStatus>()
        select new object[] { f, t };

    [Theory]
    [MemberData(nameof(AllPairs))]
    public void CanMove_allows_exactly_the_documented_transitions(BatchStatus from, BatchStatus to)
    {
        Assert.Equal(Allowed.Contains((from, to)), BatchWorkflow.CanMove(from, to));
    }

    [Fact]
    public void There_are_ten_allowed_arrows_over_eleven_statuses()
    {
        Assert.Equal(10, Allowed.Count);
        Assert.Equal(11, Enum.GetValues<BatchStatus>().Length);
    }

    [Theory]
    [InlineData(BatchStatus.Failed)]
    [InlineData(BatchStatus.Delivered)]
    public void Terminal_statuses_cannot_move_anywhere(BatchStatus from)
    {
        Assert.All(Enum.GetValues<BatchStatus>(), to => Assert.False(BatchWorkflow.CanMove(from, to)));
    }

    [Fact]
    public void A_failed_batch_can_never_reach_packing_storage_or_export()
    {
        var reachable = new HashSet<BatchStatus>();
        var queue = new Queue<BatchStatus>();
        queue.Enqueue(BatchStatus.Failed);
        while (queue.Count > 0)
        {
            var from = queue.Dequeue();
            foreach (var to in Enum.GetValues<BatchStatus>().Where(t => BatchWorkflow.CanMove(from, t)))
                if (reachable.Add(to)) queue.Enqueue(to);
        }
        Assert.Empty(reachable);
    }

    [Theory]
    [InlineData(BatchStatus.Harvested, false)]
    [InlineData(BatchStatus.Sorting, false)]
    [InlineData(BatchStatus.Passed, false)]
    [InlineData(BatchStatus.Failed, false)]
    [InlineData(BatchStatus.Packed, true)]
    [InlineData(BatchStatus.Stored, false)]
    [InlineData(BatchStatus.Exported, false)]
    public void CanStore_only_for_packed_batches(BatchStatus status, bool expected)
    {
        Assert.Equal(expected, BatchWorkflow.CanStore(status));
    }
}
