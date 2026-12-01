using TraceLinq.Data.Models;
using TraceLinq.Data.Security;

namespace TraceLinq.Data.Seeding;

/// <summary>Development-only sample data. Does nothing if users already exist.</summary>
public static class DbSeeder
{
    public const string SamplePassword = "Pass@123";

    public static void Seed(AppDbContext db)
    {
        if (!db.Users.Any())
        {
            db.Users.AddRange(
                NewUser("admin", "System Admin", UserRole.Admin),
                NewUser("producer1", "Jean Producer", UserRole.Producer),
                NewUser("inspector1", "Alice Inspector", UserRole.Inspector),
                NewUser("warehouse1", "Eric Warehouse", UserRole.Warehouse),
                NewUser("client1", "Global Roasters Ltd", UserRole.Client));
        }

        if (!db.Locations.Any())
        {
            db.Locations.AddRange(
                new Location { LocationName = "Section A, Shelf 1" },
                new Location { LocationName = "Section A, Shelf 2" },
                new Location { LocationName = "Section B, Shelf 1" },
                new Location { LocationName = "Section B, Shelf 3" },
                new Location { LocationName = "Cold Room 1" });
        }

        // Save users/locations first so the lookups below work on a fresh database.
        db.SaveChanges();

        var producer = db.Users.FirstOrDefault(u => u.Role == UserRole.Producer);
        var inspector = db.Users.FirstOrDefault(u => u.Role == UserRole.Inspector);
        var warehouseUser = db.Users.FirstOrDefault(u => u.Role == UserRole.Warehouse);
        var client = db.Users.FirstOrDefault(u => u.Role == UserRole.Client);

        if (!db.Orders.Any() && client != null)
        {
            db.Orders.AddRange(
                new Order
                {
                    ClientId = client.UserId,
                    Variety = CoffeeVariety.Bourbon,
                    Quantity = 500,
                    Unit = "kg",
                    RequestedDate = DateOnly.FromDateTime(DateTime.Today.AddDays(-20)),
                    Status = OrderStatus.Fulfilling,
                },
                new Order
                {
                    ClientId = client.UserId,
                    Variety = CoffeeVariety.Caturra,
                    Quantity = 300,
                    Unit = "kg",
                    RequestedDate = DateOnly.FromDateTime(DateTime.Today.AddDays(-5)),
                    Status = OrderStatus.Open,
                });

            db.SaveChanges();
        }

        if (!db.Batches.Any() && producer != null)
        {
            var orders = db.Orders.ToList();
            var fulfillingOrder = orders.FirstOrDefault(o => o.Status == OrderStatus.Fulfilling);

            var today = DateOnly.FromDateTime(DateTime.Today);
            var batches = new[]
            {
                NewBatch("001", CoffeeVariety.Bourbon, producer.UserId, today.AddDays(-30), BatchStatus.Harvested, fulfillingOrder?.OrderId),
                NewBatch("002", CoffeeVariety.Caturra, producer.UserId, today.AddDays(-28), BatchStatus.Processed, fulfillingOrder?.OrderId),
                NewBatch("003", CoffeeVariety.Catuai, producer.UserId, today.AddDays(-26), BatchStatus.InTransit, fulfillingOrder?.OrderId),
                NewBatch("004", CoffeeVariety.Typica, producer.UserId, today.AddDays(-24), BatchStatus.Received, fulfillingOrder?.OrderId),
                NewBatch("005", CoffeeVariety.Arabica, producer.UserId, today.AddDays(-22), BatchStatus.Sorting, fulfillingOrder?.OrderId),
                NewBatch("006", CoffeeVariety.Bourbon, producer.UserId, today.AddDays(-20), BatchStatus.Failed, fulfillingOrder?.OrderId),
                NewBatch("007", CoffeeVariety.Caturra, producer.UserId, today.AddDays(-18), BatchStatus.Passed, fulfillingOrder?.OrderId),
                NewBatch("008", CoffeeVariety.Catuai, producer.UserId, today.AddDays(-16), BatchStatus.Packed, fulfillingOrder?.OrderId),
                NewBatch("009", CoffeeVariety.Typica, producer.UserId, today.AddDays(-14), BatchStatus.Stored, fulfillingOrder?.OrderId),
                NewBatch("010", CoffeeVariety.Robusta, producer.UserId, today.AddDays(-10), BatchStatus.Exported, fulfillingOrder?.OrderId),
                NewBatch("011", CoffeeVariety.Bourbon, producer.UserId, today.AddDays(-6), BatchStatus.Delivered, fulfillingOrder?.OrderId),
            };

            db.Batches.AddRange(batches);
            db.SaveChanges();

            // One StageEvent per batch for its current status, so the append-only history
            // is never empty for seeded data.
            foreach (var batch in batches)
            {
                db.StageEvents.Add(new StageEvent
                {
                    BatchId = batch.BatchId,
                    Status = batch.Status,
                    OccurredAt = batch.CreatedAt,
                    UserId = (batch.Status is BatchStatus.Sorting or BatchStatus.Passed or BatchStatus.Failed
                        ? inspector?.UserId
                        : warehouseUser?.UserId) ?? producer.UserId,
                    Notes = batch.Status == BatchStatus.Failed ? "Rejected: excess moisture content." : null,
                });
            }

            // Processing record for batches that have passed the processing stage.
            foreach (var batch in batches.Where(b => b.Status != BatchStatus.Harvested))
            {
                db.ProcessingRecords.Add(new ProcessingRecord
                {
                    BatchId = batch.BatchId,
                    Method = ProcessingMethod.Wet,
                    StartDate = batch.HarvestDate.AddDays(1),
                    EndDate = batch.HarvestDate.AddDays(5),
                    OutputWeight = batch.Quantity * 0.8m,
                    MoisturePercent = 11.5m,
                    Facility = "Nyamagabe Washing Station",
                });
            }

            // A quality certificate for the exported/delivered batches.
            if (inspector != null)
            {
                foreach (var batch in batches.Where(b => b.Status is BatchStatus.Exported or BatchStatus.Delivered))
                {
                    db.Documents.Add(new Document
                    {
                        BatchId = batch.BatchId,
                        DocType = DocType.QualityCertificate,
                        FileRef = $"documents/{batch.BatchId}-quality-cert.pdf",
                        IsClientVisible = true,
                        UploadedByUserId = inspector.UserId,
                        UploadedAt = batch.CreatedAt,
                        Stage = batch.Status,
                    });
                }
            }

            db.SaveChanges();
        }
    }

    private static Batch NewBatch(string number, CoffeeVariety variety, int producerId, DateOnly harvestDate,
        BatchStatus status, int? orderId) => new()
    {
        BatchId = $"BT-{DateTime.Today:yyyyMMdd}-{number}",
        Variety = variety,
        Quantity = 100,
        Unit = "kg",
        OriginLocation = "Nyamagabe, Rwanda",
        HarvestDate = harvestDate,
        ProducerId = producerId,
        OrderId = orderId,
        Status = status,
    };

    private static User NewUser(string username, string fullName, UserRole role) => new()
    {
        Username = username,
        FullName = fullName,
        Role = role,
        PasswordHash = PasswordHasher.Hash(SamplePassword),
        IsActive = true
    };
}
