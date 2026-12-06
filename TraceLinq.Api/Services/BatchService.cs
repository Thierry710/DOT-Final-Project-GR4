using Microsoft.EntityFrameworkCore;
using TraceLinq.Api.DTOs;
using TraceLinq.Data;
using TraceLinq.Data.Models;

namespace TraceLinq.Api.Services;

public interface IBatchService
{
    Task<ServiceResult<BatchDetailDto>> RegisterAsync(int producerId, RegisterBatchRequest request, CancellationToken ct = default);
    Task<PagedResult<BatchSummaryDto>> ListAsync(int userId, UserRole role, BatchStatus? status, int page, int pageSize, CancellationToken ct = default);
    Task<ServiceResult<BatchDetailDto>> GetAsync(string batchId, int userId, UserRole role, CancellationToken ct = default);

    /// <summary>Harvested to Processed. Only the producer who owns the batch.</summary>
    Task<ServiceResult<BatchDetailDto>> ProcessAsync(string batchId, int producerId, ProcessBatchRequest request, CancellationToken ct = default);

    /// <summary>Processed to InTransit. The owning producer or warehouse staff; blocked if moisture is out of range.</summary>
    Task<ServiceResult<BatchDetailDto>> StartTransitAsync(string batchId, int userId, UserRole role, CancellationToken ct = default);

    /// <summary>InTransit to Received.</summary>
    Task<ServiceResult<BatchDetailDto>> ReceiveAsync(string batchId, int operatorId, CancellationToken ct = default);

    /// <summary>Received to Sorting.</summary>
    Task<ServiceResult<BatchDetailDto>> StartSortingAsync(string batchId, int inspectorId, CancellationToken ct = default);

    /// <summary>Sorting to Passed or Failed, recording the quality check.</summary>
    Task<ServiceResult<BatchDetailDto>> InspectAsync(string batchId, int inspectorId, InspectBatchRequest request, CancellationToken ct = default);

    /// <summary>Passed to Packed.</summary>
    Task<ServiceResult<BatchDetailDto>> PackAsync(string batchId, int operatorId, CancellationToken ct = default);

    /// <summary>Packed to Stored, recording the storage location.</summary>
    Task<ServiceResult<BatchDetailDto>> StoreAsync(string batchId, int operatorId, StoreBatchRequest request, CancellationToken ct = default);

    /// <summary>Stored to Exported.</summary>
    Task<ServiceResult<BatchDetailDto>> ExportAsync(string batchId, int userId, CancellationToken ct = default);

    /// <summary>Exported to Delivered, confirmed by staff. (A client confirms through the orders endpoint instead.)</summary>
    Task<ServiceResult<BatchDetailDto>> DeliverAsync(string batchId, int userId, CancellationToken ct = default);

    Task<PublicTraceDto?> TraceAsync(string batchId, CancellationToken ct = default);
    Task<IReadOnlyList<LocationDto>> GetLocationsAsync(CancellationToken ct = default);
}

/// <summary>
/// The batch lifecycle and lookups. Business rules live in <see cref="BatchRules"/> and
/// <see cref="BatchWorkflow"/>; this class applies them and writes a <see cref="StageEvent"/>
/// for every status change.
/// </summary>
public class BatchService : IBatchService
{
    public const int MaxPageSize = 100;

    // How many times to retry if another producer took the same batch ID at the same moment.
    private const int MaxIdAttempts = 5;

    private readonly AppDbContext _db;
    private readonly TimeProvider _time;
    private readonly ILogger<BatchService> _logger;

    public BatchService(AppDbContext db, TimeProvider time, ILogger<BatchService> logger)
    {
        _db = db;
        _time = time;
        _logger = logger;
    }

    private DateTime Now => _time.GetUtcNow().DateTime;
    private DateOnly Today => DateOnly.FromDateTime(Now);

    // ---------- Register ----------

    public async Task<ServiceResult<BatchDetailDto>> RegisterAsync(
        int producerId, RegisterBatchRequest request, CancellationToken ct = default)
    {
        var origin = request.OriginLocation?.Trim();

        if (request.Variety is null || !Enum.IsDefined(request.Variety.Value))
            return Fail(ErrorKind.Invalid, "Please choose a coffee variety.", "Variety");
        if (string.IsNullOrEmpty(origin))
            return Fail(ErrorKind.Invalid, "Origin location is required.", "OriginLocation");
        if (origin.Length > 150)
            return Fail(ErrorKind.Invalid, "Origin location cannot be longer than 150 characters.", "OriginLocation");

        var quantityError = BatchRules.CheckQuantity(request.Quantity);
        if (quantityError != null)
            return Fail(ErrorKind.Invalid, quantityError, "Quantity");

        if (!BatchRules.IsValidUnit(request.Unit))
            return Fail(ErrorKind.Invalid, "Please choose a unit from the list.", "Unit");

        var dateError = BatchRules.CheckHarvestDate(request.HarvestDate, Today);
        if (dateError != null)
            return Fail(ErrorKind.Invalid, dateError, "HarvestDate");

        var orderStatus = request.OrderId is null
            ? null
            : await _db.Orders.Where(o => o.OrderId == request.OrderId).Select(o => (OrderStatus?)o.Status).FirstOrDefaultAsync(ct);
        if (orderStatus is null)
            return Fail(ErrorKind.Invalid, "That order does not exist.", "OrderId");
        if (!OrderWorkflow.AcceptsBatches(orderStatus.Value))
            return Fail(ErrorKind.Invalid, "That order is " + orderStatus + " and cannot take new batches.", "OrderId");

        for (var attempt = 1; attempt <= MaxIdAttempts; attempt++)
        {
            var batchId = await BatchIdGenerator.NextIdAsync(_db, Today);

            _db.Batches.Add(new Batch
            {
                BatchId = batchId,
                Variety = request.Variety.Value,
                Quantity = request.Quantity!.Value,
                Unit = request.Unit!,
                OriginLocation = origin,
                HarvestDate = request.HarvestDate!.Value,
                ProducerId = producerId,
                OrderId = request.OrderId!.Value,
                Status = BatchStatus.Harvested,
                CreatedAt = Now
            });
            AddStageEvent(batchId, BatchStatus.Harvested, producerId);
            _db.AuditLogs.Add(new AuditLog
            {
                UserId = producerId,
                Action = "Batch " + batchId + " registered for order " + request.OrderId.Value,
                BatchId = batchId,
                CreatedAt = Now
            });

            try
            {
                await _db.SaveChangesAsync(ct);
                await OrderStatusSync.RefreshAsync(_db, request.OrderId.Value, ct);
                return ServiceResult<BatchDetailDto>.Ok((await LoadDetailAsync(batchId, ct))!);
            }
            catch (DbUpdateException ex) when (BatchIdGenerator.IsDuplicateKey(ex))
            {
                _logger.LogWarning("Batch ID {BatchId} was taken, retrying (attempt {Attempt})", batchId, attempt);
                _db.ChangeTracker.Clear();
            }
        }

        return Fail(ErrorKind.Conflict, "Could not create a unique batch ID right now. Please try again.");
    }

    // ---------- Read ----------

    public async Task<PagedResult<BatchSummaryDto>> ListAsync(
        int userId, UserRole role, BatchStatus? status, int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var query = _db.Batches.AsNoTracking().AsQueryable();

        // A producer only ever sees their own batches.
        if (role == UserRole.Producer)
            query = query.Where(b => b.ProducerId == userId);
        if (status != null)
            query = query.Where(b => b.Status == status);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(b => b.CreatedAt).ThenByDescending(b => b.BatchId)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(b => new BatchSummaryDto(
                b.BatchId, b.Variety, b.Quantity, b.Unit, b.OriginLocation, b.HarvestDate,
                b.Status, b.ProducerId, b.Producer.FullName, b.OrderId, b.CreatedAt))
            .ToListAsync(ct);

        return new PagedResult<BatchSummaryDto>(items, page, pageSize, total);
    }

    public async Task<ServiceResult<BatchDetailDto>> GetAsync(
        string batchId, int userId, UserRole role, CancellationToken ct = default)
    {
        var dto = await LoadDetailAsync(batchId, ct);

        // Another producer's batch looks exactly like a batch that does not exist.
        if (dto is null || (role == UserRole.Producer && dto.ProducerId != userId))
            return Fail(ErrorKind.NotFound, "Batch not found.");

        return ServiceResult<BatchDetailDto>.Ok(dto);
    }

    public async Task<PublicTraceDto?> TraceAsync(string batchId, CancellationToken ct = default)
    {
        var id = (batchId ?? "").Trim();

        return await _db.Batches.AsNoTracking()
            .Where(b => b.BatchId == id)
            .Select(b => new PublicTraceDto(
                b.BatchId,
                b.Status,
                b.StageEvents
                    .OrderBy(e => e.OccurredAt).ThenBy(e => e.StageEventId)
                    .Select(e => new PublicStageDto(e.Status, e.OccurredAt))
                    .ToList()))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<LocationDto>> GetLocationsAsync(CancellationToken ct = default) =>
        await _db.Locations.AsNoTracking()
            .OrderBy(l => l.LocationName)
            .Select(l => new LocationDto(l.LocationId, l.LocationName))
            .ToListAsync(ct);

    // ---------- Producer steps ----------

    public Task<ServiceResult<BatchDetailDto>> ProcessAsync(
        string batchId, int producerId, ProcessBatchRequest request, CancellationToken ct = default) =>
        MoveAsync(batchId, BatchStatus.Processed, producerId, onlyProducerId: producerId, "processed",
            "Processing has already been recorded for this batch.",
            prepare: batch =>
            {
                if (request.Method is null || !Enum.IsDefined(request.Method.Value))
                    return Fail(ErrorKind.Invalid, "Please choose Wet or Dry.", "Method");

                var facility = request.Facility?.Trim();
                if (string.IsNullOrEmpty(facility))
                    return Fail(ErrorKind.Invalid, "Facility is required.", "Facility");
                if (facility.Length > 150)
                    return Fail(ErrorKind.Invalid, "Facility cannot be longer than 150 characters.", "Facility");

                var startError = BatchRules.CheckProcessingStart(request.StartDate, batch.HarvestDate, Today);
                if (startError != null)
                    return Fail(ErrorKind.Invalid, startError, "StartDate");

                var endError = BatchRules.CheckProcessingEnd(request.EndDate, request.StartDate!.Value, Today);
                if (endError != null)
                    return Fail(ErrorKind.Invalid, endError, "EndDate");

                var weightError = BatchRules.CheckOutputWeight(request.OutputWeight);
                if (weightError != null)
                    return Fail(ErrorKind.Invalid, weightError, "OutputWeight");

                var moistureError = BatchRules.CheckMoistureReading(request.MoisturePercent);
                if (moistureError != null)
                    return Fail(ErrorKind.Invalid, moistureError, "MoisturePercent");

                _db.ProcessingRecords.Add(new ProcessingRecord
                {
                    BatchId = batch.BatchId,
                    Method = request.Method.Value,
                    StartDate = request.StartDate!.Value,
                    EndDate = request.EndDate,
                    OutputWeight = request.OutputWeight,
                    MoisturePercent = request.MoisturePercent,
                    Facility = facility
                });
                return null;
            }, ct: ct);

    public Task<ServiceResult<BatchDetailDto>> StartTransitAsync(
        string batchId, int userId, UserRole role, CancellationToken ct = default) =>
        MoveAsync(batchId, BatchStatus.InTransit, userId,
            onlyProducerId: role == UserRole.Producer ? userId : null, "sent in transit",
            "This batch is already in transit.",
            prepareAsync: async batch =>
            {
                var moisture = await _db.ProcessingRecords.AsNoTracking()
                    .Where(p => p.BatchId == batch.BatchId)
                    .Select(p => p.MoisturePercent)
                    .FirstOrDefaultAsync(ct);

                if (moisture is null)
                    return Fail(ErrorKind.Conflict, "Batch " + batch.BatchId + " has no moisture reading, so it cannot go in transit.");
                if (!BatchRules.IsMoistureInRange(moisture.Value))
                    return Fail(ErrorKind.Conflict,
                        "Moisture is " + moisture.Value + "%, outside the allowed " + BatchRules.MinMoisturePercent
                        + "% to " + BatchRules.MaxMoisturePercent + "%. The batch cannot go in transit.");
                return null;
            }, ct: ct);

    // ---------- Warehouse and inspector steps ----------

    public Task<ServiceResult<BatchDetailDto>> ReceiveAsync(string batchId, int operatorId, CancellationToken ct = default) =>
        MoveAsync(batchId, BatchStatus.Received, operatorId, null, "received",
            "This batch has already been received.", ct: ct);

    public Task<ServiceResult<BatchDetailDto>> StartSortingAsync(string batchId, int inspectorId, CancellationToken ct = default) =>
        MoveAsync(batchId, BatchStatus.Sorting, inspectorId, null, "sent for sorting",
            "This batch is already being sorted.", ct: ct);

    public Task<ServiceResult<BatchDetailDto>> InspectAsync(
        string batchId, int inspectorId, InspectBatchRequest request, CancellationToken ct = default)
    {
        if (request.Result is null || !Enum.IsDefined(request.Result.Value))
            return Task.FromResult(Fail(ErrorKind.Invalid, "Please choose Passed or Failed.", "Result"));

        var grade = request.Grade?.Trim();
        if (grade != null && grade.Length > 10)
            return Task.FromResult(Fail(ErrorKind.Invalid, "Grade cannot be longer than 10 characters.", "Grade"));

        var remarks = request.Remarks?.Trim();
        if (request.Result == QualityResult.Failed && string.IsNullOrEmpty(remarks))
            return Task.FromResult(Fail(ErrorKind.Invalid, "Remarks are required when the batch fails.", "Remarks"));
        if (remarks != null && remarks.Length > 300)
            return Task.FromResult(Fail(ErrorKind.Invalid, "Remarks cannot be longer than 300 characters.", "Remarks"));

        var passed = request.Result == QualityResult.Passed;
        return MoveAsync(batchId, passed ? BatchStatus.Passed : BatchStatus.Failed, inspectorId, null, "inspected",
            "This batch has already been inspected.",
            prepare: batch =>
            {
                _db.QualityChecks.Add(new QualityCheck
                {
                    BatchId = batch.BatchId,
                    InspectorId = inspectorId,
                    Result = request.Result.Value,
                    Grade = string.IsNullOrEmpty(grade) ? null : grade,
                    Remarks = string.IsNullOrEmpty(remarks) ? null : remarks,
                    CheckedAt = Now
                });
                // A failed batch is terminal, so the decision is also kept in the audit trail.
                if (!passed)
                    _db.AuditLogs.Add(new AuditLog
                    {
                        BatchId = batch.BatchId,
                        UserId = inspectorId,
                        Action = "Quality check Failed: batch " + batch.BatchId + " rejected",
                        CreatedAt = Now
                    });
                return null;
            }, ct: ct);
    }

    public Task<ServiceResult<BatchDetailDto>> PackAsync(string batchId, int operatorId, CancellationToken ct = default) =>
        MoveAsync(batchId, BatchStatus.Packed, operatorId, null, "packed",
            "This batch has already been packed.", ct: ct);

    public async Task<ServiceResult<BatchDetailDto>> StoreAsync(
        string batchId, int operatorId, StoreBatchRequest request, CancellationToken ct = default)
    {
        var locationName = request.LocationName?.Trim();
        if (string.IsNullOrEmpty(locationName) || !await _db.Locations.AnyAsync(l => l.LocationName == locationName, ct))
            return Fail(ErrorKind.Invalid, "Please choose a valid storage location.", "LocationName");

        return await MoveAsync(batchId, BatchStatus.Stored, operatorId, null, "stored",
            "This batch has already been stored.",
            prepare: batch =>
            {
                if (!BatchWorkflow.CanStore(batch.Status))
                    return Fail(ErrorKind.Conflict, "Batch " + batch.BatchId + " cannot be stored because its status is " + batch.Status + ".");

                _db.WarehouseStorages.Add(new WarehouseStorage
                {
                    BatchId = batch.BatchId,
                    OperatorId = operatorId,
                    Location = locationName,
                    StoredAt = Now
                });
                return null;
            }, ct: ct);
    }

    public Task<ServiceResult<BatchDetailDto>> ExportAsync(string batchId, int userId, CancellationToken ct = default) =>
        MoveAsync(batchId, BatchStatus.Exported, userId, null, "exported",
            "This batch has already been exported.",
            prepareAsync: async batch =>
            {
                // Leaving the warehouse closes its storage record.
                var storage = await _db.WarehouseStorages.FirstOrDefaultAsync(w => w.BatchId == batch.BatchId, ct);
                if (storage != null)
                {
                    storage.DispatchedAt = Now;
                }
                return null;
            }, ct: ct);

    public Task<ServiceResult<BatchDetailDto>> DeliverAsync(string batchId, int userId, CancellationToken ct = default) =>
        MoveAsync(batchId, BatchStatus.Delivered, userId, null, "delivered",
            "This batch has already been delivered.", ct: ct);

    // ---------- helpers ----------

    // Moves a batch to a new status: finds it, checks the workflow, lets the caller validate and
    // stage side effects, then saves the status change and its StageEvent together.
    private async Task<ServiceResult<BatchDetailDto>> MoveAsync(
        string batchId, BatchStatus to, int userId, int? onlyProducerId, string verb, string duplicateMessage,
        Func<Batch, ServiceResult<BatchDetailDto>?>? prepare = null,
        Func<Batch, Task<ServiceResult<BatchDetailDto>?>>? prepareAsync = null,
        CancellationToken ct = default)
    {
        var batch = await _db.Batches.FirstOrDefaultAsync(b => b.BatchId == batchId, ct);

        // Another producer's batch looks exactly like a batch that does not exist.
        if (batch is null || (onlyProducerId != null && batch.ProducerId != onlyProducerId))
            return Fail(ErrorKind.NotFound, "Batch not found.");

        if (!BatchWorkflow.CanMove(batch.Status, to))
            return Fail(ErrorKind.Conflict, "Batch " + batchId + " cannot be " + verb + " because its status is " + batch.Status + ".");

        var problem = prepare?.Invoke(batch);
        if (problem == null && prepareAsync != null)
            problem = await prepareAsync(batch);
        if (problem != null)
        {
            _db.ChangeTracker.Clear();
            return problem;
        }

        batch.Status = to;
        batch.Version++;
        AddStageEvent(batchId, to, userId);

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request moved this exact batch first; RowVersion caught the race.
            _db.ChangeTracker.Clear();
            return Fail(ErrorKind.Conflict, "Batch " + batchId + " was changed by another request. Reload and try again.");
        }
        catch (DbUpdateException)
        {
            // A unique index (one record per batch) caught a request that raced this one.
            return Fail(ErrorKind.Conflict, duplicateMessage);
        }

        await OrderStatusSync.RefreshAsync(_db, batch.OrderId, ct);
        return ServiceResult<BatchDetailDto>.Ok((await LoadDetailAsync(batchId, ct))!);
    }

    private void AddStageEvent(string batchId, BatchStatus status, int userId) =>
        _db.StageEvents.Add(new StageEvent
        {
            BatchId = batchId,
            Status = status,
            UserId = userId,
            OccurredAt = Now
        });

    private static ServiceResult<BatchDetailDto> Fail(ErrorKind kind, string error, string? field = null) =>
        ServiceResult<BatchDetailDto>.Fail(kind, error, field);

    private Task<BatchDetailDto?> LoadDetailAsync(string batchId, CancellationToken ct) =>
        _db.Batches.AsNoTracking()
            .Where(b => b.BatchId == batchId)
            .Select(b => new BatchDetailDto(
                b.BatchId, b.Variety, b.Quantity, b.Unit, b.OriginLocation, b.HarvestDate,
                b.Status, b.ProducerId, b.Producer.FullName, b.OrderId, b.CreatedAt,
                b.ProcessingRecord == null
                    ? null
                    : new ProcessingDto(b.ProcessingRecord.Method, b.ProcessingRecord.StartDate,
                        b.ProcessingRecord.EndDate, b.ProcessingRecord.OutputWeight,
                        b.ProcessingRecord.MoisturePercent, b.ProcessingRecord.Facility),
                b.QualityCheck == null
                    ? null
                    : new QualityCheckDto(b.QualityCheck.Result, b.QualityCheck.Grade, b.QualityCheck.Remarks,
                        b.QualityCheck.Inspector.FullName, b.QualityCheck.CheckedAt),
                b.WarehouseStorage == null
                    ? null
                    : new StorageDto(b.WarehouseStorage.Location,
                        b.WarehouseStorage.StoredAt, b.WarehouseStorage.DispatchedAt,
                        b.WarehouseStorage.Operator.FullName),
                b.StageEvents
                    .OrderBy(e => e.OccurredAt).ThenBy(e => e.StageEventId)
                    .Select(e => new StageEventDto(e.Status, e.OccurredAt, e.User.FullName, e.Notes))
                    .ToList()))
            .FirstOrDefaultAsync(ct);
}
