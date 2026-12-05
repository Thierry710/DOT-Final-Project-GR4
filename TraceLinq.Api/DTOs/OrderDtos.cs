using System.ComponentModel.DataAnnotations;
using TraceLinq.Data.Models;

namespace TraceLinq.Api.DTOs;

/// <summary>Body of <c>POST /api/orders</c>.</summary>
public class CreateOrderRequest
{
    /// <summary>Coffee variety: Bourbon, Caturra, Catuai, Typica, Arabica, Robusta or Other.</summary>
    [Required]
    public CoffeeVariety? Variety { get; set; }

    /// <summary>Amount wanted. Greater than 0, at most 2 decimal places.</summary>
    [Required]
    public decimal? Quantity { get; set; }

    /// <summary>One of kg, t, L, bags, crates, pieces.</summary>
    [Required]
    public string? Unit { get; set; }

    /// <summary>The date the client wants it by (yyyy-MM-dd). Cannot be in the past.</summary>
    [Required]
    public DateOnly? RequestedDate { get; set; }
}

/// <summary>An order as shown in lists.</summary>
public record OrderSummaryDto(
    int OrderId,
    int ClientId,
    string ClientName,
    CoffeeVariety Variety,
    decimal Quantity,
    string Unit,
    DateOnly RequestedDate,
    OrderStatus Status,
    int BatchCount,
    DateTime CreatedAt);

/// <summary>
/// A batch as the order's client sees it: where it is and when it got there. Deliberately has no
/// inspector remarks, no staff names and no storage details.
/// </summary>
public record OrderBatchDto(
    string BatchId,
    CoffeeVariety Variety,
    decimal Quantity,
    string Unit,
    string OriginLocation,
    BatchStatus Status,
    IReadOnlyList<PublicStageDto> Timeline);

/// <summary>An order with the progress of every batch fulfilling it.</summary>
public record OrderDetailDto(
    int OrderId,
    int ClientId,
    string ClientName,
    CoffeeVariety Variety,
    decimal Quantity,
    string Unit,
    DateOnly RequestedDate,
    OrderStatus Status,
    DateTime CreatedAt,
    IReadOnlyList<OrderBatchDto> Batches);
