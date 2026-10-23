using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;

namespace UretimERP.Modules.Sales;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SalesStatus { Draft, Confirmed, PartiallyShipped, Shipped, Cancelled }

public sealed class Customer
{
    public Guid Id { get; set; }
    public string Code { get; set; } = "";
    public string CompanyName { get; set; } = "";
    public string? ContactName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class SalesOrder
{
    public Guid Id { get; set; }
    public string Number { get; set; } = "";
    public Guid CustomerId { get; set; }
    public string CustomerCode { get; set; } = "";
    public string CustomerName { get; set; } = "";
    public DateOnly OrderDate { get; set; }
    public DateOnly? ExpectedDate { get; set; }
    public Guid WarehouseId { get; set; }
    public string WarehouseCode { get; set; } = "";
    public string Currency { get; set; } = "";
    public decimal TotalAmount { get; set; }
    public SalesStatus Status { get; set; } = SalesStatus.Draft;
    public string? Description { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public List<SalesLine> Lines { get; set; } = [];
    public List<SalesEvent> Events { get; set; } = [];
}

public sealed class SalesLine
{
    public Guid Id { get; set; }
    public Guid SalesOrderId { get; set; }
    public SalesOrder Order { get; set; } = null!;
    public int Position { get; set; }
    public Guid ItemId { get; set; }
    public string Sku { get; set; } = "";
    public Guid UnitId { get; set; }
    public string UnitCode { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal AllocatedQuantity { get; set; }
    public decimal ShippedQuantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }
    public List<SalesAllocation> Allocations { get; set; } = [];
}

public sealed class SalesAllocation
{
    public Guid Id { get; set; }
    public Guid SalesLineId { get; set; }
    public SalesLine Line { get; set; } = null!;
    public Guid InventoryReservationId { get; set; }
    public decimal Quantity { get; set; }
    public decimal ConsumedQuantity { get; set; }
    public bool Released { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public sealed class SalesEvent
{
    public Guid Id { get; set; }
    public Guid SalesOrderId { get; set; }
    public SalesOrder Order { get; set; } = null!;
    public string Kind { get; set; } = "";
    public string IdempotencyKey { get; set; } = "";
    public string RequestHash { get; set; } = "";
    public string? ShipmentReference { get; set; }
    public string InventoryOperationIdsJson { get; set; } = "[]";
    public string ResultJson { get; set; } = "{}";
    public Guid ActorUserId { get; set; }
    public DateTime OccurredAtUtc { get; set; }
}

public sealed class SalesDbContext(DbContextOptions<SalesDbContext> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<SalesOrder> Orders => Set<SalesOrder>();
    public DbSet<SalesLine> Lines => Set<SalesLine>();
    public DbSet<SalesAllocation> Allocations => Set<SalesAllocation>();
    public DbSet<SalesEvent> Events => Set<SalesEvent>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("sales");
        model.Entity<Customer>(entity =>
        {
            entity.ToTable("Customers"); entity.HasKey(x => x.Id);
            entity.Property(x => x.Code).HasMaxLength(32).IsRequired();
            entity.Property(x => x.CompanyName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.ContactName).HasMaxLength(120);
            entity.Property(x => x.Email).HasMaxLength(254);
            entity.Property(x => x.Phone).HasMaxLength(50);
            entity.HasIndex(x => x.Code).IsUnique();
        });
        model.Entity<SalesOrder>(entity =>
        {
            entity.ToTable("Orders", table => table.HasCheckConstraint("CK_Sales_Total", "\"TotalAmount\" >= 0"));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Number).HasMaxLength(64).IsRequired();
            entity.Property(x => x.CustomerCode).HasMaxLength(32).IsRequired();
            entity.Property(x => x.CustomerName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.WarehouseCode).HasMaxLength(32).IsRequired();
            entity.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            entity.Property(x => x.TotalAmount).HasPrecision(28, 4);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(24);
            entity.Property(x => x.Description).HasMaxLength(500);
            entity.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => x.Number).IsUnique();
            entity.HasIndex(x => new { x.Status, x.OrderDate });
        });
        model.Entity<SalesLine>(entity =>
        {
            entity.ToTable("Lines", table => table.HasCheckConstraint("CK_SalesLine_Amounts",
                "\"Quantity\" > 0 AND \"AllocatedQuantity\" >= 0 AND \"AllocatedQuantity\" <= \"Quantity\" AND \"ShippedQuantity\" >= 0 AND \"ShippedQuantity\" <= \"AllocatedQuantity\" AND \"UnitPrice\" >= 0 AND \"LineTotal\" >= 0"));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Sku).HasMaxLength(64).IsRequired();
            entity.Property(x => x.UnitCode).HasMaxLength(32).IsRequired();
            entity.Property(x => x.Quantity).HasPrecision(20, 6);
            entity.Property(x => x.AllocatedQuantity).HasPrecision(20, 6);
            entity.Property(x => x.ShippedQuantity).HasPrecision(20, 6);
            entity.Property(x => x.UnitPrice).HasPrecision(20, 4);
            entity.Property(x => x.LineTotal).HasPrecision(28, 4);
            entity.HasOne(x => x.Order).WithMany(x => x.Lines).HasForeignKey(x => x.SalesOrderId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => new { x.SalesOrderId, x.Position }).IsUnique();
            entity.HasIndex(x => x.ItemId);
        });
        model.Entity<SalesAllocation>(entity =>
        {
            entity.ToTable("Allocations", table => table.HasCheckConstraint("CK_Allocation_Quantity",
                "\"Quantity\" > 0 AND \"ConsumedQuantity\" >= 0 AND \"ConsumedQuantity\" <= \"Quantity\""));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Quantity).HasPrecision(20, 6);
            entity.Property(x => x.ConsumedQuantity).HasPrecision(20, 6);
            entity.HasOne(x => x.Line).WithMany(x => x.Allocations).HasForeignKey(x => x.SalesLineId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => x.InventoryReservationId).IsUnique();
        });
        model.Entity<SalesEvent>(entity =>
        {
            entity.ToTable("Events"); entity.HasKey(x => x.Id);
            entity.Property(x => x.Kind).HasMaxLength(32).IsRequired();
            entity.Property(x => x.IdempotencyKey).HasMaxLength(100).IsRequired();
            entity.Property(x => x.RequestHash).HasMaxLength(64).IsRequired();
            entity.Property(x => x.ShipmentReference).HasMaxLength(64);
            entity.Property(x => x.InventoryOperationIdsJson).HasColumnType("jsonb").IsRequired();
            entity.Property(x => x.ResultJson).HasColumnType("jsonb").IsRequired();
            entity.HasOne(x => x.Order).WithMany(x => x.Events).HasForeignKey(x => x.SalesOrderId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => x.IdempotencyKey).IsUnique();
            entity.HasIndex(x => x.ShipmentReference).IsUnique();
            entity.HasIndex(x => new { x.SalesOrderId, x.OccurredAtUtc });
        });
    }
}
