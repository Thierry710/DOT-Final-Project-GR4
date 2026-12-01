using System.ComponentModel.DataAnnotations;

namespace TraceLinq.Data.Models;

/// <summary>One-to-one with Batch: how a batch's cherries/parchment were processed.</summary>
public class ProcessingRecord
{
    public int ProcessingRecordId { get; set; }

    [Required, MaxLength(30)]
    public string BatchId { get; set; } = null!;

    public ProcessingMethod Method { get; set; }

    public DateOnly StartDate { get; set; }

    public DateOnly? EndDate { get; set; }

    public decimal? OutputWeight { get; set; }

    public decimal? MoisturePercent { get; set; }

    [Required, MaxLength(150)]
    public string Facility { get; set; } = null!;

    public Batch Batch { get; set; } = null!;
}
