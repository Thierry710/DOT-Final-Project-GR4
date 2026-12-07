using Microsoft.EntityFrameworkCore;
using TraceLinq.Api.DTOs;
using TraceLinq.Data;
using TraceLinq.Data.Models;

namespace TraceLinq.Api.Services;

public interface IOrderService
{
    Task<ServiceResult<OrderDetailDto>> CreateAsync(int clientId, CreateOrderRequest request, CancellationToken ct = default);
    Task<PagedResult<OrderSummaryDto>> ListAsync(int userId, UserRole role, OrderStatus? status, int page, int pageSize, CancellationToken ct = default);
    Task<ServiceResult<OrderDetailDto>> GetAsync(int orderId, int userId, UserRole role, CancellationToken ct = default);

    /// <summary>Cancels an order nothing has been harvested for yet. The client who owns it, or an admin.</summary>
    Task<ServiceResult<OrderDetailDto>> CancelAsync(int orderId, int userId, UserRole role, CancellationToken ct = default);

    /// <summary>Exported to Delivered. The client who owns the order, or an admin.</summary>
    Task<ServiceResult<OrderDetailDto>> ConfirmDeliveryAsync(int orderId, string batchId, int userId, UserRole role, CancellationToken ct = default);
}

/// <summary>
/// Orders and what a client can see and do with them. A client only ever reaches their own orders;
/// someone else's order looks exactly like one that does not exist.
/// </summary>
public class OrderService : IOrderService
{
    public const int MaxPageSize = 100;

    private readonly AppDbContext _db;
    private readonly TimeProvider _time;

    public OrderService(AppDbContext db, TimeProvider time)
    {
        _db = db;
        _time = time;
    }

    private DateTime Now => _time.GetUtcNow().DateTime;
    private DateOnly Today => DateOnly.FromDateTime(Now);

    public async Task<ServiceResult<OrderDetailDto>> CreateAsync(
        int clientId, CreateOrderRequest request, CancellationToken ct = default)
    {
        if (request.Variety is null || !Enum.IsDefined(request.Variety.Value))
            return Fail(ErrorKind.Invalid, "Please choose a coffee variety.", "Variety");

        var quantityError = BatchRules.CheckQuantity(request.Quantity);
        if (quantityError != null)
            return Fail(ErrorKind.Invalid, quantityError, "Quantity");

        if (!BatchRules.IsValidUnit(request.Unit))
            return Fail(ErrorKind.Invalid, "Please choose a unit from the list.", "Unit");

        if (request.RequestedDate is null)
            return Fail(ErrorKind.Invalid, "Requested date is required.", "RequestedDate");
        if (request.RequestedDate < Today)
            return Fail(ErrorKind.Invalid, "Requested date cannot be in the past.", "RequestedDate");

        var order = new Order
        {
            ClientId = clientId,
            Variety = request.Variety.Value,
            Quantity = request.Quantity!.Value,
            Unit = request.Unit!,
            RequestedDate = request.RequestedDate.Value,
            Status = OrderStatus.Open,
            CreatedAt = Now
        };
        _db.Orders.Add(order);
        await _db.SaveChangesAsync(ct);
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = clientId,
            Action = "Order " + order.OrderId + " placed: " + order.Quantity + " " + order.Unit + " " + order.Variety,
            CreatedAt = Now
        });
        await _db.SaveChangesAsync(ct);

        return ServiceResult<OrderDetailDto>.Ok((await LoadDetailAsync(order.OrderId, ct))!);
    }

    public async Task<PagedResult<OrderSummaryDto>> ListAsync(
        int userId, UserRole role, OrderStatus? status, int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var query = _db.Orders.AsNoTracking().AsQueryable();

        // A client only ever sees their own orders.
        if (role == UserRole.Client)
            query = query.Where(o => o.ClientId == userId);
        if (status != null)
            query = query.Where(o => o.Status == status);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.OrderId)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(o => new OrderSummaryDto(
                o.OrderId, o.ClientId, o.Client.FullName, o.Variety, o.Quantity, o.Unit,
                o.RequestedDate, o.Status, o.Batches.Count, o.CreatedAt))
            .ToListAsync(ct);

        return new PagedResult<OrderSummaryDto>(items, page, pageSize, total);
    }

    public async Task<ServiceResult<OrderDetailDto>> GetAsync(
        int orderId, int userId, UserRole role, CancellationToken ct = default)
    {
        var dto = await LoadDetailAsync(orderId, ct);
        if (dto is null || (role == UserRole.Client && dto.ClientId != userId))
            return Fail(ErrorKind.NotFound, "Order not found.");

        return ServiceResult<OrderDetailDto>.Ok(dto);
    }

    public async Task<ServiceResult<OrderDetailDto>> CancelAsync(
        int orderId, int userId, UserRole role, CancellationToken ct = default)
    {
        var order = await FindAsync(orderId, userId, role, ct);
        if (order is null)
            return Fail(ErrorKind.NotFound, "Order not found.");

        var batchStatuses = await _db.Batches.Where(b => b.OrderId == orderId).Select(b => b.Status).ToListAsync(ct);
        var allBatchesFailed = batchStatuses.Count > 0 && batchStatuses.All(s => s == BatchStatus.Failed);
        if (!OrderWorkflow.CanCancel(order.Status, allBatchesFailed))
            return Fail(ErrorKind.Conflict,
                "Order " + orderId + " cannot be cancelled because its status is " + order.Status + ".");

        order.Status = OrderStatus.Cancelled;
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = "Order " + orderId + " cancelled",
            CreatedAt = Now
        });
        await _db.SaveChangesAsync(ct);

        return ServiceResult<OrderDetailDto>.Ok((await LoadDetailAsync(orderId, ct))!);
    }

    public async Task<ServiceResult<OrderDetailDto>> ConfirmDeliveryAsync(
        int orderId, string batchId, int userId, UserRole role, CancellationToken ct = default)
    {
        var order = await FindAsync(orderId, userId, role, ct);
        var batch = order is null
            ? null
            : await _db.Batches.FirstOrDefaultAsync(b => b.BatchId == batchId && b.OrderId == orderId, ct);

        // A batch from another order looks exactly like a batch that does not exist.
        if (order is null || batch is null)
            return Fail(ErrorKind.NotFound, "Batch not found in this order.");

        if (!BatchWorkflow.CanMove(batch.Status, BatchStatus.Delivered))
            return Fail(ErrorKind.Conflict,
                "Batch " + batchId + " cannot be confirmed as delivered because its status is " + batch.Status + ".");

        batch.Status = BatchStatus.Delivered;
        batch.Version++;
        _db.StageEvents.Add(new StageEvent
        {
            BatchId = batchId,
            Status = BatchStatus.Delivered,
            UserId = userId,
            OccurredAt = Now
        });
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = "Delivery confirmed on order " + orderId + " for batch " + batchId + " by " + role,
            BatchId = batchId,
            CreatedAt = Now
        });
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            return Fail(ErrorKind.Conflict, "Batch " + batchId + " was changed by another request. Reload and try again.");
        }

        await OrderStatusSync.RefreshAsync(_db, orderId, ct);
        return ServiceResult<OrderDetailDto>.Ok((await LoadDetailAsync(orderId, ct))!);
    }


    // ---------- helpers ----------

    // Finds an order the caller may act on: their own for a client, any for an admin.
    private async Task<Order?> FindAsync(int orderId, int userId, UserRole role, CancellationToken ct)
    {
        var order = await _db.Orders.FirstOrDefaultAsync(o => o.OrderId == orderId, ct);
        if (order is null)
            return null;
        return role == UserRole.Admin || order.ClientId == userId ? order : null;
    }

    private static ServiceResult<OrderDetailDto> Fail(ErrorKind kind, string error, string? field = null) =>
        ServiceResult<OrderDetailDto>.Fail(kind, error, field);

    private Task<OrderDetailDto?> LoadDetailAsync(int orderId, CancellationToken ct) =>
        _db.Orders.AsNoTracking()
            .Where(o => o.OrderId == orderId)
            .Select(o => new OrderDetailDto(
                o.OrderId, o.ClientId, o.Client.FullName, o.Variety, o.Quantity, o.Unit,
                o.RequestedDate, o.Status, o.CreatedAt,
                o.Batches
                    .OrderBy(b => b.CreatedAt).ThenBy(b => b.BatchId)
                    .Select(b => new OrderBatchDto(
                        b.BatchId, b.Variety, b.Quantity, b.Unit, b.OriginLocation, b.Status,
                        b.StageEvents
                            .OrderBy(e => e.OccurredAt).ThenBy(e => e.StageEventId)
                            .Select(e => new PublicStageDto(e.Status, e.OccurredAt))
                            .ToList()))
                    .ToList()))
            .FirstOrDefaultAsync(ct);
}
