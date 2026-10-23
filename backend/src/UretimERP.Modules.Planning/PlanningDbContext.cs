using Microsoft.EntityFrameworkCore;

namespace UretimERP.Modules.Planning;

public sealed class ItemPlanningPolicy
{
    public Guid ItemId { get; set; }
    public int? PurchaseLeadDays { get; set; }
    public int? ProductionLeadDays { get; set; }
    public Guid? PreferredSupplierId { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}

public sealed class PlanningRun
{
    public Guid Id { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public bool PoolWarehouses { get; set; }
    public string AlgorithmVersion { get; set; } = "M7-1";
    public string SourceHash { get; set; } = "";
    public string SnapshotJson { get; set; } = "{}";
    public Guid ActorUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public List<PlanningBucket> Buckets { get; set; } = [];
    public List<PlanningRecommendation> Recommendations { get; set; } = [];
    public List<PlanningWarning> Warnings { get; set; } = [];
}

public sealed class PlanningBucket
{
    public Guid Id { get; set; }
    public Guid PlanningRunId { get; set; }
    public Guid ItemId { get; set; }
    public string Sku { get; set; } = "";
    public Guid WarehouseId { get; set; }
    public string WarehouseCode { get; set; } = "";
    public Guid UnitId { get; set; }
    public string UnitCode { get; set; } = "";
    public DateOnly Date { get; set; }
    public decimal GrossRequirements { get; set; }
    public decimal CoveredByReservations { get; set; }
    public decimal AvailableInventory { get; set; }
    public decimal ScheduledReceipts { get; set; }
    public decimal NetRequirements { get; set; }
    public decimal PlannedOrderReceipts { get; set; }
    public decimal PlannedOrderReleases { get; set; }
    public decimal ProjectedAvailable { get; set; }
}

public sealed class PlanningRecommendation
{
    public Guid Id { get; set; }
    public Guid PlanningRunId { get; set; }
    public string Kind { get; set; } = "";
    public Guid ItemId { get; set; }
    public string Sku { get; set; } = "";
    public Guid WarehouseId { get; set; }
    public string WarehouseCode { get; set; } = "";
    public Guid UnitId { get; set; }
    public string UnitCode { get; set; } = "";
    public decimal Quantity { get; set; }
    public DateOnly NeedDate { get; set; }
    public DateOnly ReleaseDate { get; set; }
    public Guid? BomId { get; set; }
    public string? BomCode { get; set; }
    public int? BomVersion { get; set; }
    public Guid? SupplierId { get; set; }
    public string? SupplierCode { get; set; }
    public string Reason { get; set; } = "";
    public string PeggingJson { get; set; } = "[]";
}

public sealed class PlanningWarning
{
    public Guid Id { get; set; }
    public Guid PlanningRunId { get; set; }
    public string Code { get; set; } = "";
    public string Message { get; set; } = "";
    public Guid? ItemId { get; set; }
    public Guid? SourceId { get; set; }
    public DateOnly? Date { get; set; }
}

public sealed class PlanningDbContext(DbContextOptions<PlanningDbContext> options) : DbContext(options)
{
    public DbSet<ItemPlanningPolicy> Policies => Set<ItemPlanningPolicy>();
    public DbSet<PlanningRun> Runs => Set<PlanningRun>();
    public DbSet<PlanningBucket> Buckets => Set<PlanningBucket>();
    public DbSet<PlanningRecommendation> Recommendations => Set<PlanningRecommendation>();
    public DbSet<PlanningWarning> Warnings => Set<PlanningWarning>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("planning");
        model.Entity<ItemPlanningPolicy>(e =>
        {
            e.ToTable("ItemPolicies", table => table.HasCheckConstraint("CK_ItemPolicies_LeadDays",
                "(\"PurchaseLeadDays\" IS NULL OR \"PurchaseLeadDays\" BETWEEN 0 AND 365) AND (\"ProductionLeadDays\" IS NULL OR \"ProductionLeadDays\" BETWEEN 0 AND 365)"));
            e.HasKey(x => x.ItemId);
        });
        model.Entity<PlanningRun>(e =>
        {
            e.ToTable("Runs", table => table.HasCheckConstraint("CK_PlanningRun_Horizon", "\"EndDate\" >= \"StartDate\""));
            e.HasKey(x => x.Id);
            e.Property(x => x.AlgorithmVersion).HasMaxLength(32).IsRequired();
            e.Property(x => x.SourceHash).HasMaxLength(64).IsRequired();
            e.Property(x => x.SnapshotJson).HasColumnType("jsonb").IsRequired();
            e.HasIndex(x => x.CreatedAtUtc);
            e.HasIndex(x => x.SourceHash);
        });
        model.Entity<PlanningBucket>(e =>
        {
            e.ToTable("Buckets"); e.HasKey(x => x.Id);
            e.HasOne<PlanningRun>().WithMany(x => x.Buckets).HasForeignKey(x => x.PlanningRunId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.PlanningRunId, x.ItemId, x.WarehouseId, x.Date }).IsUnique();
            e.Property(x => x.Sku).HasMaxLength(64).IsRequired();
            e.Property(x => x.WarehouseCode).HasMaxLength(32).IsRequired();
            e.Property(x => x.UnitCode).HasMaxLength(32).IsRequired();
            foreach (var property in new[] { nameof(PlanningBucket.GrossRequirements), nameof(PlanningBucket.CoveredByReservations),
                nameof(PlanningBucket.AvailableInventory), nameof(PlanningBucket.ScheduledReceipts), nameof(PlanningBucket.NetRequirements),
                nameof(PlanningBucket.PlannedOrderReceipts), nameof(PlanningBucket.PlannedOrderReleases), nameof(PlanningBucket.ProjectedAvailable) })
                e.Property(property).HasPrecision(20, 6);
        });
        model.Entity<PlanningRecommendation>(e =>
        {
            e.ToTable("Recommendations", table => table.HasCheckConstraint("CK_Recommendation_Quantity", "\"Quantity\" > 0"));
            e.HasKey(x => x.Id);
            e.HasOne<PlanningRun>().WithMany(x => x.Recommendations).HasForeignKey(x => x.PlanningRunId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.PlanningRunId, x.Kind, x.NeedDate });
            e.HasIndex(x => new { x.PlanningRunId, x.ItemId });
            e.Property(x => x.Kind).HasMaxLength(16).IsRequired();
            e.Property(x => x.Sku).HasMaxLength(64).IsRequired();
            e.Property(x => x.WarehouseCode).HasMaxLength(32).IsRequired();
            e.Property(x => x.UnitCode).HasMaxLength(32).IsRequired();
            e.Property(x => x.Quantity).HasPrecision(20, 6);
            e.Property(x => x.BomCode).HasMaxLength(64);
            e.Property(x => x.SupplierCode).HasMaxLength(32);
            e.Property(x => x.Reason).HasMaxLength(500).IsRequired();
            e.Property(x => x.PeggingJson).HasColumnType("jsonb").IsRequired();
        });
        model.Entity<PlanningWarning>(e =>
        {
            e.ToTable("Warnings"); e.HasKey(x => x.Id);
            e.HasOne<PlanningRun>().WithMany(x => x.Warnings).HasForeignKey(x => x.PlanningRunId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.PlanningRunId, x.Code });
            e.Property(x => x.Code).HasMaxLength(48).IsRequired();
            e.Property(x => x.Message).HasMaxLength(500).IsRequired();
        });
    }
}
