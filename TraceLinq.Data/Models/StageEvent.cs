using System.ComponentModel.DataAnnotations;

namespace TraceLinq.Data.Models;

/// <summary>
/// Append-only history of a batch's status changes. No Update/Delete method is exposed
/// anywhere in this project for this entity - events are only ever added.
/// </summary>
public class StageEvent
{
    public int StageEventId { get; set; }

    [Required, MaxLength(30)]
    public string BatchId { get; set; } = null!;

    public BatchStatus Status { get; set; }

    public DateTime OccurredAt { get; set; }

    public int UserId { get; set; }

    [MaxLength(300)]
    public string? Notes { get; set; }

    public Batch Batch { get; set; } = null!;
    public User User { get; set; } = null!;
}
