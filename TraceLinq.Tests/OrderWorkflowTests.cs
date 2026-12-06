using TraceLinq.Data;
using TraceLinq.Data.Models;

namespace TraceLinq.Tests;

public class OrderWorkflowTests
{
    private static OrderStatus Next(OrderStatus current, decimal orderQuantity, params (BatchStatus Status, decimal Quantity)[] batches) =>
        OrderWorkflow.NextStatus(current, orderQuantity,
            batches.Select(b => new OrderWorkflow.BatchProgress(b.Status, b.Quantity)).ToList());

    [Fact]
    public void An_order_with_no_batches_is_Open()
    {
        Assert.Equal(OrderStatus.Open, Next(OrderStatus.Open, 100));
    }

    [Fact]
    public void The_first_batch_makes_the_order_Fulfilling()
    {
        Assert.Equal(OrderStatus.Fulfilling, Next(OrderStatus.Open, 100, (BatchStatus.Harvested, 100)));
    }

    [Theory]
    [InlineData(BatchStatus.Harvested)]
    [InlineData(BatchStatus.Sorting)]
    [InlineData(BatchStatus.Exported)]
    [InlineData(BatchStatus.Failed)]
    public void A_batch_that_is_not_delivered_keeps_the_order_Fulfilling(BatchStatus status)
    {
        Assert.Equal(OrderStatus.Fulfilling, Next(OrderStatus.Fulfilling, 100, (status, 100)));
    }

    [Fact]
    public void The_order_is_Completed_once_delivered_quantity_meets_the_order_quantity()
    {
        Assert.Equal(OrderStatus.Completed,
            Next(OrderStatus.Fulfilling, 100, (BatchStatus.Delivered, 60), (BatchStatus.Delivered, 40)));
    }

    [Fact]
    public void A_partial_delivery_holds_the_order_back()
    {
        Assert.Equal(OrderStatus.Fulfilling,
            Next(OrderStatus.Fulfilling, 100, (BatchStatus.Delivered, 40)));
    }

    [Fact]
    public void One_batch_still_on_its_way_holds_the_order_back()
    {
        Assert.Equal(OrderStatus.Fulfilling,
            Next(OrderStatus.Fulfilling, 100, (BatchStatus.Delivered, 100), (BatchStatus.InTransit, 50)));
    }

    [Fact]
    public void A_failed_batch_does_not_count_toward_the_delivered_total()
    {
        Assert.Equal(OrderStatus.Fulfilling, Next(OrderStatus.Fulfilling, 100, (BatchStatus.Failed, 100)));
        Assert.Equal(OrderStatus.Completed,
            Next(OrderStatus.Fulfilling, 100, (BatchStatus.Delivered, 100), (BatchStatus.Failed, 50)));
    }

    [Theory]
    [InlineData(OrderStatus.Cancelled)]
    [InlineData(OrderStatus.Completed)]
    public void Cancelled_and_Completed_orders_never_change(OrderStatus status)
    {
        Assert.Equal(status, Next(status, 100, (BatchStatus.Harvested, 100)));
        Assert.Equal(status, Next(status, 100, (BatchStatus.Delivered, 100)));
        Assert.Equal(status, Next(status, 100));
    }

    [Theory]
    [InlineData(OrderStatus.Open, true)]
    [InlineData(OrderStatus.Fulfilling, true)]
    [InlineData(OrderStatus.Completed, false)]
    [InlineData(OrderStatus.Cancelled, false)]
    public void Only_open_or_fulfilling_orders_accept_batches(OrderStatus status, bool expected)
    {
        Assert.Equal(expected, OrderWorkflow.AcceptsBatches(status));
    }

    [Theory]
    [InlineData(OrderStatus.Open, false, true)]
    [InlineData(OrderStatus.Fulfilling, false, false)]
    [InlineData(OrderStatus.Fulfilling, true, true)]
    [InlineData(OrderStatus.Completed, true, false)]
    [InlineData(OrderStatus.Cancelled, true, false)]
    public void An_Open_order_or_a_Fulfilling_one_with_every_batch_failed_can_be_cancelled(
        OrderStatus status, bool allBatchesFailed, bool expected)
    {
        Assert.Equal(expected, OrderWorkflow.CanCancel(status, allBatchesFailed));
    }
}
