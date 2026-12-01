using System.ComponentModel.DataAnnotations;

namespace TraceLinq.Data.Models;

public class Order
{
    public int OrderId { get; set; }

    public int ClientId { get; set; }

    public CoffeeVariety Variety { get; set; }

    [Range(typeof(decimal), "0.01", "9999999999999999.99")]
    public decimal Quantity { get; set; }

    [Required, MaxLength(20)]
    public string Unit { get; set; } = null!;

    public DateOnly RequestedDate { get; set; }

    public OrderStatus Status { get; set; } = OrderStatus.Open;

    public DateTime CreatedAt { get; set; }

    public User Client { get; set; } = null!;
    public ICollection<Batch> Batches { get; set; } = new List<Batch>();
    public ICollection<Document> Documents { get; set; } = new List<Document>();
}
