using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;

namespace UretimERP.Modules.ProductionOrders;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ProductionStatus { Draft, Released, InProgress, Completed, Cancelled }

public sealed class ProductionOrder
{
    public Guid Id { get; set; }
    public string Number { get; set; } = "";
    public Guid ProductId { get; set; }
    public string ProductSku { get; set; } = "";
    public Guid ProductUnitId { get; set; }
    public string ProductUnitCode { get; set; } = "";
    public Guid BomId { get; set; }
    public string BomCode { get; set; } = "";
    public int BomVersion { get; set; }
    public decimal BomBaseQuantity { get; set; }
    public decimal PlannedQuantity { get; set; }
    public decimal ProducedQuantity { get; set; }
    public Guid SourceWarehouseId { get; set; }
    public string SourceWarehouseCode { get; set; } = "";
    public Guid TargetWarehouseId { get; set; }
    public string TargetWarehouseCode { get; set; } = "";
    public DateTime? PlannedStartUtc { get; set; }
    public DateTime? PlannedEndUtc { get; set; }
    public DateTime? ActualStartUtc { get; set; }
    public DateTime? ActualEndUtc { get; set; }
    public ProductionStatus Status { get; set; } = ProductionStatus.Draft;
    public string? Description { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public List<ProductionMaterial> Materials { get; set; } = [];
    public List<ProductionReservation> Reservations { get; set; } = [];
    public List<ProductionEvent> Events { get; set; } = [];
}

public sealed class ProductionMaterial
{
    public Guid Id { get; set; }
    public Guid ProductionOrderId { get; set; }
    public ProductionOrder Order { get; set; } = null!;
    public int Position { get; set; }
    public Guid ItemId { get; set; }
    public string Sku { get; set; } = "";
    public Guid UnitId { get; set; }
    public string UnitCode { get; set; } = "";
    public decimal QuantityPerBom { get; set; }
}

public sealed class ProductionReservation
{
    public Guid Id { get; set; }
    public Guid ProductionOrderId { get; set; }
    public ProductionOrder Order { get; set; } = null!;
    public Guid ItemId { get; set; }
    public Guid UnitId { get; set; }
    public decimal RequiredQuantity { get; set; }
    public Guid InventoryReservationId { get; set; }
}

public sealed class ProductionEvent
{
    public Guid Id { get; set; }
    public Guid ProductionOrderId { get; set; }
    public ProductionOrder Order { get; set; } = null!;
    public string Kind { get; set; } = "";
    public string IdempotencyKey { get; set; } = "";
    public string RequestHash { get; set; } = "";
    public string ResultJson { get; set; } = "";
    public decimal? OutputQuantity { get; set; }
    public string InventoryOperationIdsJson { get; set; } = "[]";
    public Guid ActorUserId { get; set; }
    public DateTime OccurredAtUtc { get; set; }
}

public sealed class ProductionOrderDbContext(DbContextOptions<ProductionOrderDbContext> options) : DbContext(options)
{
    public DbSet<ProductionOrder> Orders => Set<ProductionOrder>();
    public DbSet<ProductionMaterial> Materials => Set<ProductionMaterial>();
    public DbSet<ProductionReservation> Reservations => Set<ProductionReservation>();
    public DbSet<ProductionEvent> Events => Set<ProductionEvent>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("production");
        model.Entity<ProductionOrder>(entity =>
        {
            entity.ToTable("Orders", table => table.HasCheckConstraint("CK_Orders_Quantity",
                "\"PlannedQuantity\" > 0 AND \"ProducedQuantity\" >= 0 AND \"ProducedQuantity\" <= \"PlannedQuantity\""));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Number).HasMaxLength(64).IsRequired();
            entity.Property(x => x.ProductSku).HasMaxLength(64).IsRequired();
            entity.Property(x => x.ProductUnitCode).HasMaxLength(32).IsRequired();
            entity.Property(x => x.BomCode).HasMaxLength(64).IsRequired();
            entity.Property(x => x.SourceWarehouseCode).HasMaxLength(32).IsRequired();
            entity.Property(x => x.TargetWarehouseCode).HasMaxLength(32).IsRequired();
            entity.Property(x => x.Description).HasMaxLength(500);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.BomBaseQuantity).HasPrecision(20, 6);
            entity.Property(x => x.PlannedQuantity).HasPrecision(20, 6);
            entity.Property(x => x.ProducedQuantity).HasPrecision(20, 6);
            entity.HasIndex(x => x.Number).IsUnique();
            entity.HasIndex(x => new { x.Status, x.PlannedStartUtc });
            entity.HasIndex(x => x.ProductId);
        });
        model.Entity<ProductionMaterial>(entity =>
        {
            entity.ToTable("Materials", table => table.HasCheckConstraint("CK_Materials_Quantity", "\"QuantityPerBom\" > 0"));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Sku).HasMaxLength(64).IsRequired();
            entity.Property(x => x.UnitCode).HasMaxLength(32).IsRequired();
            entity.Property(x => x.QuantityPerBom).HasPrecision(20, 6);
            entity.HasOne(x => x.Order).WithMany(x => x.Materials).HasForeignKey(x => x.ProductionOrderId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => new { x.ProductionOrderId, x.Position }).IsUnique();
        });
        model.Entity<ProductionReservation>(entity =>
        {
            entity.ToTable("Reservations", table => table.HasCheckConstraint("CK_ProductionReservations_Quantity", "\"RequiredQuantity\" > 0"));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.RequiredQuantity).HasPrecision(20, 6);
            entity.HasOne(x => x.Order).WithMany(x => x.Reservations).HasForeignKey(x => x.ProductionOrderId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => new { x.ProductionOrderId, x.ItemId }).IsUnique();
            entity.HasIndex(x => x.InventoryReservationId).IsUnique();
        });
        model.Entity<ProductionEvent>(entity =>
        {
            entity.ToTable("Events");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Kind).HasMaxLength(32).IsRequired();
            entity.Property(x => x.IdempotencyKey).HasMaxLength(100).IsRequired();
            entity.Property(x => x.RequestHash).HasMaxLength(64).IsRequired();
            entity.Property(x => x.ResultJson).HasColumnType("jsonb").IsRequired();
            entity.Property(x => x.InventoryOperationIdsJson).HasColumnType("jsonb").IsRequired();
            entity.Property(x => x.OutputQuantity).HasPrecision(20, 6);
            entity.HasOne(x => x.Order).WithMany(x => x.Events).HasForeignKey(x => x.ProductionOrderId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => x.IdempotencyKey).IsUnique();
            entity.HasIndex(x => new { x.ProductionOrderId, x.OccurredAtUtc });
        });
    }
}
