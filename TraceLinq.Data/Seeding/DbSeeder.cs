using TraceLinq.Data.Models;
using TraceLinq.Data.Security;

namespace TraceLinq.Data.Seeding;

/// <summary>Development-only sample data. Does nothing if users already exist.</summary>
public static class DbSeeder
{
    /// <summary>The well-known password for local development. Never use it on a machine other people can reach.</summary>
    public const string SamplePassword = "Pass@123";

    /// <summary>The shortest custom seed password accepted.</summary>
    public const int MinCustomPasswordLength = 10;

    /// <summary>
    /// Adds the sample accounts, locations, orders and batches to an empty database.
    /// </summary>
    /// <param name="db">The database to fill.</param>
    /// <param name="password">
    /// The password every sample account gets. Null or empty means <see cref="SamplePassword"/>, which is
    /// fine on a developer machine. A demo that is reachable from the internet should pass its own.
    /// </param>
    public static void Seed(AppDbContext db, string? password = null)
    {
        var accountPassword = string.IsNullOrWhiteSpace(password) ? SamplePassword : password;
        if (accountPassword != SamplePassword && accountPassword.Length < MinCustomPasswordLength)
            throw new ArgumentException(
                "The seed password must be at least " + MinCustomPasswordLength + " characters.", nameof(password));

        if (!db.Users.Any())
        {
            db.Users.AddRange(
                // The admin account must pick its own password on first login, same as any
                // account an admin creates for someone else - unlike the other sample accounts,
                // which stay usable immediately for convenience during development.
                NewUser("admin", "System Admin", UserRole.Admin, accountPassword, mustChangePassword: true),
                NewUser("producer1", "Jean Producer", UserRole.Producer, accountPassword),
                NewUser("inspector1", "Alice Inspector", UserRole.Inspector, accountPassword),
                NewUser("warehouse1", "Eric Warehouse", UserRole.Warehouse, accountPassword),
                NewUser("client1", "Global Roasters Ltd", UserRole.Client, accountPassword));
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
                    Status = OrderStatus.Completed,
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
            var linkedOrder = db.Orders.FirstOrDefault(o => o.Status == OrderStatus.Completed);
            if (linkedOrder == null)
                return;

            var today = DateOnly.FromDateTime(DateTime.Today);
            var batches = new[]
            {
                NewBatch("001", CoffeeVariety.Bourbon, producer.UserId, today.AddDays(-30), BatchStatus.Harvested, linkedOrder.OrderId),
                NewBatch("002", CoffeeVariety.Caturra, producer.UserId, today.AddDays(-28), BatchStatus.Processed, linkedOrder.OrderId),
                NewBatch("003", CoffeeVariety.Catuai, producer.UserId, today.AddDays(-26), BatchStatus.InTransit, linkedOrder.OrderId),
                NewBatch("004", CoffeeVariety.Typica, producer.UserId, today.AddDays(-24), BatchStatus.Received, linkedOrder.OrderId),
                NewBatch("005", CoffeeVariety.Arabica, producer.UserId, today.AddDays(-22), BatchStatus.Sorting, linkedOrder.OrderId),
                NewBatch("006", CoffeeVariety.Bourbon, producer.UserId, today.AddDays(-20), BatchStatus.Failed, linkedOrder.OrderId),
                NewBatch("007", CoffeeVariety.Caturra, producer.UserId, today.AddDays(-18), BatchStatus.Passed, linkedOrder.OrderId),
                NewBatch("008", CoffeeVariety.Catuai, producer.UserId, today.AddDays(-16), BatchStatus.Packed, linkedOrder.OrderId),
                NewBatch("009", CoffeeVariety.Typica, producer.UserId, today.AddDays(-14), BatchStatus.Stored, linkedOrder.OrderId),
                NewBatch("010", CoffeeVariety.Robusta, producer.UserId, today.AddDays(-10), BatchStatus.Exported, linkedOrder.OrderId),
                NewBatch("011", CoffeeVariety.Bourbon, producer.UserId, today.AddDays(-6), BatchStatus.Delivered, linkedOrder.OrderId),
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

            // A quality check for every batch that has gone through sorting: Failed for the
            // rejected batch, Passed for everything further along the chain.
            if (inspector != null)
            {
                var sortedStatuses = new[]
                {
                    BatchStatus.Failed, BatchStatus.Passed, BatchStatus.Packed,
                    BatchStatus.Stored, BatchStatus.Exported, BatchStatus.Delivered
                };

                foreach (var batch in batches.Where(b => sortedStatuses.Contains(b.Status)))
                {
                    db.QualityChecks.Add(new QualityCheck
                    {
                        BatchId = batch.BatchId,
                        InspectorId = inspector.UserId,
                        Result = batch.Status == BatchStatus.Failed ? QualityResult.Failed : QualityResult.Passed,
                        Grade = batch.Status == BatchStatus.Failed ? null : "AA",
                        Remarks = batch.Status == BatchStatus.Failed ? "Excess moisture content; rejected." : null,
                        CheckedAt = batch.CreatedAt,
                    });
                }
            }

            // Warehouse storage record for the batch that has reached the Stored stage.
            if (warehouseUser != null)
            {
                var storedBatch = batches.FirstOrDefault(b => b.Status == BatchStatus.Stored);
                if (storedBatch != null)
                {
                    db.WarehouseStorages.Add(new WarehouseStorage
                    {
                        BatchId = storedBatch.BatchId,
                        OperatorId = warehouseUser.UserId,
                        Location = "Section A, Shelf 1",
                        StoredAt = storedBatch.CreatedAt,
                    });
                }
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
        BatchStatus status, int orderId) => new()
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

    private static User NewUser(string username, string fullName, UserRole role, string password, bool mustChangePassword = false) => new()
    {
        Username = username,
        FullName = fullName,
        Role = role,
        PasswordHash = PasswordHasher.Hash(password),
        IsActive = true,
        MustChangePassword = mustChangePassword
    };
}
