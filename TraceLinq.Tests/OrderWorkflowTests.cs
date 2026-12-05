using TraceLinq.Data;
using TraceLinq.Data.Models;

namespace TraceLinq.Tests;

public class OrderWorkflowTests
{
    private static OrderStatus Next(OrderStatus current, params BatchStatus[] batches) =>
        OrderWorkflow.NextStatus(current, batches);

    [Fact]
    public void An_order_with_no_batches_is_Open()
    {
        Assert.Equal(OrderStatus.Open, Next(OrderStatus.Open));
    }

    [Fact]
    public void The_first_batch_makes_the_order_Fulfilling()
    {
        Assert.Equal(OrderStatus.Fulfilling, Next(OrderStatus.Open, BatchStatus.Harvested));
    }

    [Theory]
    [InlineData(BatchStatus.Harvested)]
    [InlineData(BatchStatus.Sorting)]
    [InlineData(BatchStatus.Exported)]
    [InlineData(BatchStatus.Failed)]
    public void A_batch_that_is_not_delivered_keeps_the_order_Fulfilling(BatchStatus status)
    {
        Assert.Equal(OrderStatus.Fulfilling, Next(OrderStatus.Fulfilling, status));
    }

    [Fact]
    public void The_order_is_Completed_when_every_batch_is_delivered()
    {
        Assert.Equal(OrderStatus.Completed,
            Next(OrderStatus.Fulfilling, BatchStatus.Delivered, BatchStatus.Delivered));
    }

    [Fact]
    public void One_batch_still_on_its_way_holds_the_order_back()
    {
        Assert.Equal(OrderStatus.Fulfilling,
            Next(OrderStatus.Fulfilling, BatchStatus.Delivered, BatchStatus.InTransit));
    }

    [Fact]
    public void A_failed_batch_does_not_hold_the_order_back_but_cannot_complete_it_alone()
    {
        Assert.Equal(OrderStatus.Completed, Next(OrderStatus.Fulfilling, BatchStatus.Delivered, BatchStatus.Failed));
        Assert.Equal(OrderStatus.Fulfilling, Next(OrderStatus.Fulfilling, BatchStatus.Failed, BatchStatus.Failed));
    }

    [Theory]
    [InlineData(OrderStatus.Cancelled)]
    [InlineData(OrderStatus.Completed)]
    public void Cancelled_and_Completed_orders_never_change(OrderStatus status)
    {
        Assert.Equal(status, Next(status, BatchStatus.Harvested));
        Assert.Equal(status, Next(status, BatchStatus.Delivered));
        Assert.Equal(status, Next(status));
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
    [InlineData(OrderStatus.Open, true)]
    [InlineData(OrderStatus.Fulfilling, false)]
    [InlineData(OrderStatus.Completed, false)]
    [InlineData(OrderStatus.Cancelled, false)]
    public void Only_an_Open_order_can_be_cancelled(OrderStatus status, bool expected)
    {
        Assert.Equal(expected, OrderWorkflow.CanCancel(status));
    }
}
