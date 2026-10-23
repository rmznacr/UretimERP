using Microsoft.EntityFrameworkCore;
using System.Text.Json.Serialization;

namespace UretimERP.Modules.Catalog;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ItemKind { RawMaterial, SemiFinished, FinishedProduct, Consumable }

public sealed class Unit
{
    public Guid Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Symbol { get; set; } = "";
    public bool IsActive { get; set; } = true;
}

public sealed class Item
{
    public Guid Id { get; set; }
    public string Sku { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public ItemKind Kind { get; set; }
    public Guid BaseUnitId { get; set; }
    public Unit BaseUnit { get; set; } = null!;
    public bool IsActive { get; set; } = true;
    public List<ItemSupplier> Suppliers { get; set; } = [];
}

public sealed class Warehouse
{
    public Guid Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class Supplier
{
    public Guid Id { get; set; }
    public string Code { get; set; } = "";
    public string CompanyName { get; set; } = "";
    public string? ContactName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ItemSupplier
{
    public Guid ItemId { get; set; }
    public Item Item { get; set; } = null!;
    public Guid SupplierId { get; set; }
    public Supplier Supplier { get; set; } = null!;
}

public sealed class ItemAuditEvent
{
    public Guid Id { get; set; }
    public Guid ItemId { get; set; }
    public string Kind { get; set; } = "";
    public Guid ActorUserId { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    public string SourceReference { get; set; } = "";
}

public sealed class CatalogDbContext(DbContextOptions<CatalogDbContext> options) : DbContext(options)
{
    public DbSet<ItemAuditEvent> ItemAuditEvents => Set<ItemAuditEvent>();
    public DbSet<Unit> Units => Set<Unit>();
    public DbSet<Item> Items => Set<Item>();
    public DbSet<Warehouse> Warehouses => Set<Warehouse>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<ItemSupplier> ItemSuppliers => Set<ItemSupplier>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("catalog");
        model.Entity<ItemAuditEvent>(entity =>
        {
            entity.ToTable("ItemAuditEvents");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Kind).HasMaxLength(16).IsRequired();
            entity.Property(x => x.SourceReference).HasMaxLength(100).IsRequired();
            entity.HasOne<Item>().WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => new { x.ItemId, x.OccurredAtUtc });
        });
        model.Entity<Unit>(entity =>
        {
            entity.ToTable("Units", table => table.HasCheckConstraint("CK_Units_Code_Upper", "\"Code\" = upper(\"Code\")"));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Code).HasMaxLength(32).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Symbol).HasMaxLength(16).IsRequired();
            entity.HasIndex(x => x.Code).IsUnique();
        });
        model.Entity<Item>(entity =>
        {
            entity.ToTable("Items", table => table.HasCheckConstraint("CK_Items_Sku_Upper", "\"Sku\" = upper(\"Sku\")"));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Sku).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Description).HasMaxLength(1000);
            entity.Property(x => x.Kind).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.HasIndex(x => x.Sku).IsUnique();
            entity.HasIndex(x => new { x.Kind, x.IsActive });
            entity.HasOne(x => x.BaseUnit).WithMany().HasForeignKey(x => x.BaseUnitId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<Warehouse>(entity =>
        {
            entity.ToTable("Warehouses", table => table.HasCheckConstraint("CK_Warehouses_Code_Upper", "\"Code\" = upper(\"Code\")"));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Code).HasMaxLength(32).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Description).HasMaxLength(1000);
            entity.HasIndex(x => x.Code).IsUnique();
        });
        model.Entity<Supplier>(entity =>
        {
            entity.ToTable("Suppliers", table => table.HasCheckConstraint("CK_Suppliers_Code_Upper", "\"Code\" = upper(\"Code\")"));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Code).HasMaxLength(32).IsRequired();
            entity.Property(x => x.CompanyName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.ContactName).HasMaxLength(200);
            entity.Property(x => x.Email).HasMaxLength(254);
            entity.Property(x => x.Phone).HasMaxLength(50);
            entity.HasIndex(x => x.Code).IsUnique();
        });
        model.Entity<ItemSupplier>(entity =>
        {
            entity.ToTable("ItemSuppliers");
            entity.HasKey(x => new { x.ItemId, x.SupplierId });
            entity.HasIndex(x => x.SupplierId);
            entity.HasOne(x => x.Item).WithMany(x => x.Suppliers).HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Supplier).WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
