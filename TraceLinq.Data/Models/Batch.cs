using System.ComponentModel.DataAnnotations;

namespace TraceLinq.Data.Models;

public class Batch
{
    /// <summary>Generated in code, e.g. BT-yyyyMMdd-NNN. Not database-generated.</summary>
    [Key, MaxLength(30)]
    public string BatchId { get; set; } = null!;

    public CoffeeVariety Variety { get; set; }

    [Range(typeof(decimal), "0.01", "9999999999999999.99")]
    public decimal Quantity { get; set; }

    [Required, MaxLength(20)]
    public string Unit { get; set; } = null!;

    [Required, MaxLength(150)]
    public string OriginLocation { get; set; } = null!;

    public DateOnly HarvestDate { get; set; }

    public int ProducerId { get; set; }

    public int OrderId { get; set; }

    public BatchStatus Status { get; set; } = BatchStatus.Harvested;

    public DateTime CreatedAt { get; set; }

    // Lets EF detect two concurrent requests both moving this batch's status forward: the
    // service increments this on every move, so the second SaveChanges sees a stale value
    // and throws DbUpdateConcurrencyException instead of silently overwriting the first
    // request's change. A plain incrementing int (set by the app, not the database) behaves
    // the same on every provider, including the in-memory one the tests use.
    [ConcurrencyCheck]
    public int Version { get; set; }

    public User Producer { get; set; } = null!;
    public Order Order { get; set; } = null!;
    public QualityCheck? QualityCheck { get; set; }
    public WarehouseStorage? WarehouseStorage { get; set; }
    public ProcessingRecord? ProcessingRecord { get; set; }
    public ICollection<StageEvent> StageEvents { get; set; } = new List<StageEvent>();
    public ICollection<Document> Documents { get; set; } = new List<Document>();
}
