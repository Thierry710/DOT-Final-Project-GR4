using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using TraceLinq.Api.DTOs;
using TraceLinq.Data.Models;

namespace TraceLinq.Tests;

[Collection("api")]
public class ApiBatchTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public ApiBatchTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.EnsureSeeded();
    }

    private static string Today => DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd");
    private static string DaysAgo(int n) => DateOnly.FromDateTime(DateTime.Today.AddDays(-n)).ToString("yyyy-MM-dd");

    private object ValidBatch() => new
    {
        variety = "Arabica",
        quantity = 500,
        unit = "kg",
        originLocation = "Musanze Washing Station",
        harvestDate = DaysAgo(10),
        orderId = _factory.OrderId
    };

    private static object ValidProcessing(double moisture = 11.5) => new
    {
        method = "Wet",
        startDate = DaysAgo(9),
        endDate = DaysAgo(2),
        outputWeight = 480,
        moisturePercent = moisture,
        facility = "Musanze Washing Station"
    };

    private static async Task<BatchDetailDto> ReadAsync(HttpResponseMessage r) =>
        (await r.Content.ReadFromJsonAsync<BatchDetailDto>(Json.Options))!;

    private async Task<BatchDetailDto> RegisterAsync(HttpClient producer)
    {
        var response = await producer.PostAsJsonAsync("/api/batches", ValidBatch());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadAsync(response);
    }

    private static Task<HttpResponseMessage> Step(HttpClient c, string id, string step, object? body = null) =>
        c.PostAsJsonAsync($"/api/batches/{id}/{step}", body ?? new { });

    // ---------- the whole lifecycle ----------

    [Fact]
    public async Task A_batch_goes_from_harvested_to_exported_and_is_visible_publicly()
    {
        var producer = await _factory.ClientForAsync("producer1");
        var inspector = await _factory.ClientForAsync("inspector1");
        var warehouse = await _factory.ClientForAsync("warehouse1");
        var admin = await _factory.ClientForAsync("admin");

        var created = await producer.PostAsJsonAsync("/api/batches", ValidBatch());
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var batch = await ReadAsync(created);
        Assert.Equal(BatchStatus.Harvested, batch.Status);
        Assert.EndsWith("/api/batches/" + batch.BatchId, created.Headers.Location!.ToString());
        var id = batch.BatchId;

        var steps = new (HttpClient Who, string Step, object? Body, BatchStatus Expect)[]
        {
            (producer, "processing", ValidProcessing(), BatchStatus.Processed),
            (producer, "transit", null, BatchStatus.InTransit),
            (warehouse, "receive", null, BatchStatus.Received),
            (inspector, "sorting", null, BatchStatus.Sorting),
            (inspector, "inspection", new { result = "Passed", remarks = "Clean cup" }, BatchStatus.Passed),
            (warehouse, "pack", null, BatchStatus.Packed),
            (warehouse, "store", new { locationName = "Cold Room A" }, BatchStatus.Stored),
            (admin, "export", null, BatchStatus.Exported),
            (warehouse, "deliver", null, BatchStatus.Delivered),
        };
        foreach (var s in steps)
        {
            var response = await Step(s.Who, id, s.Step, s.Body);
            Assert.True(response.StatusCode == HttpStatusCode.OK, s.Step + " returned " + response.StatusCode);
            Assert.Equal(s.Expect, (await ReadAsync(response)).Status);
        }

        var final = await ReadAsync(await producer.GetAsync($"/api/batches/{id}"));
        Assert.Equal(10, final.Timeline.Count);
        Assert.NotNull(final.Processing);
        Assert.NotNull(final.QualityCheck);
        Assert.NotNull(final.Storage!.DispatchedAt);

        // Anyone can look it up by id, with no login.
        var trace = await _factory.CreateClient().GetAsync($"/api/trace/{id}");
        Assert.Equal(HttpStatusCode.OK, trace.StatusCode);
        var raw = await trace.Content.ReadAsStringAsync();
        Assert.Contains("\"status\":\"Delivered\"", raw);
        Assert.DoesNotContain("Pat Producer", raw);
        Assert.DoesNotContain("Ines Inspector", raw);
        Assert.DoesNotContain("Will Warehouse", raw);
        Assert.DoesNotContain("Clean cup", raw);
    }

    // ---------- rules enforced over HTTP ----------

    [Fact]
    public async Task Skipping_a_stage_is_a_409()
    {
        var producer = await _factory.ClientForAsync("producer1");
        var warehouse = await _factory.ClientForAsync("warehouse1");
        var batch = await RegisterAsync(producer);

        // Harvested straight to received, packed, stored or exported.
        Assert.Equal(HttpStatusCode.Conflict, (await Step(warehouse, batch.BatchId, "receive")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Step(warehouse, batch.BatchId, "pack")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Step(warehouse, batch.BatchId, "store", new { locationName = "Cold Room A" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Step(warehouse, batch.BatchId, "export")).StatusCode);
    }

    [Fact]
    public async Task Moisture_out_of_range_blocks_transit_with_a_409_that_says_why()
    {
        var producer = await _factory.ClientForAsync("producer1");
        var batch = await RegisterAsync(producer);
        Assert.Equal(HttpStatusCode.OK, (await Step(producer, batch.BatchId, "processing", ValidProcessing(moisture: 14.2))).StatusCode);

        var response = await Step(producer, batch.BatchId, "transit");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = (await response.Content.ReadFromJsonAsync<ProblemDetails>())!;
        Assert.Contains("14.2", problem.Title);
        Assert.Equal(BatchStatus.Processed, (await ReadAsync(await producer.GetAsync($"/api/batches/{batch.BatchId}"))).Status);
    }

    [Fact]
    public async Task A_failed_batch_stays_failed()
    {
        var producer = await _factory.ClientForAsync("producer1");
        var inspector = await _factory.ClientForAsync("inspector1");
        var warehouse = await _factory.ClientForAsync("warehouse1");
        var batch = await RegisterAsync(producer);
        await Step(producer, batch.BatchId, "processing", ValidProcessing());
        await Step(producer, batch.BatchId, "transit");
        await Step(warehouse, batch.BatchId, "receive");
        await Step(inspector, batch.BatchId, "sorting");

        var failed = await Step(inspector, batch.BatchId, "inspection", new { result = "Failed", remarks = "Mould" });
        Assert.Equal(BatchStatus.Failed, (await ReadAsync(failed)).Status);

        // It cannot be overturned or moved on.
        Assert.Equal(HttpStatusCode.Conflict, (await Step(inspector, batch.BatchId, "inspection", new { result = "Passed" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Step(warehouse, batch.BatchId, "pack")).StatusCode);
    }

    [Fact]
    public async Task Failing_without_remarks_is_a_400_naming_the_field()
    {
        var producer = await _factory.ClientForAsync("producer1");
        var inspector = await _factory.ClientForAsync("inspector1");
        var warehouse = await _factory.ClientForAsync("warehouse1");
        var batch = await RegisterAsync(producer);
        await Step(producer, batch.BatchId, "processing", ValidProcessing());
        await Step(producer, batch.BatchId, "transit");
        await Step(warehouse, batch.BatchId, "receive");
        await Step(inspector, batch.BatchId, "sorting");

        var response = await Step(inspector, batch.BatchId, "inspection", new { result = "Failed" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>())!;
        Assert.Contains("Remarks", problem.Errors.Keys);
    }

    [Fact]
    public async Task Unknown_batch_is_a_404()
    {
        var inspector = await _factory.ClientForAsync("inspector1");
        Assert.Equal(HttpStatusCode.NotFound, (await Step(inspector, "BT-00000000-001", "sorting")).StatusCode);
    }

    [Fact]
    public async Task Invalid_registration_is_a_400_with_the_field_name()
    {
        var producer = await _factory.ClientForAsync("producer1");

        var response = await producer.PostAsJsonAsync("/api/batches", new
        {
            variety = "Arabica",
            quantity = 5,
            unit = "furlongs",
            originLocation = "Musanze",
            harvestDate = "2026-01-01",
            orderId = _factory.OrderId
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>())!;
        Assert.Contains("Unit", problem.Errors.Keys);
    }

    [Fact]
    public async Task Registration_with_missing_fields_or_an_unknown_variety_is_a_400()
    {
        var producer = await _factory.ClientForAsync("producer1");
        Assert.Equal(HttpStatusCode.BadRequest, (await producer.PostAsJsonAsync("/api/batches", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await producer.PostAsJsonAsync("/api/batches", new
        {
            variety = "Instant",
            quantity = 5,
            unit = "kg",
            originLocation = "Musanze",
            harvestDate = DaysAgo(1)
        })).StatusCode);
    }

    [Fact]
    public async Task Processing_with_bad_values_is_a_400_with_the_field_name()
    {
        var producer = await _factory.ClientForAsync("producer1");
        var batch = await RegisterAsync(producer);

        var response = await Step(producer, batch.BatchId, "processing", new
        {
            method = "Wet",
            startDate = DaysAgo(9),
            outputWeight = 480,
            moisturePercent = 150,
            facility = "Station"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>())!;
        Assert.Contains("MoisturePercent", problem.Errors.Keys);
    }

    [Fact]
    public async Task Unknown_status_filter_is_a_400()
    {
        var inspector = await _factory.ClientForAsync("inspector1");
        Assert.Equal(HttpStatusCode.BadRequest, (await inspector.GetAsync("/api/batches?status=Banana")).StatusCode);
    }

    [Fact]
    public async Task The_old_registered_and_dispatch_statuses_are_gone()
    {
        var inspector = await _factory.ClientForAsync("inspector1");
        var warehouse = await _factory.ClientForAsync("warehouse1");

        Assert.Equal(HttpStatusCode.BadRequest, (await inspector.GetAsync("/api/batches?status=Registered")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await warehouse.PostAsync("/api/batches/BT-00000000-001/dispatch", null)).StatusCode);
    }

    // ---------- who can do what ----------

    [Theory]
    // step, body is irrelevant: the role check happens before the body is read.
    [InlineData("producer1", "receive", HttpStatusCode.Forbidden)]
    [InlineData("producer1", "sorting", HttpStatusCode.Forbidden)]
    [InlineData("producer1", "inspection", HttpStatusCode.Forbidden)]
    [InlineData("producer1", "pack", HttpStatusCode.Forbidden)]
    [InlineData("producer1", "store", HttpStatusCode.Forbidden)]
    [InlineData("producer1", "export", HttpStatusCode.Forbidden)]
    [InlineData("producer1", "deliver", HttpStatusCode.Forbidden)]
    [InlineData("inspector1", "deliver", HttpStatusCode.Forbidden)]
    [InlineData("client1", "deliver", HttpStatusCode.Forbidden)]
    [InlineData("inspector1", "processing", HttpStatusCode.Forbidden)]
    [InlineData("inspector1", "transit", HttpStatusCode.Forbidden)]
    [InlineData("inspector1", "receive", HttpStatusCode.Forbidden)]
    [InlineData("inspector1", "pack", HttpStatusCode.Forbidden)]
    [InlineData("inspector1", "export", HttpStatusCode.Forbidden)]
    [InlineData("warehouse1", "processing", HttpStatusCode.Forbidden)]
    [InlineData("warehouse1", "sorting", HttpStatusCode.Forbidden)]
    [InlineData("warehouse1", "inspection", HttpStatusCode.Forbidden)]
    [InlineData("admin", "processing", HttpStatusCode.Forbidden)]
    [InlineData("admin", "receive", HttpStatusCode.Forbidden)]
    [InlineData("admin", "inspection", HttpStatusCode.Forbidden)]
    public async Task A_step_is_refused_for_the_wrong_role(string user, string step, HttpStatusCode expected)
    {
        var client = await _factory.ClientForAsync(user);
        Assert.Equal(expected, (await Step(client, "BT-00000000-001", step)).StatusCode);
    }

    [Fact]
    public async Task Only_producers_can_register_a_batch()
    {
        foreach (var user in new[] { "inspector1", "warehouse1", "admin" })
        {
            var client = await _factory.ClientForAsync(user);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/batches", ValidBatch())).StatusCode);
        }
    }

    [Fact]
    public async Task Another_producer_cannot_process_or_send_a_batch_and_it_looks_like_a_404()
    {
        var owner = await _factory.ClientForAsync("producer1");
        var stranger = await _factory.ClientForAsync("producer2");
        var batch = await RegisterAsync(owner);

        Assert.Equal(HttpStatusCode.NotFound, (await Step(stranger, batch.BatchId, "processing", ValidProcessing())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Step(stranger, batch.BatchId, "transit")).StatusCode);
    }

    [Fact]
    public async Task A_producer_cannot_read_another_producers_batch()
    {
        var owner = await _factory.ClientForAsync("producer1");
        var stranger = await _factory.ClientForAsync("producer2");
        var inspector = await _factory.ClientForAsync("inspector1");
        var batch = await RegisterAsync(owner);

        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/batches/{batch.BatchId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/batches/{batch.BatchId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await inspector.GetAsync($"/api/batches/{batch.BatchId}")).StatusCode);
    }

    [Fact]
    public async Task A_producers_list_only_contains_their_own_batches()
    {
        var owner = await _factory.ClientForAsync("producer1");
        var stranger = await _factory.ClientForAsync("producer2");
        var batch = await RegisterAsync(owner);

        var theirList = (await stranger.GetFromJsonAsync<PagedResult<BatchSummaryDto>>("/api/batches", Json.Options))!;
        var ownList = (await owner.GetFromJsonAsync<PagedResult<BatchSummaryDto>>("/api/batches?pageSize=100", Json.Options))!;

        Assert.DoesNotContain(theirList.Items, b => b.BatchId == batch.BatchId);
        Assert.Contains(ownList.Items, b => b.BatchId == batch.BatchId);
        Assert.All(ownList.Items, b => Assert.Equal(_factory.UserId("producer1"), b.ProducerId));
    }

    [Fact]
    public async Task Pagination_parameters_are_honoured_and_capped()
    {
        var producer = await _factory.ClientForAsync("producer1");
        for (var i = 0; i < 3; i++) await RegisterAsync(producer);

        var page = (await producer.GetFromJsonAsync<PagedResult<BatchSummaryDto>>("/api/batches?page=1&pageSize=2", Json.Options))!;
        Assert.Equal(2, page.Items.Count);
        Assert.True(page.TotalCount >= 3);

        var capped = (await producer.GetFromJsonAsync<PagedResult<BatchSummaryDto>>("/api/batches?pageSize=100000", Json.Options))!;
        Assert.Equal(100, capped.PageSize);
    }

    [Fact]
    public async Task Locations_are_listed_for_signed_in_users()
    {
        var warehouse = await _factory.ClientForAsync("warehouse1");
        var locations = (await warehouse.GetFromJsonAsync<List<LocationDto>>("/api/locations", Json.Options))!;
        Assert.Contains(locations, l => l.LocationName == "Cold Room A");
    }

    // ---------- public trace ----------

    [Fact]
    public async Task Trace_of_an_unknown_batch_is_a_404_without_logging_in()
    {
        var response = await _factory.CreateClient().GetAsync("/api/trace/BT-00000000-999");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Enums_are_sent_as_names_not_numbers()
    {
        var producer = await _factory.ClientForAsync("producer1");
        var batch = await RegisterAsync(producer);

        var raw = await (await producer.GetAsync($"/api/batches/{batch.BatchId}")).Content.ReadAsStringAsync();

        using var doc = JsonDocument.Parse(raw);
        Assert.Equal("Harvested", doc.RootElement.GetProperty("status").GetString());
        Assert.Equal("Arabica", doc.RootElement.GetProperty("variety").GetString());
    }
}
