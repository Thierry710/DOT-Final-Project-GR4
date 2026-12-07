using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using TraceLinq.Api.DTOs;
using TraceLinq.Data.Models;

namespace TraceLinq.Tests;

[Collection("api")]
public class ApiOrderTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public ApiOrderTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.EnsureSeeded();
    }

    private static string DaysAgo(int n) => DateOnly.FromDateTime(DateTime.Today.AddDays(-n)).ToString("yyyy-MM-dd");
    private static string DaysAhead(int n) => DateOnly.FromDateTime(DateTime.Today.AddDays(n)).ToString("yyyy-MM-dd");

    private static object ValidOrder() => new { variety = "Arabica", quantity = 500, unit = "kg", requestedDate = DaysAhead(30) };

    private static async Task<OrderDetailDto> ReadOrderAsync(HttpResponseMessage r) =>
        (await r.Content.ReadFromJsonAsync<OrderDetailDto>(Json.Options))!;

    private async Task<OrderDetailDto> PlaceOrderAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/orders", ValidOrder());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadOrderAsync(response);
    }

    private async Task<BatchDetailDto> RegisterBatchAsync(HttpClient producer, int orderId, decimal quantity = 200)
    {
        var response = await producer.PostAsJsonAsync("/api/batches", new
        {
            variety = "Arabica",
            quantity,
            unit = "kg",
            originLocation = "Musanze",
            harvestDate = DaysAgo(10),
            orderId
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<BatchDetailDto>(Json.Options))!;
    }

    private static Task<HttpResponseMessage> Step(HttpClient c, string id, string step, object? body = null) =>
        c.PostAsJsonAsync($"/api/batches/{id}/{step}", body ?? new { });

    // Takes a batch through every step up to Exported, or stops it at Failed.
    private async Task ExportAsync(string batchId, bool fail = false)
    {
        var producer = await _factory.ClientForAsync("producer1");
        var inspector = await _factory.ClientForAsync("inspector1");
        var warehouse = await _factory.ClientForAsync("warehouse1");

        await Step(producer, batchId, "processing", new
        {
            method = "Wet",
            startDate = DaysAgo(9),
            endDate = DaysAgo(2),
            outputWeight = 180,
            moisturePercent = 11.5,
            facility = "Musanze Washing Station"
        });
        await Step(producer, batchId, "transit");
        await Step(warehouse, batchId, "receive");
        await Step(inspector, batchId, "sorting");
        if (fail)
        {
            await Step(inspector, batchId, "inspection", new { result = "Failed", remarks = "Internal: mould on lot 4" });
            return;
        }
        await Step(inspector, batchId, "inspection", new { result = "Passed", grade = "AA", remarks = "Clean cup" });
        await Step(warehouse, batchId, "pack");
        await Step(warehouse, batchId, "store", new { locationName = "Cold Room A" });
        await Step(warehouse, batchId, "export");
    }

    private static Task<HttpResponseMessage> Deliver(HttpClient c, int orderId, string batchId) =>
        c.PostAsync($"/api/orders/{orderId}/batches/{batchId}/delivery", null);

    // ---------- placing and reading orders ----------

    [Fact]
    public async Task A_client_places_an_order_that_starts_Open()
    {
        var client = await _factory.ClientForAsync("client1");

        var response = await client.PostAsJsonAsync("/api/orders", ValidOrder());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var order = await ReadOrderAsync(response);
        Assert.Equal(OrderStatus.Open, order.Status);
        Assert.Equal(_factory.UserId("client1"), order.ClientId);
        Assert.Equal("Cleo Client", order.ClientName);
        Assert.Empty(order.Batches);
        Assert.EndsWith("/api/orders/" + order.OrderId, response.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Only_clients_can_place_orders()
    {
        foreach (var user in new[] { "producer1", "inspector1", "warehouse1", "admin" })
        {
            var client = await _factory.ClientForAsync(user);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/orders", ValidOrder())).StatusCode);
        }
    }

    [Theory]
    [InlineData("Instant", 5, "kg", 30, "Variety")]
    [InlineData("Arabica", 0, "kg", 30, "Quantity")]
    [InlineData("Arabica", 5, "furlongs", 30, "Unit")]
    [InlineData("Arabica", 5, "kg", -1, "RequestedDate")]
    public async Task An_invalid_order_is_a_400_naming_the_field(string variety, double quantity, string unit, int days, string field)
    {
        var client = await _factory.ClientForAsync("client1");

        var response = await client.PostAsJsonAsync("/api/orders", new { variety, quantity, unit, requestedDate = DaysAhead(days) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>())!;
        Assert.Contains(problem.Errors.Keys, k => k.Contains(field, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task A_client_only_sees_their_own_orders()
    {
        var one = await _factory.ClientForAsync("client1");
        var two = await _factory.ClientForAsync("client2");
        var mine = await PlaceOrderAsync(one);
        var theirs = await PlaceOrderAsync(two);

        var myList = (await one.GetFromJsonAsync<PagedResult<OrderSummaryDto>>("/api/orders?pageSize=100", Json.Options))!;

        Assert.Contains(myList.Items, o => o.OrderId == mine.OrderId);
        Assert.DoesNotContain(myList.Items, o => o.OrderId == theirs.OrderId);
        Assert.All(myList.Items, o => Assert.Equal(_factory.UserId("client1"), o.ClientId));

        // Someone else's order looks exactly like one that does not exist.
        Assert.Equal(HttpStatusCode.OK, (await one.GetAsync($"/api/orders/{mine.OrderId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await one.GetAsync($"/api/orders/{theirs.OrderId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await one.GetAsync("/api/orders/999999")).StatusCode);
    }

    [Fact]
    public async Task Admin_and_producer_can_see_every_order_and_filter_by_status()
    {
        var one = await _factory.ClientForAsync("client1");
        var two = await _factory.ClientForAsync("client2");
        var a = await PlaceOrderAsync(one);
        var b = await PlaceOrderAsync(two);
        foreach (var user in new[] { "admin", "producer1" })
        {
            var staff = await _factory.ClientForAsync(user);
            var list = (await staff.GetFromJsonAsync<PagedResult<OrderSummaryDto>>("/api/orders?pageSize=100", Json.Options))!;
            Assert.Contains(list.Items, o => o.OrderId == a.OrderId);
            Assert.Contains(list.Items, o => o.OrderId == b.OrderId);
        }

        var admin = await _factory.ClientForAsync("admin");
        var cancelled = (await admin.GetFromJsonAsync<PagedResult<OrderSummaryDto>>("/api/orders?status=Cancelled", Json.Options))!;
        Assert.DoesNotContain(cancelled.Items, o => o.OrderId == a.OrderId);
    }

    [Fact]
    public async Task Inspector_and_warehouse_have_no_use_for_orders_and_get_403()
    {
        var inspector = await _factory.ClientForAsync("inspector1");
        var warehouse = await _factory.ClientForAsync("warehouse1");
        Assert.Equal(HttpStatusCode.Forbidden, (await inspector.GetAsync("/api/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await warehouse.GetAsync("/api/orders")).StatusCode);
    }

    [Fact]
    public async Task Unknown_order_status_filter_is_a_400_and_no_token_is_a_401()
    {
        var client = await _factory.ClientForAsync("client1");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/orders?status=Banana")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().GetAsync("/api/orders")).StatusCode);
    }

    // ---------- a client cannot reach the staff API ----------

    [Fact]
    public async Task A_client_cannot_use_the_staff_batch_endpoints()
    {
        var client = await _factory.ClientForAsync("client1");
        var order = await PlaceOrderAsync(client);
        var batch = await RegisterBatchAsync(await _factory.ClientForAsync("producer1"), order.OrderId);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/batches")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/batches/{batch.BatchId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/locations")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Step(client, batch.BatchId, "export")).StatusCode);
    }

    // ---------- cancelling ----------

    [Fact]
    public async Task A_client_can_cancel_an_Open_order_once()
    {
        var client = await _factory.ClientForAsync("client1");
        var order = await PlaceOrderAsync(client);

        var cancelled = await client.PostAsync($"/api/orders/{order.OrderId}/cancel", null);

        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.Equal(OrderStatus.Cancelled, (await ReadOrderAsync(cancelled)).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/orders/{order.OrderId}/cancel", null)).StatusCode);
    }

    [Fact]
    public async Task Another_client_cannot_cancel_it_and_producers_cannot_at_all()
    {
        var owner = await _factory.ClientForAsync("client1");
        var order = await PlaceOrderAsync(owner);

        var stranger = await _factory.ClientForAsync("client2");
        var producer = await _factory.ClientForAsync("producer1");

        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostAsync($"/api/orders/{order.OrderId}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await producer.PostAsync($"/api/orders/{order.OrderId}/cancel", null)).StatusCode);
        Assert.Equal(OrderStatus.Open, (await ReadOrderAsync(await owner.GetAsync($"/api/orders/{order.OrderId}"))).Status);
    }

    [Fact]
    public async Task An_admin_can_cancel_any_open_order()
    {
        var order = await PlaceOrderAsync(await _factory.ClientForAsync("client1"));
        var admin = await _factory.ClientForAsync("admin");

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/orders/{order.OrderId}/cancel", null)).StatusCode);
    }

    [Fact]
    public async Task An_order_with_a_batch_cannot_be_cancelled_and_a_cancelled_one_takes_no_batches()
    {
        var client = await _factory.ClientForAsync("client1");
        var producer = await _factory.ClientForAsync("producer1");

        var withBatch = await PlaceOrderAsync(client);
        await RegisterBatchAsync(producer, withBatch.OrderId);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/orders/{withBatch.OrderId}/cancel", null)).StatusCode);

        var cancelled = await PlaceOrderAsync(client);
        await client.PostAsync($"/api/orders/{cancelled.OrderId}/cancel", null);
        var response = await producer.PostAsJsonAsync("/api/batches", new
        {
            variety = "Arabica",
            quantity = 5,
            unit = "kg",
            originLocation = "Musanze",
            harvestDate = DaysAgo(1),
            orderId = cancelled.OrderId
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>())!;
        Assert.Contains("OrderId", problem.Errors.Keys);
    }

    // ---------- progress, delivery and completion ----------

    [Fact]
    public async Task The_first_batch_moves_the_order_to_Fulfilling_and_the_client_sees_its_progress()
    {
        var client = await _factory.ClientForAsync("client1");
        var order = await PlaceOrderAsync(client);

        var batch = await RegisterBatchAsync(await _factory.ClientForAsync("producer1"), order.OrderId);

        var seen = await ReadOrderAsync(await client.GetAsync($"/api/orders/{order.OrderId}"));
        Assert.Equal(OrderStatus.Fulfilling, seen.Status);
        var shown = Assert.Single(seen.Batches);
        Assert.Equal(batch.BatchId, shown.BatchId);
        Assert.Equal(BatchStatus.Harvested, shown.Status);
        Assert.Single(shown.Timeline);
    }

    [Fact]
    public async Task A_batch_reaches_Delivered_when_the_client_confirms_and_the_order_Completes()
    {
        var client = await _factory.ClientForAsync("client1");
        var order = await PlaceOrderAsync(client);
        // Matches the order's full quantity (500 kg) - the order only completes once the
        // delivered total meets what was ordered.
        var batch = await RegisterBatchAsync(await _factory.ClientForAsync("producer1"), order.OrderId, quantity: order.Quantity);
        await ExportAsync(batch.BatchId);

        var response = await Deliver(client, order.OrderId, batch.BatchId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var done = await ReadOrderAsync(response);
        Assert.Equal(OrderStatus.Completed, done.Status);
        var shown = Assert.Single(done.Batches);
        Assert.Equal(BatchStatus.Delivered, shown.Status);
        Assert.Equal(10, shown.Timeline.Count);
        Assert.Equal(BatchStatus.Delivered, shown.Timeline.Last().Status);

        // Delivering twice is refused, and the staff view agrees.
        Assert.Equal(HttpStatusCode.Conflict, (await Deliver(client, order.OrderId, batch.BatchId)).StatusCode);
        var staff = await _factory.ClientForAsync("admin");
        var detail = (await staff.GetFromJsonAsync<BatchDetailDto>($"/api/batches/{batch.BatchId}", Json.Options))!;
        Assert.Equal(BatchStatus.Delivered, detail.Status);
        Assert.Equal("Cleo Client", detail.Timeline.Last().UserName);
    }

    [Fact]
    public async Task Delivery_cannot_be_confirmed_before_the_batch_is_exported()
    {
        var client = await _factory.ClientForAsync("client1");
        var order = await PlaceOrderAsync(client);
        var batch = await RegisterBatchAsync(await _factory.ClientForAsync("producer1"), order.OrderId);

        Assert.Equal(HttpStatusCode.Conflict, (await Deliver(client, order.OrderId, batch.BatchId)).StatusCode);
    }

    [Fact]
    public async Task Another_client_cannot_confirm_delivery_and_a_batch_must_belong_to_the_order()
    {
        var owner = await _factory.ClientForAsync("client1");
        var stranger = await _factory.ClientForAsync("client2");
        var order = await PlaceOrderAsync(owner);
        var other = await PlaceOrderAsync(owner);
        var batch = await RegisterBatchAsync(await _factory.ClientForAsync("producer1"), order.OrderId);
        await ExportAsync(batch.BatchId);

        Assert.Equal(HttpStatusCode.NotFound, (await Deliver(stranger, order.OrderId, batch.BatchId)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Deliver(owner, other.OrderId, batch.BatchId)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Deliver(await _factory.ClientForAsync("warehouse1"), order.OrderId, batch.BatchId)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await Deliver(owner, order.OrderId, batch.BatchId)).StatusCode);
    }

    [Fact]
    public async Task A_failed_batch_does_not_stop_the_order_completing_through_another_batch()
    {
        var client = await _factory.ClientForAsync("client1");
        var producer = await _factory.ClientForAsync("producer1");
        var order = await PlaceOrderAsync(client);
        var bad = await RegisterBatchAsync(producer, order.OrderId);
        // Covers the order's full quantity on its own, so the failed batch is the only thing
        // that could otherwise hold the order back.
        var good = await RegisterBatchAsync(producer, order.OrderId, quantity: order.Quantity);
        await ExportAsync(bad.BatchId, fail: true);
        await ExportAsync(good.BatchId);

        var stillOpen = await ReadOrderAsync(await client.GetAsync($"/api/orders/{order.OrderId}"));
        Assert.Equal(OrderStatus.Fulfilling, stillOpen.Status);

        var done = await ReadOrderAsync(await Deliver(client, order.OrderId, good.BatchId));
        Assert.Equal(OrderStatus.Completed, done.Status);
        Assert.Contains(done.Batches, b => b.BatchId == bad.BatchId && b.Status == BatchStatus.Failed);
    }

    [Fact]
    public async Task What_a_client_sees_has_no_remarks_staff_names_or_internal_notes()
    {
        var client = await _factory.ClientForAsync("client1");
        var producer = await _factory.ClientForAsync("producer1");
        var order = await PlaceOrderAsync(client);
        var passed = await RegisterBatchAsync(producer, order.OrderId);
        var failed = await RegisterBatchAsync(producer, order.OrderId);
        await ExportAsync(passed.BatchId);
        await ExportAsync(failed.BatchId, fail: true);

        var raw = await (await client.GetAsync($"/api/orders/{order.OrderId}")).Content.ReadAsStringAsync();

        Assert.DoesNotContain("Clean cup", raw);
        Assert.DoesNotContain("mould", raw);
        Assert.DoesNotContain("Ines Inspector", raw);
        Assert.DoesNotContain("Pat Producer", raw);
        Assert.DoesNotContain("Will Warehouse", raw);
        Assert.DoesNotContain("Cold Room A", raw);
        Assert.Contains("\"status\":\"Failed\"", raw);
    }
}
