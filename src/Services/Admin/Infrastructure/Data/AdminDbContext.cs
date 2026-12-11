using Microsoft.EntityFrameworkCore;
using Svara.Admin.Domain.Entities;

namespace Svara.Admin.Infrastructure.Data;

public sealed class AdminDbContext : DbContext
{
    public AdminDbContext(DbContextOptions<AdminDbContext> options) : base(options) { }

    public DbSet<AdminUser> AdminUsers => Set<AdminUser>();
    public DbSet<AuditLogEntry> AuditLogEntries => Set<AuditLogEntry>();
    public DbSet<DualControlRequest> DualControlRequests => Set<DualControlRequest>();
    public DbSet<BotTableSetting> BotTableSettings => Set<BotTableSetting>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AdminUser>(e =>
        {
            e.HasKey(a => a.Id);
            e.Property(a => a.Email).IsRequired().HasMaxLength(256);
            e.HasIndex(a => a.Email).IsUnique();
            e.Property(a => a.DisplayName).IsRequired().HasMaxLength(100);
            e.Property(a => a.PasswordHash).IsRequired();

            // Backup codes (at most 10 short hex strings) stored as one comma-delimited column via
            // the private BackupCodeHashesRaw property, not worth a child table or array/JSON mapping.
            e.Property<string>("BackupCodeHashesRaw").HasColumnName("BackupCodeHashes").HasMaxLength(2000).IsRequired();
            e.Ignore(a => a.BackupCodeHashes);
        });

        modelBuilder.Entity<AuditLogEntry>(e =>
        {
            e.HasKey(a => a.Id);
            e.Property(a => a.Action).IsRequired().HasMaxLength(100);
            e.Property(a => a.TargetType).HasMaxLength(100);
            e.Property(a => a.TargetId).HasMaxLength(100);
            e.Property(a => a.MetadataJson).HasColumnType("jsonb");
            // Descending index supports "recent activity" queries, the common access pattern.
            e.HasIndex(a => a.OccurredAt).IsDescending(true);
            e.HasIndex(a => a.ActorAdminUserId);
        });

        modelBuilder.Entity<DualControlRequest>(e =>
        {
            e.HasKey(d => d.Id);
            e.Property(d => d.PayloadJson).IsRequired().HasColumnType("jsonb");
            e.Property(d => d.Reason).IsRequired().HasMaxLength(500);
            e.Property(d => d.ActionType).HasConversion<string>().HasMaxLength(50);
            e.Property(d => d.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(d => d.ResolutionNote).HasMaxLength(500);
            e.HasIndex(d => d.Status);
        });

        modelBuilder.Entity<BotTableSetting>(e =>
        {
            e.HasKey(b => b.TableName);
            e.Property(b => b.TableName).HasMaxLength(100);
        });
    }
}
