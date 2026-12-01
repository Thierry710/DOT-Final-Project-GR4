using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using TraceLinq.Data.Models;

namespace TraceLinq.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<Batch> Batches => Set<Batch>();
    public DbSet<QualityCheck> QualityChecks => Set<QualityCheck>();
    public DbSet<Location> Locations => Set<Location>();
    public DbSet<WarehouseStorage> WarehouseStorages => Set<WarehouseStorage>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<ProcessingRecord> ProcessingRecords => Set<ProcessingRecord>();
    public DbSet<StageEvent> StageEvents => Set<StageEvent>();
    public DbSet<Document> Documents => Set<Document>();

    // The DB stores 'In Storage' (with a space) for WarehouseStorage.Status, so that one
    // enum still needs explicit mapping.
    private static readonly ValueConverter<StorageStatus, string> StorageStatusConverter = new(
        v => v == StorageStatus.InStorage ? "In Storage" : v.ToString(),
        v => v == "In Storage" ? StorageStatus.InStorage : Enum.Parse<StorageStatus>(v));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(e =>
        {
            e.ToTable("Users");
            e.HasIndex(x => x.Username).IsUnique();
            e.Property(x => x.Role).HasMaxLength(20).HasConversion<string>();
            // ValueGeneratedNever so an explicit IsActive = false is sent (not swallowed by the default).
            e.Property(x => x.IsActive).HasDefaultValueSql("1").ValueGeneratedNever();
            e.Property(x => x.CreatedAt).HasColumnType("datetime").HasDefaultValueSql("GETDATE()");
            e.Property(x => x.TwoFactorSecret).HasMaxLength(500);
        });

        modelBuilder.Entity<Batch>(e =>
        {
            e.ToTable("Batches");
            e.Property(x => x.BatchId).ValueGeneratedNever();
            e.Property(x => x.Variety).HasMaxLength(20).HasConversion<string>();
            e.Property(x => x.Quantity).HasColumnType("decimal(18,2)");
            e.Property(x => x.HarvestDate).HasColumnType("date");
            e.Property(x => x.Status).HasMaxLength(20).HasConversion<string>()
                .HasDefaultValueSql("'Harvested'");
            e.Property(x => x.CreatedAt).HasColumnType("datetime").HasDefaultValueSql("GETDATE()");
            e.HasOne(x => x.Producer).WithMany(u => u.Batches)
                .HasForeignKey(x => x.ProducerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Order).WithMany(o => o.Batches)
                .HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Order>(e =>
        {
            e.ToTable("Orders");
            e.Property(x => x.Variety).HasMaxLength(20).HasConversion<string>();
            e.Property(x => x.Quantity).HasColumnType("decimal(18,2)");
            e.Property(x => x.RequestedDate).HasColumnType("date");
            e.Property(x => x.Status).HasMaxLength(20).HasConversion<string>()
                .HasDefaultValueSql("'Open'");
            e.Property(x => x.CreatedAt).HasColumnType("datetime").HasDefaultValueSql("GETDATE()");
            e.HasOne(x => x.Client).WithMany(u => u.Orders)
                .HasForeignKey(x => x.ClientId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ProcessingRecord>(e =>
        {
            e.ToTable("ProcessingRecords");
            e.HasIndex(x => x.BatchId).IsUnique();
            e.Property(x => x.Method).HasMaxLength(10).HasConversion<string>();
            e.Property(x => x.StartDate).HasColumnType("date");
            e.Property(x => x.EndDate).HasColumnType("date");
            e.Property(x => x.OutputWeight).HasColumnType("decimal(18,2)");
            e.Property(x => x.MoisturePercent).HasColumnType("decimal(5,2)");
            e.HasOne(x => x.Batch).WithOne(b => b.ProcessingRecord)
                .HasForeignKey<ProcessingRecord>(x => x.BatchId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<StageEvent>(e =>
        {
            e.ToTable("StageEvents");
            e.Property(x => x.Status).HasMaxLength(20).HasConversion<string>();
            e.Property(x => x.OccurredAt).HasColumnType("datetime").HasDefaultValueSql("GETDATE()");
            e.HasOne(x => x.Batch).WithMany(b => b.StageEvents)
                .HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.User).WithMany(u => u.StageEvents)
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Document>(e =>
        {
            e.ToTable("Documents");
            e.Property(x => x.DocType).HasMaxLength(30).HasConversion<string>();
            e.Property(x => x.Stage).HasMaxLength(20).HasConversion<string>();
            e.Property(x => x.UploadedAt).HasColumnType("datetime").HasDefaultValueSql("GETDATE()");
            e.HasOne(x => x.Batch).WithMany(b => b.Documents)
                .HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Order).WithMany(o => o.Documents)
                .HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.UploadedBy).WithMany(u => u.UploadedDocuments)
                .HasForeignKey(x => x.UploadedByUserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<QualityCheck>(e =>
        {
            e.ToTable("QualityChecks");
            e.HasKey(x => x.CheckId);
            e.HasIndex(x => x.BatchId).IsUnique();
            e.Property(x => x.Result).HasMaxLength(10).HasConversion<string>();
            e.Property(x => x.CheckedAt).HasColumnType("datetime").HasDefaultValueSql("GETDATE()");
            e.HasOne(x => x.Batch).WithOne(b => b.QualityCheck)
                .HasForeignKey<QualityCheck>(x => x.BatchId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Inspector).WithMany(u => u.QualityChecks)
                .HasForeignKey(x => x.InspectorId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Location>(e =>
        {
            e.ToTable("Locations");
            e.HasIndex(x => x.LocationName).IsUnique();
        });

        modelBuilder.Entity<WarehouseStorage>(e =>
        {
            e.ToTable("WarehouseStorage");
            e.HasKey(x => x.StorageId);
            e.HasIndex(x => x.BatchId).IsUnique();
            e.Property(x => x.ArrivalTime).HasColumnType("datetime").HasDefaultValueSql("GETDATE()");
            e.Property(x => x.DispatchedAt).HasColumnType("datetime");
            e.Property(x => x.Status).HasMaxLength(20).HasConversion(StorageStatusConverter)
                .HasDefaultValueSql("'In Storage'");
            e.HasOne(x => x.Batch).WithOne(b => b.WarehouseStorage)
                .HasForeignKey<WarehouseStorage>(x => x.BatchId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Operator).WithMany(u => u.WarehouseStorages)
                .HasForeignKey(x => x.OperatorId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AuditLog>(e =>
        {
            e.ToTable("AuditLog");
            e.HasKey(x => x.LogId);
            e.Property(x => x.CreatedAt).HasColumnType("datetime").HasDefaultValueSql("GETDATE()");
            e.HasOne(x => x.User).WithMany(u => u.AuditLogs)
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
