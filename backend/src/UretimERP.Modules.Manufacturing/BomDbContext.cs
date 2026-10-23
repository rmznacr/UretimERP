using Microsoft.EntityFrameworkCore;
using System.Text.Json.Serialization;

namespace UretimERP.Modules.Manufacturing;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum BomStatus { Draft, Released, Archived }

public sealed class Bom
{
    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    public string Code { get; set; } = "";
    public int Version { get; set; }
    public decimal BaseQuantity { get; set; }
    public Guid BaseUnitId { get; set; }
    public BomStatus Status { get; set; } = BomStatus.Draft;
    public bool IsDefault { get; set; }
    public long Revision { get; set; } = 1;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public List<BomLine> Lines { get; set; } = [];
}

public sealed class BomLine
{
    public Guid Id { get; set; }
    public Guid BomId { get; set; }
    public Bom Bom { get; set; } = null!;
    public int Position { get; set; }
    public Guid ComponentItemId { get; set; }
    public decimal Quantity { get; set; }
    public Guid UnitId { get; set; }
    public Guid? ChildBomId { get; set; }
}

public sealed class BomAuditEvent
{
    public Guid Id { get; set; }
    public Guid BomId { get; set; }
    public string Kind { get; set; } = "";
    public Guid ActorUserId { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    public string SourceReference { get; set; } = "";
}

public sealed class BomDbContext(DbContextOptions<BomDbContext> options) : DbContext(options)
{
    public DbSet<BomAuditEvent> BomAuditEvents => Set<BomAuditEvent>();
    public DbSet<Bom> Boms => Set<Bom>();
    public DbSet<BomLine> Lines => Set<BomLine>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("manufacturing");
        model.Entity<BomAuditEvent>(entity =>
        {
            entity.ToTable("BomAuditEvents");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Kind).HasMaxLength(16).IsRequired();
            entity.Property(x => x.SourceReference).HasMaxLength(100).IsRequired();
            entity.HasOne<Bom>().WithMany().HasForeignKey(x => x.BomId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => new { x.BomId, x.OccurredAtUtc });
        });
        model.Entity<Bom>(entity =>
        {
            entity.ToTable("Boms", table =>
            {
                table.HasCheckConstraint("CK_Boms_BaseQuantity", "\"BaseQuantity\" > 0");
                table.HasCheckConstraint("CK_Boms_Version", "\"Version\" > 0");
                table.HasCheckConstraint("CK_Boms_DefaultStatus", "NOT \"IsDefault\" OR \"Status\" = 'Released'");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Code).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            entity.Property(x => x.BaseQuantity).HasPrecision(20, 6);
            entity.Property(x => x.Revision).IsConcurrencyToken();
            entity.HasIndex(x => new { x.Code, x.Version }).IsUnique();
            entity.HasIndex(x => new { x.ProductId, x.Version }).IsUnique();
            entity.HasIndex(x => x.ProductId).IsUnique().HasFilter("\"IsDefault\" = true AND \"Status\" = 'Released'").HasDatabaseName("UX_Boms_OneDefaultReleased");
            entity.HasIndex(x => new { x.Status, x.ProductId });
        });
        model.Entity<BomLine>(entity =>
        {
            entity.ToTable("BomLines", table => table.HasCheckConstraint("CK_BomLines_Quantity", "\"Quantity\" > 0"));
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Quantity).HasPrecision(20, 6);
            entity.HasOne(x => x.Bom).WithMany(x => x.Lines).HasForeignKey(x => x.BomId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => new { x.BomId, x.Position }).IsUnique();
            entity.HasIndex(x => x.ComponentItemId);
            entity.HasIndex(x => x.ChildBomId);
            entity.HasOne<Bom>().WithMany().HasForeignKey(x => x.ChildBomId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
