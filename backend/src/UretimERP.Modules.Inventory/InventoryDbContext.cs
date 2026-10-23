using Microsoft.EntityFrameworkCore;
using System.Text.Json.Serialization;

namespace UretimERP.Modules.Inventory;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MovementKind { OpeningBalance, Receipt, Issue, TransferOut, TransferIn, Adjustment, ReservationConsume, Reversal }
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ReservationStatus { Active, Released, Consumed }

public sealed class StockBalance
{
    public Guid ItemId { get; set; }
    public Guid WarehouseId { get; set; }
    public decimal OnHand { get; set; }
    public decimal Reserved { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}

public sealed class InventoryOperation
{
    public Guid Id { get; set; }
    public string IdempotencyKey { get; set; } = "";
    public string RequestHash { get; set; } = "";
    public string Kind { get; set; } = "";
    public string ResultJson { get; set; } = "";
    public Guid ActorUserId { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    public Guid? ReversesOperationId { get; set; }
    public Guid? ReservationId { get; set; }
    public List<StockEntry> Entries { get; set; } = [];
}

public sealed class StockEntry
{
    public Guid Id { get; set; }
    public Guid OperationId { get; set; }
    public InventoryOperation Operation { get; set; } = null!;
    public int Sequence { get; set; }
    public Guid ItemId { get; set; }
    public Guid WarehouseId { get; set; }
    public Guid UnitId { get; set; }
    public MovementKind Kind { get; set; }
    public decimal QuantityDelta { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    public Guid ActorUserId { get; set; }
    public string? Reason { get; set; }
    public string? SourceReference { get; set; }
    public Guid? ReversesEntryId { get; set; }
}

public sealed class StockReservation
{
    public Guid Id { get; set; }
    public Guid ItemId { get; set; }
    public Guid WarehouseId { get; set; }
    public Guid UnitId { get; set; }
    public decimal Quantity { get; set; }
    public decimal Remaining { get; set; }
    public ReservationStatus Status { get; set; }
    public Guid ActorUserId { get; set; }
    public string? SourceReference { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public List<ReservationEvent> Events { get; set; } = [];
}

public sealed class ReservationEvent
{
    public Guid Id { get; set; }
    public Guid ReservationId { get; set; }
    public StockReservation Reservation { get; set; } = null!;
    public Guid OperationId { get; set; }
    public string Kind { get; set; } = "";
    public decimal QuantityDelta { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    public Guid ActorUserId { get; set; }
    public string? Reason { get; set; }
}

public sealed class InventoryDbContext(DbContextOptions<InventoryDbContext> options) : DbContext(options)
{
    public DbSet<StockBalance> Balances => Set<StockBalance>();
    public DbSet<InventoryOperation> Operations => Set<InventoryOperation>();
    public DbSet<StockEntry> Entries => Set<StockEntry>();
    public DbSet<StockReservation> Reservations => Set<StockReservation>();
    public DbSet<ReservationEvent> ReservationEvents => Set<ReservationEvent>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("inventory");
        model.Entity<StockBalance>(entity =>
        {
            entity.ToTable("Balances", table =>
            {
                table.HasCheckConstraint("CK_Balances_Nonnegative", "\"OnHand\" >= 0 AND \"Reserved\" >= 0 AND \"Reserved\" <= \"OnHand\"");
            });
            entity.HasKey(x => new { x.ItemId, x.WarehouseId });
            entity.Property(x => x.OnHand).HasPrecision(20, 6);
            entity.Property(x => x.Reserved).HasPrecision(20, 6);
            entity.HasIndex(x => x.WarehouseId);
        });
        model.Entity<InventoryOperation>(entity =>
        {
            entity.ToTable("Operations");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.IdempotencyKey).HasMaxLength(100).IsRequired();
            entity.Property(x => x.RequestHash).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Kind).HasMaxLength(32).IsRequired();
            entity.Property(x => x.ResultJson).HasColumnType("jsonb").IsRequired();
            entity.HasIndex(x => x.IdempotencyKey).IsUnique();
            entity.HasIndex(x => x.ReversesOperationId).IsUnique().HasFilter("\"ReversesOperationId\" IS NOT NULL");
            entity.HasIndex(x => x.ReservationId);
            entity.HasOne<InventoryOperation>().WithMany().HasForeignKey(x => x.ReversesOperationId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<StockEntry>(entity =>
        {
            entity.ToTable("Entries", table => table.HasCheckConstraint("CK_Entries_Nonzero", "\"QuantityDelta\" <> 0"));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Kind).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.QuantityDelta).HasPrecision(20, 6);
            entity.Property(x => x.Reason).HasMaxLength(500);
            entity.Property(x => x.SourceReference).HasMaxLength(100);
            entity.HasOne(x => x.Operation).WithMany(x => x.Entries).HasForeignKey(x => x.OperationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<StockEntry>().WithMany().HasForeignKey(x => x.ReversesEntryId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => new { x.OperationId, x.Sequence }).IsUnique();
            entity.HasIndex(x => new { x.ItemId, x.WarehouseId, x.OccurredAtUtc });
        });
        model.Entity<StockReservation>(entity =>
        {
            entity.ToTable("Reservations", table => table.HasCheckConstraint("CK_Reservations_Amounts",
                "\"Quantity\" > 0 AND \"Remaining\" >= 0 AND \"Remaining\" <= \"Quantity\""));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Quantity).HasPrecision(20, 6);
            entity.Property(x => x.Remaining).HasPrecision(20, 6);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.SourceReference).HasMaxLength(100);
            entity.HasIndex(x => new { x.ItemId, x.WarehouseId, x.Status });
        });
        model.Entity<ReservationEvent>(entity =>
        {
            entity.ToTable("ReservationEvents", table => table.HasCheckConstraint("CK_ReservationEvents_Nonzero", "\"QuantityDelta\" <> 0"));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Kind).HasMaxLength(16);
            entity.Property(x => x.QuantityDelta).HasPrecision(20, 6);
            entity.Property(x => x.Reason).HasMaxLength(500);
            entity.HasOne(x => x.Reservation).WithMany(x => x.Events).HasForeignKey(x => x.ReservationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<InventoryOperation>().WithMany().HasForeignKey(x => x.OperationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => x.OperationId);
        });
    }
}
