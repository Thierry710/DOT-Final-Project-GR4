using System.ComponentModel.DataAnnotations;

namespace TraceLinq.Data.Models;

public class Document
{
    public int DocumentId { get; set; }

    [MaxLength(30)]
    public string? BatchId { get; set; }

    public int? OrderId { get; set; }

    public DocType DocType { get; set; }

    [Required, MaxLength(300)]
    public string FileRef { get; set; } = null!;

    public bool IsClientVisible { get; set; }

    public int UploadedByUserId { get; set; }

    public DateTime UploadedAt { get; set; }

    // Which point in the batch's lifecycle this document belongs to, if applicable.
    public BatchStatus? Stage { get; set; }

    public Batch? Batch { get; set; }
    public Order? Order { get; set; }
    public User UploadedBy { get; set; } = null!;
}
