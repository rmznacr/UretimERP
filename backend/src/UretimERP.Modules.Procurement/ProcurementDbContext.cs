using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;

namespace UretimERP.Modules.Procurement;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PurchaseStatus { Draft, Confirmed, PartiallyReceived, Received, Cancelled }

public sealed class PurchaseOrder
{
    public Guid Id { get; set; }
    public string Number { get; set; } = "";
    public Guid SupplierId { get; set; }
    public string SupplierCode { get; set; } = "";
    public string SupplierName { get; set; } = "";
    public DateOnly OrderDate { get; set; }
    public DateOnly? ExpectedDate { get; set; }
    public Guid WarehouseId { get; set; }
    public string WarehouseCode { get; set; } = "";
    public string Currency { get; set; } = "";
    public decimal TotalAmount { get; set; }
    public PurchaseStatus Status { get; set; } = PurchaseStatus.Draft;
    public string? Description { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public List<PurchaseLine> Lines { get; set; } = [];
    public List<PurchaseEvent> Events { get; set; } = [];
}

public sealed class PurchaseLine
{
    public Guid Id { get; set; }
    public Guid PurchaseOrderId { get; set; }
    public PurchaseOrder Order { get; set; } = null!;
    public int Position { get; set; }
    public Guid ItemId { get; set; }
    public string Sku { get; set; } = "";
    public Guid UnitId { get; set; }
    public string UnitCode { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal ReceivedQuantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }
}

public sealed class PurchaseEvent
{
    public Guid Id { get; set; }
    public Guid PurchaseOrderId { get; set; }
    public PurchaseOrder Order { get; set; } = null!;
    public string Kind { get; set; } = "";
    public string IdempotencyKey { get; set; } = "";
    public string RequestHash { get; set; } = "";
    public string? ReceiptReference { get; set; }
    public string InventoryOperationIdsJson { get; set; } = "[]";
    public string ResultJson { get; set; } = "{}";
    public Guid ActorUserId { get; set; }
    public DateTime OccurredAtUtc { get; set; }
}

public sealed class ProcurementDbContext(DbContextOptions<ProcurementDbContext> options) : DbContext(options)
{
    public DbSet<PurchaseOrder> Orders => Set<PurchaseOrder>();
    public DbSet<PurchaseLine> Lines => Set<PurchaseLine>();
    public DbSet<PurchaseEvent> Events => Set<PurchaseEvent>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("procurement");
        model.Entity<PurchaseOrder>(entity =>
        {
            entity.ToTable("Orders", table => table.HasCheckConstraint("CK_Purchase_Total", "\"TotalAmount\" >= 0"));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Number).HasMaxLength(64).IsRequired();
            entity.Property(x => x.SupplierCode).HasMaxLength(32).IsRequired();
            entity.Property(x => x.SupplierName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.WarehouseCode).HasMaxLength(32).IsRequired();
            entity.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            entity.Property(x => x.TotalAmount).HasPrecision(28, 4);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(24);
            entity.Property(x => x.Description).HasMaxLength(500);
            entity.HasIndex(x => x.Number).IsUnique();
            entity.HasIndex(x => new { x.Status, x.OrderDate });
            entity.HasIndex(x => x.SupplierId);
        });
        model.Entity<PurchaseLine>(entity =>
        {
            entity.ToTable("Lines", table => table.HasCheckConstraint("CK_PurchaseLine_Amounts",
                "\"Quantity\" > 0 AND \"ReceivedQuantity\" >= 0 AND \"ReceivedQuantity\" <= \"Quantity\" AND \"UnitPrice\" >= 0 AND \"LineTotal\" >= 0"));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Sku).HasMaxLength(64).IsRequired();
            entity.Property(x => x.UnitCode).HasMaxLength(32).IsRequired();
            entity.Property(x => x.Quantity).HasPrecision(20, 6);
            entity.Property(x => x.ReceivedQuantity).HasPrecision(20, 6);
            entity.Property(x => x.UnitPrice).HasPrecision(20, 4);
            entity.Property(x => x.LineTotal).HasPrecision(28, 4);
            entity.HasOne(x => x.Order).WithMany(x => x.Lines).HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => new { x.PurchaseOrderId, x.Position }).IsUnique();
            entity.HasIndex(x => x.ItemId);
        });
        model.Entity<PurchaseEvent>(entity =>
        {
            entity.ToTable("Events");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Kind).HasMaxLength(32).IsRequired();
            entity.Property(x => x.IdempotencyKey).HasMaxLength(100).IsRequired();
            entity.Property(x => x.RequestHash).HasMaxLength(64).IsRequired();
            entity.Property(x => x.ReceiptReference).HasMaxLength(64);
            entity.Property(x => x.InventoryOperationIdsJson).HasColumnType("jsonb").IsRequired();
            entity.Property(x => x.ResultJson).HasColumnType("jsonb").IsRequired();
            entity.HasOne(x => x.Order).WithMany(x => x.Events).HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => x.IdempotencyKey).IsUnique();
            entity.HasIndex(x => x.ReceiptReference).IsUnique();
            entity.HasIndex(x => new { x.PurchaseOrderId, x.OccurredAtUtc });
        });
    }
}
