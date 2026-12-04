using System.ComponentModel.DataAnnotations;
using TraceLinq.Data.Models;

namespace TraceLinq.Api.DTOs;

/// <summary>Body of <c>POST /api/batches</c>.</summary>
public class RegisterBatchRequest
{
    /// <summary>Coffee variety: Bourbon, Caturra, Catuai, Typica, Arabica, Robusta or Other.</summary>
    [Required]
    public CoffeeVariety? Variety { get; set; }

    /// <summary>Amount harvested. Greater than 0, at most 2 decimal places.</summary>
    [Required]
    public decimal? Quantity { get; set; }

    /// <summary>One of kg, t, L, bags, crates, pieces.</summary>
    [Required]
    public string? Unit { get; set; }

    /// <summary>Cooperative or washing station the coffee came from.</summary>
    [Required, StringLength(150)]
    public string? OriginLocation { get; set; }

    /// <summary>Date of harvest (yyyy-MM-dd). Cannot be in the future.</summary>
    [Required]
    public DateOnly? HarvestDate { get; set; }

    /// <summary>The order this batch fulfils. Required: every batch belongs to an order.</summary>
    [Required]
    public int? OrderId { get; set; }
}

/// <summary>Body of <c>POST /api/batches/{id}/processing</c>.</summary>
public class ProcessBatchRequest
{
    /// <summary>"Wet" or "Dry".</summary>
    [Required]
    public ProcessingMethod? Method { get; set; }

    /// <summary>When processing started (yyyy-MM-dd). Not before the harvest date.</summary>
    [Required]
    public DateOnly? StartDate { get; set; }

    /// <summary>When processing ended (yyyy-MM-dd), if it has.</summary>
    public DateOnly? EndDate { get; set; }

    /// <summary>Weight of the green coffee produced. Greater than 0, at most 2 decimal places.</summary>
    [Required]
    public decimal? OutputWeight { get; set; }

    /// <summary>Moisture reading in percent. The batch cannot go in transit unless it is within range.</summary>
    [Required]
    public decimal? MoisturePercent { get; set; }

    /// <summary>The washing station or facility that processed the batch.</summary>
    [Required, StringLength(150)]
    public string? Facility { get; set; }
}

/// <summary>Body of <c>POST /api/batches/{id}/inspection</c>.</summary>
public class InspectBatchRequest
{
    /// <summary>"Passed" or "Failed".</summary>
    [Required]
    public QualityResult? Result { get; set; }

    /// <summary>Export grade such as "AA" or "A". Optional, at most 10 characters.</summary>
    [StringLength(10)]
    public string? Grade { get; set; }

    /// <summary>Internal remarks. Required when the result is "Failed". At most 300 characters.</summary>
    [StringLength(300)]
    public string? Remarks { get; set; }
}

/// <summary>Body of <c>POST /api/batches/{id}/store</c>.</summary>
public class StoreBatchRequest
{
    /// <summary>Name of an existing storage location (see <c>GET /api/locations</c>).</summary>
    [Required]
    public string? LocationName { get; set; }
}

/// <summary>A batch as shown in lists.</summary>
public record BatchSummaryDto(
    string BatchId,
    CoffeeVariety Variety,
    decimal Quantity,
    string Unit,
    string OriginLocation,
    DateOnly HarvestDate,
    BatchStatus Status,
    int ProducerId,
    string ProducerName,
    int OrderId,
    DateTime CreatedAt);

/// <summary>How a batch was processed.</summary>
public record ProcessingDto(
    ProcessingMethod Method,
    DateOnly StartDate,
    DateOnly? EndDate,
    decimal? OutputWeight,
    decimal? MoisturePercent,
    string Facility);

/// <summary>The inspection recorded for a batch (internal: includes remarks and the inspector).</summary>
public record QualityCheckDto(QualityResult Result, string? Grade, string? Remarks, string InspectorName, DateTime CheckedAt);

/// <summary>The warehouse record for a batch.</summary>
public record StorageDto(
    string StorageLocation,

    DateTime StoredAt,
    DateTime? DispatchedAt,
    string OperatorName);

/// <summary>One step in a batch's history (internal: includes who did it).</summary>
public record StageEventDto(BatchStatus Status, DateTime OccurredAt, string UserName, string? Notes);

/// <summary>A batch with its processing, inspection, storage and stage history.</summary>
public record BatchDetailDto(
    string BatchId,
    CoffeeVariety Variety,
    decimal Quantity,
    string Unit,
    string OriginLocation,
    DateOnly HarvestDate,
    BatchStatus Status,
    int ProducerId,
    string ProducerName,
    int OrderId,
    DateTime CreatedAt,
    ProcessingDto? Processing,
    QualityCheckDto? QualityCheck,
    StorageDto? Storage,
    IReadOnlyList<StageEventDto> Timeline);

/// <summary>One step in a batch's public history: a stage and when it was reached, nothing else.</summary>
public record PublicStageDto(BatchStatus Status, DateTime OccurredAt);

/// <summary>
/// What anyone who scans the QR code may see. Deliberately has no staff names, remarks, notes or user ids.
/// </summary>
public record PublicTraceDto(
    string BatchId,
    CoffeeVariety Variety,
    decimal Quantity,
    string Unit,
    string OriginLocation,
    DateOnly HarvestDate,
    BatchStatus Status,
    QualityResult? QualityResult,
    DateTime? CheckedAt,
    string? StorageLocation,
    IReadOnlyList<PublicStageDto> Timeline);

/// <summary>A storage location a batch can be stored in.</summary>
public record LocationDto(int LocationId, string LocationName);

/// <summary>One page of results.</summary>
public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);
