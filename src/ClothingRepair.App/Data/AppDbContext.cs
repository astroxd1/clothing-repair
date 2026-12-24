using ClothingRepair.App.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ClothingRepair.App.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Client> Clients => Set<Client>();
    public DbSet<Master> Masters => Set<Master>();
    public DbSet<RepairService> Services => Set<RepairService>();
    public DbSet<RepairOrder> Orders => Set<RepairOrder>();
    public DbSet<GarmentItem> GarmentItems => Set<GarmentItem>();
    public DbSet<OrderServiceLine> OrderServiceLines => Set<OrderServiceLine>();
    public DbSet<UserAccount> UserAccounts => Set<UserAccount>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var moneyConverter = new ValueConverter<decimal, long>(
            value => decimal.ToInt64(decimal.Round(value * 100m, 0, MidpointRounding.AwayFromZero)),
            value => value / 100m);

        modelBuilder.Entity<Client>(entity =>
        {
            entity.Property(x => x.FullName).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Phone).HasMaxLength(32).IsRequired();
            entity.Property(x => x.Notes).HasMaxLength(600);
            entity.HasIndex(x => x.Phone);
        });

        modelBuilder.Entity<Master>(entity =>
        {
            entity.Property(x => x.FullName).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Phone).HasMaxLength(32);
            entity.HasMany(x => x.AssignedLines).WithOne(x => x.Master)
                .HasForeignKey(x => x.MasterId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<RepairService>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Description).HasMaxLength(500);
            entity.Property(x => x.BasePrice).HasConversion(moneyConverter).HasColumnType("INTEGER");
            entity.ToTable(table => table.HasCheckConstraint("CK_Services_BasePrice_NonNegative", "\"BasePrice\" >= 0"));
        });

        modelBuilder.Entity<RepairOrder>(entity =>
        {
            entity.Property(x => x.Status).HasConversion<int>();
            entity.Property(x => x.Comment).HasMaxLength(800);
            entity.HasOne(x => x.Client).WithMany(x => x.Orders)
                .HasForeignKey(x => x.ClientId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.CreatedBy).WithMany(x => x.CreatedOrders)
                .HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(x => x.Items).WithOne(x => x.RepairOrder)
                .HasForeignKey(x => x.RepairOrderId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(x => new { x.Status, x.PlannedReadyAt });
        });

        modelBuilder.Entity<GarmentItem>(entity =>
        {
            entity.Property(x => x.Description).HasMaxLength(160).IsRequired();
            entity.Property(x => x.DefectDescription).HasMaxLength(600);
            entity.HasMany(x => x.Services).WithOne(x => x.GarmentItem)
                .HasForeignKey(x => x.GarmentItemId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OrderServiceLine>(entity =>
        {
            entity.Property(x => x.UnitPrice).HasConversion(moneyConverter).HasColumnType("INTEGER");
            entity.HasOne(x => x.RepairService).WithMany(x => x.OrderLines)
                .HasForeignKey(x => x.RepairServiceId).OnDelete(DeleteBehavior.Restrict);
            entity.ToTable(table =>
            {
                table.HasCheckConstraint("CK_OrderServiceLines_Quantity_Positive", "\"Quantity\" > 0");
                table.HasCheckConstraint("CK_OrderServiceLines_UnitPrice_NonNegative", "\"UnitPrice\" >= 0");
            });
        });

        modelBuilder.Entity<UserAccount>(entity =>
        {
            entity.Property(x => x.UserName).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Password).HasMaxLength(128).IsRequired();
            entity.Property(x => x.Role).HasConversion<int>();
            entity.HasIndex(x => x.UserName).IsUnique();
            entity.HasIndex(x => x.MasterId).IsUnique();
            entity.HasOne(x => x.Master).WithOne(x => x.Account)
                .HasForeignKey<UserAccount>(x => x.MasterId).OnDelete(DeleteBehavior.Restrict);
            entity.ToTable(table => table.HasCheckConstraint(
                "CK_UserAccounts_RoleMaster",
                "(\"Role\" = 0 AND \"MasterId\" IS NULL) OR (\"Role\" = 1 AND \"MasterId\" IS NOT NULL)"));
        });

        base.OnModelCreating(modelBuilder);
    }
}
