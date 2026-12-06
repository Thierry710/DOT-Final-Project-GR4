using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using TraceLinq.Api.DTOs;
using TraceLinq.Api.Services;
using TraceLinq.Data;
using TraceLinq.Data.Models;

namespace TraceLinq.Tests;

/// <summary>A clock that always says the same day, so batch IDs and date rules are predictable.</summary>
public class FixedTimeProvider : TimeProvider
{
    private readonly DateTimeOffset _now;
    public FixedTimeProvider(DateTimeOffset now) => _now = now;
    public override DateTimeOffset GetUtcNow() => _now;
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}

public class BatchServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 23, 10, 0, 0, TimeSpan.Zero);

    private readonly AppDbContext _db;
    private readonly BatchService _service;
    private readonly User _producer = new() { Username = "prod", FullName = "Pat Producer", PasswordHash = "x", Role = UserRole.Producer };
    private readonly User _otherProducer = new() { Username = "prod2", FullName = "Other Producer", PasswordHash = "x", Role = UserRole.Producer };
    private readonly User _inspector = new() { Username = "insp", FullName = "Ines Inspector", PasswordHash = "x", Role = UserRole.Inspector };
    private readonly User _warehouse = new() { Username = "wh", FullName = "Will Warehouse", PasswordHash = "x", Role = UserRole.Warehouse };
    private readonly User _admin = new() { Username = "adm", FullName = "Ada Admin", PasswordHash = "x", Role = UserRole.Admin };
    private readonly User _client = new() { Username = "cli", FullName = "Cleo Client", PasswordHash = "x", Role = UserRole.Client };
    private readonly Order _order;

    public BatchServiceTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        _db = new AppDbContext(options);
        _db.Users.AddRange(_producer, _otherProducer, _inspector, _warehouse, _admin, _client);
        _db.Locations.Add(new Location { LocationName = "Cold Room A" });
        _db.SaveChanges();
        _order = new Order { ClientId = _client.UserId, Variety = CoffeeVariety.Arabica, Quantity = 500, Unit = "kg", RequestedDate = new DateOnly(2026, 12, 20) };
        _db.Orders.Add(_order);
        _db.SaveChanges();

        _service = new BatchService(_db, new FixedTimeProvider(Now), NullLogger<BatchService>.Instance);
    }

    // ---------- helpers: walk a batch up to a given status through the service ----------

    private RegisterBatchRequest ValidRegister() => new()
    {
        Variety = CoffeeVariety.Arabica,
        Quantity = 500,
        Unit = "kg",
        OriginLocation = "Musanze Washing Station",
        HarvestDate = new DateOnly(2026, 11, 1),
        OrderId = _order.OrderId
    };

    private static ProcessBatchRequest ValidProcessing(decimal moisture = 11.5m) => new()
    {
        Method = ProcessingMethod.Wet,
        StartDate = new DateOnly(2026, 11, 2),
        EndDate = new DateOnly(2026, 11, 10),
        OutputWeight = 480m,
        MoisturePercent = moisture,
        Facility = "Musanze Washing Station"
    };

    private static T Ok<T>(ServiceResult<T> r)
    {
        Assert.True(r.IsSuccess, r.Error);
        return r.Value!;
    }

    private async Task<string> HarvestedAsync(User? by = null) =>
        Ok(await _service.RegisterAsync((by ?? _producer).UserId, ValidRegister())).BatchId;

    private async Task<string> ProcessedAsync(decimal moisture = 11.5m)
    {
        var id = await HarvestedAsync();
        Ok(await _service.ProcessAsync(id, _producer.UserId, ValidProcessing(moisture)));
        return id;
    }

    private async Task<string> InTransitAsync()
    {
        var id = await ProcessedAsync();
        Ok(await _service.StartTransitAsync(id, _producer.UserId, UserRole.Producer));
        return id;
    }

    private async Task<string> ReceivedAsync()
    {
        var id = await InTransitAsync();
        Ok(await _service.ReceiveAsync(id, _warehouse.UserId));
        return id;
    }

    private async Task<string> SortingAsync()
    {
        var id = await ReceivedAsync();
        Ok(await _service.StartSortingAsync(id, _inspector.UserId));
        return id;
    }

    private async Task<string> PassedAsync()
    {
        var id = await SortingAsync();
        Ok(await _service.InspectAsync(id, _inspector.UserId, new InspectBatchRequest { Result = QualityResult.Passed }));
        return id;
    }

    private async Task<string> PackedAsync()
    {
        var id = await PassedAsync();
        Ok(await _service.PackAsync(id, _warehouse.UserId));
        return id;
    }

    private async Task<string> StoredAsync()
    {
        var id = await PackedAsync();
        Ok(await _service.StoreAsync(id, _warehouse.UserId, new StoreBatchRequest { LocationName = "Cold Room A" }));
        return id;
    }

    private BatchStatus StatusOf(string id) => _db.Batches.AsNoTracking().Single(b => b.BatchId == id).Status;

    // ---------- register ----------

    [Fact]
    public async Task Register_creates_a_Harvested_batch_with_a_dated_id_and_the_first_stage_event()
    {
        var result = await _service.RegisterAsync(_producer.UserId, ValidRegister());

        var batch = Ok(result);
        Assert.Equal("BT-20261123-001", batch.BatchId);
        Assert.Equal(BatchStatus.Harvested, batch.Status);
        Assert.Equal("Pat Producer", batch.ProducerName);
        var first = Assert.Single(batch.Timeline);
        Assert.Equal(BatchStatus.Harvested, first.Status);
        Assert.Equal("Pat Producer", first.UserName);
        Assert.Equal(Now.DateTime, first.OccurredAt);
    }

    [Fact]
    public async Task Register_numbers_batches_in_sequence_within_a_day()
    {
        await HarvestedAsync();
        Assert.Equal("BT-20261123-002", await HarvestedAsync());
    }

    [Fact]
    public async Task Register_can_link_an_existing_order()
    {
        Assert.Equal(_order.OrderId, Ok(await _service.RegisterAsync(_producer.UserId, ValidRegister())).OrderId);
    }

    [Fact]
    public async Task Register_requires_an_order()
    {
        var request = ValidRegister();
        request.OrderId = null;

        var result = await _service.RegisterAsync(_producer.UserId, request);

        Assert.Equal("OrderId", result.Field);
        Assert.Empty(_db.Batches);
    }

    [Fact]
    public async Task Register_refuses_an_order_that_does_not_exist()
    {
        var request = ValidRegister();
        request.OrderId = 999;

        var result = await _service.RegisterAsync(_producer.UserId, request);

        Assert.Equal(ErrorKind.Invalid, result.Kind);
        Assert.Equal("OrderId", result.Field);
        Assert.Empty(_db.Batches);
    }

    [Fact]
    public async Task Register_trims_the_origin()
    {
        var request = ValidRegister();
        request.OriginLocation = "  Musanze  ";
        Assert.Equal("Musanze", Ok(await _service.RegisterAsync(_producer.UserId, request)).OriginLocation);
    }

    [Theory]
    [InlineData(0, "kg", "2026-11-20", "Quantity")]
    [InlineData(-5, "kg", "2026-11-20", "Quantity")]
    [InlineData(1.234, "kg", "2026-11-20", "Quantity")]
    [InlineData(10, "furlongs", "2026-11-20", "Unit")]
    [InlineData(10, "kg", "2026-11-24", "HarvestDate")]
    public async Task Register_rejects_invalid_values_and_names_the_field(
        double quantity, string unit, string date, string field)
    {
        var request = ValidRegister();
        request.Quantity = (decimal)quantity;
        request.Unit = unit;
        request.HarvestDate = DateOnly.Parse(date);

        var result = await _service.RegisterAsync(_producer.UserId, request);

        Assert.Equal(ErrorKind.Invalid, result.Kind);
        Assert.Equal(field, result.Field);
        Assert.Empty(_db.Batches);
    }

    [Fact]
    public async Task Register_rejects_a_missing_or_unknown_variety_and_a_blank_origin()
    {
        var noVariety = ValidRegister();
        noVariety.Variety = null;
        var badVariety = ValidRegister();
        badVariety.Variety = (CoffeeVariety)99;
        var blankOrigin = ValidRegister();
        blankOrigin.OriginLocation = "   ";

        Assert.Equal("Variety", (await _service.RegisterAsync(_producer.UserId, noVariety)).Field);
        Assert.Equal("Variety", (await _service.RegisterAsync(_producer.UserId, badVariety)).Field);
        Assert.Equal("OriginLocation", (await _service.RegisterAsync(_producer.UserId, blankOrigin)).Field);
    }

    // ---------- processing ----------

    [Fact]
    public async Task Process_records_the_processing_and_moves_to_Processed()
    {
        var id = await HarvestedAsync();

        var batch = Ok(await _service.ProcessAsync(id, _producer.UserId, ValidProcessing()));

        Assert.Equal(BatchStatus.Processed, batch.Status);
        Assert.Equal(ProcessingMethod.Wet, batch.Processing!.Method);
        Assert.Equal(11.5m, batch.Processing.MoisturePercent);
        Assert.Equal(new[] { BatchStatus.Harvested, BatchStatus.Processed }, batch.Timeline.Select(e => e.Status));
    }

    [Fact]
    public async Task Process_by_a_different_producer_looks_like_the_batch_does_not_exist()
    {
        var id = await HarvestedAsync(_producer);

        var result = await _service.ProcessAsync(id, _otherProducer.UserId, ValidProcessing());

        Assert.Equal(ErrorKind.NotFound, result.Kind);
        Assert.Equal(BatchStatus.Harvested, StatusOf(id));
        Assert.Empty(_db.ProcessingRecords);
    }

    [Fact]
    public async Task Process_twice_is_refused()
    {
        var id = await ProcessedAsync();
        var again = await _service.ProcessAsync(id, _producer.UserId, ValidProcessing());
        Assert.Equal(ErrorKind.Conflict, again.Kind);
        Assert.Single(_db.ProcessingRecords);
    }

    [Theory]
    [InlineData("2026-10-31", null, null, 480, 11.5, "Wet", "StartDate")]
    [InlineData("2026-11-02", "2026-11-01", null, 480, 11.5, "Wet", "EndDate")]
    [InlineData("2026-11-02", null, null, 0, 11.5, "Wet", "OutputWeight")]
    [InlineData("2026-11-02", null, null, 480, 101, "Wet", "MoisturePercent")]
    [InlineData("2026-11-02", null, "  ", 480, 11.5, "Wet", "Facility")]
    public async Task Process_rejects_invalid_values_and_names_the_field(
        string start, string? end, string? facility, double weight, double moisture, string method, string field)
    {
        var id = await HarvestedAsync();
        var request = ValidProcessing();
        request.StartDate = DateOnly.Parse(start);
        request.EndDate = end is null ? null : DateOnly.Parse(end);
        request.Facility = facility ?? request.Facility;
        request.OutputWeight = (decimal)weight;
        request.MoisturePercent = (decimal)moisture;
        request.Method = Enum.Parse<ProcessingMethod>(method);

        var result = await _service.ProcessAsync(id, _producer.UserId, request);

        Assert.Equal(ErrorKind.Invalid, result.Kind);
        Assert.Equal(field, result.Field);
        Assert.Equal(BatchStatus.Harvested, StatusOf(id));
        Assert.Empty(_db.ProcessingRecords);
    }

    [Fact]
    public async Task Process_rejects_a_missing_method()
    {
        var id = await HarvestedAsync();
        var request = ValidProcessing();
        request.Method = null;
        Assert.Equal("Method", (await _service.ProcessAsync(id, _producer.UserId, request)).Field);
    }

    // ---------- transit and the moisture gate ----------

    [Fact]
    public async Task Transit_is_allowed_for_the_owning_producer_and_for_warehouse_staff()
    {
        var byProducer = await ProcessedAsync();
        var byWarehouse = await ProcessedAsync();

        Assert.Equal(BatchStatus.InTransit, Ok(await _service.StartTransitAsync(byProducer, _producer.UserId, UserRole.Producer)).Status);
        Assert.Equal(BatchStatus.InTransit, Ok(await _service.StartTransitAsync(byWarehouse, _warehouse.UserId, UserRole.Warehouse)).Status);
    }

    [Fact]
    public async Task Transit_by_another_producer_looks_like_the_batch_does_not_exist()
    {
        var id = await ProcessedAsync();
        var result = await _service.StartTransitAsync(id, _otherProducer.UserId, UserRole.Producer);
        Assert.Equal(ErrorKind.NotFound, result.Kind);
    }

    [Theory]
    [InlineData("8.9")]
    [InlineData("12.6")]
    [InlineData("30")]
    public async Task Transit_is_refused_when_moisture_is_out_of_range(string moisture)
    {
        var id = await ProcessedAsync(decimal.Parse(moisture, System.Globalization.CultureInfo.InvariantCulture));

        var result = await _service.StartTransitAsync(id, _producer.UserId, UserRole.Producer);

        Assert.Equal(ErrorKind.Conflict, result.Kind);
        Assert.Contains("moisture", result.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(BatchStatus.Processed, StatusOf(id));
        // No StageEvent for a move that did not happen.
        Assert.DoesNotContain(_db.StageEvents, e => e.BatchId == id && e.Status == BatchStatus.InTransit);
    }

    [Theory]
    [InlineData("9.0")]
    [InlineData("12.5")]
    public async Task Transit_is_allowed_at_both_ends_of_the_moisture_range(string moisture)
    {
        var id = await ProcessedAsync(decimal.Parse(moisture, System.Globalization.CultureInfo.InvariantCulture));
        Assert.True((await _service.StartTransitAsync(id, _producer.UserId, UserRole.Producer)).IsSuccess);
    }

    [Fact]
    public async Task Transit_is_refused_before_processing_has_been_recorded()
    {
        var id = await HarvestedAsync();
        var result = await _service.StartTransitAsync(id, _producer.UserId, UserRole.Producer);
        Assert.Equal(ErrorKind.Conflict, result.Kind);
    }

    // ---------- receive, sorting, inspection ----------

    [Fact]
    public async Task Receive_moves_an_in_transit_batch_to_Received()
    {
        var id = await InTransitAsync();
        var batch = Ok(await _service.ReceiveAsync(id, _warehouse.UserId));
        Assert.Equal(BatchStatus.Received, batch.Status);
        Assert.Equal("Will Warehouse", batch.Timeline.Last().UserName);
    }

    [Fact]
    public async Task Receive_refuses_a_batch_that_is_not_in_transit()
    {
        var id = await ProcessedAsync();
        Assert.Equal(ErrorKind.Conflict, (await _service.ReceiveAsync(id, _warehouse.UserId)).Kind);
    }

    [Fact]
    public async Task Sorting_starts_from_Received_only()
    {
        var early = await InTransitAsync();
        var ready = await ReceivedAsync();

        Assert.Equal(ErrorKind.Conflict, (await _service.StartSortingAsync(early, _inspector.UserId)).Kind);
        Assert.Equal(BatchStatus.Sorting, Ok(await _service.StartSortingAsync(ready, _inspector.UserId)).Status);
    }

    [Fact]
    public async Task Inspect_records_a_trimmed_grade_and_refuses_one_that_is_too_long()
    {
        var id = await SortingAsync();

        var tooLong = await _service.InspectAsync(id, _inspector.UserId,
            new InspectBatchRequest { Result = QualityResult.Passed, Grade = "AAAAAAAAAAA" });
        Assert.Equal("Grade", tooLong.Field);
        Assert.Equal(BatchStatus.Sorting, StatusOf(id));

        var batch = Ok(await _service.InspectAsync(id, _inspector.UserId,
            new InspectBatchRequest { Result = QualityResult.Passed, Grade = "  AA " }));
        Assert.Equal("AA", batch.QualityCheck!.Grade);
    }

    [Fact]
    public async Task Inspect_pass_moves_the_batch_to_Passed_and_records_the_check()
    {
        var id = await SortingAsync();

        var batch = Ok(await _service.InspectAsync(id, _inspector.UserId,
            new InspectBatchRequest { Result = QualityResult.Passed, Remarks = "Clean cup" }));

        Assert.Equal(BatchStatus.Passed, batch.Status);
        Assert.Equal("Ines Inspector", batch.QualityCheck!.InspectorName);
        Assert.Equal("Clean cup", batch.QualityCheck.Remarks);
        // Registration itself is logged, but a passing inspection is not (only a failed one is).
        Assert.DoesNotContain(_db.AuditLogs.Where(a => a.BatchId == id), a => a.Action.Contains("nspect"));
    }

    [Fact]
    public async Task Inspect_fail_requires_remarks()
    {
        var id = await SortingAsync();

        var result = await _service.InspectAsync(id, _inspector.UserId,
            new InspectBatchRequest { Result = QualityResult.Failed, Remarks = "  " });

        Assert.Equal(ErrorKind.Invalid, result.Kind);
        Assert.Equal("Remarks", result.Field);
        Assert.Equal(BatchStatus.Sorting, StatusOf(id));
    }

    [Fact]
    public async Task Inspect_fail_is_terminal_and_audit_logged()
    {
        var id = await SortingAsync();

        var batch = Ok(await _service.InspectAsync(id, _inspector.UserId,
            new InspectBatchRequest { Result = QualityResult.Failed, Remarks = "Mould found" }));

        Assert.Equal(BatchStatus.Failed, batch.Status);
        Assert.Equal("Mould found", batch.QualityCheck!.Remarks);
        Assert.Equal(BatchStatus.Failed, batch.Timeline.Last().Status);
        Assert.Single(_db.AuditLogs, a => a.BatchId == id && a.UserId == _inspector.UserId && a.Action.Contains("Failed"));

        // Nothing can move it on: packing, storing and exporting are all refused.
        Assert.Equal(ErrorKind.Conflict, (await _service.PackAsync(id, _warehouse.UserId)).Kind);
        Assert.Equal(ErrorKind.Conflict, (await _service.StoreAsync(id, _warehouse.UserId, new StoreBatchRequest { LocationName = "Cold Room A" })).Kind);
        Assert.Equal(ErrorKind.Conflict, (await _service.ExportAsync(id, _warehouse.UserId)).Kind);
        Assert.Equal(BatchStatus.Failed, StatusOf(id));
    }

    [Fact]
    public async Task Inspect_before_sorting_has_started_is_refused()
    {
        var id = await ReceivedAsync();

        var result = await _service.InspectAsync(id, _inspector.UserId, new InspectBatchRequest { Result = QualityResult.Passed });

        Assert.Equal(ErrorKind.Conflict, result.Kind);
        Assert.Empty(_db.QualityChecks);
    }

    [Fact]
    public async Task Inspect_twice_is_refused_and_a_decision_cannot_be_changed()
    {
        var id = await PassedAsync();

        var again = await _service.InspectAsync(id, _inspector.UserId,
            new InspectBatchRequest { Result = QualityResult.Failed, Remarks = "changed my mind" });

        Assert.Equal(ErrorKind.Conflict, again.Kind);
        Assert.Equal(BatchStatus.Passed, StatusOf(id));
    }

    [Fact]
    public async Task Inspect_requires_a_result_and_unknown_batches_are_not_found()
    {
        var id = await SortingAsync();

        Assert.Equal("Result", (await _service.InspectAsync(id, _inspector.UserId, new InspectBatchRequest())).Field);
        Assert.Equal(ErrorKind.NotFound, (await _service.InspectAsync("BT-00000000-001", _inspector.UserId,
            new InspectBatchRequest { Result = QualityResult.Passed })).Kind);
    }

    // ---------- pack, store, export ----------

    [Fact]
    public async Task Pack_needs_a_passed_batch()
    {
        var sorting = await SortingAsync();
        var passed = await PassedAsync();

        Assert.Equal(ErrorKind.Conflict, (await _service.PackAsync(sorting, _warehouse.UserId)).Kind);
        Assert.Equal(BatchStatus.Packed, Ok(await _service.PackAsync(passed, _warehouse.UserId)).Status);
    }

    [Fact]
    public async Task Store_needs_a_packed_batch_and_a_known_location()
    {
        var passed = await PassedAsync();
        var packed = await PackedAsync();

        Assert.Equal(ErrorKind.Conflict,
            (await _service.StoreAsync(passed, _warehouse.UserId, new StoreBatchRequest { LocationName = "Cold Room A" })).Kind);

        var bad = await _service.StoreAsync(packed, _warehouse.UserId, new StoreBatchRequest { LocationName = "The Moon" });
        Assert.Equal(ErrorKind.Invalid, bad.Kind);
        Assert.Equal("LocationName", bad.Field);
        Assert.Equal(BatchStatus.Packed, StatusOf(packed));
        Assert.Empty(_db.WarehouseStorages);
    }

    [Fact]
    public async Task Store_records_the_location_operator_and_time()
    {
        var id = await PackedAsync();

        var batch = Ok(await _service.StoreAsync(id, _warehouse.UserId, new StoreBatchRequest { LocationName = "Cold Room A" }));

        Assert.Equal(BatchStatus.Stored, batch.Status);
        Assert.Equal("Cold Room A", batch.Storage!.StorageLocation);
        Assert.Equal("Will Warehouse", batch.Storage.OperatorName);
        Assert.Equal(Now.DateTime, batch.Storage.StoredAt);
        Assert.Null(batch.Storage.DispatchedAt);
    }

    [Fact]
    public async Task Store_twice_is_refused()
    {
        var id = await StoredAsync();
        var again = await _service.StoreAsync(id, _warehouse.UserId, new StoreBatchRequest { LocationName = "Cold Room A" });
        Assert.Equal(ErrorKind.Conflict, again.Kind);
    }

    [Fact]
    public async Task Export_needs_a_stored_batch_and_closes_the_storage_record()
    {
        var packed = await PackedAsync();
        var stored = await StoredAsync();

        Assert.Equal(ErrorKind.Conflict, (await _service.ExportAsync(packed, _warehouse.UserId)).Kind);

        var batch = Ok(await _service.ExportAsync(stored, _admin.UserId));
        Assert.Equal(BatchStatus.Exported, batch.Status);
        Assert.Equal(Now.DateTime, batch.Storage!.DispatchedAt);
        Assert.Equal("Ada Admin", batch.Timeline.Last().UserName);

        Assert.Equal(ErrorKind.Conflict, (await _service.ExportAsync(stored, _admin.UserId)).Kind);
    }

    // ---------- the whole chain ----------

    [Fact]
    public async Task Deliver_needs_an_exported_batch_is_final_and_completes_the_order()
    {
        var stored = await StoredAsync();
        Assert.Equal(ErrorKind.Conflict, (await _service.DeliverAsync(stored, _warehouse.UserId)).Kind);
        Assert.Equal(BatchStatus.Stored, StatusOf(stored));

        Ok(await _service.ExportAsync(stored, _warehouse.UserId));
        Assert.Equal(OrderStatus.Fulfilling, _db.Orders.AsNoTracking().Single().Status);

        var batch = Ok(await _service.DeliverAsync(stored, _warehouse.UserId));

        Assert.Equal(BatchStatus.Delivered, batch.Status);
        Assert.Equal("Will Warehouse", batch.Timeline.Last().UserName);
        // Every batch of the order is delivered, so the order is complete.
        Assert.Equal(OrderStatus.Completed, _db.Orders.AsNoTracking().Single().Status);

        // Delivered is final.
        Assert.Equal(ErrorKind.Conflict, (await _service.DeliverAsync(stored, _warehouse.UserId)).Kind);
        Assert.Equal(ErrorKind.NotFound, (await _service.DeliverAsync("BT-00000000-001", _warehouse.UserId)).Kind);
    }

    [Fact]
    public async Task A_batch_walks_the_whole_chain_and_every_step_leaves_one_stage_event()
    {
        var id = await StoredAsync();
        Ok(await _service.ExportAsync(id, _warehouse.UserId));
        Ok(await _service.DeliverAsync(id, _admin.UserId));

        var batch = Ok(await _service.GetAsync(id, _producer.UserId, UserRole.Producer));

        Assert.Equal(new[]
        {
            BatchStatus.Harvested, BatchStatus.Processed, BatchStatus.InTransit, BatchStatus.Received,
            BatchStatus.Sorting, BatchStatus.Passed, BatchStatus.Packed, BatchStatus.Stored, BatchStatus.Exported,
            BatchStatus.Delivered
        }, batch.Timeline.Select(e => e.Status));
        Assert.Equal(10, _db.StageEvents.Count(e => e.BatchId == id));
    }

    [Fact]
    public async Task A_step_that_is_refused_never_leaves_a_stage_event_behind()
    {
        var id = await HarvestedAsync();
        await _service.ReceiveAsync(id, _warehouse.UserId);
        await _service.PackAsync(id, _warehouse.UserId);
        await _service.ExportAsync(id, _warehouse.UserId);

        Assert.Single(_db.StageEvents.Where(e => e.BatchId == id));
    }

    // ---------- reading ----------

    [Fact]
    public async Task Producer_cannot_see_another_producers_batch()
    {
        var id = await HarvestedAsync(_producer);

        Assert.True((await _service.GetAsync(id, _producer.UserId, UserRole.Producer)).IsSuccess);
        Assert.Equal(ErrorKind.NotFound, (await _service.GetAsync(id, _otherProducer.UserId, UserRole.Producer)).Kind);
        Assert.True((await _service.GetAsync(id, _inspector.UserId, UserRole.Inspector)).IsSuccess);
    }

    [Fact]
    public async Task List_is_scoped_for_producers_but_not_for_staff()
    {
        await HarvestedAsync(_producer);
        await HarvestedAsync(_otherProducer);

        var asProducer = await _service.ListAsync(_producer.UserId, UserRole.Producer, null, 1, 20);
        var asInspector = await _service.ListAsync(_inspector.UserId, UserRole.Inspector, null, 1, 20);

        Assert.Equal(1, asProducer.TotalCount);
        Assert.All(asProducer.Items, b => Assert.Equal(_producer.UserId, b.ProducerId));
        Assert.Equal(2, asInspector.TotalCount);
    }

    [Fact]
    public async Task List_pages_and_filters_by_status()
    {
        for (var i = 0; i < 3; i++) await HarvestedAsync();
        await ProcessedAsync();

        var firstPage = await _service.ListAsync(_inspector.UserId, UserRole.Inspector, null, 1, 3);
        var secondPage = await _service.ListAsync(_inspector.UserId, UserRole.Inspector, null, 2, 3);
        var processedOnly = await _service.ListAsync(_inspector.UserId, UserRole.Inspector, BatchStatus.Processed, 1, 20);

        Assert.Equal(4, firstPage.TotalCount);
        Assert.Equal(3, firstPage.Items.Count);
        Assert.Single(secondPage.Items);
        Assert.Equal(1, processedOnly.TotalCount);
    }

    [Fact]
    public async Task List_caps_the_page_size()
    {
        var page = await _service.ListAsync(_inspector.UserId, UserRole.Inspector, null, 0, 100_000);
        Assert.Equal(1, page.Page);
        Assert.Equal(BatchService.MaxPageSize, page.PageSize);
    }

    [Fact]
    public async Task Trace_returns_only_the_stage_and_timeline_nothing_operational()
    {
        var id = await SortingAsync();
        Ok(await _service.InspectAsync(id, _inspector.UserId,
            new InspectBatchRequest { Result = QualityResult.Failed, Remarks = "Internal: mould on lot 4" }));

        var trace = await _service.TraceAsync(id);

        Assert.NotNull(trace);
        Assert.Equal(BatchStatus.Failed, trace!.Status);
        Assert.Equal(6, trace.Timeline.Count);
        Assert.Equal(BatchStatus.Failed, trace.Timeline.Last().Status);

        // Nothing in the public shape can carry a person's name, the inspector's remarks, or any
        // other operational detail (quantity, origin, harvest date, quality result, storage).
        var json = System.Text.Json.JsonSerializer.Serialize(trace);
        Assert.DoesNotContain("Pat Producer", json);
        Assert.DoesNotContain("Ines Inspector", json);
        Assert.DoesNotContain("Will Warehouse", json);
        Assert.DoesNotContain("mould", json);

        Assert.Null(await _service.TraceAsync("BT-00000000-999"));
    }

    [Fact]
    public async Task Trace_does_not_expose_the_storage_location()
    {
        var id = await StoredAsync();
        var json = System.Text.Json.JsonSerializer.Serialize(await _service.TraceAsync(id));
        Assert.DoesNotContain("Cold Room A", json);
    }
}
