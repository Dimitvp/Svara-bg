using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Svara.Identity.Domain;

namespace Svara.Identity.Data;

public sealed class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options) { }

    public DbSet<UserProfile>          UserProfiles          { get; set; } = null!;
    public DbSet<UsernameHistory>      UsernameHistories     { get; set; } = null!;
    public DbSet<ChipReplenishment>    ChipReplenishments    { get; set; } = null!;
    public DbSet<PlayerModerationEvent> PlayerModerationEvents { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<UserProfile>(e =>
        {
            e.HasKey(p => p.UserId);
            e.Property(p => p.Chips).HasColumnType("numeric(18,2)");
            e.Property(p => p.AvatarUrl).HasMaxLength(512);
            e.Property(p => p.LastStreakClaimDate).HasColumnType("date");
            e.HasOne<ApplicationUser>()
             .WithOne()
             .HasForeignKey<UserProfile>(p => p.UserId)
             .OnDelete(DeleteBehavior.Cascade);
            // F1a defense-in-depth: the application layer (InternalController) is the primary
            // guard against a negative balance, but this backstops any future code path that
            // forgets it.
            e.ToTable(t => t.HasCheckConstraint("CK_UserProfiles_Chips_NonNegative", "\"Chips\" >= 0"));
        });

        builder.Entity<UsernameHistory>(e =>
        {
            e.HasKey(h => h.Id);
            e.Property(h => h.Username).HasMaxLength(32).IsRequired();
            e.HasIndex(h => h.UserId);
            e.HasOne<ApplicationUser>()
             .WithMany()
             .HasForeignKey(h => h.UserId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ChipReplenishment>(e =>
        {
            e.HasKey(r => r.Id);
            e.Property(r => r.AmountAdded).HasColumnType("numeric(18,2)");
            e.Property(r => r.BalanceBefore).HasColumnType("numeric(18,2)");
            e.Property(r => r.BalanceAfter).HasColumnType("numeric(18,2)");
            e.Property(r => r.Reason).HasConversion<string>().HasMaxLength(32);
            e.Property(r => r.Note).HasMaxLength(500);
            e.HasIndex(r => r.UserId);
            e.HasIndex(r => new { r.UserId, r.TriggeredAt });
            e.HasOne<ApplicationUser>()
             .WithMany()
             .HasForeignKey(r => r.UserId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<PlayerModerationEvent>(e =>
        {
            e.HasKey(m => m.Id);
            e.Property(m => m.Action).HasConversion<string>().HasMaxLength(16);
            e.Property(m => m.Reason).IsRequired().HasMaxLength(500);
            e.HasIndex(m => new { m.UserId, m.OccurredAt });
            e.HasOne<ApplicationUser>()
             .WithMany()
             .HasForeignKey(m => m.UserId)
             .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
